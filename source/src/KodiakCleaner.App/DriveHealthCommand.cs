using System.Globalization;
using System.Text.Json;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// /drivehealth (Ted, 2026-12-06: "every tool should have a command-line option"): Drive Health with no window.
/// <c>/drivehealth</c> scans every drive (quick), <c>deep</c> also reads every sector, <c>report</c> saves reports,
/// <c>selftest short|extended</c> asks a drive to test itself, <c>schedule</c> lists or changes the scheduled scans.
/// Nothing is written to any drive. Exit code 5 when a drive should be replaced.
/// </summary>
public static partial class Cli
{
    private static int DriveHealth(string[] args, Func<string, string?> value, Func<string, bool> has)
    {
        // Words after /drivehealth that don't start with / or -: the action and its targets.
        var words = args.Where(a => a.Length > 0 && a[0] != '/' && a[0] != '-').Select(a => a.ToLowerInvariant()).ToList();
        var action = words.FirstOrDefault() ?? "scan";
        bool json = has("json");
        bool admin = Elevation.IsAdministrator;
        var disks = ParseDisks(value("disk"));
        if (disks is null) return Fail(BadArgs, "/disk: takes disk numbers, such as /disk:1 or /disk:0,2.");

        switch (action)
        {
            case "scan":
            case "quick":
            case "deep":
            {
                var deep = action == "deep";
                if (deep && !admin) return Fail(BadArgs, "A deep scan reads every sector straight from the drive. Run it from a terminal opened as administrator.");
                if (!admin && !json) Output.Line("Not running as administrator: wear, temperature, error counts and self-monitoring values may be missing.");
                var which = ParseDeepDrives(value("drives")) ?? Settings.Current.DriveScanDeepDrives;
                var newErrors = new Dictionary<int, long>();
                if (!json) Output.Line("Reading every drive's health…");
                var drives = DriveHealthScanner.QuickScan(admin, newErrors, CancellationToken.None, f => { if (!json) Output.Line("Report saved: " + f); });
                if (disks.Count > 0) drives = drives.Where(d => disks.Contains(d.Disk)).ToList();
                if (deep)
                {
                    var targets = DriveHealthScan.DeepTargets(drives, disks.Count > 0 ? DeepScanDrives.All : which);
                    foreach (var d in targets)
                    {
                        if (!json) Output.Line($"Reading every sector of Disk {d.Disk}, {d.Name} ({ByteSize.Format(d.Size)}). Nothing is written.");
                        int lastTen = -1;
                        var progress = new Progress<SurfaceProgress>(p =>
                        {
                            if (json || p.Total <= 0) return;
                            int ten = (int)(10 * p.Done / p.Total);
                            if (ten == lastTen) return;
                            lastTen = ten;
                            Output.Line($"  {ten * 10}%: {ByteSize.Format(p.Done)} of {ByteSize.Format(p.Total)}, {p.UnreadableAreas} unreadable, {p.SlowAreas} slow");
                        });
                        try
                        {
                            var fresh = DriveHealthScanner.SurfaceTest(d, progress, CancellationToken.None);
                            drives[drives.FindIndex(x => x.Disk == d.Disk)] = fresh;
                            if (!json) Output.Line("  " + fresh.Surface);
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                        {
                            if (!json) Output.Line($"  Couldn't read Disk {d.Disk}: {e.Message}");
                        }
                    }
                }
                if (json) Output.Raw(JsonSerializer.Serialize(drives.Select(d => DriveJson(d, newErrors.GetValueOrDefault(d.Disk))), JsonOut));
                else
                {
                    Output.Line("");
                    foreach (var d in drives) PrintDrive(d, newErrors.GetValueOrDefault(d.Disk));
                    var notice = DriveHealthScan.Notice(drives, newErrors);
                    Output.Line(notice ?? (drives.Count == 0 ? "Windows didn't list any drives." : "Every drive that shared its health looks fine."));
                }
                return drives.Any(d => DriveOutlookText.RecommendsReplacing(d.Outlook)) ? DriveNeedsReplacing : Ok;
            }
            case "report":
            {
                var drives = DriveHealthScanner.QuickScan(admin, null, CancellationToken.None);
                if (disks.Count > 0) drives = drives.Where(d => disks.Contains(d.Disk)).ToList();
                if (drives.Count == 0) return Fail(BadArgs, "No drive found" + (disks.Count > 0 ? " with that disk number." : "."));
                foreach (var d in drives)
                {
                    var file = DriveHealthScanner.SaveReport(d)!;
                    Output.Line($"Disk {d.Disk}, {d.Name}: {d.OutlookName}. Report: {file}");
                    if (has("open")) Shell.OpenFile(file);
                }
                return drives.Any(d => DriveOutlookText.RecommendsReplacing(d.Outlook)) ? DriveNeedsReplacing : Ok;
            }
            case "selftest":
            {
                var kind = words.ElementAtOrDefault(1);
                if (kind is not ("short" or "extended" or "stop" or "status") || disks.Count != 1)
                    return Fail(BadArgs, "Use /drivehealth selftest short|extended|stop|status /disk:N.");
                if (!admin) return Fail(BadArgs, "Asking a drive to test itself needs administrator rights.");
                int disk = disks[0];
                if (kind == "status")
                {
                    var (state, shortMin, extMin) = DriveSelfTest.Read(disk);
                    Output.Line($"Disk {disk}: {state.Text}." + (shortMin is { } sm ? $" Short takes about {sm} minutes" : "") + (extMin is { } em ? $", extended about {em} minutes." : ""));
                    return Ok;
                }
                if (kind == "stop")
                {
                    bool stopped = DriveSelfTest.Stop(disk);
                    Output.Line(stopped ? $"Self-test on Disk {disk} stopped." : $"Disk {disk} didn't accept the stop.");
                    return stopped ? Ok : Partly;
                }
                if (!DriveSelfTest.Start(disk, kind == "extended"))
                    return Fail(Partly, $"Disk {disk} didn't accept the self-test. NVMe drives and many USB enclosures don't take it through Windows; use /drivehealth deep /disk:{disk} instead.");
                ActivityLog.Write("Drive Health", $"Command line started the {kind} self-test on Disk {disk}.");
                Output.Line($"The {kind} self-test started on Disk {disk}. The drive runs it by itself; check with /drivehealth selftest status /disk:{disk}.");
                return Ok;
            }
            case "speed":
            {
                var letter = words.ElementAtOrDefault(1);
                if (letter is null || letter.Length < 2 || letter[1] != ':') return Fail(BadArgs, "Use /drivehealth speed DRIVE: (for example D:).");
                var root = char.ToUpperInvariant(letter[0]) + ":\\";
                var folder = root.Equals(Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase) ? Path.GetTempPath() : root;
                long free;
                try { free = new DriveInfo(root).AvailableFreeSpace; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return Fail(BadArgs, $"{root} couldn't be read: {e.Message}"); }
                var size = DriveSpeedTest.SizeFor(free);
                if (size == 0) return Fail(Partly, $"{root} is too full to test: the test needs at least 256 MB free.");
                Output.Line($"Testing {root} with a {ByteSize.Format(size)} file in {folder} (deleted afterwards)…");
                try
                {
                    var speed = DriveSpeedTest.Run(folder, size, null, CancellationToken.None);
                    foreach (var line in DriveSpeedTest.ReportLines(root, folder, speed)) Output.Line(line);
                    ActivityLog.Write("Drive Health", $"Speed Test of {root} from the command line: read {speed.ReadText}, write {speed.WriteText}");
                    return Ok;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Fail(Partly, "The Speed Test couldn't run: " + e.Message); }
            }
            case "schedule":
                return DriveHealthSchedule(words, value, json);
            default:
                return Fail(BadArgs, $"Drive Health has no \"{action}\". Use scan, deep, report, selftest, speed or schedule (see /help).");
        }
    }

    private static int DriveHealthSchedule(List<string> words, Func<string, string?> value, bool json)
    {
        var s = Settings.Current;
        if (words.Count == 1)
        {
            if (json)
            {
                Output.Raw(JsonSerializer.Serialize(new
                {
                    quick = new { on = s.DriveScanQuick, every = s.DriveScanQuickEvery.ToString(), hour = s.DriveScanQuickHour },
                    deep = new { on = s.DriveScanDeep, every = s.DriveScanDeepEvery.ToString(), hour = s.DriveScanDeepHour, drives = s.DriveScanDeepDrives.ToString() },
                    last = s.DriveScanLast,
                }, JsonOut));
                return Ok;
            }
            Output.Line("Quick scan: " + (s.DriveScanQuick ? DriveHealthScanner.Describe(DriveScanKind.Quick) : "off"));
            Output.Line("Deep scan: " + (s.DriveScanDeep ? DriveHealthScanner.Describe(DriveScanKind.Deep) + ", " + DriveHealthScan.DeepChoices.First(c => c.Drives == s.DriveScanDeepDrives).Label.ToLowerInvariant() : "off"));
            if (s.DriveScanLast.Length > 0) Output.Line("Last: " + s.DriveScanLast);
            return Ok;
        }
        DriveScanKind? kind = words[1] switch { "quick" => DriveScanKind.Quick, "deep" => DriveScanKind.Deep, _ => null };
        bool? on = words.ElementAtOrDefault(2) switch { "on" => true, "off" => false, null => null, _ => null };
        if (kind is null || (words.Count > 2 && on is null))
            return Fail(BadArgs, "Use /drivehealth schedule quick|deep on|off [/every:day|3days|week|2weeks|30days] [/hour:0-23] [/drives:all|watch].");
        var every = ParseEvery(value("every"));
        if (value("every") is not null && every is null) return Fail(BadArgs, "/every: takes day, 3days, week, 2weeks or 30days.");
        int? hour = value("hour") is { } h ? int.TryParse(h, out var hh) && hh is >= 0 and <= 23 ? hh : -1 : null;
        if (hour == -1) return Fail(BadArgs, "/hour: takes 0 to 23.");
        var drives = ParseDeepDrives(value("drives"));
        if (value("drives") is not null && drives is null) return Fail(BadArgs, "/drives: takes all or watch.");
        if (kind == DriveScanKind.Quick)
        {
            if (every is { } e) s.DriveScanQuickEvery = e;
            if (hour is { } q) s.DriveScanQuickHour = q;
        }
        else
        {
            if (every is { } e) s.DriveScanDeepEvery = e < UpdateTaskEvery.Week ? UpdateTaskEvery.Week : e;
            if (hour is { } q) s.DriveScanDeepHour = q;
            if (drives is { } d) s.DriveScanDeepDrives = d;
        }
        try
        {
            if (on is { } turn) DriveHealthScanner.SetSchedule(kind.Value, turn);
            else DriveHealthScanner.Reschedule(kind.Value);
        }
        catch (InvalidOperationException ex) { return Fail(Partly, ex.Message); }
        bool nowOn = kind == DriveScanKind.Quick ? s.DriveScanQuick : s.DriveScanDeep;
        Output.Line($"{DriveHealthScan.Name(kind.Value)}: " + (nowOn ? DriveHealthScanner.Describe(kind.Value) : "off") + ".");
        return Ok;
    }

    private static readonly JsonSerializerOptions JsonOut = new() { WriteIndented = true };

    private static object DriveJson(DriveHealthSnapshot d, long newErrors) => new
    {
        disk = d.Disk, name = d.Name, model = d.Model, serial = d.Serial, firmware = d.Firmware, kind = d.Kind, letters = d.Letters,
        sizeBytes = d.Size, recommendation = d.OutlookName, reasons = d.Reasons, estimate = d.Estimate,
        temperatureC = d.TemperatureC, wearPercent = d.WearPercent, powerOnHours = d.PowerOnHours,
        replacedSectors = d.Reallocated, pendingSectors = d.Pending, newErrorsSinceLastScan = newErrors,
        badBlocks = d.BadBlocks?.Count ?? 0, surface = d.Surface.Length > 0 ? d.Surface : null,
    };

    private static void PrintDrive(DriveHealthSnapshot d, long newErrors)
    {
        var bits = new List<string> { d.Kind };
        if (d.Letters.Length > 0) bits.Add(d.Letters);
        if (d.TemperatureC is { } t) bits.Add($"{t} °C");
        if (d.WearPercent is { } w) bits.Add($"{w}% of rated life used");
        if (d.PowerOnHours is { } h) bits.Add(DriveHealthAdvisor.HoursText(h) + " powered on");
        Output.Line($"Disk {d.Disk}: {d.Name}: {d.OutlookName} ({string.Join(", ", bits)})");
        if (newErrors > 0) Output.Line($"  {newErrors.ToString("N0", CultureInfo.CurrentCulture)} more drive {(newErrors == 1 ? "error" : "errors")} since the last scan.");
        foreach (var r in d.Reasons) Output.Line("  - " + r);
        if (d.Estimate.Length > 0 && d.Outlook != DriveOutlook.Good) Output.Line("  " + d.Estimate);
    }

    /// <summary>"1" or "0,2" gives the disk numbers; empty or missing gives none (every drive); anything else null.</summary>
    internal static List<int>? ParseDisks(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var list = new List<int>();
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
            list.Add(n);
        }
        return list;
    }

    private static DeepScanDrives? ParseDeepDrives(string? text) => text?.ToLowerInvariant() switch
    {
        null => null, "all" => DeepScanDrives.All, "watch" or "notgood" => DeepScanDrives.NeedWatching, _ => null,
    };

    private static UpdateTaskEvery? ParseEvery(string? text) => text?.ToLowerInvariant() switch
    {
        "day" or "1" => UpdateTaskEvery.Day, "3days" or "3" => UpdateTaskEvery.ThreeDays, "week" or "7" => UpdateTaskEvery.Week,
        "2weeks" or "14" => UpdateTaskEvery.TwoWeeks, "30days" or "month" or "30" => UpdateTaskEvery.ThirtyDays, _ => null,
    };
}
