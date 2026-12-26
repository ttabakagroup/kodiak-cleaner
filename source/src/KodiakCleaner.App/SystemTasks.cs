using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App;

/// <summary>
/// The Windows tasks under Advanced Cleaning. Each uses Windows' own tool for the job (DISM, powercfg, compact, the shadow copy
/// and event log services, netsh, and Disk Cleanup's own item handlers) from System32, so nothing is done in a way Windows doesn't support.
/// </summary>
public static class SystemTasks
{
    /// <summary>What a task would do, measured where Windows can tell: the bytes it would free (0 when unknown) and a short note.</summary>
    public sealed record Plan(long Bytes, string Note);

    private static string Sys(string exe) => Path.Combine(Environment.SystemDirectory, exe);
    private static string SystemDrive => (Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\").TrimEnd('\\');

    public static Plan Analyze(string id) => id switch
    {
        "task.hibernate" => HibernationFile() is { } size and > 0
            ? new Plan(size, "Hibernation is on")
            : new Plan(0, "Hibernation is already off"),
        "task.shadows" => ShadowCount() switch
        {
            null => new Plan(0, "Couldn't count shadow copies"),
            <= 1 and var n => new Plan(0, n == 1 ? "Only the newest one exists; it is kept" : "None found"),
            var n => new Plan(0, $"{n - 1} older of {n} would be deleted"),
        },
        "task.eventlogs" => new Plan(EventLogFiles().Sum(f => SafeLength(f)), "Application, System and Setup logs"),
        "task.runmru" => new Plan(0, RunMruCount() is var c and > 0 ? TargetRun.Plural(c, "command") : "Nothing typed yet"),
        _ when RegistryLists.Lists.ContainsKey(id) => new Plan(0, RegistryLists.Count(id) is var n and > 0 ? TargetRun.Plural(n, "entry") : "Nothing to clear"),
        "task.envpath" => new Plan(0, PathCleanup.Missing().Count is var m and > 0 ? TargetRun.Plural(m, "missing folder") : "Every folder exists"),
        "task.components" => new Plan(0, "Windows measures this when it runs"),
        "task.compactos" => new Plan(0, "Windows measures this when it runs"),
        "task.fontcache" => new Plan(FontCacheFiles().Sum(SafeLength), "Ready"),
        "task.netusage" => new Plan(SruFiles().Sum(SafeLength), "Ready"),
        "task.netpasswords" => new Plan(0, SavedNetworkCredentials() is { Count: > 0 } c ? TargetRun.Plural(c.Count, "saved password") : "None saved"),
        "task.storagesense" => StorageSense.IsThere() ? new Plan(0, "Windows measures this when it runs") : new Plan(0, "Not on this version of Windows"),
        _ when DiskCleanup.Handlers.ContainsKey(id) => DiskCleanup.Find(id) is null
            ? new Plan(0, "Not on this version of Windows")
            : new Plan(0, "Windows measures this when it runs"),
        _ => new Plan(0, "Ready"),
    };

    /// <returns>Bytes freed (0 when Windows doesn't say) and a status line.</returns>
    public static (long Freed, string Status) Run(string id, CancellationToken ct, IProgress<TaskProgress>? progress = null)
    {
        switch (id)
        {
            case "task.dns":
                return (0, DnsFlushResolverCache() ? "DNS cache emptied" : "Windows couldn't empty the DNS cache");
            case "task.clipboard":
                var cleared = Application.Current.Dispatcher.Invoke(ClipboardHelper.Clear);
                return (0, cleared ? "Clipboard emptied" : "Another program is using the clipboard");
            case "task.runmru":
                return (0, ClearRunMru());
            case "task.branchcache":
                return (0, Tool(Sys("netsh.exe"), "branchcache flush", TimeSpan.FromMinutes(2), ct) == 0 ? "BranchCache emptied" : "BranchCache isn't in use on this PC");
            case "task.components":
                // DISM draws its own percentage bar; each redraw becomes this step's progress (0.9.30).
                return Measured(() => Tool(Sys("Dism.exe"), "/Online /Cleanup-Image /StartComponentCleanup /NoRestart", TimeSpan.FromHours(2), ct,
                        out _, piece => { if (ToolProgress.Dism(piece) is { } p) progress?.Report(p); }),
                    "Windows component store cleaned up", "DISM reported a problem (code {0})");
            case "task.compactos":
                // compact names each folder and file it compresses; the count is this step's progress (0.9.30).
                var counter = new ToolProgress.CompactCounter();
                return Measured(() => Tool(Sys("compact.exe"), "/CompactOS:always", TimeSpan.FromHours(3), ct,
                        out _, piece => { if (counter.Read(piece) is { } p) progress?.Report(p); }),
                    "Windows is now compressed", "compact reported a problem (code {0})");
            case "task.hibernate":
                return Measured(() => Tool(Sys("powercfg.exe"), "/hibernate off", TimeSpan.FromMinutes(2), ct),
                    "Hibernation turned off", "powercfg reported a problem (code {0})");
            case "task.shadows":
                return Measured(() => DeleteOlderShadows(ct), "Older shadow copies deleted", "Windows reported a problem deleting a shadow copy (code {0})");
            case "task.eventlogs":
                return ClearEventLogs(ct);
            case "task.traynotify":
                return (0, ClearTrayIcons());
            case var list when RegistryLists.Lists.ContainsKey(list):
                return (0, RegistryLists.Clear(list));
            case "task.envpath":
                return (0, PathCleanup.Run());
            case "task.fontcache":
                return RebuildServiceFiles("FontCache", FontCacheFiles, "Font cache deleted; Windows rebuilds it", ct);
            case "task.netusage":
                return RebuildServiceFiles("DPS", SruFiles, "Usage record deleted; Windows starts a new one", ct);
            case "task.netpasswords":
                return (0, ClearNetworkCredentials(ct));
            case "task.wipefree":
                return WipeFreeSpace(ct, progress);
            case "task.storagesense":
                return StorageSense.Run(ct);
            case var dc when DiskCleanup.Handlers.ContainsKey(dc):
                return DiskCleanup.Run(dc, ct, progress);
            default:
                return (0, "Unknown task");
        }
    }

    /// <summary>
    /// Wipe Free Space (Ted, 2026-12-03: he couldn't tell what it did or whether it was zeroing anything). Was Windows' cipher /w,
    /// which runs three passes (zeros, ones, random) for hours with no way to tell how far along it is, and kept running after Stop.
    /// Now Kodiak Cleaner's own free-space wipe, the one Drive Wiper uses: one pass of zeros (NIST SP 800-88 Clear) written as filler
    /// files in a folder on the Windows drive until it's full, then deleted. Every 64 MB it reports what it's writing, how much of how
    /// much, the speed and the time left; Stop deletes the filler files at once. Existing files are never touched.
    /// </summary>
    private static (long, string) WipeFreeSpace(CancellationToken ct, IProgress<TaskProgress>? progress)
    {
        var root = SystemDrive + "\\";
        var meter = new WipeMeter();
        progress?.Report(new TaskProgress(WipeMeter.Starting, null));
        // Reported from the writing thread; the caller's Progress<T> moves it to the window (or the console) itself.
        var report = progress is null ? null
            : new InlineProgress<WipeProgress>(p => progress.Report(new TaskProgress(meter.Describe(p), WipeMeter.Percent(p), WipeMeter.Brief(p))));
        try
        {
            var written = FreeSpaceWiper.Wipe(root, 1, () => new DriveInfo(root).AvailableFreeSpace, report, ct);
            return (0, $"Free space wiped: {ByteSize.Format(written)} of zeros written, then removed");
        }
        catch (OperationCanceledException)
        {
            return (0, "Stopped; the space was given back");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (0, "Free space wasn't wiped: " + e.Message);
        }
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    /// <summary>
    /// Explorer keeps the tray icon list in memory and writes it back when it closes, so it is stopped first (without letting it
    /// save), the list cleared (backed up first), and Explorer started again. Only this account's Explorer is touched.
    /// </summary>
    private static string ClearTrayIcons()
    {
        if (RegistryLists.Count("task.traynotify") == 0) return "Nothing to clear";
        var session = Process.GetCurrentProcess().SessionId;
        var stopped = false;
        foreach (var p in Process.GetProcessesByName("explorer"))
            using (p)
            {
                if (p.SessionId != session) continue;
                try { p.Kill(); p.WaitForExit(5000); stopped = true; }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        var result = RegistryLists.Clear("task.traynotify");
        if (stopped)
        {
            // Windows usually starts Explorer again by itself; start it if it hasn't after a few seconds.
            for (var i = 0; i < 6 && Process.GetProcessesByName("explorer").All(p => { using (p) return p.SessionId != session; }); i++)
                Thread.Sleep(500);
            if (Process.GetProcessesByName("explorer").All(p => { using (p) return p.SessionId != session; }))
                try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = true }); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            result += "; the taskbar restarted";
        }
        return result;
    }

    /// <summary>Runs a tool and reports how much free space the Windows drive gained.</summary>
    private static (long, string) Measured(Func<int> run, string done, string failed)
    {
        var before = FreeSpace();
        var code = run();
        var gained = Math.Max(0, FreeSpace() - before);
        return code == 0 ? (gained, done) : (gained, string.Format(failed, code));
    }

    private static long FreeSpace()
    {
        try { return new DriveInfo(SystemDrive).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>Runs a Windows tool hidden and waits for it. Returns its exit code (-1 if it couldn't start or was cancelled).</summary>
    private static int Tool(string exe, string arguments, TimeSpan limit, CancellationToken ct) => Tool(exe, arguments, limit, ct, out _);

    private static int Tool(string exe, string arguments, TimeSpan limit, CancellationToken ct, out string output) =>
        Tool(exe, arguments, limit, ct, out output, null);

    /// <param name="onPiece">Called with each line (and each carriage-return redraw) the tool prints, as it prints it, so its own
    /// progress can be shown while it works (0.9.30).</param>
    private static int Tool(string exe, string arguments, TimeSpan limit, CancellationToken ct, out string output, Action<string>? onPiece)
    {
        output = "";
        if (!File.Exists(exe)) return -1;
        var info = new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false, CreateNoWindow = true,
            // Hidden too (Ted, 0.9.23: Clean Everything and the command line run silently): CreateNoWindow only hides console windows,
            // and this asks Windows to start a windowed tool such as Disk Cleanup's progress window hidden as well.
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        try
        {
            using var p = Process.Start(info);
            if (p is null) return -1;
            var read = onPiece is null ? p.StandardOutput.ReadToEndAsync() : Stream(p.StandardOutput, onPiece);
            p.StandardError.ReadToEndAsync();
            var deadline = DateTime.UtcNow + limit;
            // A cancel stops waiting, not the tool: stopping DISM or compact part way could leave Windows half done.
            while (!p.WaitForExit(500))
                if (ct.IsCancellationRequested || DateTime.UtcNow > deadline) return -1;
            output = read.Result;
            return p.ExitCode;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { return -1; }
    }

    /// <summary>Reads a tool's output as it comes, handing each piece on; returns all of it at the end.</summary>
    private static async Task<string> Stream(StreamReader reader, Action<string> onPiece)
    {
        var all = new System.Text.StringBuilder();
        var splitter = new ToolProgress.Splitter(piece =>
        {
            try { onPiece(piece); }
            catch (Exception e) when (e is FormatException or ArgumentException or InvalidOperationException) { } // progress never stops the tool
        });
        var buffer = new char[4096];
        int n;
        while ((n = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
        {
            all.Append(buffer, 0, n);
            splitter.Add(buffer.AsSpan(0, n));
        }
        splitter.End();
        return all.ToString();
    }

    private static long? HibernationFile()
    {
        try
        {
            var file = new FileInfo(Path.Combine(SystemDrive + "\\", "hiberfil.sys"));
            return file.Exists ? file.Length : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static int? ShadowCount() => ShadowCopies.List(SystemDrive)?.Count;

    /// <summary>Deletes every shadow copy but the newest, oldest first, through Windows' own shadow copy provider. Never the newest.</summary>
    private static int DeleteOlderShadows(CancellationToken ct) => ShadowCopies.DeleteAllButNewest(SystemDrive, ct);

    private static readonly string[] EventLogs = { "Application", "System", "Setup" };

    private static IEnumerable<string> EventLogFiles() =>
        EventLogs.Select(l => Path.Combine(Environment.SystemDirectory, @"winevt\Logs", l + ".evtx"));

    private static long SafeLength(string file)
    {
        try { return File.Exists(file) ? new FileInfo(file).Length : 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>Clears each log through Windows' own event log service after exporting it to Backups\Event Logs. A log whose copy
    /// fails is left alone. (Not wevtutil since 0.9.84: its clear command is what malware runs to hide, and a virus scanner flagged it.)</summary>
    private static (long, string) ClearEventLogs(CancellationToken ct)
    {
        var folder = Settings.Data.EventLogs;
        Directory.CreateDirectory(folder);
        var before = EventLogFiles().Sum(SafeLength);
        var failed = new List<string>();
        using var session = new System.Diagnostics.Eventing.Reader.EventLogSession();
        foreach (var log in EventLogs)
        {
            ct.ThrowIfCancellationRequested();
            // Export first and check the copy exists; only then clear. No copy, no clear.
            var backup = Path.Combine(folder, $"{DateTime.Now:yyyy-MM-dd_HHmmss}_{log}.evtx");
            try
            {
                session.ExportLog(log, System.Diagnostics.Eventing.Reader.PathType.LogName, "*", backup);
                if (!File.Exists(backup)) { failed.Add(log); continue; }
                session.ClearLog(log);
            }
            catch (Exception e) when (e is System.Diagnostics.Eventing.Reader.EventLogException or UnauthorizedAccessException or IOException)
            {
                failed.Add(log);
            }
        }
        var freed = Math.Max(0, before - EventLogFiles().Sum(SafeLength));
        return failed.Count == 0
            ? (freed, "Cleared; copies saved in Backups\\Event Logs")
            : (freed, $"Not cleared (no copy could be saved): {string.Join(", ", failed)}");
    }

    private static string WinDir(string rel) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), rel);

    /// <summary>The Windows Font Cache service's files (it locks them while it runs).</summary>
    private static IEnumerable<string> FontCacheFiles() =>
        SafeFiles(WinDir(@"ServiceProfiles\LocalService\AppData\Local\FontCache"), "*.dat")
            .Concat(SafeFiles(WinDir(@"ServiceProfiles\LocalService\AppData\Local"), "FontCache*.dat"))
            .Append(Sys("FNTCACHE.DAT")).Where(File.Exists);

    /// <summary>System Resource Usage Monitor's database (network and battery usage per app), kept by the Diagnostic Policy Service.</summary>
    private static IEnumerable<string> SruFiles() => SafeFiles(Sys("sru"), "*");

    private static IEnumerable<string> SafeFiles(string folder, string pattern)
    {
        try { return Directory.Exists(folder) ? Directory.GetFiles(folder, pattern) : Array.Empty<string>(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    /// <summary>
    /// Stops a Windows service, deletes the cache files it keeps open, and always starts it again (net stop/start wait for it).
    /// Files still locked are left alone.
    /// </summary>
    private static (long, string) RebuildServiceFiles(string service, Func<IEnumerable<string>> files, string done, CancellationToken ct)
    {
        long freed = 0;
        int failed = 0;
        Tool(Sys("net.exe"), $"stop {service} /y", TimeSpan.FromMinutes(2), ct);
        try
        {
            foreach (var file in files().ToList())
            {
                var size = SafeLength(file);
                try { File.Delete(file); freed += size; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed++; }
            }
        }
        finally { Tool(Sys("net.exe"), $"start {service}", TimeSpan.FromMinutes(2), CancellationToken.None); }
        return (freed, failed == 0 ? done : $"{done}; {failed:N0} in use were left alone");
    }

    /// <summary>Credential Manager's Windows (domain) credentials, from cmdkey /list: their targets.</summary>
    private static List<string> SavedNetworkCredentials()
    {
        if (Tool(Sys("cmdkey.exe"), "/list", TimeSpan.FromMinutes(1), CancellationToken.None, out var text) != 0) return new();
        return KodiakCleaner.Core.Cleaning.NetworkCredentials.Parse(text);
    }

    private static string ClearNetworkCredentials(CancellationToken ct)
    {
        var targets = SavedNetworkCredentials();
        if (targets.Count == 0) return "None saved";
        int failed = targets.Count(t => Tool(Sys("cmdkey.exe"), $"/delete:\"{t}\"", TimeSpan.FromMinutes(1), ct) != 0);
        return failed == 0 ? $"Removed {TargetRun.Plural(targets.Count, "saved password")}" : $"Removed {targets.Count - failed:N0}; {failed:N0} couldn't be removed";
    }

    private const string RunMruKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU";

    private static int RunMruCount()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunMruKey);
            return key?.GetValueNames().Count(n => n.Length > 0) ?? 0;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return 0; }
    }

    /// <summary>Backs up the Run box history to a .reg file, then empties it. Nothing is changed if the backup fails.</summary>
    private static string ClearRunMru()
    {
        if (RunMruCount() == 0) return "Nothing to clear";
        try
        {
            RegistryBackup.Save(new[] { new RegistryLocation(RegistryHive.CurrentUser, RegistryView.Default, RunMruKey) }, "Run_History");
            using var key = Registry.CurrentUser.OpenSubKey(RunMruKey, writable: true);
            if (key is null) return "Nothing to clear";
            foreach (var name in key.GetValueNames().Where(n => n.Length > 0)) key.DeleteValue(name, throwOnMissingValue: false);
            return "Cleared; backup saved";
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return "Couldn't be backed up, so nothing was changed";
        }
    }

    /// <summary>
    /// History lists in HKEY_CURRENT_USER (Explorer's recent lists, typed addresses, User Assist, ...). Each list's keys are backed up
    /// to one .reg file before anything is removed, and nothing is changed when the backup fails. The keys themselves stay.
    /// </summary>
    private static class RegistryLists
    {
        private const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer";

        /// <param name="Values">Only these values; null for every value (and every subkey when <paramref name="Subkeys"/> is set).</param>
        /// <param name="Keep">Values never removed (MUI Cache's LangID, which Windows needs).</param>
        public sealed record List(string Backup, Func<IEnumerable<string>> Keys, string[]? Values = null, bool Subkeys = true, string[]? Keep = null)
        {
            public bool Removable(string value) => value.Length > 0 && !(Keep?.Contains(value, StringComparer.OrdinalIgnoreCase) ?? false);
        }

        private static Func<IEnumerable<string>> Fixed(params string[] keys) => () => keys;

        public static readonly Dictionary<string, List> Lists = new()
        {
            ["task.explorermru"] = new("Explorer_Lists", Fixed($@"{Explorer}\RecentDocs", $@"{Explorer}\ComDlg32\OpenSavePidlMRU",
                $@"{Explorer}\ComDlg32\LastVisitedPidlMRU", $@"{Explorer}\ComDlg32\OpenSaveMRU", $@"{Explorer}\ComDlg32\LastVisitedMRU",
                $@"{Explorer}\TypedPaths", $@"{Explorer}\WordWheelQuery")),
            ["task.typedurls"] = new("Typed_URLs", Fixed(@"Software\Microsoft\Internet Explorer\TypedURLs", @"Software\Microsoft\Internet Explorer\TypedURLsTime")),
            // Each UserAssist GUID keeps its counts in a Count subkey.
            ["task.userassist"] = new("User_Assist", () => Subkeys($@"{Explorer}\UserAssist").Select(k => $@"{Explorer}\UserAssist\{k}\Count")),
            ["task.menuorder"] = new("Menu_Order", Fixed($@"{Explorer}\MenuOrder")),
            ["task.shellbags"] = new("Folder_Views", Fixed(@"Software\Microsoft\Windows\Shell\BagMRU", @"Software\Microsoft\Windows\Shell\Bags",
                @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\BagMRU", @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags")),
            ["task.regedit"] = new("Regedit_Last_Key", Fixed(@"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit"), new[] { "LastKey" }),
            ["task.7zip"] = new("7-Zip_History", Fixed(@"Software\7-Zip\FM", @"Software\7-Zip\Compression"),
                new[] { "FolderHistory", "CopyHistory", "PathHistory", "ArcHistory" }),
            // 0.9.14 Beta (Ted's deep-clean list).
            ["task.muicache"] = new("MUI_Cache", Fixed(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache"),
                Subkeys: false, Keep: new[] { "LangID" }),
            ["task.rdpmru"] = new("Remote_Desktop_Recent", Fixed(@"Software\Microsoft\Terminal Server Client\Default", @"Software\Microsoft\Terminal Server Client\Servers")),
            ["task.ieforms"] = new("IE_Form_History", Fixed(@"Software\Microsoft\Internet Explorer\IntelliForms\Storage1"), Subkeys: false),
            ["task.iepasswords"] = new("IE_Saved_Passwords", Fixed(@"Software\Microsoft\Internet Explorer\IntelliForms\Storage2"), Subkeys: false),
            // 0.9.23 (Ted's screenshots): the notification area's icon history; Windows rebuilds it.
            ["task.traynotify"] = new("Tray_Notifications", Fixed(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\TrayNotify"),
                new[] { "IconStreams", "PastIconsStream" }),
            ["task.ielastdownload"] = new("IE_Download_Folder", Fixed(@"Software\Microsoft\Internet Explorer\Main"), new[] { "Default Download Directory" }),
        };

        private static IEnumerable<string> Subkeys(string path)
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            return key?.GetSubKeyNames() ?? Array.Empty<string>();
        }

        /// <summary>How many values and subkeys would go; 0 when the list is empty or can't be read.</summary>
        public static int Count(string id)
        {
            var list = Lists[id];
            try
            {
                int n = 0;
                foreach (var path in list.Keys())
                {
                    using var key = Registry.CurrentUser.OpenSubKey(path);
                    if (key is null) continue;
                    n += list.Values is { } names
                        ? names.Count(v => key.GetValue(v) is not null)
                        : key.GetValueNames().Count(list.Removable) + (list.Subkeys ? key.SubKeyCount : 0);
                }
                return n;
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return 0; }
        }

        public static string Clear(string id)
        {
            if (Count(id) == 0) return "Nothing to clear";
            var list = Lists[id];
            var keys = list.Keys().ToList();
            try
            {
                RegistryBackup.Save(keys.Select(k => new RegistryLocation(RegistryHive.CurrentUser, RegistryView.Default, k)), list.Backup);
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                return "Couldn't be backed up, so nothing was changed";
            }
            int failed = 0;
            foreach (var path in keys)
            {
                try
                {
                    using var key = Registry.CurrentUser.OpenSubKey(path, writable: true);
                    if (key is null) continue;
                    foreach (var name in list.Values ?? key.GetValueNames().Where(list.Removable).ToArray())
                        key.DeleteValue(name, throwOnMissingValue: false);
                    if (list.Values is null && list.Subkeys)
                        foreach (var sub in key.GetSubKeyNames()) key.DeleteSubKeyTree(sub, throwOnMissingSubKey: false);
                }
                catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException) { failed++; }
            }
            return failed == 0 ? "Cleared; backup saved" : "Partly cleared (some entries are in use); backup saved";
        }
    }

    /// <summary>
    /// Takes folders that are gone off the PATH setting: the user's always, the system's only when running as administrator. Both
    /// values are backed up to one .reg file first, keep their kind (so %SystemRoot% and similar still work), and only folders on
    /// fixed drives that are ready count as gone.
    /// </summary>
    private static class PathCleanup
    {
        private const string UserKey = "Environment";
        private const string SystemKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";

        private static IEnumerable<(RegistryHive Hive, string Key)> Places() =>
            Elevation.IsAdministrator ? new[] { (RegistryHive.CurrentUser, UserKey), (RegistryHive.LocalMachine, SystemKey) } : new[] { (RegistryHive.CurrentUser, UserKey) };

        private static bool IsMissing(string entry) => PathSafety.IsMissingOnFixedDrive(Environment.ExpandEnvironmentVariables(entry));

        private static (string Value, RegistryValueKind Kind)? Read(RegistryHive hive, string path)
        {
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var key = root.OpenSubKey(path);
            if (key?.GetValue("Path", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string value) return null;
            return (value, key.GetValueKind("Path"));
        }

        public static IReadOnlyList<string> Missing()
        {
            try
            {
                return Places().SelectMany(p => Read(p.Hive, p.Key) is { } v ? PathSafety.RemoveMissingPathEntries(v.Value, IsMissing).Removed : Array.Empty<string>()).ToList();
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return Array.Empty<string>(); }
        }

        public static string Run()
        {
            var places = Places().ToList();
            if (Missing().Count == 0) return "Every folder exists";
            try
            {
                RegistryBackup.Save(places.Select(p => new RegistryLocation(p.Hive, RegistryView.Default, p.Key, "Path")), "Environment_Path");
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                return "Couldn't be backed up, so nothing was changed";
            }
            int removed = 0;
            try
            {
                foreach (var (hive, path) in places)
                {
                    if (Read(hive, path) is not { } v) continue;
                    var (value, gone) = PathSafety.RemoveMissingPathEntries(v.Value, IsMissing);
                    if (gone.Count == 0) continue;
                    using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
                    using var key = root.OpenSubKey(path, writable: true);
                    if (key is null) continue;
                    key.SetValue("Path", value, v.Kind == RegistryValueKind.ExpandString ? RegistryValueKind.ExpandString : RegistryValueKind.String);
                    removed += gone.Count;
                }
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            // Tell open programs (Explorer, new command prompts) that the setting changed.
            SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Environment", 0x0002, 2000, out _);
            return removed > 0 ? $"Removed {TargetRun.Plural(removed, "missing folder")}; backup saved" : "Nothing could be changed";
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
    }

    /// <summary>
    /// Windows' own Storage Sense (Ted, 0.9.23): starts Windows' StorageSense task (\Microsoft\Windows\DiskFootprint), the same
    /// cleanup Settings > System > Storage runs, and waits for it. The task itself and the person's Storage Sense settings are never
    /// changed. Windows gives other programs no way to press Settings' Temporary Files "Remove files" button; that page and Disk
    /// Cleanup use the same Windows cleanup handlers, which the task.dc.* items run one at a time.
    /// </summary>
    private static class StorageSense
    {
        private const string Folder = @"\Microsoft\Windows\DiskFootprint";
        private const string Name = "StorageSense";

        private static dynamic? GetTask()
        {
            try
            {
                var type = Type.GetTypeFromProgID("Schedule.Service");
                if (type is null) return null;
                dynamic service = Activator.CreateInstance(type)!;
                service.Connect();
                return service.GetFolder(Folder).GetTask(Name);
            }
            catch (Exception e) when (e is COMException or FileNotFoundException or UnauthorizedAccessException
                                          or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return null; }
        }

        public static bool IsThere() => GetTask() is not null;

        public static (long, string) Run(CancellationToken ct)
        {
            if (GetTask() is not { } task) return (0, "Storage Sense isn't on this version of Windows");
            try
            {
                if (!(bool)task.Enabled) return (0, "Windows' Storage Sense task is turned off on this PC");
                var before = FreeSpace();
                const int ignoreConstraints = 0x2; // run now, not only when the PC is idle
                task.RunEx(null, ignoreConstraints, 0, "");
                var watch = Stopwatch.StartNew();
                Thread.Sleep(2000);
                while ((int)task.State == 4 /* TASK_STATE_RUNNING */ && watch.Elapsed < TimeSpan.FromMinutes(30))
                {
                    if (ct.IsCancellationRequested)
                        return (Math.Max(0, FreeSpace() - before), "Stopped waiting; Storage Sense finishes by itself");
                    Thread.Sleep(2000);
                }
                var gained = Math.Max(0, FreeSpace() - before);
                if ((int)task.State == 4) return (gained, "Storage Sense is still running; Windows finishes it by itself");
                var result = (int)task.LastTaskResult;
                return result == 0 ? (gained, "Cleaned by Windows' Storage Sense") : (gained, $"Storage Sense reported a problem (code 0x{result:X8})");
            }
            catch (Exception e) when (e is COMException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                return (0, "Windows didn't let Storage Sense start");
            }
        }
    }

    /// <summary>
    /// Runs one Disk Cleanup item through that item's own Windows handler (<see cref="VolumeCacheHandler"/>), for files that only
    /// Windows knows about or may delete (Defender, language packs, setup leftovers, File History). Disk Cleanup's own settings are
    /// never changed and the Disk Cleanup program never starts.
    /// </summary>
    private static class DiskCleanup
    {
        private const string Root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches";

        /// <summary>The item as Disk Cleanup shows it, and the handler key names it has on Windows 10 and 11.</summary>
        public sealed record Handler(string Display, string[] Keys);

        public static readonly Dictionary<string, Handler> Handlers = new()
        {
            ["task.dc.defender"] = new("Microsoft Defender Antivirus", new[] { "Windows Defender" }),
            ["task.dc.drivers"] = new("Device driver packages", new[] { "Device Driver Packages" }),
            ["task.dc.esd"] = new("Windows ESD installation files", new[] { "Windows ESD installation files" }),
            ["task.dc.oldwindows"] = new("Previous Windows installation(s)", new[] { "Previous Installations" }),
            ["task.dc.diagviewer"] = new("Diagnostic data viewer database files", new[] { "Diagnostic Data Viewer database files" }),
            ["task.dc.feedbackhub"] = new("Feedback Hub Archive log files", new[] { "Feedback Hub Archive log files" }),
            ["task.dc.filehistory"] = new("User file history", new[] { "User file versions" }),
            ["task.dc.language"] = new("Language Resource Files", new[] { "Language Pack" }),
            ["task.dc.retaildemo"] = new("RetailDemo Offline Content", new[] { "RetailDemo Offline Content" }),
            ["task.dc.setup"] = new("Temporary Setup Files", new[] { "Temporary Setup Files" }),
            ["task.dc.setuplogs"] = new("Setup Log Files", new[] { "Setup Log Files" }),
            ["task.dc.upgradelogs"] = new("Windows upgrade log files", new[] { "Windows Upgrade Log Files" }),
            ["task.dc.updatecleanup"] = new("Windows Update Cleanup", new[] { "Update Cleanup" }),
            // Found by the name Disk Cleanup shows, since its key name differs between Windows versions.
            ["task.dc.wininstall"] = new("Temporary Windows installation files", Array.Empty<string>()),
        };

        private static RegistryKey OpenRoot(bool writable) =>
            RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(Root, writable)
            ?? throw new IOException("Disk Cleanup isn't installed");

        /// <summary>The handler key for this item: the one whose shown name matches, else a known key name. Null when there is none.</summary>
        public static string? Find(string id)
        {
            var handler = Handlers[id];
            try
            {
                using var root = OpenRoot(writable: false);
                var names = root.GetSubKeyNames();
                foreach (var name in names)
                {
                    using var key = root.OpenSubKey(name);
                    if (key?.GetValue("Display") is string display &&
                        string.Equals(ShownName(display), handler.Display, StringComparison.OrdinalIgnoreCase))
                        return name;
                }
                return handler.Keys.FirstOrDefault(k => names.Contains(k, StringComparer.OrdinalIgnoreCase));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
        }

        /// <summary>
        /// Runs the item's own Windows handler directly (<see cref="VolumeCacheHandler"/>), never the Disk Cleanup program, so
        /// nothing opens on screen (Ted, 0.9.23). Windows' handler decides what is safe to remove, as it does inside Disk Cleanup.
        /// </summary>
        public static (long, string) Run(string id, CancellationToken ct, IProgress<TaskProgress>? progress = null) => RunHandler(id, purge: true, ct, progress);

        private static (long, string) RunHandler(string id, bool purge, CancellationToken ct, IProgress<TaskProgress>? progress = null)
        {
            if (Find(id) is not { } name) return (0, "Not on this version of Windows");
            try
            {
                using var root = OpenRoot(writable: false);
                using var key = root.OpenSubKey(name);
                if (key is null) return (0, "Not on this version of Windows");
                var before = purge ? FreeSpace() : 0;
                var (bytes, status) = VolumeCacheHandler.Run(key, name, SystemDrive + "\\", purge, ct, progress);
                if (!purge) return (bytes ?? 0, status);
                // The drive's own count is the truth; the handler's estimate is the fallback when other programs write meanwhile.
                var gained = Math.Max(0, FreeSpace() - before);
                return (gained > 0 ? gained : Math.Max(0, bytes ?? 0), status);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return (0, "Windows didn't allow this item to be read");
            }
        }

        /// <summary>Disk Cleanup's names are often "@file.dll,-123" pointers to text inside Windows; this reads the text.</summary>
        private static string ShownName(string display)
        {
            if (!display.StartsWith('@')) return display;
            var text = new System.Text.StringBuilder(512);
            return SHLoadIndirectString(Environment.ExpandEnvironmentVariables(display), text, text.Capacity, IntPtr.Zero) == 0
                ? text.ToString() : display;
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int SHLoadIndirectString(string source, System.Text.StringBuilder output, int size, IntPtr reserved);
    }

    [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
    private static extern bool DnsFlushResolverCacheNative();

    private static bool DnsFlushResolverCache()
    {
        try { return DnsFlushResolverCacheNative(); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }
}
