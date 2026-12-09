using System.Globalization;

namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>
/// One program's short runs in one hour (Ted, 2026-12-09: "hidden or intermittent processes that run over time"). A run is short when
/// the process ended within <see cref="ShortRunTracker.ShortRun"/> of starting. <c>Blinks</c> are starts Windows reported that never
/// lived long enough to show in a 5-second snapshot (only seen while Kodiak Cleaner runs as administrator).
/// </summary>
public sealed record RunRow(DateTime Hour, string Id, int Count, int ShortestSeconds, string ParentId, int Blinks)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public string ToLine() => string.Join(',', Hour.ToString("yyyy-MM-ddTHH:mm", Inv), Id, Count.ToString(Inv), ShortestSeconds.ToString(Inv),
        ParentId, Blinks.ToString(Inv));

    public static RunRow? Parse(string line)
    {
        var p = line.Split(',');
        if (p.Length < 6) return null;
        if (!DateTime.TryParseExact(p[0], "yyyy-MM-ddTHH:mm", Inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var hour)) return null;
        if (!int.TryParse(p[2], NumberStyles.Integer, Inv, out var count) || !int.TryParse(p[3], NumberStyles.Integer, Inv, out var shortest)
            || !int.TryParse(p[5], NumberStyles.Integer, Inv, out var blinks)) return null;
        return new RunRow(DateTime.SpecifyKind(hour, DateTimeKind.Utc), p[1], count, shortest, p[4], blinks);
    }
}

/// <summary>
/// Notices processes that start and end again soon after, from the snapshots Resource Watch already takes (no extra reading), and
/// from Windows' process-start events when there are any (<see cref="AddBlink"/>). Keeps one small row per program per hour, never one
/// per run, so a program that starts a thousand times an hour still writes one line. Memory is bounded: only processes alive in the
/// last snapshot and the current hour's rows are held.
/// </summary>
public sealed class ShortRunTracker
{
    /// <summary>A process that ends within this long of starting counts as a short run.</summary>
    public static readonly TimeSpan ShortRun = TimeSpan.FromMinutes(10);

    /// <summary>At most this many programs are held per hour (a runaway loop of new names can't grow memory without end).</summary>
    public const int MaxProgramsPerHour = 500;

    private readonly Func<ProcessSample, string> _idOf;
    private readonly Func<string, string> _idOfName;
    private readonly int _ownPid;
    private Dictionary<(int, long), (ProcessSample Sample, string Id, string ParentId)> _alive = new();
    private readonly Dictionary<string, (int Count, int Shortest, string Parent, int Blinks)> _hour = new();
    private DateTime _hourStart;
    private readonly HashSet<int> _seenPids = new();

    /// <param name="idOf">The Resource Watch program id of a process.</param>
    /// <param name="idOfName">The id for a program known only by its file name (a start event whose process was already gone).</param>
    /// <param name="ownPid">Kodiak Cleaner's own process: what it starts itself (wevtutil, sc) is never counted.</param>
    public ShortRunTracker(Func<ProcessSample, string> idOf, Func<string, string> idOfName, int ownPid)
    {
        _idOf = idOf;
        _idOfName = idOfName;
        _ownPid = ownPid;
    }

    /// <summary>Takes a snapshot; returns the rows of any hour that ended.</summary>
    public List<RunRow> Add(Snapshot s)
    {
        var done = new List<RunRow>();
        var hour = UsageAccumulator.Trim(s.Utc, TimeSpan.FromHours(1));
        if (_hourStart == default) _hourStart = hour;
        if (hour != _hourStart) { done.AddRange(CloseHour()); _hourStart = hour; }

        var byPid = new Dictionary<int, ProcessSample>(s.Processes.Count);
        foreach (var p in s.Processes) byPid[p.Pid] = p;
        var now = new Dictionary<(int, long), (ProcessSample, string, string)>(s.Processes.Count);
        _seenPids.Clear();
        foreach (var p in s.Processes)
        {
            _seenPids.Add(p.Pid);
            if (_alive.TryGetValue(p.Key, out var known)) { now[p.Key] = (p, known.Id, known.ParentId); continue; }
            string parent = byPid.TryGetValue(p.ParentPid, out var pp) && pp.CreateTime <= p.CreateTime ? _idOf(pp) : "";
            now[p.Key] = (p, _idOf(p), parent);
        }
        foreach (var (key, gone) in _alive)
        {
            if (now.ContainsKey(key)) continue;
            if (gone.Sample.ParentPid == _ownPid || gone.Sample.Pid == _ownPid) continue;
            if (gone.Sample.CreateTime <= 0) continue;
            var started = DateTime.FromFileTimeUtc(gone.Sample.CreateTime);
            var lived = s.Utc - started;
            if (lived > ShortRun || lived < TimeSpan.Zero) continue;
            Count(gone.Id, (int)Math.Max(1, lived.TotalSeconds), gone.ParentId, blink: false);
        }
        _alive = now;
        return done;
    }

    /// <summary>Windows said a process started; if it never shows in a snapshot it ran for under 5 seconds.</summary>
    public void AddBlink(string imageName, int pid, int parentPid, DateTime utc)
    {
        if (parentPid == _ownPid || pid == _ownPid) return;
        // Wait one snapshot: a process that lives on is counted normally (or not at all if it keeps running).
        _pending.Add((imageName, pid, parentPid, utc));
    }

    private readonly List<(string Image, int Pid, int Parent, DateTime Utc)> _pending = new();

    /// <summary>Settles start events older than one snapshot: those whose process never showed were blinks.</summary>
    public void SettleBlinks(DateTime nowUtc, Func<int, string> parentIdOf)
    {
        if (_pending.Count == 0) return;
        var settled = _pending.Where(p => nowUtc - p.Utc >= ResourceWatcher.Interval + TimeSpan.FromSeconds(1)).ToList();
        foreach (var b in settled)
        {
            _pending.Remove(b);
            bool seen = _alive.Keys.Any(k => k.Item1 == b.Pid) || _seenPids.Contains(b.Pid);
            if (seen) continue;
            Count(_idOfName(b.Image), 0, parentIdOf(b.Parent), blink: true);
        }
        if (_pending.Count > 5000) _pending.RemoveRange(0, _pending.Count - 5000);
    }

    private void Count(string id, int seconds, string parent, bool blink)
    {
        if (!_hour.TryGetValue(id, out var h))
        {
            if (_hour.Count >= MaxProgramsPerHour) return;
            h = (0, int.MaxValue, parent, 0);
        }
        _hour[id] = blink
            ? (h.Count, h.Shortest, h.Parent.Length > 0 ? h.Parent : parent, h.Blinks + 1)
            : (h.Count + 1, Math.Min(h.Shortest, seconds), h.Parent.Length > 0 ? h.Parent : parent, h.Blinks);
    }

    private List<RunRow> CloseHour()
    {
        var rows = _hour.Select(kv => new RunRow(_hourStart, kv.Key, kv.Value.Count,
            kv.Value.Shortest == int.MaxValue ? 0 : kv.Value.Shortest, kv.Value.Parent, kv.Value.Blinks)).ToList();
        _hour.Clear();
        return rows;
    }

    /// <summary>The current hour so far (Kodiak Cleaner is closing).</summary>
    public List<RunRow> Flush() => CloseHour();
}

/// <summary>A program that keeps starting and stopping.</summary>
/// <param name="Explained">Why it runs, when Kodiak Cleaner found the reason ("A scheduled task", "A service"); empty when nothing explains it.</param>
public sealed record OnAndOffProgram(string Id, string Name, string Path, int Runs, int Blinks, int Days, int Hours, int ShortestSeconds,
    IReadOnlyList<string> Parents, string Explained, SignatureKind Signature, DateTime LastUtc)
{
    public bool Unexplained => Explained.Length == 0;
}

/// <summary>Finds programs that run on and off over days from the hourly run rows.</summary>
public static class OnAndOff
{
    /// <summary>Short runs in at least this many different hours, on at least <see cref="MinDays"/> days, make a pattern.</summary>
    public const int MinHours = 3, MinDays = 2;

    /// <param name="explain">Why a program runs (a task, a service, a startup entry), given it and the ids of what started it, or ""
    /// when nothing on this PC explains it.</param>
    public static List<OnAndOffProgram> Find(IEnumerable<RunRow> rows, IReadOnlyDictionary<string, WatchedApp> apps,
        Func<WatchedApp, IReadOnlyList<string>, string> explain,
        DateTime fromUtc)
    {
        var list = new List<OnAndOffProgram>();
        foreach (var g in rows.Where(r => r.Hour >= fromUtc && !AppIds.IsSpecial(r.Id)).GroupBy(r => r.Id))
        {
            int hours = g.Select(r => r.Hour).Distinct().Count();
            int days = g.Select(r => r.Hour.Date).Distinct().Count();
            if (hours < MinHours || days < MinDays) continue;
            apps.TryGetValue(g.Key, out var app);
            app ??= new WatchedApp { Id = g.Key, Name = g.Key };
            var parentIds = g.Select(r => r.ParentId).Where(p => p.Length > 0).Distinct().ToList();
            var parents = parentIds
                .Select(p => apps.TryGetValue(p, out var a) ? (a.Name.Length > 0 ? a.Name : a.Image) : "")
                .Where(n => n.Length > 0).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).Take(4).ToList();
            var shortest = g.Where(r => r.Count > 0).Select(r => r.ShortestSeconds).DefaultIfEmpty(0).Min();
            list.Add(new OnAndOffProgram(g.Key, app.Name.Length > 0 ? app.Name : app.Image, app.Path, g.Sum(r => r.Count), g.Sum(r => r.Blinks),
                days, hours, shortest, parents, explain(app, parentIds), app.Signature, g.Max(r => r.Hour).AddHours(1)));
        }
        // Unexplained first, then not Windows' own, then the busiest.
        return list.OrderByDescending(p => p.Unexplained).ThenBy(p => p.Signature == SignatureKind.Windows)
            .ThenByDescending(p => p.Runs + p.Blinks).ToList();
    }
}

/// <summary>Why a program that runs on and off runs: the rules shared by Windows, Linux and Mac (Hidden Activity).</summary>
public static class RunReasons
{
    /// <param name="startedByTask">Program paths (lower case) that scheduled tasks start.</param>
    /// <param name="services">Program paths (lower case) of services.</param>
    /// <param name="startup">Program paths (lower case) of startup entries.</param>
    public static string Explain(WatchedApp app, IReadOnlyList<string> parentIds, IReadOnlyDictionary<string, WatchedApp> apps,
        IReadOnlySet<string> startedByTask, IReadOnlySet<string> services, IReadOnlySet<string> startup)
    {
        var path = app.Path.ToLowerInvariant();
        if (path.Length > 0 && startedByTask.Contains(path)) return "A scheduled task";
        if (path.Length > 0 && services.Contains(path)) return "A service";
        if (path.Length > 0 && startup.Contains(path)) return "A startup entry";
        if (app.Signature == SignatureKind.Windows) return "Part of Windows";
        // Started by a signed program that isn't Windows' own (an updater's helper, a browser's tool): that program explains it.
        foreach (var id in parentIds)
            if (apps.TryGetValue(id, out var parent) && parent.Signature == SignatureKind.Signed)
                return "Started by " + (parent.Name.Length > 0 ? parent.Name : parent.Image);
        return "";
    }
}
