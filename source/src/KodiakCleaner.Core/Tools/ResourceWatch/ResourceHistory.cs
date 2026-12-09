using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>Facts about the watcher itself, written by the watcher.</summary>
public sealed class WatchState
{
    public int Cores { get; set; } = 1;
    /// <summary>When Resource Watch first ran on this PC.</summary>
    public DateTime FirstStartedUtc { get; set; }
    public DateTime StartedUtc { get; set; }
    /// <summary>Updated every minute while it runs, so the page can tell whether it's watching right now.</summary>
    public DateTime HeartbeatUtc { get; set; }
    public bool GpuAvailable { get; set; }
    public bool DrivesAvailable { get; set; }
}

/// <summary>
/// Resource Watch's history (Ted, 2026-11-27), plain files in the "Resource Watch" folder in Kodiak Cleaner's data folder:
/// <code>
///   minutes yyyy-MM-dd.csv   one row per program per minute (UTC day), kept 3 days
///   hours yyyy-MM-dd.csv     one row per program per hour, kept as long as Keep History says
///   flags yyyy-MM.csv        each time a program went over a limit
///   programs.json            each program's path, name, signature and when it was first seen
///   watch.json               the watcher's own state
/// </code>
/// Only the watcher writes these; the page reads them. Nothing leaves the PC.
/// </summary>
public sealed class ResourceHistory
{
    public const string FolderName = "Resource Watch";
    public const int MinuteDaysKept = 3;
    public static readonly int[] KeepChoices = [7, 14, 30, 90];
    private const string UsageHeader = "start_utc,program,cpu_percent,cpu_peak,memory_bytes,read_bytes,write_bytes,gpu_percent,gpu_peak,gpu_memory_bytes,minutes";
    private const string FlagHeader = "time_utc,program,limit,value";
    private const string RunHeader = "hour_utc,program,short_runs,shortest_seconds,started_by,blinks";

    public ResourceHistory(string folder) => Folder = folder;

    public string Folder { get; }

    private string MinuteFile(DateTime utc) => Path.Combine(Folder, $"minutes {utc:yyyy-MM-dd}.csv");
    private string HourFile(DateTime utc) => Path.Combine(Folder, $"hours {utc:yyyy-MM-dd}.csv");
    private string FlagFile(DateTime utc) => Path.Combine(Folder, $"flags {utc:yyyy-MM}.csv");
    private string RunFile(DateTime utc) => Path.Combine(Folder, $"runs {utc:yyyy-MM}.csv");
    private string ProgramsFile => Path.Combine(Folder, "programs.json");

    /// <summary>Called with the bytes of every write, so Kodiak Cleaner can hold its own writing to a budget (<see cref="OwnUseGuard"/>).</summary>
    public Action<long>? Wrote { get; set; }
    private string StateFile => Path.Combine(Folder, "watch.json");

    // ---- Writing (the watcher) ----

    public void AppendMinutes(IEnumerable<UsageRow> rows) => AppendRows(rows, MinuteFile, UsageHeader);
    public void AppendHours(IEnumerable<UsageRow> rows) => AppendRows(rows, HourFile, UsageHeader);

    public void AppendFlags(IEnumerable<LimitEvent> events)
    {
        foreach (var g in events.GroupBy(e => FlagFile(e.Utc)))
            Append(g.Key, FlagHeader, g.Select(e => e.ToLine()));
    }

    /// <summary>Short runs, one row per program per hour (Hidden Activity).</summary>
    public void AppendRuns(IEnumerable<RunRow> rows)
    {
        foreach (var g in rows.GroupBy(r => RunFile(r.Hour)))
            Append(g.Key, RunHeader, g.Select(r => r.ToLine()));
    }

    public List<RunRow> ReadRuns(DateTime fromUtc, DateTime toUtc)
    {
        var rows = new List<RunRow>();
        for (var m = new DateTime(fromUtc.Year, fromUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc); m < toUtc; m = m.AddMonths(1))
            foreach (var line in Lines(RunFile(m)))
                if (RunRow.Parse(line) is { } r && r.Hour >= fromUtc && r.Hour < toUtc) rows.Add(r);
        return rows;
    }

    private void AppendRows(IEnumerable<UsageRow> rows, Func<DateTime, string> file, string header)
    {
        foreach (var g in rows.GroupBy(r => file(r.Start)))
            Append(g.Key, header, g.Select(r => r.ToLine()));
    }

    private void Append(string path, string header, IEnumerable<string> lines)
    {
        Directory.CreateDirectory(Folder);
        var sb = new StringBuilder();
        if (!File.Exists(path)) sb.Append(header).Append('\n');
        foreach (var l in lines) sb.Append(l).Append('\n');
        using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        fs.Write(bytes);
        Wrote?.Invoke(bytes.Length);
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public void SavePrograms(IEnumerable<WatchedApp> apps) => SaveJson(ProgramsFile, apps.OrderBy(a => a.Id).ToList());
    public void SaveState(WatchState state) => SaveJson(StateFile, state);

    private void SaveJson<T>(string path, T value)
    {
        Directory.CreateDirectory(Folder);
        var temp = path + ".part";
        var text = JsonSerializer.Serialize(value, Json);
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
        Wrote?.Invoke(text.Length);
    }

    /// <summary>Deletes minute files older than 3 days, and hour and flag files older than <paramref name="keepDays"/>.</summary>
    public int Prune(DateTime nowUtc, int keepDays)
    {
        if (!Directory.Exists(Folder)) return 0;
        int removed = 0;
        foreach (var file in Directory.EnumerateFiles(Folder, "*.csv"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            DateTime? last = null; // the last moment the file covers
            if (TryDate(name, "minutes ", "yyyy-MM-dd", out var d)) last = d.AddDays(1) < nowUtc.AddDays(-MinuteDaysKept) ? d : null;
            else if (TryDate(name, "hours ", "yyyy-MM-dd", out d)) last = d.AddDays(1) < nowUtc.AddDays(-keepDays) ? d : null;
            else if (TryDate(name, "flags ", "yyyy-MM", out d)) last = d.AddMonths(1) < nowUtc.AddDays(-keepDays) ? d : null;
            // Short runs feed Hidden Activity's 30 to 90 days, so they're kept at least 90 days (one small row per program per hour).
            else if (TryDate(name, "runs ", "yyyy-MM", out d)) last = d.AddMonths(1) < nowUtc.AddDays(-Math.Max(keepDays, 90)) ? d : null;
            if (last is null) continue;
            try { File.Delete(file); removed++; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return removed;
    }

    private static bool TryDate(string name, string prefix, string format, out DateTime date)
    {
        date = default;
        return name.StartsWith(prefix, StringComparison.Ordinal) &&
               DateTime.TryParseExact(name[prefix.Length..], format, CultureInfo.InvariantCulture,
                   DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out date);
    }

    // ---- Reading (the page; tolerant of a half-written last line) ----

    public List<WatchedApp> LoadPrograms() => LoadJson<List<WatchedApp>>(ProgramsFile) ?? new();
    public WatchState? LoadState() => LoadJson<WatchState>(StateFile);

    private static T? LoadJson<T>(string path) where T : class
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(ReadShared(path), Json) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private static string ReadShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(fs, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static IEnumerable<string> Lines(string path)
    {
        if (!File.Exists(path)) yield break;
        string text;
        try { text = ReadShared(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { yield break; }
        foreach (var line in text.Split('\n'))
            if (line.Length > 0 && char.IsDigit(line[0])) yield return line.TrimEnd('\r');
    }

    /// <summary>Minute rows from <paramref name="fromUtc"/> up to (not including) <paramref name="toUtc"/>.</summary>
    public List<UsageRow> ReadMinutes(DateTime fromUtc, DateTime toUtc) => Read(fromUtc, toUtc, MinuteFile, 1);

    /// <summary>
    /// Hour rows in the range. The current hour isn't written until it ends, so its minutes so far are added as one more hour row.
    /// </summary>
    public List<UsageRow> ReadHours(DateTime fromUtc, DateTime toUtc)
    {
        var rows = Read(fromUtc, toUtc, HourFile, 1);
        var lastHour = UsageAccumulator.Trim(toUtc, TimeSpan.FromHours(1));
        var covered = rows.Select(r => r.Start).DefaultIfEmpty(DateTime.MinValue).Max();
        var openFrom = covered >= lastHour ? lastHour.AddHours(1) : (covered == DateTime.MinValue ? Max(fromUtc, lastHour.AddHours(-1)) : covered.AddHours(1));
        if (openFrom < toUtc)
        {
            var partial = ReadMinutes(openFrom, toUtc)
                .GroupBy(r => (UsageAccumulator.Trim(r.Start, TimeSpan.FromHours(1)), r.Id))
                .Select(g => g.Select(r => r with { Start = g.Key.Item1, Cpu = r.Cpu / 60, Gpu = r.Gpu / 60 }).Aggregate((a, b) => a.Add(b)));
            rows.AddRange(partial);
        }
        return rows;
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private static List<UsageRow> Read(DateTime fromUtc, DateTime toUtc, Func<DateTime, string> file, int stepDays)
    {
        var rows = new List<UsageRow>();
        for (var day = fromUtc.Date; day < toUtc; day = day.AddDays(stepDays))
            foreach (var line in Lines(file(DateTime.SpecifyKind(day, DateTimeKind.Utc))))
                if (UsageRow.Parse(line) is { } r && r.Start >= fromUtc && r.Start < toUtc) rows.Add(r);
        return rows;
    }

    public List<LimitEvent> ReadFlags(DateTime fromUtc, DateTime toUtc)
    {
        var events = new List<LimitEvent>();
        for (var m = new DateTime(fromUtc.Year, fromUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc); m < toUtc; m = m.AddMonths(1))
            foreach (var line in Lines(FlagFile(m)))
                if (LimitEvent.Parse(line) is { } e && e.Utc >= fromUtc && e.Utc < toUtc) events.Add(e);
        return events;
    }

    /// <summary>Total size of the history files, for the page.</summary>
    public long Size()
    {
        if (!Directory.Exists(Folder)) return 0;
        try { return Directory.EnumerateFiles(Folder).Sum(f => new FileInfo(f).Length); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>Clear History: deletes every history file (the watcher starts a fresh file on its next minute).</summary>
    public int Clear()
    {
        if (!Directory.Exists(Folder)) return 0;
        int n = 0;
        foreach (var f in Directory.EnumerateFiles(Folder).Where(f => !f.EndsWith("watch.json", StringComparison.OrdinalIgnoreCase)))
        {
            try { File.Delete(f); n++; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return n;
    }

    /// <summary>
    /// Adds up rows per program for the page: averages over the whole period (<paramref name="periodMinutes"/>), peaks, totals and
    /// the highest single hour of writes.
    /// </summary>
    public static List<UsageTotal> Totals(IEnumerable<UsageRow> rows, double periodMinutes, bool hourRows)
    {
        return rows.GroupBy(r => r.Id).Select(g =>
        {
            // Hour rows hold hourly averages, minute rows minute averages: weight each by how long it covers.
            double weight = hourRows ? 60 : 1;
            double cpu = g.Sum(r => r.Cpu) * weight / Math.Max(1, periodMinutes);
            double gpu = g.Sum(r => r.Gpu) * weight / Math.Max(1, periodMinutes);
            long worstHour = hourRows
                ? g.Max(r => r.Writes)
                : g.GroupBy(r => UsageAccumulator.Trim(r.Start, TimeSpan.FromHours(1))).Select(h => h.Sum(r => r.Writes)).DefaultIfEmpty(0).Max();
            return new UsageTotal(g.Key, cpu, g.Max(r => r.CpuPeak), g.Max(r => r.Memory), g.Sum(r => r.Reads), g.Sum(r => r.Writes),
                worstHour, gpu, g.Max(r => r.GpuPeak), g.Max(r => r.GpuMemory), g.Sum(r => r.Minutes), g.Max(r => r.Start));
        }).ToList();
    }
}

/// <summary>A program's use over the page's period.</summary>
public sealed record UsageTotal(string Id, double Cpu, double CpuPeak, long Memory, long Reads, long Writes, long WritesWorstHour,
    double Gpu, double GpuPeak, long GpuMemory, int ActiveMinutes, DateTime LastUtc);
