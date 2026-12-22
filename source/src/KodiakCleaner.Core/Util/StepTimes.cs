using System.Globalization;
using System.Text;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// How long each step of each tool took on this PC (Ted, 2026-12-09: "take the average on how long it takes to run specific
/// steps for each process ... measure against this over time"). One line per finished step in Logs\Step Times.csv:
/// when (UTC), step key, scope (the drive or "" for none), seconds. Kept locally only; the newest 5000 lines stay.
/// </summary>
public sealed class StepTimes
{
    public const int Keep = 5000;
    /// <summary>Averages use at most this many of the newest runs, so they follow the PC as it changes.</summary>
    public const int AverageOf = 20;
    public const string Header = "When (UTC),Step,Scope,Seconds";

    public sealed record Entry(DateTime WhenUtc, string Key, string Scope, double Seconds);

    /// <summary>This PC's times for one step: the average of the newest runs, the last run and how many there were.</summary>
    public sealed record Summary(TimeSpan Average, TimeSpan Last, int Runs);

    private readonly string? _file;
    private readonly List<Entry> _entries = new();
    private readonly object _gate = new();

    public StepTimes(string? file = null)
    {
        _file = file;
        if (file is null || !File.Exists(file)) return;
        try
        {
            foreach (var line in File.ReadLines(file).Skip(1))
                if (Parse(line) is { } e) _entries.Add(e);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public IReadOnlyList<Entry> Entries { get { lock (_gate) return _entries.ToList(); } }

    /// <summary>Keeps one finished step. Steps under half a second and over two days aren't kept (nothing to compare / clock jumps).</summary>
    public void Add(string key, string scope, TimeSpan took, DateTime whenUtc)
    {
        if (took < TimeSpan.FromSeconds(0.5) || took > TimeSpan.FromDays(2) || key.Length == 0) return;
        var e = new Entry(whenUtc, key, scope, Math.Round(took.TotalSeconds, 1));
        lock (_gate)
        {
            _entries.Add(e);
            if (_file is null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                if (_entries.Count > Keep + 500 || !File.Exists(_file))
                {
                    if (_entries.Count > Keep) _entries.RemoveRange(0, _entries.Count - Keep);
                    var text = new StringBuilder(Header).Append("\r\n");
                    foreach (var x in _entries) text.Append(Line(x)).Append("\r\n");
                    File.WriteAllText(_file, text.ToString());
                }
                else File.AppendAllText(_file, Line(e) + "\r\n");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>This PC's times for a step (same scope only, when one is given), or null before its first run.</summary>
    public Summary? For(string key, string scope = "")
    {
        List<Entry> runs;
        lock (_gate) runs = _entries.Where(e => e.Key == key && (scope.Length == 0 || e.Scope == scope)).ToList();
        if (runs.Count == 0) return null;
        var recent = runs.TakeLast(AverageOf).ToList();
        return new Summary(TimeSpan.FromSeconds(recent.Average(e => e.Seconds)), TimeSpan.FromSeconds(runs[^1].Seconds), runs.Count);
    }

    /// <summary>"On this PC: about 3 min on average (5 runs), last time 2:50". "" before the first run.</summary>
    public static string Text(Summary? s) => s is null ? ""
        : s.Runs == 1 ? $"On this PC it took {Said(s.Last)} last time"
        : $"On this PC: {Said(s.Average)} on average ({s.Runs} runs), {Said(s.Last)} last time";

    /// <summary>
    /// After a run: "Took 2:50, 22 s faster than your average (3:12)". The first run just says how long it took, since there's
    /// nothing to compare with yet (Ted). Within 5% or 3 s counts as "about your usual".
    /// </summary>
    public static string Compare(TimeSpan took, Summary? before)
    {
        var text = $"Took {Said(took)}";
        if (before is null) return text + " (the first time on this PC, so there's nothing to compare with yet)";
        var diff = took - before.Average;
        var abs = diff.Duration();
        if (abs <= TimeSpan.FromSeconds(3) || abs.TotalSeconds <= before.Average.TotalSeconds * 0.05)
            return text + $", about your usual ({Said(before.Average)})";
        return text + $", {StepTime.Short(abs)} {(diff < TimeSpan.Zero ? "faster" : "slower")} than your average ({Said(before.Average)})";
    }

    /// <summary>
    /// A time said in a sentence: "under a second" for a step that took less than one (speed and design audit, 2026-12-22: Windows
    /// Update Repair read "Took 0:00, about your usual (0:00)"), otherwise <see cref="Clock"/>.
    /// </summary>
    public static string Said(TimeSpan t) => t < TimeSpan.FromSeconds(1) ? "under a second" : Clock(t);

    /// <summary>0:42, 12:05, 1:02:03.</summary>
    public static string Clock(TimeSpan t) => ProgressClock.FormatElapsed(t);

    private static string Line(Entry e) => string.Join(",",
        e.WhenUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), CsvCell.Of(e.Key), CsvCell.Of(e.Scope),
        e.Seconds.ToString("0.0", CultureInfo.InvariantCulture));

    public static Entry? Parse(string line)
    {
        var parts = SplitCsv(line);
        if (parts.Count != 4) return null;
        if (!DateTime.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var when)) return null;
        if (!double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)) return null;
        return new Entry(when, parts[1].TrimStart('\''), parts[2].TrimStart('\''), seconds);
    }

    private static List<string> SplitCsv(string line)
    {
        var parts = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else sb.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { parts.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        parts.Add(sb.ToString());
        return parts;
    }
}
