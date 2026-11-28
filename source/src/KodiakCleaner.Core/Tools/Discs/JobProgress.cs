namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>
/// One percentage for a whole USB Writer job (Ted, 2026-11-28: "display the full status, how long it takes and the percentage completed,
/// rather than breaking it into sections"). The job is a list of steps, each weighed by about how long it takes (in bytes the drive
/// writes, roughly); a step's own progress moves the overall bar only through its share, a step without a percentage holds the bar
/// where the step began, and the bar never goes back. The words say which step it is: "Step 3 of 6 · Copying files… 1.2 GB of 6.9 GB".
/// </summary>
public sealed class JobProgress : IProgress<UsbProgress>
{
    private readonly IProgress<UsbProgress>? _outer;
    private readonly List<(string Key, double Weight)> _steps = [];
    private int _at = -1;
    private double _last;
    // How long each step took, for USB Writer History (Ted, 2026-11-28).
    private readonly List<JobStep> _timed = [];
    private string? _curKey;
    private DateTime _curStart;

    private readonly Dictionary<string, double> _raw = [];

    public JobProgress(IProgress<UsbProgress>? outer) => _outer = outer;

    /// <summary>
    /// Seconds per unit of weight for each step, learned from this PC's USB Writer History (<see cref="JobHistory.Rates"/>). Steps are
    /// weighed in expected seconds, so the percentage moves with time and the time left is right (Ted, 2026-11-28: "the time-remaining
    /// counter doesn't seem accurate"). A step with no history yet goes by <see cref="DefaultBytesPerSecond"/>.
    /// </summary>
    public IReadOnlyDictionary<string, double>? Rates { get; init; }

    /// <summary>A USB 3 drive's usual speed when there's nothing better to go on.</summary>
    public const double DefaultBytesPerSecond = 25e6;

    private double Expected(string key, double weight) =>
        Rates is not null && Rates.TryGetValue(key, out var rate) && rate > 0 ? weight * rate : weight / DefaultBytesPerSecond;

    /// <summary>The job's progress when <paramref name="p"/> is one; otherwise a new one around it (so the writer works on its own too).</summary>
    public static JobProgress For(IProgress<UsbProgress>? p) => p as JobProgress ?? new JobProgress(p);

    /// <summary>Adds a step at the end; a weight of 0 or less leaves it out (a step that won't happen).</summary>
    public JobProgress Add(string key, double weight)
    {
        if (weight <= 0) return this;
        _raw[key] = weight;
        _steps.Add((key, Expected(key, weight)));
        return this;
    }

    /// <summary>
    /// Replaces the steps still to come with a closer plan (the writer knows the files once the image is open). Steps already started
    /// stay; the bar never goes back, so a plan that came out bigger than the guess just holds the bar a little longer.
    /// </summary>
    public void Plan(IEnumerable<(string Key, double Weight)> steps)
    {
        lock (_gate) PlanLocked(steps);
    }

    private void PlanLocked(IEnumerable<(string Key, double Weight)> steps)
    {
        int keep = _at + 1;
        // A placeholder still current (its step began but nothing came of it yet) is replaced too, not kept as a step of its own.
        if (_at >= 0 && _steps[_at].Key == Placeholder) keep = _at;
        _steps.RemoveRange(keep, _steps.Count - keep);
        foreach (var (k, w) in steps) Add(k, w);
        _at = keep - 1;
    }

    /// <summary>The key of a step that stands in for the writer's own steps until it plans them.</summary>
    public const string Placeholder = "work";

    /// <summary>Moves on to a step (a key not in the plan, or one already passed, changes nothing).</summary>
    public void Begin(string key)
    {
        lock (_gate)
        {
            int i = _steps.FindIndex(Math.Max(0, _at), s => s.Key == key);
            if (i > _at || (i >= 0 && _curKey is null)) { Close(); _curKey = key; _curStart = DateTime.UtcNow; _waitingText = null; }
            if (i > _at) _at = i;
        }
    }

    private void Close()
    {
        if (_curKey is not { } key) return;
        double weight = _raw.GetValueOrDefault(key);
        double bytes = key is "copy" or "start" or "write" ? weight : key == "verify" ? weight / ReadBack : 0;
        _timed.Add(new JobStep { Key = key, Name = JobHistory.StepName(key), Seconds = (DateTime.UtcNow - _curStart).TotalSeconds, Bytes = bytes, Weight = weight });
        _curKey = null;
    }

    /// <summary>Ends the step under way and returns how long each step took, in order.</summary>
    public List<JobStep> Finish()
    {
        lock (_gate) { _finished = true; _ticker?.Dispose(); _ticker = null; }
        Close();
        return [.. _timed];
    }

    public int Count => _steps.Count;
    /// <summary>1-based number of the step under way, 0 before the first.</summary>
    public int Current => _at + 1;
    /// <summary>The whole job's share done, 0 to 1.</summary>
    public double Fraction => _last;

    /// <summary>The overall share for <paramref name="local"/> (0 to 1, or null) of the current step.</summary>
    public double Overall(double? local)
    {
        if (_steps.Count == 0) return _last;
        int at = Math.Max(0, _at);
        double total = 0, before = 0;
        for (int i = 0; i < _steps.Count; i++)
        {
            if (i < at) before += _steps[i].Weight;
            total += _steps[i].Weight;
        }
        double f = (before + _steps[at].Weight * Math.Clamp(local ?? 0, 0, 1)) / total;
        return _last = Math.Clamp(Math.Max(_last, f), 0, 1);
    }

    private readonly object _gate = new();
    private Timer? _ticker;
    private string? _waitingText;
    private bool _finished;

    public void Report(UsbProgress value)
    {
        lock (_gate) ReportLocked(value);
    }

    /// <summary>While a step without a percentage runs, its expected time moves the bar once a second.</summary>
    private void Tick(object? _)
    {
        lock (_gate)
        {
            if (!_finished && _waitingText is { } text) ReportLocked(new UsbProgress(text, null));
        }
    }

    private void ReportLocked(UsbProgress value)
    {
        if (_finished) return;
        if (_steps.Count == 0) { _outer?.Report(value); return; }
        _waitingText = value.Fraction is null ? value.Step : null;
        if (_waitingText is not null && _outer is not null) _ticker ??= new Timer(Tick, null, 1000, 1000);
        if (_at < 0) _at = 0;
        double? local = value.Fraction;
        // A step that can't say how far it is (formatting, DISM splitting) moves on by its expected time, up to 90%, so the bar and
        // the time left don't stand still.
        if (local is null && _curKey == _steps[_at].Key && _steps[_at].Weight >= 2)
            local = Math.Min(0.9, (DateTime.UtcNow - _curStart).TotalSeconds / _steps[_at].Weight);
        var f = Overall(local);
        var text = _steps.Count > 1 ? $"Step {_at + 1} of {_steps.Count} · {value.Step}" : value.Step;
        _outer?.Report(new UsbProgress(text, f));
    }

    // Rough weights, in bytes the drive writes (a USB drive writes about 30 to 100 MB a second; reading back is quicker).
    /// <summary>diskpart's clean and a quick format.</summary>
    public const double QuickSetup = 512d * 1024 * 1024;
    /// <summary>A small step: writing a few files, hiding a partition.</summary>
    public const double Tiny = 16d * 1024 * 1024;
    /// <summary>Reading back: about twice as quick as writing.</summary>
    public const double ReadBack = 0.5;
    /// <summary>Converting install.esd with DISM: copy out, decompress and recompress, write the bigger WIM.</summary>
    public const double ConvertEsd = 2.5; // Ted's run: 6.3 GB took 26 min against 1 GB of copying in 2 min (and that was writing to the stick)
    /// <summary>The same with DISM's fast compression (opt-in): about half the work.</summary>
    public const double ConvertEsdFast = 1.5;
}

/// <summary>
/// Hands each value on at once, on the thread that reported it. Steps of one job use this rather than <see cref="Progress{T}"/>, whose
/// values arrive later on another thread and could land after the next step has begun.
/// </summary>
public sealed class DirectProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
