using System.Globalization;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>What a usual-use check compares.</summary>
public enum TrendMetric
{
    /// <summary>Average share of every processor core while the program runs, in percent.</summary>
    Cpu,
    /// <summary>Bytes written to the drives per hour of running.</summary>
    DiskWrites,
    /// <summary>Average use of the busiest graphics engine while the program runs, in percent.</summary>
    Gpu,
    /// <summary>Most memory held at one time, in bytes.</summary>
    Memory,
}

/// <summary>How a program's recent use compares with its usual use, for one measure.</summary>
public sealed record TrendChange(TrendMetric Metric, double Recent, double Usual, bool Steady)
{
    /// <summary>The line the pop-up shows, for example "Writing to the drives: 31 GB an hour in the last day, usually 400 MB".</summary>
    public string Describe()
    {
        var what = ResourceTrends.Name(Metric);
        var recent = ResourceTrends.Format(Metric, Recent);
        if (Steady) return $"{what}: {recent} in the last day, and this high almost every hour it has run";
        if (Usual < 0) return $"{what}: {recent} in the last day"; // new to this PC: nothing to compare with yet
        if (Usual <= 0) return $"{what}: {recent} in the last day, usually next to nothing";
        return $"{what}: {recent} in the last day, usually {ResourceTrends.Format(Metric, Usual)}";
    }
}

/// <summary>A program whose use changed (or that is always busy), with what to show for it.</summary>
public sealed record AppTrend(WatchedApp App, IReadOnlyList<TrendChange> Changes, bool IsNew, bool IsUnsigned)
{
    /// <summary>One short sentence on why it's listed, in plain words.</summary>
    public string Headline =>
        IsNew && Changes.All(c => c.Usual < 0) ? "A new program that's already busy"
        : Changes.Any(c => !c.Steady) ? "Using more than it usually does"
        : "Busy most of the time it runs";
}

/// <summary>
/// "Is this a normal trend?" (Ted, 2026-12-07). Resource Watch learns what each program usually uses from its hourly history and,
/// when Kodiak Cleaner starts and every hour after, lists the programs that changed: the last day's use against the usual use of
/// the 14 days before it. A program is listed when one measure is well above its usual level (and above a floor, so tiny numbers
/// never count), when a program new to this PC is already busy, or when a program is over its Resource Watch limit in almost every hour
/// it runs over several days. "That's Normal" stores today's level, so it's only listed again when it climbs well past that.
/// Only reads the history Resource Watch already keeps; nothing is sent anywhere.
/// </summary>
public static class ResourceTrends
{
    /// <summary>The last day is compared with the 14 days before it.</summary>
    public static readonly TimeSpan Recent = TimeSpan.FromDays(1);
    public static readonly TimeSpan Usual = TimeSpan.FromDays(14);

    /// <summary>Recent use has to be this many times the usual level (memory: twice).</summary>
    public const double Factor = 3;
    public const double MemoryFactor = 2;

    /// <summary>A usual level needs this many recorded hours, over at least <see cref="UsualDays"/> different days.</summary>
    public const int UsualHours = 6;
    public const int UsualDays = 2;

    /// <summary>Busy "almost every hour": over the floor in this share of hours, over at least <see cref="SteadyDays"/> days.</summary>
    public const double SteadyShare = 0.75;
    public const int SteadyDays = 3;

    /// <summary>A recent hour counts only when the program ran at least this many minutes of it.</summary>
    public const int MinMinutes = 5;

    /// <summary>Below these, use never counts as a change: 10% processor, 1 GB written an hour, 10% graphics, 1 GB memory.</summary>
    public static double Floor(TrendMetric m) => m switch
    {
        TrendMetric.Cpu => 10,
        TrendMetric.DiskWrites => 1L << 30,
        TrendMetric.Gpu => 10,
        _ => 1L << 30,
    };

    public static string Name(TrendMetric m) => m switch
    {
        TrendMetric.Cpu => "Processor",
        TrendMetric.DiskWrites => "Writing to the drives",
        TrendMetric.Gpu => "Graphics",
        _ => "Memory",
    };

    public static string Format(TrendMetric m, double v) => m switch
    {
        TrendMetric.Cpu or TrendMetric.Gpu => v.ToString(v < 10 ? "0.#" : "0", CultureInfo.CurrentCulture) + "%",
        TrendMetric.DiskWrites => ByteSize.Format((long)v) + " an hour",
        _ => ByteSize.Format((long)v),
    };

    /// <summary>One hour row as the four measures, scaled to the minutes the program actually ran in that hour.</summary>
    public static double Value(UsageRow r, TrendMetric m)
    {
        double scale = r.Minutes <= 0 ? 0 : 60.0 / Math.Min(60, r.Minutes);
        return m switch
        {
            TrendMetric.Cpu => r.Cpu * scale,
            TrendMetric.DiskWrites => r.Writes * scale,
            TrendMetric.Gpu => r.Gpu * scale,
            _ => r.Memory,
        };
    }

    private static readonly TrendMetric[] Metrics = [TrendMetric.Cpu, TrendMetric.DiskWrites, TrendMetric.Gpu, TrendMetric.Memory];

    /// <summary>
    /// The programs to ask about, A to Z. <paramref name="hours"/> are hour rows covering at least the last 15 days;
    /// <paramref name="accepted"/> holds the levels people marked as normal; <paramref name="trusted"/> programs are never listed.
    /// </summary>
    public static List<AppTrend> Find(IEnumerable<UsageRow> hours, IEnumerable<WatchedApp> apps, TrendAccepted accepted,
        ISet<string> trusted, DateTime nowUtc, ResourceLimits? limits = null)
    {
        limits ??= ResourceLimits.Default;
        var byId = apps.ToDictionary(a => a.Id);
        var recentFrom = nowUtc - Recent;
        var usualFrom = recentFrom - Usual;
        var result = new List<AppTrend>();
        foreach (var g in hours.Where(r => !AppIds.IsSpecial(r.Id) && r.Minutes > 0 && r.Start >= usualFrom).GroupBy(r => r.Id))
        {
            if (!byId.TryGetValue(g.Key, out var app) || trusted.Contains(app.Id)) continue;
            var recent = g.Where(r => r.Start >= recentFrom && r.Minutes >= MinMinutes).ToList();
            if (recent.Count == 0) continue;
            var usual = g.Where(r => r.Start < recentFrom).ToList();
            bool hasUsual = usual.Count >= UsualHours && usual.Select(r => r.Start.Date).Distinct().Count() >= UsualDays;
            bool isNew = ResourceFlags.IsNew(app, nowUtc);
            bool strict = isNew || ResourceFlags.IsUnsigned(app);
            var all = g.Where(r => r.Minutes >= MinMinutes).ToList();
            int days = all.Select(r => r.Start.Date).Distinct().Count();
            var changes = new List<TrendChange>();
            foreach (var m in Metrics)
            {
                double now = Recent_(recent, m);
                double floor = Floor(m);
                if (now < floor) continue;
                double known = accepted.Level(app.Id, m);
                if (hasUsual)
                {
                    double usualLevel = Median(usual.Select(r => Value(r, m)));
                    double baseline = Math.Max(usualLevel, known);
                    double factor = m == TrendMetric.Memory ? MemoryFactor : Factor;
                    if (now >= baseline * factor && now - baseline >= floor / 2)
                    {
                        changes.Add(new TrendChange(m, now, usualLevel, false));
                        continue;
                    }
                    // Always heavy: over its Resource Watch limit (half for new or unsigned programs) in most hours it ran, over
                    // several days, and not already marked as normal. A photo editor at 15% isn't worth asking about; 60% all day is.
                    double heavy = limits.LimitFor(Kind(m), strict);
                    if (now >= heavy && days >= SteadyDays && all.Count(r => Value(r, m) >= heavy) >= SteadyShare * all.Count && known < now / 1.5)
                        changes.Add(new TrendChange(m, now, usualLevel, true));
                }
                else if (isNew && known < now / 1.5)
                    changes.Add(new TrendChange(m, now, -1, false)); // new to this PC and already over the floor; no usual level yet
            }
            if (changes.Count > 0)
                result.Add(new AppTrend(app, changes, isNew, ResourceFlags.IsUnsigned(app)));
        }
        return result.OrderBy(t => t.App.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static LimitKind Kind(TrendMetric m) => m switch
    {
        TrendMetric.Cpu => LimitKind.Cpu,
        TrendMetric.DiskWrites => LimitKind.DiskWrites,
        TrendMetric.Gpu => LimitKind.Gpu,
        _ => LimitKind.Memory,
    };

    /// <summary>The last day's level: minute-weighted average for rates, the highest for memory.</summary>
    private static double Recent_(List<UsageRow> rows, TrendMetric m)
    {
        if (m == TrendMetric.Memory) return rows.Max(r => (double)r.Memory);
        double minutes = rows.Sum(r => Math.Min(60, r.Minutes));
        return minutes <= 0 ? 0 : rows.Sum(r => Value(r, m) * Math.Min(60, r.Minutes)) / minutes;
    }

    public static double Median(IEnumerable<double> values)
    {
        var v = values.OrderBy(x => x).ToList();
        if (v.Count == 0) return 0;
        return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
    }
}

/// <summary>
/// The levels people marked as normal with "That's Normal", one entry per program and measure, kept in Settings as
/// "id:Metric=value" ([Resource Watch] Normal). A program is only listed again when it goes well past what was accepted.
/// </summary>
public sealed class TrendAccepted
{
    private readonly Dictionary<(string, TrendMetric), double> _levels = new();

    public static TrendAccepted Parse(IEnumerable<string> entries)
    {
        var a = new TrendAccepted();
        foreach (var e in entries)
        {
            int colon = e.IndexOf(':'), eq = e.IndexOf('=');
            if (colon <= 0 || eq <= colon) continue;
            if (!Enum.TryParse<TrendMetric>(e[(colon + 1)..eq], true, out var m) || !Enum.IsDefined(m)) continue;
            if (!double.TryParse(e[(eq + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v < 0) continue;
            a._levels[(e[..colon], m)] = v;
        }
        return a;
    }

    public double Level(string id, TrendMetric m) => _levels.TryGetValue((id, m), out var v) ? v : 0;

    /// <summary>Marks the program's listed levels as normal (kept if higher than what's already there).</summary>
    public void Accept(AppTrend t)
    {
        foreach (var c in t.Changes)
            _levels[(t.App.Id, c.Metric)] = Math.Max(Level(t.App.Id, c.Metric), c.Recent);
    }

    public void Forget(string id)
    {
        foreach (var k in _levels.Keys.Where(k => k.Item1 == id).ToList()) _levels.Remove(k);
    }

    public bool Any(string id) => _levels.Keys.Any(k => k.Item1 == id);

    public List<string> ToEntries() => _levels
        .OrderBy(kv => kv.Key.Item1, StringComparer.Ordinal).ThenBy(kv => kv.Key.Item2)
        .Select(kv => $"{kv.Key.Item1}:{kv.Key.Item2}={Math.Round(kv.Value, 1).ToString(CultureInfo.InvariantCulture)}").ToList();
}
