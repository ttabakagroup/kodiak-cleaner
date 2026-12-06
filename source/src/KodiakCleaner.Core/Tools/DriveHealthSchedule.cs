using System.Globalization;
using System.Security;
using KodiakCleaner.Core.Updates;

namespace KodiakCleaner.Core.Tools;

/// <summary>Quick: every drive's health in a few seconds. Deep: a quick scan plus a read of every sector (hours on a big hard drive).</summary>
public enum DriveScanKind { Quick, Deep }

/// <summary>Which drives a deep scan reads every sector of.</summary>
public enum DeepScanDrives { All, NeedWatching }

/// <summary>
/// Drive Health scans (Ted, 2026-12-06: "a prominent button labeled Scan for Drive Health, with an option to schedule scans"):
/// what a quick and a deep scan cover, their Windows tasks, and the one-line result a scheduled scan shows from the tray.
/// Nothing here writes to a drive.
/// </summary>
public static class DriveHealthScan
{
    /// <summary>The task's start argument: /drivehealthscan:quick or /drivehealthscan:deep.</summary>
    public const string TaskArg = "/drivehealthscan:";

    public static string Name(DriveScanKind kind) => kind == DriveScanKind.Quick ? "Quick Scan" : "Deep Scan";

    public static string TaskName(string appId, DriveScanKind kind) => $@"{appId}\Drive Health {Name(kind)}";

    public static string ArgFor(DriveScanKind kind) => TaskArg + kind.ToString().ToLowerInvariant();

    /// <summary>The scan kind from "/drivehealthscan:deep" (any case); null for anything else.</summary>
    public static DriveScanKind? ParseArg(string arg)
    {
        if (!arg.StartsWith(TaskArg, StringComparison.OrdinalIgnoreCase)) return null;
        return Enum.TryParse<DriveScanKind>(arg[TaskArg.Length..], ignoreCase: true, out var k) && Enum.IsDefined(k) ? k : null;
    }

    /// <summary>The deep scan's choices, as shown.</summary>
    public static readonly IReadOnlyList<(DeepScanDrives Drives, string Label)> DeepChoices =
    [
        (DeepScanDrives.All, "Every Drive"),
        (DeepScanDrives.NeedWatching, "Only Drives That Aren't Good"),
    ];

    /// <summary>
    /// The drives a deep scan reads every sector of: every drive Windows can read (it has a size), or only those whose last
    /// recommendation isn't Good. Smallest first, so a quick USB stick is done before a big hard drive.
    /// </summary>
    public static List<DriveHealthSnapshot> DeepTargets(IEnumerable<DriveHealthSnapshot> drives, DeepScanDrives which) =>
        drives.Where(d => d.Size > 0 && (which == DeepScanDrives.All || d.Outlook != DriveOutlook.Good))
              .OrderBy(d => d.Size).ToList();

    /// <summary>
    /// A scan's result in one or two sentences, worst drive first, for the tray notice, the activity log and the command line.
    /// Null when there's nothing to tell (every drive good, or none shared anything) so a scheduled scan stays quiet.
    /// </summary>
    public static string? Notice(IReadOnlyList<DriveHealthSnapshot> drives, IReadOnlyDictionary<int, long>? newErrors = null)
    {
        var worst = drives.Where(d => d.Outlook >= DriveOutlook.Watch).OrderByDescending(d => d.Outlook).ThenBy(d => d.Disk).ToList();
        var growing = drives.Where(d => newErrors?.GetValueOrDefault(d.Disk) > 0).ToList();
        if (worst.Count == 0 && growing.Count == 0) return null;
        var parts = new List<string>();
        foreach (var d in worst.Where(d => DriveOutlookText.RecommendsReplacing(d.Outlook)))
            parts.Add($"{Label(d)}: {d.OutlookName}.");
        foreach (var d in growing.Where(g => !DriveOutlookText.RecommendsReplacing(g.Outlook)))
            parts.Add($"{Label(d)}: {newErrors![d.Disk].ToString("N0", CultureInfo.CurrentCulture)} more drive {(newErrors[d.Disk] == 1 ? "error" : "errors")} since the last scan.");
        foreach (var d in worst.Where(d => d.Outlook == DriveOutlook.Watch && !growing.Contains(d)))
            parts.Add($"{Label(d)}: {d.OutlookName}.");
        return string.Join(" ", parts.Take(3)) + (parts.Count > 3 ? $" And {parts.Count - 3} more." : "") + " Open Drive Health for the reasons.";
    }

    private static string Label(DriveHealthSnapshot d)
    {
        var name = d.Model.Trim().Length > 0 ? d.Model.Trim() : $"Disk {d.Disk}";
        return d.Letters.Length > 0 ? $"{name} ({d.Letters})" : name;
    }

    /// <summary>
    /// The Windows task: as this user, when the PC is on at that time or as soon as it can afterwards. With administrator rights
    /// (an administrator on the installed copy) it can read every value and, for a deep scan, every sector; otherwise a quick
    /// scan reads what Windows shares without them. A deep scan stops if the PC goes onto battery and may run for 3 days.
    /// </summary>
    public static string TaskXml(DriveScanKind kind, string exe, string user, DateTime start, UpdateTaskEvery every, bool administrator, string description) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>{SecurityElement.Escape(description)}</Description></RegistrationInfo>
          <Triggers>
            <CalendarTrigger><StartBoundary>{start:yyyy-MM-ddTHH:mm:ss}</StartBoundary><Enabled>true</Enabled><ScheduleByDay><DaysInterval>{(int)every}</DaysInterval></ScheduleByDay></CalendarTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author"><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>{(administrator ? "HighestAvailable" : "LeastPrivilege")}</RunLevel></Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>{(kind == DriveScanKind.Deep ? "true" : "false")}</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>{(kind == DriveScanKind.Deep ? "true" : "false")}</StopIfGoingOnBatteries>
            <StartWhenAvailable>true</StartWhenAvailable>
            <AllowStartOnDemand>true</AllowStartOnDemand>
            <ExecutionTimeLimit>{(kind == DriveScanKind.Deep ? "P3D" : "PT15M")}</ExecutionTimeLimit>
            <Priority>7</Priority>
          </Settings>
          <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{SecurityElement.Escape(ArgFor(kind))}</Arguments></Exec></Actions>
        </Task>
        """;
}
