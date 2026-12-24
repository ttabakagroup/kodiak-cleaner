using System.Globalization;
using System.Text.Json;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools;

/// <summary>What this PC looked like the first time Check My PC ran, so later checks can show the difference.</summary>
public sealed class ResultsBaseline
{
    public DateTime? Since { get; set; }
    public int? StartupOn { get; set; }
    public double? FirstStartSeconds { get; set; }
}

/// <summary>
/// Your Results So Far (audit 2026-12-24): "it didn't make my PC faster" is the most common complaint about cleaners, so Check
/// My PC shows what really changed, measured on this PC: the space every cleaning freed, how many programs start with Windows
/// now against the first check, and the latest timed start against the first one. Nothing is guessed; a line with nothing
/// to compare yet is left out.
/// </summary>
public static class YourResults
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static ResultsBaseline Load(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<ResultsBaseline>(File.ReadAllText(file), Json) ?? new() : new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public static void Save(string file, ResultsBaseline baseline)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(baseline, Json));
    }

    /// <summary>Fills in whatever the baseline doesn't hold yet (first check, first timed start). True when it changed.</summary>
    public static bool Remember(ResultsBaseline baseline, DateTime nowLocal, int? startupOn, BootTimerState boot)
    {
        var changed = false;
        if (baseline.StartupOn is null && startupOn is { } on) { baseline.StartupOn = on; baseline.Since = nowLocal.Date; changed = true; }
        if (baseline.FirstStartSeconds is null && boot.History.Count > 0) { baseline.FirstStartSeconds = boot.History[0].TotalSeconds; changed = true; }
        return changed;
    }

    /// <summary>The lines shown under "Your Results So Far", in a fixed order: space, startup, start time.</summary>
    public static List<(string Title, string Detail)> Lines(IEnumerable<CleaningRecord> records, ResultsBaseline baseline, int? startupOn,
                                                         BootTimerState boot)
    {
        var lines = new List<(string, string)>();
        var cleanings = records.Where(r => !r.ScanOnly && r.Bytes > 0).ToList();
        if (cleanings.Count > 0)
        {
            var first = cleanings.Min(r => r.Started);
            lines.Add(("Space Freed", $"{ByteSize.Format(cleanings.Sum(r => r.Bytes))} in {Count(cleanings.Count, "cleaning")} since {Day(first)}."));
        }
        if (startupOn is { } now && baseline.StartupOn is { } then && baseline.Since is { } since)
        {
            var programs = Count(now, "program");
            var verb = now == 1 ? "starts" : "start";
            lines.Add(("Startup", now == then
                ? $"{programs} {verb} with Windows, the same as on {Day(since)}."
                : now < then
                    ? $"{programs} {verb} with Windows, {then - now} fewer than on {Day(since)} ({then})."
                    : $"{programs} {verb} with Windows, {now - then} more than on {Day(since)} ({then})."));
        }
        if (boot.History.Count > 0 && baseline.FirstStartSeconds is { } firstSeconds && boot.History.Count > 1)
        {
            var last = boot.History[^1].TotalSeconds;
            var gap = Math.Round(firstSeconds - last, 1);
            var lastText = BootTimer.Format(TimeSpan.FromSeconds(last));
            var firstText = BootTimer.Format(TimeSpan.FromSeconds(firstSeconds));
            lines.Add(("Start Time", Math.Abs(gap) < 1
                ? $"The last timed start took {lastText}, about the same as the first one ({firstText})."
                : gap > 0
                    ? $"The last timed start took {lastText}, {BootTimer.Format(TimeSpan.FromSeconds(gap))} faster than the first one ({firstText})."
                    : $"The last timed start took {lastText}, {BootTimer.Format(TimeSpan.FromSeconds(-gap))} slower than the first one ({firstText})."));
        }
        return lines;
    }

    private static string Count(int n, string word) => n == 1 ? $"1 {word}" : $"{n.ToString("N0", CultureInfo.CurrentCulture)} {word}s";

    private static string Day(DateTime d) => d.ToString("MMMM d, yyyy", CultureInfo.CurrentCulture);
}
