using System.Globalization;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// A tool that should run every so often to keep its report or history useful (Ted, 2026-12-06): its page key, its name, what
/// running it does, and how often unless changed. Every run here only reads; nothing is changed or fixed.
/// </summary>
public sealed record DueTool(string Key, string Name, string Action, string Why, int DefaultDays, string? AdminNote = null);

/// <summary>One tool that is due now, with when it last ran (null: never, since Kodiak Cleaner started keeping track).</summary>
public sealed record DueNow(DueTool Tool, DateTime? LastRunUtc, int Days)
{
    /// <summary>"Last run 34 days ago" or "Not run yet".</summary>
    public string LastRunText(DateTime nowUtc) => DueTools.Describe(LastRunUtc, nowUtc);
}

/// <summary>
/// Settings > Tools > Reminders for Tools That Are Due (Ted, 2026-12-06): which tools are watched and how often each should run, whether a
/// pop-up says so (on unless turned off) and whether they simply run by themselves (off unless turned on). Kept in
/// KodiakCleaner.ini under [Due Tools]; when each tool last ran is under [Tool Runs].
/// </summary>
public sealed class DueToolSettings
{
    public const string Section = "Due Tools", RunsSection = "Tool Runs";

    /// <summary>The pop-up that lists the tools that are due.</summary>
    public bool Remind { get; set; } = true;
    /// <summary>Run the tools that are due by themselves, with no pop-up (Ted: off by default).</summary>
    public bool AutoRun { get; set; }
    /// <summary>Each tool's period in days; 0 = not watched. A tool missing here uses its <see cref="DueTool.DefaultDays"/>.</summary>
    public Dictionary<string, int> Days { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>No pop-up before this (Remind Me Tomorrow, or the pop-up was closed).</summary>
    public DateTime? QuietUntilUtc { get; set; }
    /// <summary>When Kodiak Cleaner started keeping track. A tool that has never run is due only once this is a day old, so a new
    /// install's first start isn't greeted by the pop-up.</summary>
    public DateTime? TrackingSinceUtc { get; set; }
    /// <summary>When each tool last finished, by page key.</summary>
    public Dictionary<string, DateTime> LastRuns { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int DaysFor(DueTool t) => Days.TryGetValue(t.Key, out var d) ? d : t.DefaultDays;

    public void Record(string key, DateTime nowUtc) => LastRuns[key] = nowUtc;

    public static DueToolSettings Read(IniFile ini)
    {
        var s = new DueToolSettings
        {
            Remind = ini.GetBool(Section, "Remind", true),
            AutoRun = ini.GetBool(Section, "RunAutomatically", false),
            QuietUntilUtc = Time(ini.Get(Section, "QuietUntil")),
            TrackingSinceUtc = Time(ini.Get(Section, "TrackingSince")),
        };
        foreach (var t in DueTools.All)
            if (ini.Get(Section, t.Key + "Days") is { } text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d))
                s.Days[t.Key] = DueTools.NormalizeDays(d, t.DefaultDays);
        foreach (var (key, value) in ini.Section(RunsSection))
            if (Time(value) is { } when) s.LastRuns[key] = when;
        return s;
    }

    public void Write(IniFile ini)
    {
        ini.Set(Section, "Remind", Remind);
        ini.Set(Section, "RunAutomatically", AutoRun);
        foreach (var t in DueTools.All) ini.Set(Section, t.Key + "Days", DaysFor(t));
        ini.Set(Section, "QuietUntil", Text(QuietUntilUtc));
        ini.Set(Section, "TrackingSince", Text(TrackingSinceUtc));
        foreach (var (key, when) in LastRuns.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)) ini.Set(RunsSection, key, Text(when));
    }

    /// <summary>A copy for Reset to Default: the choices go back to defaults, the run times and tracking date stay (they're a record).</summary>
    public DueToolSettings KeepRecords()
    {
        var s = new DueToolSettings { TrackingSinceUtc = TrackingSinceUtc };
        foreach (var (k, v) in LastRuns) s.LastRuns[k] = v;
        return s;
    }

    private static string Text(DateTime? utc) => utc?.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) ?? "";

    private static DateTime? Time(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : null;
}

/// <summary>Which tools are due, and the words for them.</summary>
public static class DueTools
{
    /// <summary>Ted's words for the pop-up (2026-12-06).</summary>
    public const string Message = "Hey, these tools haven't run. To generate a report or complete successfully, they need to be run now.";

    /// <summary>The periods offered, in days; 0 = Don't Watch.</summary>
    public static readonly int[] DayChoices = { 7, 14, 30, 60, 90 };

    /// <summary>A tool that has never run waits this long after tracking starts before it counts as due.</summary>
    public static readonly TimeSpan NewInstallGrace = TimeSpan.FromDays(1);

    /// <summary>No second pop-up for this long after one was shown and closed.</summary>
    public static readonly TimeSpan QuietAfterAsking = TimeSpan.FromDays(1);

    /// <summary>The watched tools, A to Z. Each run only reads.</summary>
    public static readonly DueTool[] All =
    {
        new("checkup", "Check My PC", "Check your PC",
            "Looks at free space, the last cleaning, startup programs, restore points and more.", 14),
        new("drivehealth", "Drive Health", "Scan every drive's health",
            "Adds a check to each drive's history, so growing problems and the Failure Forecast stay up to date.", 30),
        new("integrity", "Integrity Check", "Check Everything",
            "Checks Windows' system files, the drives' file systems, memory and recent crashes, and saves a report.", 30,
            "Three of its checks need Kodiak Cleaner to run as administrator."),
        new("registry", "Registry", "Scan the registry",
            "Finds entries that point to programs and files that are gone. Nothing is fixed until you choose to.", 30),
    };

    public static DueTool? ByKey(string key) => All.FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    public static int NormalizeDays(int days, int fallback) => days <= 0 ? 0 : DayChoices.Contains(days) ? days : fallback;

    /// <summary>
    /// The watched tools that haven't run within their period, oldest first. A tool that has never run counts only once tracking
    /// is <see cref="NewInstallGrace"/> old, unless <paramref name="includeNew"/> (Settings' Check Now).
    /// </summary>
    public static List<DueNow> Find(DueToolSettings s, DateTime nowUtc, bool includeNew = false, IReadOnlySet<string>? ownSchedule = null)
    {
        var since = s.TrackingSinceUtc ?? nowUtc;
        var list = new List<DueNow>();
        foreach (var t in All)
        {
            // A tool that runs on its own schedule (Drive Health's Quick or Deep Scan) steps aside here: one job, one owner (Ted, 2026-12-26).
            if (ownSchedule?.Contains(t.Key) == true) continue;
            var days = s.DaysFor(t);
            if (days <= 0) continue;
            if (s.LastRuns.TryGetValue(t.Key, out var last))
            {
                if (nowUtc - last >= TimeSpan.FromDays(days)) list.Add(new DueNow(t, last, days));
            }
            else if (includeNew || nowUtc - since >= NewInstallGrace) list.Add(new DueNow(t, null, days));
        }
        return list.OrderBy(d => d.LastRunUtc ?? DateTime.MinValue).ThenBy(d => d.Tool.Name, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>True when the pop-up may show now (it's on, nothing is quieting it, and they don't run by themselves).</summary>
    public static bool MayAsk(DueToolSettings s, DateTime nowUtc) => s.Remind && !s.AutoRun && (s.QuietUntilUtc is not { } q || nowUtc >= q);

    /// <summary>"Last run today", "Last run yesterday", "Last run 34 days ago" or "Not run yet".</summary>
    public static string Describe(DateTime? lastUtc, DateTime nowUtc)
    {
        if (lastUtc is not { } last) return "Not run yet";
        var days = (int)Math.Floor((nowUtc - last).TotalDays);
        return days switch
        {
            <= 0 => "Last run today",
            1 => "Last run yesterday",
            _ => $"Last run {days} days ago",
        };
    }

    /// <summary>"Every 30 Days" or "Don't Watch".</summary>
    public static string PeriodLabel(int days) => days <= 0 ? "Don't Watch" : $"Every {days} Days";

    /// <summary>The notice after they ran by themselves: "Ran Drive Health and Registry because they were due."</summary>
    public static string RanNotice(IReadOnlyList<string> names) =>
        names.Count == 0 ? "" : $"Ran {Join(names)} because {(names.Count == 1 ? "it was" : "they were")} due. Open {(names.Count == 1 ? "it" : "each one")} to see what was found.";

    /// <summary>"Drive Health", "Drive Health and Registry", "Check My PC, Drive Health and Registry".</summary>
    public static string Join(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        2 => $"{names[0]} and {names[1]}",
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };
}
