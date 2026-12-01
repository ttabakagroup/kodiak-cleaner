using System.Globalization;
using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Tools.UpdateHistory;

/// <summary>
/// Kodiak Cleaner's own history (Ted, 2026-12-01): when it was first used on this PC and each version it was updated to. Every
/// start writes its version to the activity log ("Kodiak Cleaner 0.9.24 Beta started"), so two starts with different versions
/// mean an update between them; an "Installing the update" line narrows that down. The settings file keeps the version and
/// time of the last start as well, for when the activity log is turned off.
/// </summary>
public static partial class SelfHistory
{
    public sealed record Start(DateTime When, string Version);

    [GeneratedRegex(@"^(?<t>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})\s+Start\s+Kodiak Cleaner (?<v>\d+(?:\.\d+){2,3})\b")]
    private static partial Regex StartLine();

    [GeneratedRegex(@"^(?<t>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})\s+Updates\s+(?:Installing the update|Updated the portable copy)")]
    private static partial Regex InstallLine();

    private static DateTime Time(Match m) =>
        DateTime.ParseExact(m.Groups["t"].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>The starts (with their version) and the update installs in activity log lines, oldest first.</summary>
    public static (List<Start> Starts, List<DateTime> Installs) ReadLog(IEnumerable<string> lines)
    {
        var starts = new List<Start>();
        var installs = new List<DateTime>();
        foreach (var line in lines)
        {
            if (StartLine().Match(line) is { Success: true } s) starts.Add(new(Time(s), s.Groups["v"].Value));
            else if (InstallLine().Match(line) is { Success: true } i) installs.Add(Time(i));
        }
        starts.Sort((a, b) => a.When.CompareTo(b.When));
        installs.Sort();
        return (starts, installs);
    }

    /// <summary>
    /// One record for each start whose version isn't the one of the start before: the update happened after that start (or
    /// after the last "Installing the update" line between them) and before this one.
    /// </summary>
    public static List<HistoryEntry> FromStarts(IEnumerable<Start> starts, IEnumerable<DateTime> installs, string name, string publisher)
    {
        var list = new List<HistoryEntry>();
        var installed = installs.ToList();
        Start? before = null;
        foreach (var s in starts.OrderBy(s => s.When))
        {
            if (before is not null && !string.Equals(before.Version, s.Version, StringComparison.OrdinalIgnoreCase))
            {
                var since = installed.Where(t => t >= before.When && t <= s.When).DefaultIfEmpty(before.When).Max();
                list.Add(Transition(name, publisher, before.Version, since, s.Version, s.When));
            }
            before = s;
        }
        return list;
    }

    /// <summary>An update (or a change back to an older version) seen at a start.</summary>
    public static HistoryEntry Transition(string name, string publisher, string fromVersion, DateTime? since, string toVersion, DateTime when)
    {
        bool older = Version.TryParse(fromVersion, out var a) && Version.TryParse(toVersion, out var b) && b < a;
        return new()
        {
            Id = $"self|{fromVersion}>{toVersion}|{when:yyyyMMdd}",
            When = when,
            Since = since,
            Change = older ? HistoryChange.Changed : HistoryChange.Updated,
            Category = HistoryCategory.Program,
            Source = HistorySource.AppStart,
            Name = name,
            Publisher = publisher,
            FromVersion = fromVersion,
            ToVersion = toVersion,
            Detail = older ? "Went back to an older version; seen when Kodiak Cleaner started" : "Seen when Kodiak Cleaner started",
        };
    }

    /// <summary>
    /// The update the settings file noted at a start, unless the activity log already shows that start's update (the log knows the
    /// version just before; the settings may only have What's New's older one).
    /// </summary>
    public static bool AlreadyLogged(IEnumerable<HistoryEntry> fromLog, HistoryEntry noted) =>
        fromLog.Any(e => string.Equals(e.ToVersion, noted.ToVersion, StringComparison.OrdinalIgnoreCase) &&
                         Math.Abs((e.When - noted.When).TotalMinutes) <= 5);

    /// <summary>The first time Kodiak Cleaner was used on this PC: its settings file was made or its first start was logged.</summary>
    public static HistoryEntry FirstUse(string name, string publisher, DateTime when, string version) => new()
    {
        Id = "self|first",
        When = when,
        Change = HistoryChange.Installed,
        Category = HistoryCategory.Program,
        Source = HistorySource.AppStart,
        Name = name,
        Publisher = publisher,
        ToVersion = version,
        Detail = "First used on this PC (from Kodiak Cleaner's settings file and activity log)",
    };

    /// <summary>
    /// When Kodiak Cleaner was first used (its earliest install record) and its newest update or install, from the records
    /// Update History shows. Either is null when nothing is known yet.
    /// </summary>
    public static (HistoryEntry? First, HistoryEntry? Latest) Summary(IEnumerable<HistoryEntry> shown, string name)
    {
        var key = UpdateHistoryText.ProgramKey(name);
        var mine = shown.Where(e => e.ProgramKey == key && !e.Failed && e.Change != HistoryChange.Removed).OrderBy(e => e.When).ToList();
        var first = mine.FirstOrDefault(e => e.Change == HistoryChange.Installed) ?? mine.FirstOrDefault();
        var latest = mine.LastOrDefault();
        return (first, ReferenceEquals(first, latest) ? null : latest);
    }
}
