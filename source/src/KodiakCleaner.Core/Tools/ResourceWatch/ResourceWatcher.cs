namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>One process right now, with its use since the previous snapshot (rates per second).</summary>
public sealed record LiveProcess(int Pid, long CreateTime, string ImageName, string Path, string AppId, double Cpu, long Memory,
    double ReadsPerSecond, double WritesPerSecond, double Gpu, long GpuMemory,
    int ParentPid = 0, int Threads = 0, int Handles = 0, int SessionId = 0, long WorkingSet = 0)
{
    public (int, long) Key => (Pid, CreateTime);
}

/// <summary>What every subscriber gets after each snapshot.</summary>
public sealed record LiveSnapshot(DateTime Utc, IReadOnlyList<LiveProcess> Processes, bool GpuAvailable);

/// <summary>
/// The one sampler in Kodiak Cleaner (Ted, 2026-11-27). Takes a snapshot every 5 seconds on its own thread while anyone needs one:
/// Resource Watch recording (only while Kodiak Cleaner runs, Ted's choice), or a page showing live numbers (<see cref="Subscribe"/>).
/// When recording it turns snapshots into minute and hour rows, writes down limits gone over, keeps programs.json current and
/// raises <see cref="ProgramsStarted"/> for alerts. Nothing it reads leaves the PC.
/// </summary>
public sealed class ResourceWatcher : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly ResourceHistory _history;
    private readonly Func<string, SignatureInfo> _checkFile;
    private readonly ProcessSampler _sampler = new();
    private GpuSampler? _gpu;
    private readonly DriveCounters _drives = new();
    private readonly LimitTracker _tracker = new();
    private UsageAccumulator? _acc;
    private readonly Dictionary<string, WatchedApp> _apps = new();
    private readonly object _lock = new();
    private Timer? _timer;
    private int _subscribers;
    private bool _recording;
    private bool _programsDirty;
    private DateTime _lastPrune, _lastState;
    private WatchState _state = new();
    private Dictionary<(int, long), ProcessSample> _previous = new();
    private DateTime _previousUtc;
    private int _busy;

    /// <param name="checkFile">Reads a program file's signature, description and creation time (Windows only; the app passes it in).</param>
    public ResourceWatcher(ResourceHistory history, Func<string, SignatureInfo> checkFile)
    {
        _history = history;
        _checkFile = checkFile;
        foreach (var a in history.LoadPrograms()) _apps[a.Id] = a;
        _state = history.LoadState() ?? new WatchState();
    }

    public ResourceHistory History => _history;

    /// <summary>After each snapshot, on the sampler's thread.</summary>
    public event Action<LiveSnapshot>? Sampled;

    /// <summary>Programs that started since the last snapshot (or were running when recording began: <c>atStart</c> true).</summary>
    public event Action<IReadOnlyList<WatchedApp>, bool>? ProgramsStarted;

    /// <summary>Limits gone over, as written down.</summary>
    public event Action<IReadOnlyList<LimitEvent>>? LimitsPassed;

    public ResourceLimits Limits
    {
        get => _tracker.Limits;
        set { lock (_lock) _tracker.Limits = value.Clamped(); }
    }

    public int KeepDays { get; set; } = 30;
    public bool IsRecording => _recording;

    /// <summary>Starts or stops recording history (the Watch Resource Use switch).</summary>
    public void SetRecording(bool on)
    {
        lock (_lock)
        {
            if (on == _recording) return;
            if (!on) FlushLocked();
            _recording = on;
            _acc = null;
            if (on)
            {
                var now = DateTime.UtcNow;
                if (_state.FirstStartedUtc == default) _state.FirstStartedUtc = now;
                _state.StartedUtc = now;
                _state.Cores = Environment.ProcessorCount;
            }
            UpdateTimer();
        }
    }

    /// <summary>Live numbers for a page (Task Manager, Resource Watch's own Now view). Dispose the result to stop.</summary>
    public IDisposable Subscribe(Action<LiveSnapshot> onSample)
    {
        lock (_lock)
        {
            Sampled += onSample;
            _subscribers++;
            UpdateTimer();
        }
        return new Unsubscriber(() =>
        {
            lock (_lock)
            {
                Sampled -= onSample;
                _subscribers--;
                UpdateTimer();
            }
        });
    }

    private sealed class Unsubscriber(Action a) : IDisposable
    {
        private Action? _a = a;
        public void Dispose() { _a?.Invoke(); _a = null; }
    }

    private void UpdateTimer()
    {
        bool needed = _recording || _subscribers > 0;
        if (needed && _timer is null)
        {
            _gpu ??= new GpuSampler();
            _timer = new Timer(_ => Tick(), null, TimeSpan.Zero, Interval);
        }
        else if (!needed && _timer is not null)
        {
            _timer.Dispose();
            _timer = null;
            _previous = new();
        }
    }

    /// <summary>Known programs, by id.</summary>
    public IReadOnlyDictionary<string, WatchedApp> Programs
    {
        get { lock (_lock) return new Dictionary<string, WatchedApp>(_apps); }
    }

    private void Tick()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return; // the last one is still going
        try
        {
            Snapshot snap;
            try { snap = _sampler.Take(_gpu, _drives); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException)
            {
                Util.ActivityLog.Write("Resource Watch", "Couldn't read the running programs: " + e.Message);
                return;
            }
            LiveSnapshot live;
            List<WatchedApp>? started = null;
            bool atStart = false;
            List<LimitEvent>? passed = null;
            lock (_lock)
            {
                live = Live(snap);
                if (_recording)
                {
                    _acc ??= new UsageAccumulator(IdOf, Environment.ProcessorCount);
                    var r = _acc.Add(snap);
                    if (r.Minutes.Count > 0)
                    {
                        Try(() => _history.AppendMinutes(r.Minutes));
                        passed = _tracker.Add(r.Minutes);
                        if (passed.Count > 0) Try(() => _history.AppendFlags(passed));
                    }
                    if (r.Hours.Count > 0) Try(() => _history.AppendHours(r.Hours));
                    foreach (var id in _acc.Running)
                        if (_apps.TryGetValue(id, out var a) && a.LastSeenUtc < snap.Utc.AddMinutes(-1)) { a.LastSeenUtc = snap.Utc; _programsDirty = true; }
                    started = r.Started.Where(id => _apps.ContainsKey(id)).Select(id => _apps[id]).ToList();
                    atStart = r.First;
                    Housekeeping(snap.Utc);
                }
            }
            Sampled?.Invoke(live);
            if (passed is { Count: > 0 }) LimitsPassed?.Invoke(passed);
            if (started is { Count: > 0 }) ProgramsStarted?.Invoke(started, atStart);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Util.ActivityLog.Write("Resource Watch", "A reading failed: " + e.Message);
        }
        finally { Volatile.Write(ref _busy, 0); }
    }

    private LiveSnapshot Live(Snapshot snap)
    {
        double dt = _previousUtc == default ? 0 : (snap.Utc - _previousUtc).TotalSeconds;
        bool rates = dt > 0 && dt <= UsageAccumulator.MaxGap.TotalSeconds;
        int cores = Math.Max(1, Environment.ProcessorCount);
        var list = new List<LiveProcess>(snap.Processes.Count);
        foreach (var p in snap.Processes)
        {
            double cpu = 0, r = 0, w = 0;
            if (rates && _previous.TryGetValue(p.Key, out var b))
            {
                cpu = Math.Max(0, p.CpuTime - b.CpuTime) / 1e7 / (dt * cores) * 100;
                r = Math.Max(0, p.ReadBytes - b.ReadBytes) / dt;
                w = Math.Max(0, p.WriteBytes - b.WriteBytes) / dt;
            }
            list.Add(new LiveProcess(p.Pid, p.CreateTime, p.ImageName, _sampler.PathOf(p), IdOf(p), cpu, p.Memory, r, w,
                snap.Gpu.GetValueOrDefault(p.Pid), snap.GpuMemory.GetValueOrDefault(p.Pid), p.ParentPid, p.Threads, p.Handles, p.SessionId, p.WorkingSet));
        }
        _previous = snap.Processes.ToDictionary(p => p.Key);
        _previousUtc = snap.Utc;
        _state.GpuAvailable = _gpu?.Available == true;
        _state.DrivesAvailable = _drives.Available;
        return new LiveSnapshot(snap.Utc, list, _state.GpuAvailable);
    }

    /// <summary>The program id for a process; a program seen for the first time is added to programs.json (signature checked once).</summary>
    private string IdOf(ProcessSample p)
    {
        var path = _sampler.PathOf(p);
        var id = AppIds.For(path, p.ImageName);
        var now = DateTime.UtcNow;
        if (!_apps.TryGetValue(id, out var app))
        {
            _apps[id] = app = new WatchedApp { Id = id, Path = path, Image = p.ImageName, FirstSeenUtc = now, LastSeenUtc = now };
            Describe(app);
            _programsDirty = true;
        }
        else if (path.Length > 0 && app.Signature == SignatureKind.Unknown && now - app.LastSeenUtc > TimeSpan.FromMinutes(1))
        {
            Describe(app); // try again: the file may have been locked or mid-update
            _programsDirty = true;
        }
        return id;
    }

    private void Describe(WatchedApp app)
    {
        app.Name = app.Image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? app.Image[..^4] : app.Image;
        if (app.Path.Length == 0)
        {
            // System, Registry, Memory Compression, Secure System: Windows' own.
            if (app.Image is "System" or "Registry" or "Memory Compression" or "Secure System" or "smss.exe" or "csrss.exe" or "wininit.exe" or "services.exe")
                app.Signature = SignatureKind.Windows;
            return;
        }
        try
        {
            var info = _checkFile(app.Path);
            if (info.Description.Length > 0) app.Name = info.Description;
            app.Publisher = info.Publisher;
            app.Signature = info.Signature;
            app.FileCreatedUtc = info.CreatedUtc;
            app.FileSize = info.Size;
            app.FileWrittenUtc = info.WrittenUtc;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private void Housekeeping(DateTime now)
    {
        if (now - _lastState >= TimeSpan.FromMinutes(1))
        {
            _state.HeartbeatUtc = now;
            Try(() => _history.SaveState(_state));
            if (_programsDirty) Try(() => _history.SavePrograms(_apps.Values));
            _programsDirty = false;
            _lastState = now;
        }
        if (now - _lastPrune >= TimeSpan.FromHours(6))
        {
            _lastPrune = now;
            Try(() => _history.Prune(now, KeepDays));
        }
    }

    /// <summary>Marks a program alerted (saved with programs.json).</summary>
    public void MarkAlerted(string id, DateTime utc)
    {
        lock (_lock)
            if (_apps.TryGetValue(id, out var a)) { a.LastAlertUtc = utc; _programsDirty = true; }
    }

    private void FlushLocked()
    {
        if (_acc is null || !_recording) return;
        var (minutes, hours) = _acc.Flush();
        Try(() => _history.AppendMinutes(minutes));
        Try(() => _history.AppendHours(hours));
        var passed = _tracker.Add(minutes);
        if (passed.Count > 0) Try(() => _history.AppendFlags(passed));
        _state.HeartbeatUtc = DateTime.UtcNow;
        Try(() => _history.SaveState(_state));
        Try(() => _history.SavePrograms(_apps.Values));
        _acc = null;
    }

    private static void Try(Action a)
    {
        try { a(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Util.ActivityLog.Write("Resource Watch", "Couldn't save the history: " + e.Message);
        }
    }

    /// <summary>Saves what the current minute and hour hold so far (Kodiak Cleaner is closing) and stops.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _timer?.Dispose();
            _timer = null;
            FlushLocked();
            _gpu?.Dispose();
        }
    }
}

/// <summary>What a program file says about itself.</summary>
public sealed record SignatureInfo(SignatureKind Signature, string Publisher, string Description, DateTime? CreatedUtc, long Size, DateTime WrittenUtc);
