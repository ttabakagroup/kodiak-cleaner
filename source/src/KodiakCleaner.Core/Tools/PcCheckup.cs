using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools;

/// <summary>How a Check My PC result looks: a green tick, an amber note, or a red warning.</summary>
public enum CheckLevel { Good, Notice, Warning }

/// <summary>A fix Check My PC's Fix What It Can makes on its own.</summary>
public enum CheckFix { RestorePoint, EmptyRecycleBin, Clean }

/// <summary>One line of Check My PC: what was looked at, what was found, and the page that fixes it ("" for none).</summary>
public sealed record CheckResult(string Title, string Detail, CheckLevel Level, string ActionLabel = "", string ActionPage = "");

/// <summary>
/// Check My PC (clarity review feature, 0.9.43): a quick, read-only look at the things that most often slow a PC or put it at
/// risk, each with a button to the tool that deals with it. Nothing is changed and nothing is sent anywhere. These are the rules;
/// the app reads the numbers (free space, last cleaning, startup programs, restore points, Recycle Bin, uptime, battery).
/// </summary>
public static class PcCheckup
{
    private const long GB = 1L << 30;

    public static CheckResult FreeSpace(string drive, long free, long total)
    {
        var name = drive.TrimEnd('\\');
        var text = $"{ByteSize.Format(free)} free of {ByteSize.Format(total)}.";
        if (total <= 0) return new("Free Space", $"{name} couldn't be read.", CheckLevel.Notice);
        if (free < Math.Min(10 * GB, total / 10)) return new("Free Space", $"{name} is almost full: {text} Windows needs room to update and run smoothly.", CheckLevel.Warning, "Find What Takes Space", "disk");
        if (free < Math.Min(25 * GB, total / 5)) return new("Free Space", $"{name} is getting full: {text}", CheckLevel.Notice, "Find What Takes Space", "disk");
        return new("Free Space", $"{name} has plenty of room: {text}", CheckLevel.Good);
    }

    public static CheckResult LastCleaning(DateTime? last, DateTime now)
    {
        if (last is null) return new("Last Cleaning", "No cleaning in the last few months.", CheckLevel.Notice, "Open the Cleaner", "cleaner");
        var days = (int)(now.Date - last.Value.Date).TotalDays;
        var when = days switch { 0 => "today", 1 => "yesterday", _ => $"{days} days ago" };
        return days > 30
            ? new("Last Cleaning", $"Last cleaned {when}.", CheckLevel.Notice, "Open the Cleaner", "cleaner")
            : new("Last Cleaning", $"Last cleaned {when}.", CheckLevel.Good);
    }

    public static CheckResult Startup(int enabled) => enabled switch
    {
        > 15 => new("Startup Programs", $"{enabled} programs start with Windows, which slows the start. Turn off the ones you don't need right away.", CheckLevel.Warning, "Open Startup", "startup"),
        > 8 => new("Startup Programs", $"{enabled} programs start with Windows. Turning off a few you don't need speeds up the start.", CheckLevel.Notice, "Open Startup", "startup"),
        _ => new("Startup Programs", enabled == 1 ? "1 program starts with Windows." : $"{enabled} programs start with Windows.", CheckLevel.Good),
    };

    /// <summary><paramref name="newest"/> is null when there's no restore point at all.</summary>
    public static CheckResult RestorePoint(DateTime? newest, DateTime now)
    {
        if (newest is null) return new("Restore Point", "There's no restore point, so a bad driver or update can't be rolled back.", CheckLevel.Warning, "Open System Restore", "restore");
        var days = (int)(now - newest.Value).TotalDays;
        return days > 30
            ? new("Restore Point", $"The newest restore point is {days} days old.", CheckLevel.Notice, "Open System Restore", "restore")
            : new("Restore Point", days == 0 ? "A restore point was made today." : $"The newest restore point is {days} {(days == 1 ? "day" : "days")} old.", CheckLevel.Good);
    }

    public static CheckResult RecycleBin(long bytes, long items) => bytes >= GB
        ? new("Recycle Bin", $"The Recycle Bin holds {ByteSize.Format(bytes)} in {items:N0} items.", CheckLevel.Notice, "Open the Cleaner", "cleaner")
        : new("Recycle Bin", items == 0 ? "The Recycle Bin is empty." : $"The Recycle Bin holds {ByteSize.Format(bytes)}.", CheckLevel.Good);

    public static CheckResult Uptime(TimeSpan up, bool restartPending)
    {
        if (restartPending) return new("Restart", "Windows is waiting for a restart to finish installing updates.", CheckLevel.Warning);
        return up.TotalDays >= 7
            ? new("Restart", $"This PC has been on for {(int)up.TotalDays} days. A restart clears memory and finishes updates.", CheckLevel.Notice)
            : new("Restart", "Restarted recently.", CheckLevel.Good);
    }

    public static CheckResult Battery(int percent) => new("Battery", $"The battery holds {BatteryHealth.Describe(percent)}.",
        percent >= 80 ? CheckLevel.Good : percent >= 60 ? CheckLevel.Notice : CheckLevel.Warning,
        percent >= 80 ? "" : "Battery Details", percent >= 80 ? "" : "sysinfo");

    /// <summary>The summary line above the results.</summary>
    public static string Summary(IReadOnlyCollection<CheckResult> results)
    {
        int warn = results.Count(r => r.Level == CheckLevel.Warning), notes = results.Count(r => r.Level == CheckLevel.Notice);
        if (warn == 0 && notes == 0) return "Everything looks good.";
        var parts = new List<string>();
        if (warn > 0) parts.Add(warn == 1 ? "1 thing needs attention" : $"{warn} things need attention");
        if (notes > 0) parts.Add(notes == 1 ? "1 suggestion" : $"{notes} suggestions");
        return string.Join(" and ", parts) + ".";
    }

    /// <summary>
    /// Fix What It Can (one-click audit, Ted 2026-12-06): the safe fixes for what was found, in the order they run. A restore point
    /// comes first so the rest can be undone; the cleaning runs last because it opens the Cleaner with the person's own ticks.
    /// Free space, startup programs, restarts and the battery need a person's choice, so they keep their buttons.
    /// </summary>
    public static List<CheckFix> Fixes(IEnumerable<CheckResult> results)
    {
        var titles = results.Where(r => r.Level != CheckLevel.Good).Select(r => r.Title).ToHashSet();
        var list = new List<CheckFix>();
        if (titles.Contains("Restore Point")) list.Add(CheckFix.RestorePoint);
        if (titles.Contains("Recycle Bin")) list.Add(CheckFix.EmptyRecycleBin);
        if (titles.Contains("Last Cleaning")) list.Add(CheckFix.Clean);
        return list;
    }

    /// <summary>What Fix What It Can will do, for its one confirmation.</summary>
    public static string FixesText(IReadOnlyList<CheckFix> fixes) => string.Join("\n", fixes.Select(f => "• " + f switch
    {
        CheckFix.RestorePoint => "Create a restore point, so a bad driver or update can be rolled back",
        CheckFix.EmptyRecycleBin => "Empty the Recycle Bin",
        _ => "Run the Cleaner with the items ticked on its page",
    }));

    /// <summary>
    /// Full Tune-Up (Ted, 2026-12-06): what one click does, in order. Restore point and drive optimizing need administrator rights;
    /// the Keep List step runs only once the Keep List has been set up (it would otherwise turn off everything that isn't Windows').
    /// </summary>
    public static List<string> TuneUpSteps(bool admin, bool keepListSetUp)
    {
        var steps = new List<string>();
        if (admin) steps.Add("Create a restore point first, so anything can be rolled back");
        steps.Add("Empty the Recycle Bin, if Check My PC suggests it");
        steps.Add("Run the Cleaner with the items ticked on its page");
        steps.Add("Scan the registry and fix what it finds (backed up first)");
        steps.Add(keepListSetUp ? "Turn off startup programs, tasks and services that aren't allowed to start (never deleted)"
                                : "Startup is left alone until you choose what may start (Startup > Choose What Starts)");
        steps.Add(admin ? "Optimize every drive (defragment hard drives, TRIM SSDs)" : "Optimizing drives is skipped: it needs administrator rights");
        return steps;
    }

    public static string TuneUpText(bool admin, bool keepListSetUp) =>
        string.Join("\n", TuneUpSteps(admin, keepListSetUp).Select(s => "• " + s)) + "\n\nIt can take a while; you can keep using your PC.";

    /// <summary>Warnings first, then suggestions, then what's fine; each group in the order checked.</summary>
    /// <summary>A Check My PC report (Ted, 2026-12-15): what a fix or tune-up did, the summary, then every check.</summary>
    public static List<string> ReportLines(string summary, IEnumerable<CheckResult> results, IEnumerable<string>? done = null)
    {
        var lines = new List<string>();
        if (done?.ToList() is { Count: > 0 } did) { lines.Add("Done: " + string.Join("; ", did) + "."); lines.Add(""); }
        lines.Add(summary);
        lines.Add("");
        lines.AddRange(results.Select(r => $"  {r.Title}: {(r.Level switch { CheckLevel.Good => "Good", CheckLevel.Notice => "Worth Knowing", _ => "Needs Attention" })}. {r.Detail}"));
        return lines;
    }

    public static List<CheckResult> Order(IEnumerable<CheckResult> results) =>
        results.Select((r, i) => (r, i)).OrderByDescending(x => x.r.Level).ThenBy(x => x.i).Select(x => x.r).ToList();
}
