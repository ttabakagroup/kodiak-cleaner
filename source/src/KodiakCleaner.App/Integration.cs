using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Windows.Shell;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App;

/// <summary>Everything Kodiak Cleaner registers with Windows. Each feature can be turned on and off from Settings.</summary>
public static class Integration
{
    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "KodiakCleaner.exe");

    /// <summary>The package family name when Kodiak Cleaner runs as a Store (MSIX) app; null for the MSI and portable copies. Declared
    /// before <see cref="Kind"/>, which reads it while the class starts.</summary>
    public static string? PackageFamilyName { get; } = ReadPackageFamilyName();

    /// <summary>Portable, the MSI, or the Microsoft Store package. Worked out once; the rules are in <see cref="InstallKinds"/>.</summary>
    public static InstallKind Kind { get; } = InstallKinds.Detect(ExePath,
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), PackageFamilyName is not null);

    /// <summary>True when running from the MSI install location (Program Files), not a portable or Store copy.</summary>
    public static bool IsInstalled => Kind == InstallKind.Installed;

    /// <summary>True for the Microsoft Store copy.</summary>
    public static bool IsStore => Kind == InstallKind.Store;

    /// <summary>What Windows should start (see <see cref="InstallKinds.LaunchPath"/>): the Store copy's app alias, otherwise this exe.</summary>
    public static string LaunchPath => InstallKinds.LaunchPath(Kind, ExePath,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    private static string? ReadPackageFamilyName()
    {
        try
        {
            int length = 0;
            // 15700 = APPMODEL_ERROR_NO_PACKAGE (not packaged); 122 = ERROR_INSUFFICIENT_BUFFER (packaged, length now set).
            if (GetCurrentPackageFamilyName(ref length, null) != 122 || length <= 0) return null;
            var name = new char[length];
            return GetCurrentPackageFamilyName(ref length, name) == 0 ? new string(name, 0, Math.Max(0, length - 1)) : null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; } // Windows 7, Wine
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetCurrentPackageFamilyName(ref int packageFamilyNameLength, char[]? packageFamilyName);

    // ---- Clean when Windows starts -------------------------------------------------------------
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Names include the channel so Dev, Beta and Stable copies never overwrite each other's registrations.
    private static string RunValue => RunValueFor(AppInfo.Channel);
    private static string RunValueFor(KodiakCleaner.Core.About.ReleaseChannel channel) =>
        $"{KodiakCleaner.Core.About.ReleaseChannels.AppName(AppInfo.ShortName, channel)} AutoClean";
    public const string AutoCleanArg = "/autoclean";

    public static void SetCleanOnStartup(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (on) key.SetValue(RunValue, $"\"{LaunchPath}\" {AutoCleanArg}");
        else key.DeleteValue(RunValue, throwOnMissingValue: false);
    }

    // ---- Start Kodiak Cleaner when Windows starts (Ted, 2026-11-27, so Resource Watch can watch from sign-in) ----
    private static string StartValue => StartValueFor(AppInfo.Channel);
    private static string StartValueFor(KodiakCleaner.Core.About.ReleaseChannel channel) =>
        KodiakCleaner.Core.About.ReleaseChannels.AppName(AppInfo.ShortName, channel);
    /// <summary>Given by the sign-in entry: open as Settings.StartAs says (tray, minimized or window), and not counted as a start.</summary>
    public const string StartupArg = KodiakCleaner.Core.Util.StartHandOff.StartupArg;

    public static void SetStartWithWindows(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (on) key.SetValue(StartValue, $"\"{LaunchPath}\" {StartupArg}");
        else key.DeleteValue(StartValue, throwOnMissingValue: false);
    }

    // ---- Recycle Bin context menu ---------------------------------------------------------------
    // Per-user registration (HKCU\Software\Classes), so it needs no administrator rights.
    /// <summary>The Recycle Bin's per-user menu keys, which <see cref="RecycleBinMenuWatch"/> watches.</summary>
    public const string RecycleBinShellParent = @"Software\Classes\CLSID\{645FF040-5081-101B-9F08-00AA002F954E}\shell";
    private static string RecycleBinShell => RecycleBinShellFor(AppInfo.Id);
    private static string RecycleBinShellFor(string id) => RecycleBinShellParent + @"\" + id;

    /// <summary>
    /// The machine-wide copy of the entry (Ted, 2026-12-05). On Ted's PC something outside Kodiak Cleaner kept deleting the per-user
    /// entry after updates, while Kodiak Cleaner was closed. The installed (MSI) copy, when it runs as administrator, also writes the
    /// same verb under HKLM; Windows shows HKCU and HKLM verbs of the same name as one entry, so the menu stays even when the per-user
    /// one is deleted. Turning the setting off, Remove Windows Changes and uninstalling (--uninstall-system) remove it.
    /// </summary>
    public const string MachineRecycleBinShellParent = @"SOFTWARE\Classes\CLSID\{645FF040-5081-101B-9F08-00AA002F954E}\shell";
    private static string MachineRecycleBinShellFor(string id) => MachineRecycleBinShellParent + @"\" + id;
    private static bool UsesMachineRecycleBinMenu => Kind == InstallKind.Installed;

    public static bool MachineRecycleBinMenuExists()
    {
        using var command = Registry.LocalMachine.OpenSubKey(MachineRecycleBinShellFor(AppInfo.Id) + @"\command");
        return command?.GetValue("") is string text && text.Length > 0;
    }

    /// <summary>Removes the machine-wide entry of this channel and the others (needs administrator rights; uninstall and Remove Windows Changes).</summary>
    public static void RemoveMachineRecycleBinMenu()
    {
        foreach (var id in new[] { AppInfo.Id }.Concat(AppInfo.OtherChannels.Select(AppInfo.IdFor)))
            Registry.LocalMachine.DeleteSubKeyTree(MachineRecycleBinShellFor(id), throwOnMissingSubKey: false);
    }

    private static void WriteRecycleBinVerb(RegistryKey root, string path)
    {
        using var verb = root.CreateSubKey(path, writable: true);
        verb.SetValue("", $"Open {AppInfo.Name}...");
        // The icon comes from the exe itself; SyncAll sets it again at each start, so a Store update's new folder is picked up.
        verb.SetValue("Icon", $"\"{ExePath}\",0");
        using var cmd = verb.CreateSubKey("command", writable: true);
        cmd.SetValue("", $"\"{LaunchPath}\"");
        // 0.9.3 Beta's Store copy pointed the verb at a Windows 11 menu command (ExplorerCommandHandler), which hid the entry
        // from both menus on Ted's PC (2026-10-26). That command is gone; the value is removed from copies that set it.
        verb.DeleteValue("ExplorerCommandHandler", throwOnMissingValue: false);
    }
    private static DateTime _removedOnPurposeUtc = DateTime.MinValue;

    /// <summary>True for a few seconds after Kodiak Cleaner itself removed the entry, so the watch never puts it back then.</summary>
    public static bool RecentlyRemovedOnPurpose => DateTime.UtcNow - _removedOnPurposeUtc < TimeSpan.FromSeconds(10);

    public static bool RecycleBinMenuExists()
    {
        using var command = Registry.CurrentUser.OpenSubKey(RecycleBinShell + @"\command");
        return command?.GetValue("") is string text && text.Length > 0;
    }

    /// <summary>Raised after the Recycle Bin menu setting changed (Settings switch or the tray icon's menu), so both show it.</summary>
    public static event Action? RecycleBinMenuSettingChanged;

    /// <summary>Turns the Recycle Bin menu entry and its setting on or off together and saves the settings (Settings and the tray icon).</summary>
    public static void ChangeRecycleBinMenuSetting(bool on, string why)
    {
        SetRecycleBinMenu(on, why);
        TryQuietly(() => RecycleBinMenuCheck.SyncTask(on));
        Settings.Current.RecycleBinMenu = on;
        Settings.Current.Save();
        RecycleBinMenuSettingChanged?.Invoke();
    }

    /// <summary>Adds or removes Open Kodiak Cleaner on the Recycle Bin menu; every real change is logged with <paramref name="why"/>.</summary>
    public static void SetRecycleBinMenu(bool on, string why = "")
    {
        bool had = RecycleBinMenuExists();
        var because = why.Length > 0 ? " (" + why + ")" : "";
        if (!on)
        {
            _removedOnPurposeUtc = DateTime.UtcNow;
            Registry.CurrentUser.DeleteSubKeyTree(RecycleBinShell, throwOnMissingSubKey: false);
            if (had) KodiakCleaner.Core.Util.ActivityLog.Write("Windows", $"Removed the Recycle Bin menu entry{because}.");
            RemoveMachineCopy(because);
            return;
        }
        if (!had) KodiakCleaner.Core.Util.ActivityLog.Write("Windows", $"Added the Recycle Bin menu entry{because}.");
        WriteRecycleBinVerb(Registry.CurrentUser, RecycleBinShell);
        if (UsesMachineRecycleBinMenu && Elevation.IsAdministrator)
        {
            bool machineHad = MachineRecycleBinMenuExists();
            try
            {
                WriteRecycleBinVerb(Registry.LocalMachine, MachineRecycleBinShellFor(AppInfo.Id));
                if (!machineHad) KodiakCleaner.Core.Util.ActivityLog.Write("Windows", $"Added the machine-wide Recycle Bin menu entry{because}.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                KodiakCleaner.Core.Util.ActivityLog.Write("Windows", "The machine-wide Recycle Bin menu entry couldn't be written: " + e.Message);
            }
        }
    }

    private static void RemoveMachineCopy(string because)
    {
        if (!MachineRecycleBinMenuExists()) return;
        if (!Elevation.IsAdministrator)
        {
            KodiakCleaner.Core.Util.ActivityLog.Write("Windows", "The machine-wide Recycle Bin menu entry stays until Kodiak Cleaner runs as administrator, which removes it.");
            return;
        }
        try
        {
            RemoveMachineRecycleBinMenu();
            KodiakCleaner.Core.Util.ActivityLog.Write("Windows", $"Removed the machine-wide Recycle Bin menu entry{because}.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            KodiakCleaner.Core.Util.ActivityLog.Write("Windows", "The machine-wide Recycle Bin menu entry couldn't be removed: " + e.Message);
        }
    }

    // ---- Shred with Kodiak Cleaner (File Shredder, Ted 2026-12-15) ------------------------------------------------
    /// <summary>Explorer's per-user verb keys for files and folders (HKCU only, so no administrator rights are needed).</summary>
    public static IEnumerable<string> ShredMenuKeys => ShredMenuKeysFor(AppInfo.Id);
    private static IEnumerable<string> ShredMenuKeysFor(string id) =>
        new[] { @"Software\Classes\*\shell\", @"Software\Classes\Directory\shell\" }.Select(k => k + id + ".Shred");

    public static bool ShredMenuExists()
    {
        using var key = Registry.CurrentUser.OpenSubKey(ShredMenuKeys.First() + @"\command");
        return key is not null;
    }

    /// <summary>Adds or removes Shred with Kodiak Cleaner on the right-click menu of files and folders (every channel's on removal).</summary>
    public static void SetShredMenu(bool on, string why = "")
    {
        bool had = ShredMenuExists();
        var because = why.Length > 0 ? " (" + why + ")" : "";
        if (!on)
        {
            foreach (var id in new[] { AppInfo.Id }.Concat(AppInfo.OtherChannels.Select(AppInfo.IdFor)))
                foreach (var k in ShredMenuKeysFor(id)) Registry.CurrentUser.DeleteSubKeyTree(k, throwOnMissingSubKey: false);
            if (had) KodiakCleaner.Core.Util.ActivityLog.Write("Windows", $"Removed Shred with {AppInfo.Name} from the right-click menu{because}.");
            return;
        }
        foreach (var k in ShredMenuKeys)
        {
            using var verb = Registry.CurrentUser.CreateSubKey(k, writable: true);
            verb.SetValue("", $"Shred with {AppInfo.Name}...");
            verb.SetValue("Icon", $"\"{ExePath}\",0");
            verb.SetValue("MultiSelectModel", "Player"); // several picked files go to one start each, all into the same list
            using var cmd = verb.CreateSubKey("command", writable: true);
            cmd.SetValue("", $"\"{LaunchPath}\" {KodiakCleaner.Core.Tools.FileShredder.Arg}\"%1\"");
        }
        if (!had) KodiakCleaner.Core.Util.ActivityLog.Write("Windows", $"Added Shred with {AppInfo.Name} to the right-click menu{because}.");
    }

    // ---- Command line on PATH (Ted, 0.9.23) -------------------------------------------------------------
    /// <summary>The Store copy already has its own app alias, so the switch is only for the MSI and portable copies.</summary>
    public static bool CanAddToPath => !IsStore;

    /// <summary>
    /// Adds Kodiak Cleaner's folder to this person's PATH (HKCU\Environment, backed up to a .reg file first) or takes it out,
    /// together with any folder an earlier (moved) copy added. Writes kodiak.cmd beside a portable exe when it's missing (the Portable
    /// ZIP doesn't carry it since 0.9.31, Ted) and takes it away again when turned off, so a portable folder holds only what it needs.
    /// Open programs are told the setting changed; Command Prompt windows opened before need reopening.
    /// </summary>
    public static void SetCommandLine(bool on)
    {
        var s = Settings.Current;
        var folder = Path.GetDirectoryName(ExePath)!;
        if (on && !CanAddToPath) return;
        if (on) EnsureShim(folder);
        else if (Kind == InstallKind.Portable) RemoveShim(folder);
        using var env = Registry.CurrentUser.CreateSubKey("Environment", writable: true);
        var current = env.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
        var kind = env.GetValueNames().Contains("Path", StringComparer.OrdinalIgnoreCase) ? env.GetValueKind("Path") : RegistryValueKind.ExpandString;
        // Off only removes an entry Kodiak Cleaner added (remembered), so a folder the person put there themselves stays.
        var (value, changed) = CommandLinePath.Update(current, on ? folder : s.CommandLinePathEntry ?? "", s.CommandLinePathEntry, on);
        if (changed)
        {
            KodiakCleaner.Core.RegistryTools.RegistryBackup.Save(new[]
            {
                new KodiakCleaner.Core.RegistryTools.RegistryLocation(RegistryHive.CurrentUser, RegistryView.Default, "Environment", "Path"),
            }, "Environment_Path");
            env.SetValue("Path", value, kind == RegistryValueKind.String ? RegistryValueKind.String : RegistryValueKind.ExpandString);
            SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Environment", 0x0002, 2000, out _);
            ActivityLog.Write("Settings", on ? $"Added {folder} to your PATH (command: {CommandLinePath.CommandName})." : "Took Kodiak Cleaner's folder out of your PATH.");
        }
        s.CommandLinePathEntry = on ? folder : null;
        s.Save();
    }

    private static void EnsureShim(string folder)
    {
        var shim = Path.Combine(folder, CommandLinePath.ShimFileName);
        try { if (!File.Exists(shim)) File.WriteAllText(shim, CommandLinePath.Shim, Encoding.ASCII); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Program Files: the MSI ships it
    }

    /// <summary>Removes kodiak.cmd from a portable folder (one this copy wrote, or one an older Portable ZIP brought), only when it's
    /// still exactly Kodiak Cleaner's own (never a file the person changed).</summary>
    private static void RemoveShim(string folder)
    {
        var shim = Path.Combine(folder, CommandLinePath.ShimFileName);
        try { if (File.Exists(shim) && File.ReadAllText(shim) == CommandLinePath.Shim) File.Delete(shim); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);

    // ---- Skip UAC (scheduled task that runs Kodiak Cleaner with highest privileges) --------------------
    private static string TaskName => SkipUacTaskFor(AppInfo.Id);
    private static string SkipUacTaskFor(string id) => $@"{id}\SkipUAC";
    public const string ElevatedArg = "/elevated";

    /// <summary>Only offered for the MSI copy: a task pointing at a user-writable exe (portable, or the Store's alias) would let anything elevate.</summary>
    public static bool CanSkipUac => InstallKinds.MayStartElevatedWithoutPrompt(Kind);

    public static void SetSkipUac(bool on)
    {
        if (!on)
        {
            RunSchtasks($"/Delete /TN \"{TaskName}\" /F", ignoreErrors: true);
            foreach (var c in AppInfo.OtherChannels) RunSchtasks($"/Delete /TN \"{SkipUacTaskFor(AppInfo.IdFor(c))}\" /F", ignoreErrors: true);
            return;
        }
        if (!CanSkipUac) throw new InvalidOperationException("Skipping UAC is only available for the installed version.");
        var user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        var exe = SecurityElement.Escape(ExePath);
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Starts {SecurityElement.Escape(AppInfo.Name)} with administrator rights without a UAC prompt. Turn off in {SecurityElement.Escape(AppInfo.Name)} Settings.</Description></RegistrationInfo>
              <Principals>
                <Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
              </Settings>
              <Actions Context="Author"><Exec><Command>{exe}</Command><Arguments>{ElevatedArg}</Arguments></Exec></Actions>
            </Task>
            """;
        var file = Path.Combine(Path.GetTempPath(), $"kodiakcleaner-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            RunSchtasks($"/Create /TN \"{TaskName}\" /XML \"{file}\" /F", ignoreErrors: false);
            // An earlier channel's task (a Dev install updated to Beta) is replaced by this one.
            foreach (var c in AppInfo.OtherChannels) RunSchtasks($"/Delete /TN \"{SkipUacTaskFor(AppInfo.IdFor(c))}\" /F", ignoreErrors: true);
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// Starts the elevated copy through the task. Returns false if the task is missing. A Dev install updated to Beta still
    /// has the Dev build's task (it runs the same exe) until the elevated copy moves it over, so that one is tried too.
    /// </summary>
    public static bool TryLaunchViaTask(IReadOnlyCollection<string>? args = null)
    {
        // The elevated copy reads these (Task Scheduler can't pass arguments); a plain start clears any left over.
        try { KodiakCleaner.Core.Util.ElevatedStartArgs.Write(TaskStartArgsFile, args ?? [], DateTime.UtcNow); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (args is { Count: > 0 }) return false; }
        bool ran = new[] { AppInfo.Id }.Concat(AppInfo.OtherChannels.Select(AppInfo.IdFor))
            .Any(id => RunSchtasks($"/Run /TN \"{SkipUacTaskFor(id)}\"", ignoreErrors: true) == 0);
        if (!ran) KodiakCleaner.Core.Util.ElevatedStartArgs.Delete(TaskStartArgsFile);
        return ran;
    }

    /// <summary>Per user (the elevated copy runs as the same person, so it sees the same Temp folder).</summary>
    private static string TaskStartArgsFile => Path.Combine(Path.GetTempPath(), AppInfo.Id + "-start.txt");

    /// <summary>The arguments the start that ran the no-prompt task left for this copy (read once, then deleted).</summary>
    public static string[] TakeTaskStartArgs() =>
        KodiakCleaner.Core.Util.ElevatedStartArgs.Take(TaskStartArgsFile, DateTime.UtcNow);

    /// <summary>
    /// The no-prompt task is kept while either setting uses it: Skip the User Account Control Prompt (every start) or Start as
    /// Administrator Without Asking (Ted, 2026-12-14: only the start when you sign in). Needs administrator rights.
    /// </summary>
    public static void SyncNoPromptTask()
    {
        var s = Settings.Current;
        SetSkipUac(CanSkipUac && (s.SkipUac || (s.StartWithWindows && s.StartAsAdminAtSignIn)));
    }

    internal static int RunSchtasks(string args, bool ignoreErrors)
    {
        // Full System32 path (a bare name looks in the app's own folder first) and both streams read at once, with a time limit,
        // so a long answer on standard output can't fill its pipe and hang the app (audit 2026-12-24).
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(60_000))
        {
            try { p.Kill(); } catch (InvalidOperationException) { }
            if (!ignoreErrors) throw new InvalidOperationException("Task Scheduler didn't answer within a minute.");
            return -1;
        }
        var err = error.GetAwaiter().GetResult();
        _ = output.GetAwaiter().GetResult();
        if (p.ExitCode != 0 && !ignoreErrors) throw new InvalidOperationException(err.Trim());
        return p.ExitCode;
    }

    // ---- Jump list ------------------------------------------------------------------------------
    public const string PageArgPrefix = KodiakCleaner.Core.Util.StartHandOff.PageArgPrefix;

    public static void ApplyJumpList(bool on)
    {
        var list = new JumpList { ShowFrequentCategory = false, ShowRecentCategory = false };
        if (on)
        {
            void Add(string title, string args, string description) => list.JumpItems.Add(new JumpTask
            {
                Title = title,
                Arguments = args,
                Description = description,
                ApplicationPath = LaunchPath,
                IconResourcePath = ExePath,
            });
            // Tools hidden in Settings › Tools are left out (Ted, 0.9.1 Beta); Run Cleaner cleans without a window, so it stays.
            void Page(string title, string key, string description)
            {
                if (!Settings.Current.HiddenTools.Contains(key, StringComparer.OrdinalIgnoreCase)) Add(title, PageArgPrefix + key, description);
            }
            Add("Run Cleaner", AutoCleanArg, $"Clean the selected items now without opening {AppInfo.Name}");
            Page("Cleaner", "cleaner", "Open the Cleaner");
            Page("Registry", "registry", "Open the registry scanner");
            Page("Startup", "startup", "Manage startup programs");
            Page("Duplicate Finder", "duplicates", "Find duplicate files");
            Page("Restore Points", "restore", "Manage restore points");
        }
        JumpList.SetJumpList(System.Windows.Application.Current, list);
        list.Apply();
    }

    /// <summary>Puts the jump list in step with Settings (a tool hidden or shown again); never shows an error.</summary>
    public static void RefreshJumpList() => TryQuietly(() => ApplyJumpList(Settings.Current.JumpList));

    /// <summary>Re-applies every saved integration setting (paths can change after an update or move).</summary>
    public static void SyncAll()
    {
        // Settings that couldn't be read are only defaults: acting on them would remove the Recycle Bin menu, scheduled
        // cleanings and the rest (Ted, 2026-12-05). Leave Windows as it is; the next start that reads the file syncs.
        if (Settings.LoadProblem is { } problem)
        {
            KodiakCleaner.Core.Util.ActivityLog.Write("Start", $"Settings couldn't be read ({problem}); Windows registrations left as they are.");
            return;
        }
        var s = Settings.Current;
        TryQuietly(MoveFromOtherChannels);
        if (s.PauseBackground)
        {
            // Background Work is paused: keep it all off (an update or another copy may have put something back), and touch nothing else.
            SetBackgroundPaused(true);
            RecycleBinMenuWatch.Start();
            return;
        }
        TryQuietly(() => SetCleanOnStartup(s.CleanOnStartup));
        TryQuietly(() => SetStartWithWindows(s.StartWithWindows));
        // Start as Administrator Without Asking: puts the no-prompt task back if something removed it (checked only when it's on).
        if (s.StartWithWindows && s.StartAsAdminAtSignIn && !s.SkipUac && Elevation.IsAdministrator && CanSkipUac)
            TryQuietly(() => { if (!TaskExists(TaskName)) SetSkipUac(true); });
        TryQuietly(() => SetRecycleBinMenu(s.RecycleBinMenu, "the setting is " + (s.RecycleBinMenu ? "on" : "off") + " at start"));
        TryQuietly(() => RecycleBinMenuCheck.SyncTask(s.RecycleBinMenu));
        // Only when on or still there, so a PC that never used it never gets its keys touched; follows a moved copy.
        if (s.ShredMenu || ShredMenuExists()) TryQuietly(() => SetShredMenu(s.ShredMenu, "the setting is " + (s.ShredMenu ? "on" : "off") + " at start"));
        // Only when on or still listed, so a PC that never used it never gets its PATH touched (a moved portable copy is followed).
        if (s.CommandLine || s.CommandLinePathEntry is not null) TryQuietly(() => SetCommandLine(s.CommandLine && CanAddToPath));
        // A portable copy that doesn't use the command line removes a kodiak.cmd left by an older Portable ZIP (Ted, 0.9.31).
        else if (Kind == InstallKind.Portable) TryQuietly(() => RemoveShim(Path.GetDirectoryName(ExePath)!));
        TryQuietly(() => ApplyJumpList(s.JumpList));
        TryQuietly(ScheduledCleaning.SyncTasks);
        TryQuietly(UpdateHistoryService.SyncTask);
        TryQuietly(ScheduledUpdateCheck.SyncTask);
        TryQuietly(DriveHealthScanner.SyncTasks); // Drive Health's scheduled scans follow a moved copy (Ted, 2026-12-06)
        TryQuietly(MoveKitSchedule.SyncTask); // and so does the automatic Move to a New PC kit (Ted, 2026-12-17)
        TryQuietly(StartupGuard.SyncTask); // and Startup Guard's sign-in task (Ted, 2026-12-18)
        TryQuietly(TaskManagerTools.Sync); // Ctrl+Shift+Esc follows a moved installed copy
        TryQuietly(TaskManagerTools.UpdateListening); // remembered priorities and the CPU readout by the clock
        RecycleBinMenuWatch.Start(); // puts the entry back if another program removes it while Kodiak Cleaner runs (Ted, 2026-12-05)
    }

    /// <summary>
    /// Settings › Advanced › Pause All Background Work (audit 2026-12-24). On: the sign-in entries (Start With Windows, Clean When
    /// Windows Starts) are removed and every task in Kodiak Cleaner's Task Scheduler folder is turned off, except the one that
    /// opens it as administrator without asking (it only runs when the person opens Kodiak Cleaner). The settings themselves are
    /// kept. Off: everything is put back from the settings (<see cref="SyncAll"/>), and the turned-off tasks are turned on.
    /// Returns how many tasks couldn't be changed (those made as administrator, while this copy isn't).
    /// </summary>
    public static int SetBackgroundPaused(bool paused)
    {
        if (paused)
        {
            TryQuietly(() => SetStartWithWindows(false));
            TryQuietly(() => SetCleanOnStartup(false));
        }
        var left = 0;
        try
        {
            var service = TaskService();
            if (service is not null)
            {
                dynamic folder = service.GetFolder("\\" + AppInfo.Id);
                foreach (dynamic task in folder.GetTasks(1))
                {
                    string name = task.Name;
                    if (string.Equals(name, "SkipUAC", StringComparison.OrdinalIgnoreCase)) continue;
                    try { if ((bool)task.Enabled == paused) task.Enabled = !paused; }
                    catch (Exception e) when (e is UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { left++; }
                }
            }
        }
        catch (System.Runtime.InteropServices.COMException) { } // no folder yet: nothing scheduled
        if (!paused) SyncAll();
        KodiakCleaner.Core.Util.ActivityLog.Write("Settings", paused ? "Background work paused" : "Background work back on");
        return left;
    }

    /// <summary>
    /// Every channel installs to Program Files\Kodiak Cleaner and replaces the others (one upgrade code), but Windows
    /// registrations carry the channel ("Kodiak Cleaner Dev AutoClean", Task Scheduler's \KodiakCleaner.Dev folder). After a
    /// Dev install is updated to Beta, this removes the Dev build's per-user entries (SyncAll then makes this channel's
    /// own) and moves its scheduled cleanings and Skip UAC task into this channel's folder, so nothing runs twice, every
    /// schedule can still be changed or deleted, and uninstalling leaves nothing behind. Tasks that need administrator
    /// rights to replace stay where they are (they still run this exe) until Kodiak Cleaner runs as administrator.
    /// </summary>
    public static void MoveFromOtherChannels()
    {
        RemoveOtherChannelEntries();
        var s = Settings.Current;
        foreach (var id in AppInfo.OtherChannels.Select(AppInfo.IdFor).Where(TaskFolderExists))
        {
            if ((s.SkipUac || s.StartAsAdminAtSignIn) && Elevation.IsAdministrator && CanSkipUac && TaskExists(SkipUacTaskFor(id)))
                SetSkipUac(true); // makes this channel's task, then deletes the old one
            foreach (var schedule in s.Schedules)
            {
                var old = $@"{id}\Cleaning {schedule.Id}";
                if (!TaskExists(old) || (schedule.AsAdmin && !ScheduledCleaning.CanRunAsAdmin)) continue;
                ScheduledCleaning.Register(schedule); // also deletes the old channel's task
            }
            s.Save();
            DeleteTaskFolderIfEmpty(id);
        }
    }

    /// <summary>Removes other channels' Clean When Windows Starts value and Recycle Bin menu (per user, no rights needed).</summary>
    public static void RemoveOtherChannelEntries()
    {
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
            foreach (var c in AppInfo.OtherChannels)
            {
                run?.DeleteValue(RunValueFor(c), throwOnMissingValue: false);
                run?.DeleteValue(StartValueFor(c), throwOnMissingValue: false);
            }
        foreach (var c in AppInfo.OtherChannels) Registry.CurrentUser.DeleteSubKeyTree(RecycleBinShellFor(AppInfo.IdFor(c)), throwOnMissingSubKey: false);
    }

    private static bool TaskExists(string name) => RunSchtasks($"/Query /TN \"{name}\"", ignoreErrors: true) == 0;

    private static dynamic? TaskService()
    {
        var type = Type.GetTypeFromProgID("Schedule.Service");
        if (type is null) return null;
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        return service;
    }

    private static bool TaskFolderExists(string id)
    {
        try { return TaskService()?.GetFolder("\\" + id) is not null; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    private static void DeleteTaskFolderIfEmpty(string id)
    {
        try
        {
            var service = TaskService();
            if (service is null) return;
            dynamic folder = service.GetFolder("\\" + id);
            if (folder.GetTasks(1).Count == 0 && folder.GetFolders(0).Count == 0) service.GetFolder("\\").DeleteFolder(id, 0);
        }
        catch (System.Runtime.InteropServices.COMException) { }
    }

    private static void TryQuietly(Action a)
    {
        try { a(); }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException or InvalidOperationException
            or System.Runtime.InteropServices.COMException or NotImplementedException) { }
    }
}
