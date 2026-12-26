using System.IO;
using System.Security.Principal;
using System.Text;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Drive Health's scans without a window (Ted, 2026-12-06), shared by the page, the command line (/drivehealth) and the
/// scheduled scans: read every drive, judge it against its history, add it to its permanent log, save a report when it should
/// be replaced, and for a deep scan read every sector. Nothing is ever written to a drive.
/// </summary>
public static class DriveHealthScanner
{
    /// <summary>A check of the same drive within this long, with the same recommendation, isn't added to its history again.</summary>
    private static readonly TimeSpan HistoryGap = TimeSpan.FromHours(6);

    public static string ReportsFolder => Path.Combine(Settings.Data.Reports, "Drive Health");

    /// <summary>
    /// The permanent, protected log folder: C:\ProgramData\Kodiak Cleaner\Drive Health for an installed or Store copy,
    /// "Drive Health Logs" beside the exe for a portable copy. One folder per drive, add-only (see DriveHealthLog).
    /// </summary>
    public static string HistoryFolder => Integration.Kind == InstallKind.Portable
        ? Path.Combine(Settings.Data.Root, "Drive Health Logs")
        : DriveHealthLog.DefaultRoot;

    /// <summary>The 0.9.42.4 review build kept history in Reports\Drive Health\History; it's copied into the log once.</summary>
    private static string OldHistoryFolder => Path.Combine(ReportsFolder, "History");

    private static bool _imported;

    private static void ImportOnce()
    {
        if (_imported) return;
        _imported = true;
        try { DriveHealthHistory.Import(OldHistoryFolder, HistoryFolder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static List<DriveHealthSnapshot> Load(DriveHealthSnapshot s)
    {
        try { return DriveHealthHistory.Load(HistoryFolder, s.Model, s.Serial); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Every drive read and judged (and recorded). <paramref name="newErrors"/> gets each disk's new errors since its last check.</summary>
    public static List<DriveHealthSnapshot> QuickScan(bool administrator, Dictionary<int, long>? newErrors, CancellationToken ct, Action<string>? saved = null)
    {
        ImportOnce();
        var when = DateTime.Now;
        var list = new List<DriveHealthSnapshot>();
        foreach (var d in DriveHealthReader.ReadAll(administrator, when, ct))
        {
            ct.ThrowIfCancellationRequested();
            var before = Load(d).LastOrDefault(h => h.When < d.When);
            var judged = Judge(d, record: true, saved);
            if (newErrors is not null && before is not null) newErrors[d.Disk] = DriveHealthChanges.Errors(judged) - DriveHealthChanges.Errors(before);
            list.Add(judged);
        }
        return list;
    }

    /// <summary>Adds the recommendation and estimate, records it in the drive's history and saves a report when it should be replaced.</summary>
    public static DriveHealthSnapshot Judge(DriveHealthSnapshot s, bool record, Action<string>? saved = null)
    {
        var history = Load(s);
        var (outlook, reasons) = DriveHealthAdvisor.Judge(s, history);
        s = s with { Outlook = outlook, Reasons = reasons };
        s = s with { Estimate = DriveHealthAdvisor.Estimate(s, history) };
        if (!record || outlook == DriveOutlook.Unknown) return s;
        var last = history.LastOrDefault();
        bool worse = last is null || outlook > last.Outlook;
        if (last is null || s.When - last.When >= HistoryGap || outlook != last.Outlook || s.Surface.Length > 0 || s.SelfTest != last.SelfTest)
        {
            try { DriveHealthHistory.Append(HistoryFolder, s); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        if (DriveOutlookText.RecommendsReplacing(outlook) && (worse || s.When.Date != last!.When.Date || s.Surface.Length > 0))
        {
            try { if (SaveReport(s) is { } file) saved?.Invoke(file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            ActivityLog.Write("Drive Health", $"{s.Name} ({s.Serial}): {s.OutlookName}. " + string.Join(" ", reasons));
        }
        return s;
    }

    /// <summary>
    /// Reads every sector of one drive (read-only, the same scan as Drive Wiper's check), then reads and judges it again with
    /// the result. Needs administrator rights. Throws IOException or UnauthorizedAccessException when the drive can't be opened.
    /// </summary>
    public static DriveHealthSnapshot SurfaceTest(DriveHealthSnapshot s, IProgress<SurfaceProgress>? progress, CancellationToken ct, Action<string>? saved = null)
    {
        var scan = DriveHealthCheck.ScanDisk(s.Disk, progress, ct);
        return Record(s.Disk, scan, null, "Surface Test", saved, s)!;
    }

    /// <summary>
    /// Drive Wiper's Check Drive (and Check the Drive Afterwards) hands its result to Drive Health, the owner of drive checks (one job,
    /// one owner: Ted, 2026-12-26): the drive's health is read again, the surface scan (or the wipe's read-back) is added, and the
    /// check lands in the drive's own history and report like Drive Health's own Surface Test. Returns the report's path.
    /// </summary>
    public static string? RecordWiperCheck(int disk, DriveCheckResult result, bool readBack)
    {
        try
        {
            var s = Record(disk, result.Scan, readBack ? "Every Sector Written and Read Back by Drive Wiper" : null, "Drive Wiper's Check Drive", null, null);
            return SaveReport(s);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static DriveHealthSnapshot? Record(int disk, SurfaceScanResult? scan, string? surfaceText, string who, Action<string>? saved, DriveHealthSnapshot? fallback)
    {
        var fresh = DriveHealthReader.ReadOne(disk, true, DateTime.Now) ?? (fallback is null ? null : fallback with { When = DateTime.Now });
        if (fresh is null) return null;
        if (scan is null)
        {
            if (surfaceText is not null) fresh = fresh with { Surface = surfaceText, UnreadableAreas = 0, SlowAreas = 0 };
            ActivityLog.Write("Drive Health", $"{who} of {fresh.Name}" + (surfaceText is null ? "." : $": {surfaceText}."));
            return Judge(fresh, record: true, saved);
        }
        var surface = (scan.Finished ? "Every Sector Read" : $"Stopped after {ByteSize.Format(scan.Read)} of {ByteSize.Format(scan.Total)}")
                      + $": {scan.Unreadable.Count} unreadable, {scan.Slow.Count} slow" + (scan.TypicalMegabytesPerSecond is { } mbs ? $", about {mbs:0} MB/s" : "");
        fresh = fresh with
        {
            Surface = surface, UnreadableAreas = scan.Unreadable.Count, SlowAreas = scan.Slow.Count,
            BadBlocks = (fresh.BadBlocks ?? []).Concat(DriveLogs.FromScan(scan.Unreadable)).ToList() is { Count: > 0 } all ? all : null,
        };
        ActivityLog.Write("Drive Health", $"{who} of {fresh.Name}: {surface}.");
        return Judge(fresh, record: true, saved);
    }

    /// <summary>Saves the drive's report as a web page and a text file (and a copy in its protected log). Returns the web page's path.</summary>
    public static string? SaveReport(DriveHealthSnapshot? s)
    {
        if (s is null) return null;
        Directory.CreateDirectory(ReportsFolder);
        var history = Load(s).Where(h => h.When < s.When).ToList();
        var html = Path.Combine(ReportsFolder, DriveHealthReportFile.FileName(s, ".html"));
        File.WriteAllText(html, DriveHealthReportFile.Html(s, history, AppInfo.Name, SystemInfoViewModel.CurrentStyle()));
        var text = DriveHealthReportFile.Text(s, history, AppInfo.Name);
        File.WriteAllText(Path.ChangeExtension(html, ".txt"), text);
        // A copy in the drive's protected log, so the record survives a cleared Reports folder.
        try
        {
            var logReports = Path.Combine(DriveHealthHistory.FolderOf(HistoryFolder, s.Model, s.Serial), "Reports");
            DriveHealthLog.EnsureFolder(logReports);
            DriveHealthLog.WriteNew(Path.Combine(logReports, Path.GetFileName(html)), File.ReadAllText(html));
            DriveHealthLog.WriteNew(Path.Combine(logReports, Path.ChangeExtension(Path.GetFileName(html), ".txt")), text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return html;
    }

    /// <summary>
    /// A whole scan without a window: quick, or quick then every sector of the deep scan's drives (only as administrator).
    /// Returns the drives and the tray notice (null when everything is fine).
    /// </summary>
    public static (List<DriveHealthSnapshot> Drives, string? Notice) Scan(DriveScanKind kind, DeepScanDrives which, bool administrator,
        CancellationToken ct, Action<string>? say = null, Action<string>? saved = null)
    {
        var newErrors = new Dictionary<int, long>();
        var drives = QuickScan(administrator, newErrors, ct, saved);
        if (kind == DriveScanKind.Deep && administrator)
        {
            foreach (var d in DriveHealthScan.DeepTargets(drives, which))
            {
                ct.ThrowIfCancellationRequested();
                say?.Invoke($"Reading every sector of {d.Name}. Nothing is written.");
                try
                {
                    var fresh = SurfaceTest(d, null, ct, saved);
                    drives[drives.FindIndex(x => x.Disk == d.Disk)] = fresh;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    ActivityLog.Write("Drive Health", $"Surface Test of {d.Name} couldn't run: {e.Message}");
                }
            }
        }
        var notice = DriveHealthScan.Notice(drives, newErrors);
        var worst = drives.Count == 0 ? DriveOutlook.Unknown : drives.Max(d => d.Outlook);
        ActivityLog.Write("Drive Health", $"{DriveHealthScan.Name(kind)}: {drives.Count} {(drives.Count == 1 ? "drive" : "drives")}, worst {DriveOutlookText.Name(worst)}."
                                          + (notice is null ? "" : " " + notice));
        return (drives, notice);
    }

    // ---------- Scheduled scans ----------

    /// <summary>A scheduled scan runs with full rights only for an administrator on the installed copy (as scheduled cleanings do).</summary>
    public static bool CanScheduleAsAdmin => ScheduledCleaning.CanRunAsAdmin;

    private static bool On(DriveScanKind k) => k == DriveScanKind.Quick ? Settings.Current.DriveScanQuick : Settings.Current.DriveScanDeep;

    /// <summary>Turns a scheduled scan on (its task made with the current schedule) or off. Throws InvalidOperationException with Windows' message.</summary>
    public static void SetSchedule(DriveScanKind kind, bool on)
    {
        var s = Settings.Current;
        if (on) RegisterTask(kind);
        else RemoveTask(kind);
        if (kind == DriveScanKind.Quick) s.DriveScanQuick = on; else s.DriveScanDeep = on;
        if (!on) { if (kind == DriveScanKind.Quick) s.DriveScanQuickTaskFor = null; else s.DriveScanDeepTaskFor = null; }
        s.Save();
        ActivityLog.Write("Drive Health", $"Scheduled {DriveHealthScan.Name(kind).ToLowerInvariant()} turned {(on ? "on: " + Describe(kind) : "off")}.");
    }

    /// <summary>The schedule changed: the task is made again (when it's on).</summary>
    public static void Reschedule(DriveScanKind kind)
    {
        if (On(kind)) RegisterTask(kind);
        Settings.Current.Save();
    }

    /// <summary>"Every Week at 12:00 PM".</summary>
    /// <summary>"Quick Scan every week at 12:00 PM", both scans when both are on, "" when neither is.</summary>
    public static string ScheduleText()
    {
        var s = Settings.Current;
        var parts = new List<string>();
        if (s.DriveScanQuick) parts.Add("Quick Scan " + Describe(DriveScanKind.Quick).ToLowerInvariant());
        if (s.DriveScanDeep) parts.Add("Deep Scan " + Describe(DriveScanKind.Deep).ToLowerInvariant());
        return string.Join(", ", parts);
    }

    public static string Describe(DriveScanKind kind)
    {
        var s = Settings.Current;
        var (every, hour) = kind == DriveScanKind.Quick ? (s.DriveScanQuickEvery, s.DriveScanQuickHour) : (s.DriveScanDeepEvery, s.DriveScanDeepHour);
        return UpdateTaskSchedule.Options.First(o => o.Every == every).Label + " at " + DateTime.Today.AddHours(hour).ToString("t");
    }

    public static void RemoveTask(DriveScanKind kind)
    {
        foreach (var id in AppInfo.OtherChannels.Select(AppInfo.IdFor).Prepend(AppInfo.Id))
            Integration.RunSchtasks($"/Delete /TN \"{DriveHealthScan.TaskName(id, kind)}\" /F", ignoreErrors: true);
    }

    /// <summary>Both tasks (Remove Windows Changes; the uninstall deletes Task Scheduler's whole Kodiak Cleaner folder).</summary>
    public static void RemoveTasks()
    {
        RemoveTask(DriveScanKind.Quick);
        RemoveTask(DriveScanKind.Deep);
    }

    /// <summary>At startup: a copy that moved (portable) or was updated to a new folder points its tasks at itself again.</summary>
    public static void SyncTasks()
    {
        var s = Settings.Current;
        bool changed = false;
        foreach (var kind in new[] { DriveScanKind.Quick, DriveScanKind.Deep })
        {
            var taskFor = kind == DriveScanKind.Quick ? s.DriveScanQuickTaskFor : s.DriveScanDeepTaskFor;
            if (!On(kind) || string.Equals(taskFor, Integration.LaunchPath, StringComparison.OrdinalIgnoreCase)) continue;
            // An administrator task can only be remade by an administrator; a deep scan is always one.
            if ((kind == DriveScanKind.Deep || s.DriveScanAsAdmin) && !CanScheduleAsAdmin) continue;
            RegisterTask(kind);
            changed = true;
        }
        if (changed) s.Save();
    }

    private static void RegisterTask(DriveScanKind kind)
    {
        var s = Settings.Current;
        bool admin = CanScheduleAsAdmin;
        if (kind == DriveScanKind.Deep && !admin)
            throw new InvalidOperationException("A deep scan reads every sector straight from the drive, which needs administrator rights. Restart Kodiak Cleaner as administrator to schedule it.");
        var (every, hour) = kind == DriveScanKind.Quick ? (s.DriveScanQuickEvery, s.DriveScanQuickHour) : (s.DriveScanDeepEvery, s.DriveScanDeepHour);
        var start = UpdateTaskSchedule.FirstRun(DateTime.Now, hour);
        var what = kind == DriveScanKind.Quick
            ? "reads every drive's health"
            : "reads every drive's health and every sector of " + (s.DriveScanDeepDrives == DeepScanDrives.All ? "every drive" : "drives that aren't Good");
        var xml = DriveHealthScan.TaskXml(kind, Integration.LaunchPath, WindowsIdentity.GetCurrent().Name, start, every, admin,
            $"{AppInfo.Name} Drive Health {DriveHealthScan.Name(kind)}: {what}, without a window, and says from the system tray when a drive needs attention. Nothing is written to the drives. Change or turn it off in {AppInfo.Name} > Drive Health > Scheduled Scans.");
        var file = Path.Combine(Path.GetTempPath(), $"kodiakcleaner-drivescan-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            Integration.RunSchtasks($"/Create /TN \"{DriveHealthScan.TaskName(AppInfo.Id, kind)}\" /XML \"{file}\" /F", ignoreErrors: false);
            if (kind == DriveScanKind.Quick) { s.DriveScanQuickTaskFor = Integration.LaunchPath; s.DriveScanAsAdmin = admin; }
            else s.DriveScanDeepTaskFor = Integration.LaunchPath;
            foreach (var c in AppInfo.OtherChannels) Integration.RunSchtasks($"/Delete /TN \"{DriveHealthScan.TaskName(AppInfo.IdFor(c), kind)}\" /F", ignoreErrors: true);
        }
        finally
        {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    /// <summary>
    /// Started by the task with no Kodiak Cleaner open (an open copy gets the argument instead and runs <see cref="RunInOpenCopyAsync"/>).
    /// Returns the notice to show from the system tray, or null when Kodiak Cleaner should simply close.
    /// </summary>
    public static string? RunFromTask(DriveScanKind kind)
    {
        if (SingleInstance.IsRunning && SingleInstance.Send(new[] { DriveHealthScan.ArgFor(kind) }) != SingleInstance.HandOff.Declined) return null;
        var s = Settings.Current;
        var (_, notice) = Scan(kind, s.DriveScanDeepDrives, Elevation.IsAdministrator, CancellationToken.None);
        s.DriveScanLast = $"{DriveHealthScan.Name(kind)} {DateTime.Now:g}: " + (notice ?? "every drive looked fine.");
        s.DueTools.Record("drivehealth", DateTime.UtcNow); // a scheduled scan counts for Tools That Are Due
        s.Save();
        return notice;
    }

    /// <summary>The task ran while Kodiak Cleaner was open: this copy scans in the background and says what it found.</summary>
    public static async Task RunInOpenCopyAsync(DriveScanKind kind, Action<string> notify)
    {
        var s = Settings.Current;
        var (_, notice) = await Task.Run(() => Scan(kind, s.DriveScanDeepDrives, Elevation.IsAdministrator, CancellationToken.None));
        s.DriveScanLast = $"{DriveHealthScan.Name(kind)} {DateTime.Now:g}: " + (notice ?? "every drive looked fine.");
        s.DueTools.Record("drivehealth", DateTime.UtcNow); // a scheduled scan counts for Tools That Are Due
        s.Save();
        if (notice is not null) notify(notice);
    }
}
