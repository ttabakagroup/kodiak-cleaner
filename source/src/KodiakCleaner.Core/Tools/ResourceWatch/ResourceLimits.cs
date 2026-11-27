using System.Globalization;

namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>What a limit measures.</summary>
public enum LimitKind
{
    /// <summary>Bytes written in any 60 minutes in a row.</summary>
    DiskWrites,
    /// <summary>Average share of every processor core over <see cref="ResourceLimits.CpuMinutes"/>.</summary>
    Cpu,
    /// <summary>Memory held at one time, in bytes.</summary>
    Memory,
    /// <summary>Average use of the busiest GPU engine over <see cref="ResourceLimits.GpuMinutes"/>.</summary>
    Gpu,
}

/// <summary>
/// The limits a program is judged by (Ted, 2026-11-27; changeable on the Resource Watch page). New and unsigned programs are held
/// to half of each when <see cref="Stricter"/> is on.
/// </summary>
public sealed record ResourceLimits
{
    public double WriteGbPerHour { get; init; } = 10;
    public double CpuPercent { get; init; } = 50;
    public int CpuMinutes { get; init; } = 10;
    public double MemoryGb { get; init; } = 4;
    public double GpuPercent { get; init; } = 60;
    public int GpuMinutes { get; init; } = 10;
    public bool Stricter { get; init; } = true;

    public static ResourceLimits Default { get; } = new();

    /// <summary>A program counts as flagged after going over a limit in this many different hours (one for new or unsigned programs).</summary>
    public const int TimesForKnown = 2;

    /// <summary>How far back flags look, and how long a program counts as new after it was installed and first seen.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(7);

    /// <summary>The limit in its stored unit (bytes per hour, percent, bytes), halved for a new or unsigned program.</summary>
    public double LimitFor(LimitKind kind, bool strict)
    {
        double v = kind switch
        {
            LimitKind.DiskWrites => WriteGbPerHour * Gb,
            LimitKind.Cpu => CpuPercent,
            LimitKind.Memory => MemoryGb * Gb,
            _ => GpuPercent,
        };
        return strict && Stricter ? v / 2 : v;
    }

    /// <summary>The lowest value worth writing down: a stricter limit later still finds it.</summary>
    public double RecordFloor(LimitKind kind) => LimitFor(kind, strict: true);

    public const double Gb = 1024d * 1024 * 1024;

    /// <summary>Kept in sensible ranges, whatever the settings file says.</summary>
    public ResourceLimits Clamped() => this with
    {
        WriteGbPerHour = Math.Clamp(WriteGbPerHour, 0.5, 1000),
        CpuPercent = Math.Clamp(CpuPercent, 5, 100),
        CpuMinutes = Math.Clamp(CpuMinutes, 1, 60),
        MemoryGb = Math.Clamp(MemoryGb, 0.25, 512),
        GpuPercent = Math.Clamp(GpuPercent, 5, 100),
        GpuMinutes = Math.Clamp(GpuMinutes, 1, 60),
    };

    /// <summary>How a measured value reads ("31.2 GB in an hour", "78% of the processor for 10 minutes").</summary>
    public string Describe(LimitKind kind, double value) => kind switch
    {
        LimitKind.DiskWrites => $"Wrote {Util.ByteSize.Format((long)value)} in an hour",
        LimitKind.Cpu => string.Create(CultureInfo.InvariantCulture, $"Used {value:0}% of the processor for {CpuMinutes} minutes"),
        LimitKind.Memory => $"Held {Util.ByteSize.Format((long)value)} of memory",
        _ => string.Create(CultureInfo.InvariantCulture, $"Kept the GPU {value:0}% busy for {GpuMinutes} minutes"),
    };
}

/// <summary>A program went over the lowest limit it could be judged by. <c>Value</c> is in the limit's own unit.</summary>
public sealed record LimitEvent(DateTime Utc, string Id, LimitKind Kind, double Value)
{
    public string ToLine() => string.Join(',', Utc.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture), Id, Kind.ToString(),
        Value.ToString("0.###", CultureInfo.InvariantCulture));

    public static LimitEvent? Parse(string line)
    {
        var p = line.Split(',');
        if (p.Length < 4) return null;
        if (!DateTime.TryParseExact(p[0], "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t)) return null;
        if (!Enum.TryParse<LimitKind>(p[2], out var kind)) return null;
        if (!double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return null;
        return new LimitEvent(DateTime.SpecifyKind(t, DateTimeKind.Utc), p[1], kind, v);
    }
}

/// <summary>
/// Watches each program's last hour of minutes and writes down when it goes over a limit: the writes in the last 60 minutes, the
/// processor and GPU averaged over their minutes, and memory at its peak. One event per program, kind and clock hour, written again
/// only when the value grows by a quarter, so a program stuck at a high level doesn't fill the file.
/// </summary>
public sealed class LimitTracker
{
    private readonly Dictionary<string, Queue<UsageRow>> _recent = new();
    private readonly Dictionary<(string, LimitKind, DateTime), double> _written = new();

    public ResourceLimits Limits { get; set; } = ResourceLimits.Default;

    public List<LimitEvent> Add(IEnumerable<UsageRow> minuteRows)
    {
        var events = new List<LimitEvent>();
        foreach (var row in minuteRows)
        {
            if (AppIds.IsSpecial(row.Id)) continue; // totals are shown, never flagged
            if (!_recent.TryGetValue(row.Id, out var q)) _recent[row.Id] = q = new Queue<UsageRow>();
            q.Enqueue(row);
            var end = row.Start.AddMinutes(1);
            while (q.Count > 0 && q.Peek().Start < end.AddMinutes(-60)) q.Dequeue();

            Check(events, row, LimitKind.DiskWrites, q.Sum(r => (double)r.Writes));
            Check(events, row, LimitKind.Memory, row.Memory);
            Check(events, row, LimitKind.Cpu, Average(q, end, Limits.CpuMinutes, r => r.Cpu));
            Check(events, row, LimitKind.Gpu, Average(q, end, Limits.GpuMinutes, r => r.Gpu));
        }
        // Forget programs that went quiet an hour ago.
        var cutoff = minuteRows.Select(r => r.Start).DefaultIfEmpty(DateTime.MinValue).Max().AddMinutes(-60);
        foreach (var id in _recent.Where(kv => kv.Value.Count == 0 || kv.Value.Last().Start < cutoff).Select(kv => kv.Key).ToList()) _recent.Remove(id);
        foreach (var k in _written.Keys.Where(k => k.Item3 < cutoff.AddHours(-1)).ToList()) _written.Remove(k);
        return events;
    }

    /// <summary>The average over the last <paramref name="minutes"/> minutes; minutes with no row count as zero.</summary>
    private static double Average(IEnumerable<UsageRow> rows, DateTime end, int minutes, Func<UsageRow, double> value)
    {
        var from = end.AddMinutes(-minutes);
        return rows.Where(r => r.Start >= from).Sum(value) / Math.Max(1, minutes);
    }

    private void Check(List<LimitEvent> events, UsageRow row, LimitKind kind, double value)
    {
        if (value < Limits.RecordFloor(kind) || value <= 0) return;
        var hour = UsageAccumulator.Trim(row.Start, TimeSpan.FromHours(1));
        var key = (row.Id, kind, hour);
        if (_written.TryGetValue(key, out var before) && value < before * 1.25) return;
        _written[key] = value;
        events.Add(new LimitEvent(row.Start.AddMinutes(1), row.Id, kind, value));
    }
}
