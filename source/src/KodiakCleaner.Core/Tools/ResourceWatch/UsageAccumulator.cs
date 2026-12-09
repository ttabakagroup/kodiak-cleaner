namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>
/// Turns snapshots taken every few seconds into one <see cref="UsageRow"/> per program per minute, and those into one per hour.
/// Processes of the same program file (every browser tab, say) are added together. Counters only ever grow, so the use
/// between two snapshots is the difference; a gap of more than a minute (sleep, hibernation) starts the differences over.
/// </summary>
public sealed class UsageAccumulator
{
    /// <summary>Longer than this between snapshots means the PC slept: no use is counted across the gap.</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(60);

    private readonly Func<ProcessSample, string> _idOf;
    private readonly int _cores;
    private Snapshot? _last;
    private readonly Dictionary<(int, long), ProcessSample> _lastByKey = new();
    private readonly Dictionary<(int, long), string> _ids = new();
    private HashSet<string> _running = new();

    private DateTime _minute;
    private readonly Dictionary<string, Bucket> _minuteBuckets = new();
    private DateTime _hour;
    private readonly Dictionary<string, UsageRow> _hourRows = new();

    public UsageAccumulator(Func<ProcessSample, string> idOf, int cores)
    {
        _idOf = idOf;
        _cores = Math.Max(1, cores);
    }

    /// <summary>Program ids running in the newest snapshot.</summary>
    public IReadOnlyCollection<string> Running => _running;

    private sealed class Bucket
    {
        public double CpuSeconds, CpuPeak, GpuSeconds, GpuPeak;
        public long Memory, Reads, Writes, GpuMemory;
        public bool Seen;
    }

    /// <summary>What one snapshot finished: minutes and hours that ended, and programs that started since the last snapshot.</summary>
    public sealed record Result(List<UsageRow> Minutes, List<UsageRow> Hours, List<string> Started, bool First);

    public Result Add(Snapshot s)
    {
        var minutes = new List<UsageRow>();
        var hours = new List<UsageRow>();
        var minute = Trim(s.Utc, TimeSpan.FromMinutes(1));
        if (_last is not null && minute != _minute) CloseMinute(minutes, hours, minute);
        if (_last is null || minute != _minute) _minute = minute;
        if (_hour == default) _hour = Trim(minute, TimeSpan.FromHours(1));

        // Program id per process, worked out once per process.
        var now = new HashSet<string>();
        var perApp = new Dictionary<string, (double cpu, long mem, long reads, long writes, double gpu, long gpuMem)>();
        bool first = _last is null;
        double dt = first ? 0 : (s.Utc - _last!.Utc).TotalSeconds;
        bool counting = !first && dt > 0 && dt <= MaxGap.TotalSeconds;
        long sinceFileTime = first ? 0 : _last!.Utc.ToFileTimeUtc();
        var keys = new HashSet<(int, long)>();

        foreach (var p in s.Processes)
        {
            keys.Add(p.Key);
            if (!_ids.TryGetValue(p.Key, out var id)) _ids[p.Key] = id = _idOf(p);
            now.Add(id);
            double cpu = 0;
            long reads = 0, writes = 0;
            if (counting)
            {
                if (_lastByKey.TryGetValue(p.Key, out var before))
                {
                    cpu = Math.Max(0, p.CpuTime - before.CpuTime) / 1e7 / (dt * _cores) * 100;
                    reads = Math.Max(0, p.ReadBytes - before.ReadBytes);
                    writes = Math.Max(0, p.WriteBytes - before.WriteBytes);
                }
                else if (p.CreateTime >= sinceFileTime)
                {
                    // Started since the last snapshot: everything it did so far happened in this interval.
                    cpu = Math.Max(0, p.CpuTime) / 1e7 / (dt * _cores) * 100;
                    reads = Math.Max(0, p.ReadBytes);
                    writes = Math.Max(0, p.WriteBytes);
                }
            }
            double gpu = s.Gpu.TryGetValue(p.Pid, out var g) ? g : 0;
            long gpuMem = s.GpuMemory.TryGetValue(p.Pid, out var gm) ? gm : 0;
            perApp.TryGetValue(id, out var a);
            perApp[id] = (a.cpu + cpu, a.mem + Math.Max(0, p.Memory), a.reads + reads, a.writes + writes, Math.Min(100, a.gpu + gpu), a.gpuMem + gpuMem);
        }

        var all = (cpu: 0.0, mem: 0L, reads: 0L, writes: 0L, gpu: 0.0, gpuMem: 0L);
        foreach (var (id, a) in perApp)
        {
            Fold(id, a.cpu, a.mem, a.reads, a.writes, a.gpu, a.gpuMem, dt, counting);
            all = (all.cpu + a.cpu, all.mem + a.mem, all.reads + a.reads, all.writes + a.writes, Math.Max(all.gpu, a.gpu), all.gpuMem + a.gpuMem);
        }
        Fold(AppIds.All, Math.Min(100, all.cpu), all.mem, all.reads, all.writes, all.gpu, all.gpuMem, dt, counting);
        if (s.CpuBusy is { } busy && s.CpuDriver is { } driver && counting && _last!.CpuBusy is { } lb && _last.CpuDriver is { } ld)
        {
            // Hidden Activity: busy time no listed process was charged for (all.cpu is the sum before the 100% cap).
            long processes = (long)(all.cpu / 100 * dt * _cores * 1e7);
            Fold(AppIds.Unseen, UnseenUse.Percent(busy - lb, driver - ld, processes, dt, _cores), 0, 0, 0, 0, 0, dt, counting);
        }
        if (s.DiskWrites is { } dw && s.DiskReads is { } dr)
        {
            long r = 0, w = 0;
            if (counting && _last!.DiskWrites is { } lw && _last.DiskReads is { } lr)
            {
                r = Math.Max(0, dr - lr);
                w = Math.Max(0, dw - lw);
            }
            Fold(AppIds.Drives, 0, 0, r, w, 0, 0, dt, counting);
        }

        var started = first ? new List<string>() : now.Where(id => !_running.Contains(id)).ToList();
        _running = now;
        _lastByKey.Clear();
        foreach (var p in s.Processes) _lastByKey[p.Key] = p;
        foreach (var k in _ids.Keys.Where(k => !keys.Contains(k)).ToList()) _ids.Remove(k);
        _last = s;
        return new Result(minutes, hours, first ? now.ToList() : started, first);
    }

    private void Fold(string id, double cpu, long mem, long reads, long writes, double gpu, long gpuMem, double dt, bool counting)
    {
        if (!_minuteBuckets.TryGetValue(id, out var b)) _minuteBuckets[id] = b = new Bucket();
        b.Seen = true;
        b.Memory = Math.Max(b.Memory, mem);
        b.GpuMemory = Math.Max(b.GpuMemory, gpuMem);
        if (!counting) return;
        b.CpuSeconds += cpu * dt;
        b.CpuPeak = Math.Max(b.CpuPeak, cpu);
        b.GpuSeconds += gpu * dt;
        b.GpuPeak = Math.Max(b.GpuPeak, gpu);
        b.Reads += reads;
        b.Writes += writes;
    }

    private void CloseMinute(List<UsageRow> minutes, List<UsageRow> hours, DateTime next)
    {
        foreach (var (id, b) in _minuteBuckets)
        {
            if (!b.Seen) continue;
            var row = new UsageRow(_minute, id, b.CpuSeconds / 60, b.CpuPeak, b.Memory, b.Reads, b.Writes, b.GpuSeconds / 60, b.GpuPeak, b.GpuMemory, 1);
            minutes.Add(row);
            var asHour = row with { Start = _hour, Cpu = row.Cpu / 60, Gpu = row.Gpu / 60 };
            _hourRows[id] = _hourRows.TryGetValue(id, out var h) ? h.Add(asHour) : asHour;
        }
        _minuteBuckets.Clear();
        var nextHour = Trim(next, TimeSpan.FromHours(1));
        if (nextHour != _hour)
        {
            hours.AddRange(_hourRows.Values);
            _hourRows.Clear();
            _hour = nextHour;
        }
    }

    /// <summary>Ends the current minute and hour early (Resource Watch is stopping) and returns what they hold so far.</summary>
    public (List<UsageRow> Minutes, List<UsageRow> Hours) Flush()
    {
        var minutes = new List<UsageRow>();
        var hours = new List<UsageRow>();
        if (_last is null) return (minutes, hours);
        CloseMinute(minutes, hours, _minute.AddMinutes(1));
        hours.AddRange(_hourRows.Values);
        _hourRows.Clear();
        return (minutes, hours);
    }

    public static DateTime Trim(DateTime utc, TimeSpan unit) => new(utc.Ticks - utc.Ticks % unit.Ticks, DateTimeKind.Utc);
}
