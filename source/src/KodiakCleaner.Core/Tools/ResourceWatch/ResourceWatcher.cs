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
    private readonly ShortRunTracker _runs;
    private readonly OwnUseGuard _guard = new();
    private readonly List<UsageRow> _pendingMinutes = new();
    private DateTime _lastMinuteWrite, _lastProgramsSave;
    private bool _lastSeenDirty;
    private TimeSpan _interval = Interval;
    /// <summary>What the own-use guard allows: <see cref="Interval"/> normally, longer while Kodiak Cleaner itself is busy.</summary>
    private TimeSpan _guardInterval = Interval;
    private readonly List<LiveSubscription> _live = new();

    /// <summary>The quickest a live page may ask for (Task Manager's Every Second).</summary>
    public static readonly TimeSpan FastestInterval = TimeSpan.FromSeconds(1);
    private readonly int _ownPid = Environment.ProcessId;

    /// <summary>Minute rows are written in batches this often (fewer, larger writes; at most this much is lost if the PC loses power).</summary>
    public static readonly TimeSpan MinuteWriteEvery = TimeSpan.FromMinutes(5);
    /// <summary>"Last seen" times alone are saved this often; new programs are saved within a minute.</summary>
    public static readonly TimeSpan LastSeenSaveEvery = TimeSpan.FromMinutes(30);
    /// <summary>Programs not seen for this long (and longer than the history is kept) are forgotten, so programs.json can't grow without end.</summary>
    public const int ForgetProgramsAfterDays = 120;

    /// <param name="checkFile">Reads a program file's signature, description and creation time (Windows only; the app passes it in).</param>
    public ResourceWatcher(ResourceHistory history, Func<string, SignatureInfo> checkFile)
    {
        _history = history;
        _checkFile = checkFile;
        foreach (var a in history.LoadPrograms()) _apps[a.Id] = a;
        _state = history.LoadState() ?? new WatchState();
        _runs = new ShortRunTracker(IdOf, IdOfName, _ownPid);
        history.Wrote = bytes =>
        {
            if (_guard.NoteWritten(bytes, DateTime.UtcNow) is { } line) Util.ActivityLog.Write("Resource Watch", line);
        };
    }

    /// <summary>Kodiak Cleaner's own use and what its guard did, for the page and the report.</summary>
    public OwnUseSummary OwnUse { get { lock (_lock) return _guard.Summary(); } }

    /// <summary>The newest snapshot with rates, or null before the first one.</summary>
    public LiveSnapshot? Last { get; private set; }

    /// <summary>Raised (on the sampler's thread, outside the lock) when Kodiak Cleaner should hand unused memory back to Windows.</summary>
    public event Action? TrimRequested;

    /// <summary>
    /// Windows reported a process start (only while Kodiak Cleaner runs as administrator). One that never shows in a snapshot ran for
    /// under 5 seconds and is counted as a blink in Hidden Activity.
    /// </summary>
    public void NoteProcessStart(string imageName, int pid, int parentPid)
    {
        lock (_lock)
            if (_recording) _runs.AddBlink(imageName, pid, parentPid, DateTime.UtcNow);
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

    /// <summary>
    /// Live numbers for a page (Task Manager, Resource Watch's own Now view). Dispose the result to stop. Set
    /// <see cref="LiveSubscription.Every"/> to sample faster than every 5 seconds while the page is open (Task Manager's Update
    /// Speed, Ted 2026-12-20); the own-use guard still slows everything down when Kodiak Cleaner itself gets busy.
    /// </summary>
    public LiveSubscription Subscribe(Action<LiveSnapshot> onSample, TimeSpan? every = null)
    {
        var sub = new LiveSubscription(this, onSample, every);
        lock (_lock)
        {
            Sampled += onSample;
            _subscribers++;
            _live.Add(sub);
            ApplyIntervalLocked();
            UpdateTimer();
        }
        return sub;
    }

    /// <summary>How often snapshots are taken now.</summary>
    public TimeSpan CurrentInterval { get { lock (_lock) return _interval; } }

    /// <summary>The interval to use: the guard's when it has slowed down, otherwise the quickest a live page asked for (never under 1 s).</summary>
    public static TimeSpan Effective(TimeSpan guard, IEnumerable<TimeSpan?> wanted)
    {
        if (guard > Interval) return guard;
        var quickest = wanted.Where(w => w is not null).Select(w => w!.Value).DefaultIfEmpty(Interval).Min();
        return quickest < FastestInterval ? FastestInterval : quickest < guard ? quickest : guard;
    }

    private void ApplyIntervalLocked()
    {
        var want = Effective(_guardInterval, _live.Select(l => l.Every));
        if (want == _interval) return;
        _interval = want;
        _timer?.Change(_interval, _interval);
    }

    public sealed class LiveSubscription : IDisposable
    {
        private ResourceWatcher? _owner;
        private readonly Action<LiveSnapshot> _onSample;
        private TimeSpan? _every;

        internal LiveSubscription(ResourceWatcher owner, Action<LiveSnapshot> onSample, TimeSpan? every)
        {
            _owner = owner;
            _onSample = onSample;
            _every = every;
        }

        /// <summary>How often this page wants a snapshot; null takes the usual 5 seconds.</summary>
        public TimeSpan? Every
        {
            get => _every;
            set
            {
                if (_owner is not { } o) return;
                lock (o._lock)
                {
                    _every = value;
                    o.ApplyIntervalLocked();
                }
            }
        }

        public void Dispose()
        {
            if (_owner is not { } o) return;
            _owner = null;
            lock (o._lock)
            {
                o.Sampled -= _onSample;
                o._subscribers--;
                o._live.Remove(this);
                o.ApplyIntervalLocked();
                o.UpdateTimer();
            }
        }
    }

    private void UpdateTimer()
    {
        bool needed = _recording || _subscribers > 0;
        if (needed && _timer is null)
        {
            if (_guard.Mode != OwnUseMode.Reduced) _gpu ??= new GpuSampler();
            _timer = new Timer(_ => Tick(), null, TimeSpan.Zero, _interval);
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
            bool trim = false;
            List<WatchedApp>? started = null;
            bool atStart = false;
            List<LimitEvent>? passed = null;
            lock (_lock)
            {
                double dt = _previousUtc == default ? 0 : (snap.Utc - _previousUtc).TotalSeconds;
                live = Live(snap);
                trim = GuardSelf(snap, live, dt);
                if (_recording)
                {
                    _acc ??= new UsageAccumulator(IdOf, Environment.ProcessorCount);
                    var r = _acc.Add(snap);
                    if (r.Minutes.Count > 0)
                    {
                        if (!_guard.MinuteRowsPaused) _pendingMinutes.AddRange(r.Minutes);
                        passed = _tracker.Add(r.Minutes);
                        if (passed.Count > 0) Try(() => _history.AppendFlags(passed));
                    }
                    if (_pendingMinutes.Count > 0 && (snap.Utc - _lastMinuteWrite >= MinuteWriteEvery || r.Hours.Count > 0)) WriteMinutesLocked(snap.Utc);
                    if (r.Hours.Count > 0) Try(() => _history.AppendHours(r.Hours));
                    var runRows = _runs.Add(snap);
                    _runs.SettleBlinks(snap.Utc, ParentIdOf(snap));
                    if (runRows.Count > 0) Try(() => _history.AppendRuns(runRows));
                    foreach (var id in _acc.Running)
                        if (_apps.TryGetValue(id, out var a) && a.LastSeenUtc < snap.Utc.AddMinutes(-1)) { a.LastSeenUtc = snap.Utc; _lastSeenDirty = true; }
                    started = r.Started.Where(id => _apps.ContainsKey(id)).Select(id => _apps[id]).ToList();
                    atStart = r.First;
                    Housekeeping(snap.Utc);
                }
            }
            Last = live;
            if (trim) TrimRequested?.Invoke();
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

    private void WriteMinutesLocked(DateTime now)
    {
        var rows = _pendingMinutes.ToList();
        _pendingMinutes.Clear();
        _lastMinuteWrite = now;
        if (rows.Count > 0) Try(() => _history.AppendMinutes(rows));
    }

    private Func<int, string> ParentIdOf(Snapshot snap)
    {
        Dictionary<int, ProcessSample>? byPid = null;
        return pid =>
        {
            byPid ??= snap.Processes.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());
            return byPid.TryGetValue(pid, out var p) ? IdOf(p) : "";
        };
    }

    /// <summary>Feeds Kodiak Cleaner's own row to the guard and applies what it decides. True when memory should be handed back.</summary>
    private bool GuardSelf(Snapshot snap, LiveSnapshot live, double dt)
    {
        var own = snap.Processes.FirstOrDefault(p => p.Pid == _ownPid);
        if (own is null) return false;
        var cpu = live.Processes.FirstOrDefault(p => p.Pid == _ownPid)?.Cpu ?? 0;
        var d = _guard.Add(snap.Utc, cpu, dt is > 0 and <= 60 ? dt : 0, own.Memory, own.Handles, own.Threads);
        if (d.LogLine is { } line) Util.ActivityLog.Write("Resource Watch", line);
        if (d.StopGpu && _gpu is not null)
        {
            _gpu.Dispose();
            _gpu = null;
        }
        if (d.Interval != _guardInterval)
        {
            _guardInterval = d.Interval;
            ApplyIntervalLocked();
        }
        return d.TrimMemory;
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
            if (_programsDirty || (_lastSeenDirty && now - _lastProgramsSave >= LastSeenSaveEvery)) SaveProgramsLocked(now);
            _lastState = now;
        }
        if (now - _lastPrune >= TimeSpan.FromHours(6))
        {
            _lastPrune = now;
            Try(() => _history.Prune(now, KeepDays));
            if (ForgetOldPrograms(now) > 0) _programsDirty = true;
        }
    }

    private void SaveProgramsLocked(DateTime now)
    {
        Try(() => _history.SavePrograms(_apps.Values));
        _programsDirty = _lastSeenDirty = false;
        _lastProgramsSave = now;
    }

    /// <summary>Forgets programs not seen for <see cref="ForgetProgramsAfterDays"/> days (or the history length, if longer).</summary>
    private int ForgetOldPrograms(DateTime now)
    {
        var cutoff = now.AddDays(-Math.Max(ForgetProgramsAfterDays, KeepDays + 7));
        var old = _apps.Values.Where(a => a.LastSeenUtc < cutoff).Select(a => a.Id).ToList();
        foreach (var id in old) _apps.Remove(id);
        return old.Count;
    }

    /// <summary>The id for a program known only by its file name (a process that ended before any snapshot saw it).</summary>
    private string IdOfName(string imageName)
    {
        var id = AppIds.For("", imageName);
        if (!_apps.ContainsKey(id))
        {
            var now = DateTime.UtcNow;
            var app = new WatchedApp { Id = id, Image = imageName, FirstSeenUtc = now, LastSeenUtc = now };
            Describe(app);
            _apps[id] = app;
            _programsDirty = true;
        }
        return id;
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
        if (!_guard.MinuteRowsPaused) _pendingMinutes.AddRange(minutes);
        WriteMinutesLocked(DateTime.UtcNow);
        var runs = _runs.Flush();
        if (runs.Count > 0) Try(() => _history.AppendRuns(runs));
        Try(() => _history.AppendHours(hours));
        var passed = _tracker.Add(minutes);
        if (passed.Count > 0) Try(() => _history.AppendFlags(passed));
        _state.HeartbeatUtc = DateTime.UtcNow;
        Try(() => _history.SaveState(_state));
        SaveProgramsLocked(DateTime.UtcNow);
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
