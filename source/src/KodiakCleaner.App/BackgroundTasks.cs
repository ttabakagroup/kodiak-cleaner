using System.IO;
using System.Collections.ObjectModel;
using System.Windows;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// One piece of work a page is doing (a scan, a clean, a wipe). The corner pop-up shows it while another page is open,
/// and closing Kodiak Cleaner asks first while it runs (Ted, 2026-10-23).
/// </summary>
public sealed class RunningTask : ObservableObject, IDisposable
{
    /// <summary>Started by Ready Tools reading ahead: never shown or timed.</summary>
    internal bool Quiet { get; set; }

    internal RunningTask(object owner, string title)
    {
        Owner = owner;
        _title = title;
        _clock = new ProgressClock(Started);
        _firstKey = TaskGuide.For(title).Key;
        _keys.Add(_firstKey);
        _step = TaskGuide.For(title);
        _stepStarted = Started;
        _stepBefore = StepTimesStore.For(_step.Key, _step.Scope);
        _taskBefore = StepTimesStore.For(_firstKey);
    }

    // ---------- What it's doing now, how long that usually takes, and this PC's own times (Ted, 2026-12-09) ----------

    private TaskStep _step;
    private bool _stepIsDefault = true;
    private DateTime _stepStarted;
    private StepTimes.Summary? _stepBefore, _taskBefore;
    private readonly string _firstKey;
    private readonly List<string> _keys = new();
    private readonly HashSet<string> _scopes = new();
    private bool _stopped;

    /// <summary>The step, short: "Step 4 of 4: Checking the change journal on C:". Starts as the task's own title.</summary>
    public string StepNow => _step.Now;
    /// <summary>What the step does and why it can take a while.</summary>
    public string StepExplain => _step.Explain;
    public bool HasStepExplain => _step.Explain.Length > 0;
    /// <summary>"Usually about 2 to 8 min for this drive (…)" and this PC's own average for the step, on one line.</summary>
    public string StepTimesText
    {
        get
        {
            var mine = StepTimes.Text(_stepBefore);
            return _step.Estimate.Length == 0 ? mine : mine.Length == 0 ? _step.Estimate : _step.Estimate + " · " + mine;
        }
    }
    public bool HasStepTimes => StepTimesText.Length > 0;
    /// <summary>The step text differs from the title (worth a line of its own under it).</summary>
    public bool StepDiffers => !string.Equals(_step.Now, _title, StringComparison.Ordinal);

    /// <summary>A tool moved on to a new step. The step before is timed and kept in Logs\Step Times.csv.</summary>
    public void SetStep(TaskStep step) => OnUi(() => SetStepNow(step, isDefault: false));

    /// <summary>The person stopped it (or it failed): this run's times aren't kept, so averages only count finished runs.</summary>
    public void Stopped() => _stopped = true;

    private void SetStepNow(TaskStep step, bool isDefault)
    {
        var now = DateTime.UtcNow;
        // A default step replaced by a tool's own first step isn't a step of its own (Integrity Check's card -> chkdsk's steps).
        if (!_stepIsDefault || isDefault) Keep(_step, now - _stepStarted, now);
        _step = step;
        _stepIsDefault = isDefault;
        _stepStarted = now;
        _stepBefore = StepTimesStore.For(step.Key, step.Scope); // a default step shows the times of whole runs of that kind
        if (!isDefault && step.Scope.Length > 0) _scopes.Add(step.Scope);
        if (!_keys.Contains(step.Key) && isDefault) _keys.Add(step.Key);
        OnPropertyChanged(nameof(StepNow));
        OnPropertyChanged(nameof(StepExplain));
        OnPropertyChanged(nameof(HasStepExplain));
        OnPropertyChanged(nameof(StepTimesText));
        OnPropertyChanged(nameof(HasStepTimes));
        OnPropertyChanged(nameof(StepDiffers));
        StepChanged?.Invoke();
    }

    /// <summary>Raised on the UI thread when the step changes (TaskClock rebuilds its lines).</summary>
    public event Action? StepChanged;

    private void Keep(TaskStep step, TimeSpan took, DateTime now)
    {
        if (_stopped) return;
        // The task's first default step is the whole task, kept by Finish.
        if (_stepIsDefault && step.Key == _firstKey) return;
        StepTimesStore.Add(StoredKey(step, _stepIsDefault), step.Scope, took, now);
    }

    /// <summary>
    /// A stage named only by the task's title (Duplicate Finder's "Comparing Files") is kept as "key.stage", so it never mixes
    /// with a whole run of that kind of task, which is kept under the plain key. The first step shows the whole task's times.
    /// </summary>
    private string StoredKey(TaskStep step, bool isDefault) => isDefault && step.Key != _firstKey ? step.Key + ".stage" : step.Key;

    /// <summary>The task's own key for its whole run: the one kind of task it turned into (a single Integrity Check card), else its first.</summary>
    private string TaskKey => _keys.Count == 2 ? _keys[1] : _firstKey;

    /// <summary>Times the last step and the whole run, and says how it compares with this PC's average (null when stopped).</summary>
    internal string? Finish()
    {
        if (_stopped) return null;
        var now = DateTime.UtcNow;
        if (!_stepIsDefault) Keep(_step, now - _stepStarted, now);
        var key = TaskKey;
        var scope = _scopes.Count == 1 ? _scopes.First() : "";
        var before = key == _firstKey ? _taskBefore : StepTimesStore.For(key);
        var took = now - Started;
        if (took < TimeSpan.FromSeconds(0.5)) return null;
        StepTimesStore.Add(key, scope, took, now);
        return StepTimes.Compare(took, before);
    }

    public DateTime Started { get; } = DateTime.UtcNow;

    private readonly ProgressClock _clock;

    private bool _rough;
    /// <summary>The percentage is itself a guess (Disk Analyzer's bytes found against the drive's used space): shown as "~42%".</summary>
    public bool Rough
    {
        get => _rough;
        set => OnUi(() =>
        {
            if (!Set(ref _rough, value, nameof(Rough))) return;
            OnPropertyChanged(nameof(PercentText));
            OnPropertyChanged(nameof(TimeText));
        });
    }

    /// <summary>"1:05 elapsed · about 3 min left" (Ted, 2026-10-23); refreshed every second while the task runs.</summary>
    public string TimeText => _clock.Text(DateTime.UtcNow, Rough);

    internal void Tick() => OnPropertyChanged(nameof(TimeText));

    /// <summary>The page's view model, so the pop-up hides on that page and a click opens it.</summary>
    public object Owner { get; }

    private string _title;
    /// <summary>What is happening, in Title Case: "Scanning for Files", "Optimizing Drives".</summary>
    public string Title
    {
        get => _title;
        set => OnUi(() =>
        {
            if (!Set(ref _title, value, nameof(Title))) return;
            // A page that renames its task (Duplicate Finder's stages, Integrity Check's cards) gets that title's explanation,
            // unless it already gave a step of its own.
            if (_stepIsDefault) SetStepNow(TaskGuide.For(value), isDefault: true);
            else OnPropertyChanged(nameof(StepDiffers));
        });
    }

    private double? _percent;
    /// <summary>0 to 100, or null when there is no way to tell how far along it is (the bar just moves).</summary>
    public double? Percent
    {
        get => _percent;
        set => OnUi(() =>
        {
            var v = value is { } p ? Math.Clamp(p, 0, 100) : (double?)null;
            if (!Set(ref _percent, v, nameof(Percent))) return;
            _clock.Report(v, DateTime.UtcNow);
            OnPropertyChanged(nameof(TimeText));
            OnPropertyChanged(nameof(HasPercent));
            OnPropertyChanged(nameof(NoPercent));
            OnPropertyChanged(nameof(PercentValue));
            OnPropertyChanged(nameof(PercentText));
        });
    }

    public bool HasPercent => _percent is not null;
    public bool NoPercent => _percent is null;
    public double PercentValue => _percent ?? 0;
    public string PercentText => _percent is { } p ? $"{(Rough ? "~" : "")}{Math.Floor(p):0}%" : "";

    /// <summary>Sets the percent from a count; a total of 0 means "can't tell".</summary>
    public void Step(long done, long total) => Percent = total > 0 ? 100.0 * done / total : null;

    /// <summary>The task is over (also when it was cancelled or failed).</summary>
    public void Dispose() => BackgroundTasks.End(this);

    private static void OnUi(Action a)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess()) a();
        else d.BeginInvoke(a);
    }
}

/// <summary>Every task running in any page. Pages add one with <c>using var task = BackgroundTasks.Start(this, "...")</c>.</summary>
public static class BackgroundTasks
{
    public static ObservableCollection<RunningTask> Running { get; } = new();

    /// <summary>Raised when a task starts or ends.</summary>
    public static event Action? Changed;

    public static bool Any => Running.Count > 0;

    public static RunningTask Start(object owner, string title)
    {
        var task = new RunningTask(owner, title);
        // Ready Tools reading a page's list ahead of time (Ted, 2026-12-10): no corner card, no Running Tasks entry, no close
        // warning and no Time Guide record for it; only Ready Tools knows it's still reading (IsQuietlyBusy).
        if (ReferenceEquals(owner, _quietOwner))
        {
            task.Quiet = true;
            lock (QuietTasks) QuietTasks.Add(task);
            return task;
        }
        OnUi(() => LastResults.Remove(owner));
        OnUi(() =>
        {
            Running.Add(task);
            if (!Clock.IsEnabled) Clock.Start();
            Changed?.Invoke();
        });
        return task;
    }

    /// <summary>
    /// How the last finished task of each page compared with this PC's average ("Took 2:50, 22 s faster than your average (3:12)"),
    /// shown on the page's Time Guide until its next run (Ted, 2026-12-09).
    /// </summary>
    public static Dictionary<object, (string Title, string Compare, DateTime When)> LastResults { get; } = new();

    private static object? _quietOwner;
    private static readonly HashSet<RunningTask> QuietTasks = new();

    /// <summary>Runs <paramref name="start"/> (a page's EnsureLoaded) so the tasks that page starts meanwhile are quiet.</summary>
    public static void Quietly(object owner, Action start)
    {
        var before = _quietOwner;
        _quietOwner = owner;
        try { start(); }
        finally { _quietOwner = before; }
    }

    /// <summary>Whether a page is still reading quietly for Ready Tools.</summary>
    public static bool IsQuietlyBusy(object owner)
    {
        lock (QuietTasks) return QuietTasks.Any(t => ReferenceEquals(t.Owner, owner));
    }

    /// <summary>Whether a page has a task running, quiet or not.</summary>
    public static bool IsBusy(object owner) => IsQuietlyBusy(owner) || Running.Any(t => ReferenceEquals(t.Owner, owner));

    internal static void End(RunningTask task)
    {
        if (task.Quiet)
        {
            lock (QuietTasks) QuietTasks.Remove(task);
            return;
        }
        EndShown(task);
    }

    private static void EndShown(RunningTask task) => OnUi(() =>
    {
        if (!Running.Contains(task)) return;
        try
        {
            if (task.Finish() is { } compare) LastResults[task.Owner] = (task.Title, compare, DateTime.Now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        if (!Running.Remove(task)) return;
        if (Running.Count == 0) Clock.Stop(); // nothing ticks while Kodiak Cleaner is idle
        Changed?.Invoke();
    });

    /// <summary>Updates every running task's elapsed and remaining time once a second; runs only while a task does.</summary>
    private static readonly System.Windows.Threading.DispatcherTimer Clock = MakeClock();

    private static System.Windows.Threading.DispatcherTimer MakeClock()
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            foreach (var t in Running) t.Tick();
            WindowStatus.Publish(force: false);
        };
        return timer;
    }

    /// <summary>The newest task a page is running, for the time line under its own progress bar.</summary>
    public static RunningTask? For(object? owner) => owner is null ? null : Running.LastOrDefault(t => t.Owner == owner);

    /// <summary>Pages that can hold work not finished yet besides a running task (an archive not saved, a file open to edit).</summary>
    private static readonly List<Func<IEnumerable<string>>> PendingSources = new();

    /// <summary>
    /// A page names its unfinished work here, one short line each ("Changes to photos.zip aren't saved"); asked only when
    /// Kodiak Cleaner is about to close (Ted, 2026-11-27).
    /// </summary>
    public static void AddPendingSource(Func<IEnumerable<string>> source) => PendingSources.Add(source);

    public static List<string> Pending()
    {
        var all = new List<string>();
        foreach (var source in PendingSources)
        {
            try { all.AddRange(source()); }
            catch (Exception e) when (e is InvalidOperationException or IOException or System.ComponentModel.Win32Exception) { }
        }
        return all;
    }

    /// <summary>
    /// Asks before Kodiak Cleaner closes (or restarts) while something is still running, or there's work that isn't finished
    /// (changes not saved, a file still open to edit). The question lists all of it. Keep Open is the default and what Esc or
    /// closing the question means, so nothing is stopped or lost by accident.
    /// </summary>
    /// <returns>true to go ahead and close.</returns>
    public static bool ConfirmStop(string action = "Close")
    {
        var running = Running.Select(t => t.Title).Distinct().ToList();
        var pending = Pending();
        if (running.Count == 0 && pending.Count == 0) return true;
        var lines = running.Select(t => "• Still running: " + t).Concat(pending.Select(p => "• " + p)).ToList();
        int total = lines.Count;
        var heading = pending.Count == 0
            ? (running.Count == 1 ? "A Task Is Still Running" : "Tasks Are Still Running")
            : running.Count == 0 ? "Some Work Isn't Finished" : "Work Is Still Going On";
        var caution = (running.Count > 0 ? $"{action} Anyway stops what's running part way" : $"{action} Anyway")
            + (pending.Count > 0 ? (running.Count > 0 ? " and loses" : " loses") + " changes that aren't saved." : ".")
            + " Keep Open lets you finish first.";
        int choice = Dialogs.Choose(MessageKind.Warning, heading,
            $"{(total == 1 ? "This isn't" : "These aren't")} finished yet:\n{string.Join("\n", lines)}\n\n{action} {AppInfo.Name} anyway?",
            caution, new[] { $"{action} Anyway", "Keep Open" }, defaultButton: 1, cancelButton: 1);
        return choice == 0;
    }

    private static void OnUi(Action a)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess()) a();
        else d.Invoke(a);
    }
}

/// <summary>
/// The open window's answer to <c>/status</c> (Ted, 2026-12-03): a status file in Logs\Status that says the window is open and what
/// its tools are doing ("Scanning for Files 42%"), written when a task starts or ends and at most every 2 seconds while one runs,
/// and removed when Kodiak Cleaner closes.
/// </summary>
public static class WindowStatus
{
    private static DateTime _started, _processStart, _written;
    private static string? _lastNow;
    private static bool _on;

    public static void Start()
    {
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        try { _processStart = me.StartTime.ToUniversalTime(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { _processStart = DateTime.UtcNow; }
        _started = DateTime.UtcNow;
        _on = true;
        BackgroundTasks.Changed += () => Publish(force: true);
        Publish(force: true);
    }

    public static void Publish(bool force)
    {
        if (!_on) return;
        var now = BackgroundTasks.Running.Count == 0
            ? RunStatusEntry.Idle
            : string.Join("; ", BackgroundTasks.Running.Select(t => t.Title + (t.PercentText.Length > 0 ? " " + t.PercentText : "") + $" ({t.TimeText})"));
        var utc = DateTime.UtcNow;
        if (!force && (now == _lastNow || utc - _written < TimeSpan.FromSeconds(2))) return;
        _lastNow = now;
        _written = utc;
        var entry = new RunStatusEntry(Environment.ProcessId, _processStart, RunStatusEntry.WindowKind, "Window", _started, utc, now, 0, 0, null, Elevation.IsAdministrator);
        Task.Run(() => RunStatus.Save(Settings.Data.Logs, entry)); // never holds up the window
    }

    public static void Stop()
    {
        if (!_on) return;
        _on = false;
        RunStatus.Remove(Settings.Data.Logs, Environment.ProcessId);
    }
}
