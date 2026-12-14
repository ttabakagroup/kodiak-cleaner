using System.IO;
using System.Management;
using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Hidden Activity (Ted, 2026-12-09), part of Resource Watch: new services with their processes, programs that run on and off,
/// processor use no program accounts for, hidden processes, crypto miners and AI tools that can watch the PC. Checks two minutes
/// after Kodiak Cleaner starts and every 6 hours while Resource Watch records (Check Automatically, on by default), and on Check Now.
/// Each check replaces the day's saved report (one file a day). A new miner, hidden process or unexplained use gets one tray
/// notification a day. As administrator (and with Catch Programs That Run for Under 5 Seconds on) Windows' process-start events
/// feed the on-and-off count; that is event driven, so it costs nothing while nothing starts.
/// </summary>
public static class HiddenActivityService
{
    public static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan Every = TimeSpan.FromHours(6);

    private static DispatcherTimer? _timer;
    private static ManagementEventWatcher? _starts;
    private static bool _checking;
    private static readonly HashSet<string> _alerted = new();
    private static DateTime _alertDay;

    /// <summary>The newest check, for the page (null until one ran).</summary>
    public static HiddenActivityResult? Last { get; private set; }
    public static string? LastReport { get; private set; }

    /// <summary>Raised on the UI thread after each check.</summary>
    public static event Action? Checked;

    public static bool IsChecking => _checking;

    /// <summary>Starts the automatic checks and the start-event listener (Resource Watch turned on, or Kodiak Cleaner started with it on).</summary>
    public static void Start()
    {
        var s = Settings.Current;
        if (!s.ResourceWatch) return;
        StartListening();
        if (_timer is not null || !s.HiddenActivityAuto) return;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = FirstCheck };
        _timer.Tick += async (_, _) =>
        {
            _timer!.Interval = Every;
            if (Settings.Current.ResourceWatch && Settings.Current.HiddenActivityAuto) await CheckAsync(automatic: true);
        };
        _timer.Start();
    }

    public static void Stop()
    {
        _timer?.Stop();
        _timer = null;
        StopListening();
    }

    /// <summary>Settings changed (Check Automatically, Catch Programs That Run for Under 5 Seconds, Resource Watch on or off).</summary>
    public static void Apply()
    {
        Stop();
        Start();
    }

    /// <summary>True when Windows' process-start events are coming in (administrator only).</summary>
    public static bool CatchesQuickPrograms => _starts is not null;

    private static void StartListening()
    {
        if (_starts is not null || !Elevation.IsAdministrator || !Settings.Current.HiddenActivityQuick) return;
        try
        {
            var w = new ManagementEventWatcher(new WqlEventQuery("SELECT ProcessName, ProcessID, ParentProcessID FROM Win32_ProcessStartTrace"));
            w.EventArrived += (_, e) =>
            {
                try
                {
                    using var ev = e.NewEvent;
                    var name = ev["ProcessName"] as string ?? "";
                    var pid = Convert.ToInt32(ev["ProcessID"] ?? 0);
                    var parent = Convert.ToInt32(ev["ParentProcessID"] ?? 0);
                    if (name.Length > 0) ResourceWatchService.Watcher.NoteProcessStart(name, pid, parent);
                }
                catch (Exception ex) when (ex is ManagementException or InvalidCastException or FormatException or OverflowException) { }
            };
            w.Start();
            _starts = w;
            ActivityLog.Write("Resource Watch", "Catching programs that run for under 5 seconds (Windows' process-start events)");
        }
        catch (Exception e) // WMI missing or broken (it can throw nearly anything): never stop Kodiak Cleaner for it
        {
            ActivityLog.Write("Resource Watch", "Couldn't listen for process starts: " + e.Message);
        }
    }

    private static void StopListening()
    {
        if (_starts is null) return;
        try { _starts.Stop(); } catch (Exception) { /* WMI already gone */ }
        _starts.Dispose();
        _starts = null;
    }

    /// <summary>Runs every check off the UI thread, saves the day's report and, if <paramref name="automatic"/>, notifies about new warnings.</summary>
    public static async Task<HiddenActivityResult?> CheckAsync(bool automatic)
    {
        if (_checking) return Last;
        _checking = true;
        try
        {
            int days = Settings.Current.HiddenActivityDays;
            var live = await LiveAsync();
            var watcher = ResourceWatchService.Watcher;
            var style = CleanReports.Style();
            var result = await Task.Run(() => Collect(watcher, live, days));
            Last = result;
            try
            {
                LastReport = await Task.Run(() => HiddenActivityReport.Save(Settings.Data.Reports, result, style));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ActivityLog.Write("Resource Watch", "Couldn't save the Hidden Activity report: " + e.Message);
            }
            ActivityLog.Write("Resource Watch", $"Hidden Activity checked{(automatic ? " automatically" : "")}: {result.Headline}");
            if (automatic) Notify(result);
            Checked?.Invoke();
            return result;
        }
        finally { _checking = false; }
    }

    /// <summary>A snapshot with rates: the watcher's newest if it's fresh, else two quick ones.</summary>
    private static async Task<LiveSnapshot?> LiveAsync()
    {
        var watcher = ResourceWatchService.Watcher;
        if (watcher.Last is { } l && DateTime.UtcNow - l.Utc < TimeSpan.FromSeconds(40)) return l;
        var done = new TaskCompletionSource<LiveSnapshot>();
        int seen = 0;
        using (watcher.Subscribe(s => { if (Interlocked.Increment(ref seen) >= 2) done.TrySetResult(s); }))
            await Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(15)));
        return done.Task.IsCompleted ? done.Task.Result : watcher.Last;
    }

    private static HiddenActivityResult Collect(ResourceWatcher watcher, LiveSnapshot? live, int days)
    {
        var now = DateTime.UtcNow;
        var problems = new List<string>();
        // Each part is read on its own: one that fails (WMI broken, a log that can't be read) is named in the report, never stops the rest.
        T Part<T>(string name, Func<T> read, T fallback)
        {
            try { return read(); }
            catch (Exception e)
            {
                problems.Add($"{name}: {e.Message}");
                ActivityLog.Write("Resource Watch", $"Hidden Activity couldn't read {name.ToLowerInvariant()}: {e.Message}");
                return fallback;
            }
        }
        var apps = watcher.Programs;

        // Services: the newest "installed" events and each service's key and file.
        var services = Part("Services", HiddenActivityReader.Services, new List<ServiceSeen>());
        var events = Part("Services' install events", () => HiddenActivityReader.InstallEvents(days), new Dictionary<string, DateTime>());
        var installed = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in services)
            if (events.TryGetValue(s.Name, out var t) || events.TryGetValue(s.DisplayName, out t)) installed[s.Name] = t;
        var newServices = NewServices.Pick(services, installed, now, days, path =>
        {
            try { var i = FileSignature.Check(path); return (i.Signature, i.Publisher); }
            catch (Exception) { return (SignatureKind.Unknown, ""); } // unreadable file: listed as not checked
        });

        // On and off: what explains each program.
        var tasks = Part("Scheduled tasks", () => ScheduledTaskTools.ReadAll().Where(t => t.ProgramPath.Length > 0)
            .Select(t => t.ProgramPath.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal), new HashSet<string>());
        var servicePaths = services.Where(s => s.Program.Length > 0).Select(s => s.Program.ToLowerInvariant()).ToHashSet();
        var startup = Part("Startup entries", () => StartupManager.List().Where(i => i.FilePath is { Length: > 0 })
            .Select(i => i.FilePath!.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal), new HashSet<string>());
        var runs = Part("Short runs", () => watcher.History.ReadRuns(now.AddDays(-days), now.AddHours(1)), new List<RunRow>());
        var onOff = OnAndOff.Find(runs, apps, (a, parents) => RunReasons.Explain(a, parents, apps, tasks, servicePaths, startup), now.AddDays(-days));

        // Processor use no program accounts for.
        var unseen = Part("Processor totals", () => UnseenUse.Summarize(
            watcher.History.ReadHours(now.AddDays(-15), now.AddMinutes(1)).Where(r => r.Id == AppIds.Unseen), now), UnseenSummary.None);

        // Hidden processes.
        var hidden = Part("Hidden processes", () => HiddenActivityReader.FindHidden(new ProcessSampler()), new List<HiddenProcess>());

        // Miners and AI tools, from the live snapshot.
        var miners = new List<MinerFinding>();
        var running = new List<(string, string)>();
        if (live is not null)
        {
            var ports = Part("Network connections", HiddenActivityReader.RemotePorts, new Dictionary<int, HashSet<int>>());
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            foreach (var p in live.Processes)
            {
                running.Add((p.ImageName, p.Path));
                if (p.Pid == Environment.ProcessId) continue;
                apps.TryGetValue(p.AppId, out var app);
                var sig = app?.Signature ?? SignatureKind.Unknown;
                ports.TryGetValue(p.Pid, out var pp);
                bool inWindows = p.Path.StartsWith(windows, StringComparison.OrdinalIgnoreCase);
                string cmd = "";
                if (!(inWindows && sig == SignatureKind.Windows))
                    try { cmd = HiddenActivityReader.CommandLine(p.Pid); } catch (Exception) { /* protected or gone: judged without it */ }
                if (MinerCheck.Judge(p.ImageName, p.Path, p.Pid, p.AppId, cmd, (IReadOnlyCollection<int>?)pp ?? Array.Empty<int>(), p.Cpu, p.Gpu, sig) is { } m
                    && miners.All(x => x.AppId != m.AppId))
                    miners.Add(m);
            }
        }
        else problems.Add("Running programs: no snapshot could be taken");
        var uses = Part("Screen, microphone and camera records", HiddenActivityReader.CapabilityUses, new List<CapabilityUse>());
        var ai = AiWatchers.Find(running, uses, now, Part("Windows Recall", HiddenActivityReader.RecallSnapshots, false));

        return new HiddenActivityResult
        {
            // (Part adds to problems as it goes.)
            CheckedUtc = now, Days = days, Administrator = Elevation.IsAdministrator, CatchesQuickPrograms = CatchesQuickPrograms,
            NewServices = newServices, OnAndOff = onOff, Unseen = unseen, Hidden = hidden, Miners = miners, AiTools = ai,
            OwnUse = watcher.OwnUse, Problems = problems,
        };
    }

    /// <summary>One notification a day per miner, hidden process or unexplained use.</summary>
    private static void Notify(HiddenActivityResult r)
    {
        if (!Settings.Current.ResourceAlerts) return;
        var today = DateTime.Now.Date;
        if (today != _alertDay) { _alertDay = today; _alerted.Clear(); }
        var fresh = new List<string>();
        foreach (var m in r.Miners) if (_alerted.Add("m:" + m.AppId)) fresh.Add($"crypto miner {m.Name}");
        foreach (var h in r.Hidden) if (_alerted.Add("h:" + h.Pid)) fresh.Add("a hidden process");
        if (r.Unseen.Warn && _alerted.Add("u")) fresh.Add("processor use no program accounts for");
        if (fresh.Count == 0) return;
        var text = "Resource Watch found " + string.Join(", ", fresh.Distinct()) + ". Click to see Hidden Activity.";
        Application.Current?.Dispatcher.BeginInvoke(() =>
            ResourceWatchService.Notifier?.Notify("Hidden Activity Found", text, () => (Application.Current as App)?.ShowPage("resources", HiddenActivityPageArg), KodiakCleaner.Core.Util.NoticeTopic.ResourceWatch));
    }

    /// <summary>What ShowPage gets to open Resource Watch on Hidden Activity.</summary>
    public const string HiddenActivityPageArg = "hidden";
}
