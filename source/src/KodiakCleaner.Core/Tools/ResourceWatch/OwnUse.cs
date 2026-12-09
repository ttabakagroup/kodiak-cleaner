namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>How Resource Watch is running, given its own use.</summary>
public enum OwnUseMode
{
    /// <summary>A snapshot every 5 seconds, everything on.</summary>
    Normal,
    /// <summary>Kodiak Cleaner used more processor time than its budget: a snapshot every 15 seconds until it settles.</summary>
    Slowed,
    /// <summary>Memory stayed over the hard ceiling: a snapshot every 30 seconds and no graphics counters, until Kodiak Cleaner restarts.</summary>
    Reduced,
}

/// <summary>Kodiak Cleaner's own use, for the page and the report.</summary>
/// <param name="CpuPercent">Average share of every core over the last 10 minutes.</param>
/// <param name="WrittenToday">Bytes Resource Watch wrote to its history today (UTC day).</param>
/// <param name="Events">What the guard did and why, newest last (at most <see cref="OwnUseGuard.MaxEvents"/>).</param>
public sealed record OwnUseSummary(double CpuPercent, long Memory, long PeakMemory, int Handles, int Threads, long WrittenToday,
    OwnUseMode Mode, bool MinuteRowsPaused, bool MemoryGrowing, IReadOnlyList<string> Events)
{
    public static OwnUseSummary None { get; } = new(0, 0, 0, 0, 0, 0, OwnUseMode.Normal, false, false, Array.Empty<string>());

    public string ModeText => Mode switch
    {
        OwnUseMode.Slowed => "Slowed down: a snapshot every 15 seconds while Kodiak Cleaner itself is busy",
        OwnUseMode.Reduced => "Reduced: a snapshot every 30 seconds and no graphics counters, because its memory stayed high",
        _ => "Normal: a snapshot every 5 seconds",
    };
}

/// <summary>What the watcher should do after a snapshot.</summary>
public sealed record OwnUseDecision(TimeSpan Interval, bool TrimMemory, bool StopGpu, string? LogLine);

/// <summary>
/// Kodiak Cleaner keeps an eye on itself (Ted, 2026-12-09: "monitor Kodiak Cleaner's own system-resource consumption ... prevent memory
/// leaks ... avoid extensive writing"). Fed Kodiak Cleaner's own row from each snapshot, it holds Resource Watch to a budget:
/// over <see cref="CpuBudget"/>% of the processor for 10 minutes slows snapshots to every 15 s until it's back under half for 30 min;
/// memory over <see cref="MemoryBudget"/> asks for a trim (at most once an hour); memory that keeps climbing for 6 hours is reported as a
/// possible leak and trimmed; memory still over <see cref="MemoryCeiling"/> after a trim reduces Resource Watch until the next start;
/// history writes over <see cref="DailyWriteBudget"/> in a day pause the minute-by-minute rows (hourly rows go on) until the next day.
/// Each step writes one activity-log line. Holds a fixed amount of memory itself.
/// </summary>
public sealed class OwnUseGuard
{
    public const double CpuBudget = 2;
    public const long MemoryBudget = 500L * 1024 * 1024;
    public const long MemoryCeiling = 900L * 1024 * 1024;
    public const long DailyWriteBudget = 64L * 1024 * 1024;
    public const int HandleBudget = 10_000;
    public const int MaxEvents = 20;
    /// <summary>Starting up (loading pages, reading history) is not steady use, so the processor budget starts counting after this.</summary>
    public static readonly TimeSpan StartGrace = TimeSpan.FromMinutes(3);

    public static readonly TimeSpan NormalInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan SlowInterval = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan ReducedInterval = TimeSpan.FromSeconds(30);

    private readonly Queue<(DateTime Utc, double Cpu, double Seconds)> _cpu = new();
    private DateTime _firstAdd;
    private readonly Queue<(DateTime Utc, long Memory)> _memory = new(); // one sample per 10 minutes, 6 hours
    private readonly List<string> _events = new();
    private DateTime _lastMemorySample, _lastTrim, _overCpuSince, _underCpuSince, _writeDay, _lastHandleNote, _lastLeakNote;
    private long _written, _peak, _lastMemory;
    private int _handles, _threads;
    private bool _trimmedForCeiling;

    public OwnUseMode Mode { get; private set; } = OwnUseMode.Normal;
    public bool MinuteRowsPaused { get; private set; }
    public bool MemoryGrowing { get; private set; }

    /// <summary>Takes Kodiak Cleaner's own row from a snapshot (its share of every core since the last one, private memory, handles, threads).</summary>
    public OwnUseDecision Add(DateTime utc, double cpuPercent, double seconds, long memory, int handles, int threads)
    {
        string? log = null;
        bool trim = false, stopGpu = false;
        _lastMemory = memory;
        _peak = Math.Max(_peak, memory);
        _handles = handles;
        _threads = threads;

        // Processor: the last 10 minutes, weighted by time.
        if (_firstAdd == default) _firstAdd = utc;
        if (seconds > 0 && utc - _firstAdd >= StartGrace) _cpu.Enqueue((utc, cpuPercent, seconds));
        while (_cpu.Count > 0 && utc - _cpu.Peek().Utc > TimeSpan.FromMinutes(10)) _cpu.Dequeue();
        double avg = AverageCpu();
        bool fullWindow = _cpu.Count > 0 && utc - _cpu.Peek().Utc >= TimeSpan.FromMinutes(9);
        if (Mode == OwnUseMode.Normal && fullWindow && avg > CpuBudget)
        {
            Mode = OwnUseMode.Slowed;
            _underCpuSince = default;
            log = Note(utc, $"Kodiak Cleaner used {avg:0.0}% of the processor for 10 minutes (budget {CpuBudget}%): snapshots every 15 seconds");
        }
        else if (Mode == OwnUseMode.Slowed)
        {
            if (avg <= CpuBudget / 2) { if (_underCpuSince == default) _underCpuSince = utc; }
            else _underCpuSince = default;
            if (_underCpuSince != default && utc - _underCpuSince >= TimeSpan.FromMinutes(30))
            {
                Mode = OwnUseMode.Normal;
                log = Note(utc, "Kodiak Cleaner's own processor use settled: snapshots every 5 seconds again");
            }
        }

        // Memory: trim when over budget (once an hour), reduce when still over the ceiling after a trim.
        if (memory > MemoryBudget && utc - _lastTrim >= TimeSpan.FromHours(1))
        {
            trim = true;
            _lastTrim = utc;
            log ??= Note(utc, $"Kodiak Cleaner held {Mb(memory)} of memory (budget {Mb(MemoryBudget)}): handing unused memory back");
            _trimmedForCeiling = memory > MemoryCeiling;
        }
        else if (memory > MemoryCeiling && _trimmedForCeiling && Mode != OwnUseMode.Reduced && utc - _lastTrim >= TimeSpan.FromMinutes(5))
        {
            Mode = OwnUseMode.Reduced;
            stopGpu = true;
            log ??= Note(utc, $"Kodiak Cleaner still held {Mb(memory)} after handing memory back: Resource Watch reduced until Kodiak Cleaner restarts");
        }

        // Leak watch: a sample every 10 minutes; climbing in nearly every step for 6 hours (and by 100 MB or more) is worth a note.
        if (utc - _lastMemorySample >= TimeSpan.FromMinutes(10))
        {
            _lastMemorySample = utc;
            _memory.Enqueue((utc, memory));
            while (_memory.Count > 37) _memory.Dequeue();
            MemoryGrowing = IsGrowing(_memory.Select(m => m.Memory).ToList());
            if (MemoryGrowing && utc - _lastLeakNote >= TimeSpan.FromHours(6))
            {
                _lastLeakNote = utc;
                trim = true;
                _lastTrim = utc;
                log ??= Note(utc, $"Kodiak Cleaner's memory kept growing for 6 hours (now {Mb(memory)}): handing unused memory back and noting it in the report");
            }
        }

        if (handles > HandleBudget && utc - _lastHandleNote >= TimeSpan.FromHours(6))
        {
            _lastHandleNote = utc;
            log ??= Note(utc, $"Kodiak Cleaner has {handles:N0} handles open (budget {HandleBudget:N0}); noted in the report");
        }

        var interval = Mode switch { OwnUseMode.Slowed => SlowInterval, OwnUseMode.Reduced => ReducedInterval, _ => NormalInterval };
        return new OwnUseDecision(interval, trim, stopGpu, log);
    }

    /// <summary>Counts bytes written to the history; returns a log line when the day's budget is first passed.</summary>
    public string? NoteWritten(long bytes, DateTime utc)
    {
        if (utc.Date != _writeDay) { _writeDay = utc.Date; _written = 0; MinuteRowsPaused = false; }
        _written += bytes;
        if (!MinuteRowsPaused && _written > DailyWriteBudget)
        {
            MinuteRowsPaused = true;
            return Note(utc, $"Resource Watch wrote {Mb(_written)} today (budget {Mb(DailyWriteBudget)}): minute-by-minute rows paused until tomorrow, hourly rows go on");
        }
        return null;
    }

    /// <summary>True when the series rises in at least 90% of its steps and by 100 MB or more overall (36 steps = 6 hours).</summary>
    public static bool IsGrowing(IReadOnlyList<long> samples)
    {
        if (samples.Count < 37) return false;
        int ups = 0;
        for (int i = 1; i < samples.Count; i++) if (samples[i] > samples[i - 1]) ups++;
        return ups >= (samples.Count - 1) * 9 / 10 && samples[^1] - samples[0] >= 100L * 1024 * 1024;
    }

    private double AverageCpu()
    {
        double secs = _cpu.Sum(c => c.Seconds);
        return secs <= 0 ? 0 : _cpu.Sum(c => c.Cpu * c.Seconds) / secs;
    }

    private string Note(DateTime utc, string text)
    {
        _events.Add($"{utc.ToLocalTime():MMM d, h:mm tt}: {text}");
        if (_events.Count > MaxEvents) _events.RemoveAt(0);
        return text;
    }

    public OwnUseSummary Summary() => new(AverageCpu(), _lastMemory, _peak, _handles, _threads, _written, Mode, MinuteRowsPaused, MemoryGrowing, _events.ToList());

    private static string Mb(long bytes) => $"{bytes / 1048576.0:0} MB";
}
