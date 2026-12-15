using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.Core.Programs;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Tools.UpdateHistory;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App;

/// <summary>
/// Update History (Ted, 2026-12-01): when each program, Store app and Windows update was installed, updated or removed. Reads
/// Windows' own records (install dates, Windows Installer's log, Windows Update's history) and compares the list of program
/// versions with the last check, which catches programs that update themselves without telling Windows. Two checks, each its
/// own switch (Ted): Check While Kodiak Cleaner Is Open (at start and hourly, on by default) and Check Once a Day (a Windows
/// task that runs <see cref="Arg"/> with no window, off by default). Everything stays on this PC.
/// </summary>
public static class UpdateHistoryService
{
    /// <summary>The daily task starts Kodiak Cleaner with this; it checks with no window and exits.</summary>
    public const string Arg = "/updatehistory";

    public static readonly TimeSpan Every = TimeSpan.FromHours(1);
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(20);

    private static readonly SemaphoreSlim Busy = new(1, 1);
    private static UpdateHistoryStore? _store;
    private static DispatcherTimer? _timer;

    public static UpdateHistoryStore Store => _store ??= UpdateHistoryStore.Load(Settings.Data.UpdateHistory);

    /// <summary>Raised on the UI thread after a check (the page reads the records again).</summary>
    public static event Action? Changed;

    public static bool IsChecking { get; private set; }

    /// <summary>At startup: the hourly check while Kodiak Cleaner runs, when it's on.</summary>
    public static void StartIfOn()
    {
        if (!Settings.Current.UpdateHistoryWhileOpen) return;
        _timer ??= new DispatcherTimer(DispatcherPriority.Background);
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        _timer.Interval = FirstDelay;
        _timer.Start();
    }

    public static void SetWhileOpen(bool on)
    {
        Settings.Current.UpdateHistoryWhileOpen = on;
        Settings.Current.Save();
        if (on) StartIfOn();
        else _timer?.Stop();
        ActivityLog.Write("Update History", on ? "Checking while open turned on" : "Checking while open turned off");
    }

    private static async void OnTick(object? sender, EventArgs e)
    {
        if (_timer is not null) _timer.Interval = Every;
        await CheckAsync();
    }

    /// <summary>Reads everything and adds what's new. Returns how many records were new (-1 when the check couldn't save).</summary>
    public static async Task<int> CheckAsync()
    {
        if (!await Busy.WaitAsync(0)) return 0; // one at a time; the running one will raise Changed
        IsChecking = true;
        try
        {
            var added = await Task.Run(() =>
            {
                try { return CheckNow(); }
                catch (Exception e) // never let a timer tick end the app
                {
                    ActivityLog.Write("Update History", "Check failed: " + e.Message);
                    return -1;
                }
            });
            Application.Current?.Dispatcher.BeginInvoke(() => Changed?.Invoke());
            return added;
        }
        finally
        {
            IsChecking = false;
            Busy.Release();
        }
    }

    /// <summary>The check itself, on the calling thread (the daily task has no window).</summary>
    public static int CheckNow()
    {
        try
        {
            var snapshot = TakeSnapshot();
            var found = new List<HistoryEntry>();
            // Each source on its own: one that can't be read (an old Windows, a policy) never stops the others.
            found.AddRange(Quietly("Windows Installer's log", InstallerLog));
            found.AddRange(Quietly("Windows Update history", WindowsUpdate));
            found.AddRange(Quietly("Programs History", KodiakRecords));
            found.AddRange(Quietly("Kodiak Cleaner's own versions", SelfRecords));
            int added;
            lock (Store) added = Store.Record(snapshot, found);
            if (added > 0) ActivityLog.Write("Update History", $"Found {TargetRun.Plural(added, "new record")}");
            return added;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            ActivityLog.Write("Update History", "Couldn't save the history: " + e.Message);
            return -1;
        }
    }

    private static IEnumerable<HistoryEntry> Quietly(string what, Func<IEnumerable<HistoryEntry>> read)
    {
        try { return read().ToList(); }
        catch (Exception e)
        {
            ActivityLog.Write("Update History", $"Couldn't read {what}: {e.Message}");
            return [];
        }
    }

    /// <summary>Started by the daily task: a running copy does the check (it holds the files); otherwise this one does and exits.</summary>
    public static void RunFromTask()
    {
        if (SingleInstance.IsRunning && SingleInstance.Send(new[] { Arg }) != SingleInstance.HandOff.Declined) return;
        CheckNow();
    }

    /// <summary>Forgets every record; the next check starts again from what Windows still has.</summary>
    public static void Clear()
    {
        lock (Store) Store.Clear();
        ActivityLog.Write("Update History", "History cleared");
        Changed?.Invoke();
    }

    // ---- Reading Windows ---------------------------------------------------------------------------------

    /// <summary>Every program in Windows' installed programs list and every Store app, with its version.</summary>
    public static ProgramSnapshot TakeSnapshot()
    {
        var snap = new ProgramSnapshot { Taken = DateTime.Now };
        foreach (var p in ProgramInventory.List())
            snap.Items.Add(new SnapshotItem
            {
                Key = $"{p.Location.Hive}|{p.Location.View}|{p.Location.SubKey}", Name = p.Name, Publisher = p.Publisher, Version = p.Version,
                Category = HistoryCategory.Program, InstallDate = p.InstallDate,
            });
        try { snap.Items.AddRange(StoreApps()); }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { }
        return snap;
    }

    private const string PackagesKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    /// <summary>Pieces that apps share (runtimes and libraries), not apps a person installs.</summary>
    private static readonly string[] Frameworks =
    [
        "Microsoft.VCLibs", "Microsoft.NET.", "Microsoft.UI.Xaml", "Microsoft.WindowsAppRuntime", "Microsoft.Services.Store.Engagement",
        "Microsoft.DirectXRuntime", "Microsoft.Advertising", "Microsoft.WinAppRuntime", "Microsoft.Windows.Search",
    ];

    /// <summary>This user's Store apps from the app list Windows keeps in the registry (full names carry the version).</summary>
    private static IEnumerable<SnapshotItem> StoreApps()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PackagesKey);
        if (key is null) yield break;
        var seen = new HashSet<string>();
        foreach (var full in key.GetSubKeyNames())
        {
            if (UpdateHistoryText.ParsePackage(full) is not { } p) continue;
            if (Frameworks.Any(f => p.Name.StartsWith(f, StringComparison.OrdinalIgnoreCase))) continue;
            if (!seen.Add(p.Key)) continue;
            string display = "";
            using (var sub = key.OpenSubKey(full))
                display = sub?.GetValue("DisplayName") as string ?? "";
            if (display.StartsWith('@')) display = Indirect(display);
            if (display.Length == 0 || display.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) display = UpdateHistoryText.PackageName(p.Name);
            yield return new SnapshotItem { Key = "app:" + p.Key, Name = display, Version = p.Version, Category = HistoryCategory.StoreApp };
        }
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int SHLoadIndirectString(string source, StringBuilder output, int size, IntPtr reserved);

    private static string Indirect(string source)
    {
        var sb = new StringBuilder(512);
        try { return SHLoadIndirectString(source, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString().Trim() : ""; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return ""; }
    }

    private static List<HistoryEntry> InstallerLog() =>
        IntegrityCheck.QueryEvents(UpdateHistoryReader.InstallerQueryArgs()) is { } xml ? UpdateHistoryReader.ParseInstallerEvents(xml) : new();

    /// <summary>Windows Update's own history, through its COM interface (no administrator rights needed). Empty when it can't be read.</summary>
    private static List<HistoryEntry> WindowsUpdate()
    {
        var records = new List<UpdateHistoryReader.UpdateRecord>();
        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (type is null) return new();
            dynamic session = Activator.CreateInstance(type)!;
            dynamic searcher = session.CreateUpdateSearcher();
            int count = searcher.GetTotalHistoryCount();
            for (int start = 0; start < count; start += 500)
            {
                dynamic page = searcher.QueryHistory(start, Math.Min(500, count - start));
                foreach (dynamic h in page)
                {
                    try
                    {
                        DateTime when = h.Date; // UTC
                        records.Add(new UpdateHistoryReader.UpdateRecord(DateTime.SpecifyKind(when, DateTimeKind.Utc),
                            (string)(h.Title ?? ""), (int)h.Operation, (int)h.ResultCode, (int)h.HResult));
                    }
                    catch (Exception) { } // one unreadable entry is skipped
                }
            }
        }
        catch (Exception e) // no Windows Update service, or it refused: whatever was read before still counts
        {
            ActivityLog.Write("Update History", "Couldn't read Windows Update history: " + e.Message);
        }
        return UpdateHistoryReader.FromWindowsUpdate(records);
    }

    /// <summary>Programs removed on the Programs page (their own uninstaller, or Delete Entry).</summary>
    private static IEnumerable<HistoryEntry> KodiakRecords() =>
        ProgramHistoryStore.Current.Records
            .Where(r => r.Change is ProgramChange.Uninstalled or ProgramChange.DeletedEntry)
            .Select(r => new HistoryEntry
            {
                Id = "kc|" + r.Id,
                When = r.When,
                Change = HistoryChange.Removed,
                Category = HistoryCategory.Program,
                Source = HistorySource.KodiakCleaner,
                Name = r.Program,
                Publisher = r.Publisher,
                FromVersion = r.Version,
                Detail = r.Change == ProgramChange.Uninstalled ? "Uninstalled from Kodiak Cleaner" : "Entry deleted in Kodiak Cleaner (its files were left)",
            }).ToList();

    // ---- Kodiak Cleaner's own installs and updates (Ted, 2026-12-01) ----------------------------------------

    public const string SelfPublisher = "Ted Tabaka";

    /// <summary>This copy's version as Update History writes it: 0.9.24, or 0.9.24.3 for a test build.</summary>
    public static string SelfVersion => AppInfo.Revision > 0 ? $"{AppInfo.Version.ToString(3)}.{AppInfo.Revision}" : AppInfo.Version.ToString(3);

    /// <summary>
    /// At every start: a version other than the last start's is an update, kept in the settings until Update History has it
    /// (the activity log has the same starts, but it can be turned off). Never stops a start.
    /// </summary>
    public static void NoteStart()
    {
        try
        {
            var s = Settings.Current;
            var now = DateTime.Now;
            var version = SelfVersion;
            if (s.SelfLastVersion is { } last)
            {
                if (!string.Equals(last, version, StringComparison.OrdinalIgnoreCase))
                    (s.SelfUpdateFrom, s.SelfUpdateSince, s.SelfUpdateWhen) = (last, s.SelfLastStart, now);
            }
            // The first start since this was added: What's New's last seen version is the one before (three numbers only).
            else if (s.LastSeenVersion is { Length: > 0 } seen && !string.Equals(seen, AppInfo.Version.ToString(3), StringComparison.OrdinalIgnoreCase))
                (s.SelfUpdateFrom, s.SelfUpdateSince, s.SelfUpdateWhen) = (seen, null, now);
            s.SelfLastVersion = version;
            s.SelfLastStart = now;
            s.Save();
        }
        catch (Exception e) { ActivityLog.Write("Update History", "Couldn't note this version: " + e.Message); }
    }

    /// <summary>For About: "Installed on Nov 2, 2026 · Updated to 0.9.24 on Dec 1, 2026 (from 0.9.23)", or "" with no records yet.</summary>
    public static string SelfSummary()
    {
        try
        {
            List<HistoryEntry> shown;
            lock (Store) shown = UpdateHistoryReader.ForDisplay(Store.Entries);
            var (first, latest) = SelfHistory.Summary(shown, AppInfo.Name);
            var parts = new List<string>();
            static string Day(DateTime t) => t.ToString("MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture);
            if (first is not null)
                parts.Add((first.Source == HistorySource.AppStart && first.Change == HistoryChange.Installed ? "First used on " : $"{first.ChangeText} on ") +
                          Day(first.When) + (first.ToVersion.Length > 0 ? $" ({first.ToVersion})" : ""));
            if (latest is not null)
                parts.Add($"{latest.ChangeText}{(latest.ToVersion.Length > 0 ? " to " + latest.ToVersion : "")} on {Day(latest.When)}" +
                          (latest.FromVersion.Length > 0 ? $" (from {latest.FromVersion})" : ""));
            return string.Join("  ·  ", parts);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return ""; }
    }

    /// <summary>Kodiak Cleaner's own records: its first use on this PC and every update its starts show.</summary>
    private static IEnumerable<HistoryEntry> SelfRecords()
    {
        var list = new List<HistoryEntry>();
        var name = AppInfo.Name;
        var lines = new List<string>();
        if (ActivityLog.Folder is { } logs && Directory.Exists(logs))
            foreach (var file in Directory.EnumerateFiles(logs, "Kodiak Cleaner ????-??.log").OrderBy(f => f, StringComparer.Ordinal))
            {
                try { lines.AddRange(File.ReadLines(file)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        var (starts, installs) = SelfHistory.ReadLog(lines);
        list.AddRange(SelfHistory.FromStarts(starts, installs, name, SelfPublisher));

        var s = Settings.Current;
        if (s.SelfUpdateFrom is { } from && s.SelfUpdateWhen is { } when && s.SelfLastVersion is { } to)
        {
            var noted = SelfHistory.Transition(name, SelfPublisher, from, s.SelfUpdateSince, to, when);
            if (!SelfHistory.AlreadyLogged(list, noted)) list.Add(noted);
        }

        // First use: the settings file was made at the first start; the activity log's first start can be older (Reset to Default).
        DateTime? first = null;
        string firstVersion = "";
        try { if (File.Exists(Settings.FilePath)) first = File.GetCreationTime(Settings.FilePath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (starts.Count > 0 && (first is null || starts[0].When <= first.Value.AddDays(1)))
        {
            if (first is null || starts[0].When < first) first = starts[0].When;
            firstVersion = starts[0].Version;
        }
        if (first is { } f) list.Add(SelfHistory.FirstUse(name, SelfPublisher, f, firstVersion));
        return list;
    }

    // ---- Check Once a Day (a Windows task) ----------------------------------------------------------------

    private static string TaskName => TaskNameFor(AppInfo.Id);
    private static string TaskNameFor(string id) => $@"{id}\Update History Check";

    /// <summary>Makes (or replaces) the daily task, or deletes it. Throws InvalidOperationException with Windows' message when it can't be made.</summary>
    public static void SetDaily(bool on)
    {
        var s = Settings.Current;
        if (on) RegisterTask();
        else
        {
            RemoveTask();
            s.UpdateHistoryTaskFor = null;
        }
        s.UpdateHistoryDaily = on;
        s.Save();
        ActivityLog.Write("Update History", on ? "Daily check turned on" : "Daily check turned off");
    }

    /// <summary>Deletes the daily task (this channel's and an earlier channel's); for turning it off and for uninstalling.</summary>
    public static void RemoveTask()
    {
        foreach (var id in AppInfo.OtherChannels.Select(AppInfo.IdFor).Prepend(AppInfo.Id))
            Integration.RunSchtasks($"/Delete /TN \"{TaskNameFor(id)}\" /F", ignoreErrors: true);
    }

    /// <summary>At startup: a copy that moved (portable) or was updated to a new folder points the task at itself again.</summary>
    public static void SyncTask()
    {
        var s = Settings.Current;
        if (!s.UpdateHistoryDaily || string.Equals(s.UpdateHistoryTaskFor, Integration.LaunchPath, StringComparison.OrdinalIgnoreCase)) return;
        RegisterTask();
        s.Save();
    }

    private static void RegisterTask()
    {
        var xml = TaskXml(Integration.LaunchPath, Arg, WindowsIdentity.GetCurrent().Name, DateTime.Now);
        var file = Path.Combine(Path.GetTempPath(), $"kodiakcleaner-updatehistory-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            Integration.RunSchtasks($"/Create /TN \"{TaskName}\" /XML \"{file}\" /F", ignoreErrors: false);
            Settings.Current.UpdateHistoryTaskFor = Integration.LaunchPath;
            foreach (var c in AppInfo.OtherChannels) Integration.RunSchtasks($"/Delete /TN \"{TaskNameFor(AppInfo.IdFor(c))}\" /F", ignoreErrors: true);
        }
        finally
        {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    /// <summary>
    /// Once a day at noon as this user, without administrator rights; when the PC was off at noon it runs as soon as it can.
    /// The check reads the registry and logs and takes seconds, so it may stop after 10 minutes.
    /// </summary>
    public static string TaskXml(string exe, string arguments, string user, DateTime now) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>{SecurityElement.Escape($"Notes program and Windows updates for {AppInfo.Name}'s Update History once a day. Turn it off there, under Update History > Settings.")}</Description></RegistrationInfo>
          <Triggers>
            <CalendarTrigger><StartBoundary>{now.Date.AddHours(12):yyyy-MM-ddTHH:mm:ss}</StartBoundary><Enabled>true</Enabled><ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author"><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <StartWhenAvailable>true</StartWhenAvailable>
            <AllowStartOnDemand>true</AllowStartOnDemand>
            <ExecutionTimeLimit>PT10M</ExecutionTimeLimit>
            <Priority>7</Priority>
          </Settings>
          <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{SecurityElement.Escape(arguments)}</Arguments></Exec></Actions>
        </Task>
        """;
}
