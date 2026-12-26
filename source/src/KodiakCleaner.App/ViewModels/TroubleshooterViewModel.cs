using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Data;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One likely cause on the page, with the button that opens the tool that helps.</summary>
public sealed class TroubleFindingRow(TroubleFinding finding, Action<string> open)
{
    public TroubleFinding Finding { get; } = finding;
    public string AreaText => Finding.AreaText;
    public string Headline => Finding.Headline;
    public string EvidenceText => Finding.EvidenceText;
    public string ToTryText => Finding.ToTryText;
    public bool HasEvidence => Finding.Evidence.Count > 0;
    public bool HasTips => Finding.ToTry.Count > 0;
    public bool HasTool => Finding.HasTool;
    public string ToolButton => "Open " + Finding.ToolName;
    /// <summary>Segoe Fluent glyph per area.</summary>
    public string Glyph => Finding.Area switch
    {
        TroubleArea.Sleep => "\uE708",
        TroubleArea.Network => "\uE701",
        TroubleArea.Drivers => "\uE950",
        TroubleArea.Hardware => "\uE964",
        TroubleArea.Windows => "\uE770",
        _ => "\uE71D",
    };
    public ICommand OpenToolCommand { get; } = new RelayCommand(() => open(finding.ToolKey));
}

/// <summary>
/// Troubleshooter (Ted, 2026-12-23): pick what's happening (or All), press Scan Now, read the most likely cause with its
/// evidence and what to try, plus a plain answer to "does it really go to sleep?". Reads Windows' logs and powercfg; changes nothing.
/// Advanced: how far back, Watch from Now (read only what happens after pressing it) and routine entries in the timeline.
/// </summary>
public sealed class TroubleshooterViewModel : ObservableObject, ILoadOnFirstVisit
{
    private const string Tool = "Troubleshooter";

    public TroubleshooterViewModel()
    {
        FindCommand = new RelayCommand(() => LoadAsync(report: true), () => !IsBusy);
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open(Tool));
        LogLookBack.Changed += OnLookBackChanged;
        CopyCommand = new RelayCommand(() => { if (_last is { } r) ClipboardHelper.CopyOrExplain(string.Join(Environment.NewLine, Troubleshooter.ReportLines(r, ShowRoutine))); },
            () => _last is not null);
        WatchCommand = new RelayCommand(ToggleWatch);
        HideForNowCommand = new RelayCommand<object>(o => Dismiss(o, always: false));
        NeverShowCommand = new RelayCommand<object>(o => Dismiss(o, always: true));
        ShowAgainCommand = new RelayCommand<TroubleDismissal>(ShowAgain);
        ShowAllAgainCommand = new RelayCommand(ShowAllAgain, () => Dismissed.Count > 0);
        foreach (var d in Enumerable.Reverse(_dismissed)) Dismissed.Add(d);
        TimelineView = CollectionViewSource.GetDefaultView(Timeline);
        TimelineView.Filter = o => o is TroubleSign s && (ShowRoutine || !s.IsRoutine);
    }

    /// <summary>Opens another page by key (set by MainViewModel).</summary>
    public Action<string> OpenTool { get; set; } = _ => { };

    /// Look Closer links under Scan Now (audit 2026-12-24): Crash and Wake History, Integrity Check, Network Repair.
    public ICommand OpenRelatedCommand => _openRelated ??= new RelayCommand<string>(key => OpenTool(key));
    private ICommand? _openRelated;

    public ObservableCollection<TroubleFindingRow> Findings { get; } = new();
    public ObservableCollection<TroubleSign> Timeline { get; } = new();
    /// <summary>What Happened: each event with its red (serious) or yellow (warning) mark (Ted, 2026-12-23).</summary>
    public ObservableCollection<TroubleEvent> Events { get; } = new();

    // ---------- Dismissed (Ted, 2026-12-24: hide what's fixed or already known; dismiss a long-standing event for good) ----------

    private List<TroubleDismissal> _dismissed = Troubleshooter.ParseDismissed(ToolMemory.Get("troubleshoot.dismissed", ""));
    /// <summary>Advanced's Dismissed list, newest first.</summary>
    public ObservableCollection<TroubleDismissal> Dismissed { get; } = new();
    public ICommand HideForNowCommand { get; }
    public ICommand NeverShowCommand { get; }
    public ICommand ShowAgainCommand { get; }
    public ICommand ShowAllAgainCommand { get; }

    private string _dismissedNote = "";
    /// <summary>"2 dismissed items are hidden." under the results; "" when nothing on this scan was hidden.</summary>
    public string DismissedNote { get => _dismissedNote; private set => Set(ref _dismissedNote, value); }

    private void Dismiss(object? item, bool always)
    {
        TroubleDismissal? d = item switch
        {
            TroubleEvent e => Troubleshooter.HideEvent(e, always),
            TroubleFindingRow f => Troubleshooter.HideFinding(f.Finding, always, DateTime.Now),
            _ => null,
        };
        if (d is null) return;
        SaveDismissed(Troubleshooter.Add(_dismissed, d));
        ActivityLog.Write(Tool, $"{(always ? "Never show again" : "Hidden for now")}: {d.Name}");
    }

    private void ShowAgain(TroubleDismissal? d)
    {
        if (d is null) return;
        SaveDismissed(_dismissed.Where(x => x != d).ToList());
        ActivityLog.Write(Tool, $"Showing again: {d.Name}");
    }

    private void ShowAllAgain()
    {
        if (_dismissed.Count == 0) return;
        ActivityLog.Write(Tool, $"Showing {_dismissed.Count} dismissed items again");
        SaveDismissed([]);
    }

    private void SaveDismissed(List<TroubleDismissal> list)
    {
        _dismissed = list;
        ToolMemory.Put("troubleshoot.dismissed", Troubleshooter.Format(list));
        Dismissed.Clear();
        foreach (var d in Enumerable.Reverse(list)) Dismissed.Add(d);
        if (_raw is { } r) Show(r);
        CommandManager.InvalidateRequerySuggested();
    }

    private string _eventsSummary = "";
    public string EventsSummary { get => _eventsSummary; private set => Set(ref _eventsSummary, value); }

    private string _eventsEmptyTitle = "Not Read Yet";
    public string EventsEmptyTitle { get => _eventsEmptyTitle; private set => Set(ref _eventsEmptyTitle, value); }

    private string _eventsEmpty = "Blue screens, hard shutdowns, driver resets, network drops and other events show here after Scan Now.";
    public string EventsEmpty { get => _eventsEmpty; private set => Set(ref _eventsEmpty, value); }

    // ---------- Simple and Advanced (Ted, 2026-12-23: "simple mode would quickly show you ... advanced mode could include everything") ----------

    /// <summary>Beside the Simple/Advanced switch: the recommended view and the one used last time.</summary>
    public string ViewHint { get; } = ToolView.Hint("troubleshoot");
    private bool _simple = ToolView.StartsSimple("troubleshoot");

    /// <summary>Simple: what happened in plain words with the likely causes. Advanced adds what to try, the log entries behind each
    /// event, the timeline and the settings (Watch from Now, Look Back, routine entries, Copy Results).</summary>
    public bool IsSimple
    {
        get => _simple;
        set
        {
            if (!Set(ref _simple, value)) return;
            ToolView.Remember("troubleshoot", value);
            OnPropertyChanged(nameof(IsAdvanced));
            Tab(value ? "events" : _tab);
            if (_fullHeadline.Length > 0) Headline = value ? Troubleshooter.ShortHeadline(_fullHeadline) : _fullHeadline;   // Simple shows one list, What Happened (Ted, 2026-12-23 23:01Z: "organize this and simplify")
        }
    }
    public bool IsAdvanced { get => !IsSimple; set => IsSimple = !value; }
    public ICollectionView TimelineView { get; }
    public ICommand FindCommand { get; }
    public ICommand OpenReportsCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand WatchCommand { get; }
    private TroubleResult? _last;

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); OnPropertyChanged(nameof(ScanLabel)); } }

    private int _scanPercent;
    /// <summary>How far the scan is, 0 to 100: one step per log read and powercfg read (the ring around Scan Now, Ted 2026-12-24).</summary>
    public int ScanPercent { get => _scanPercent; private set { if (Set(ref _scanPercent, value)) OnPropertyChanged(nameof(ScanLabel)); } }
    /// <summary>The button's label: "Scan Now", or the percentage while a scan runs.</summary>
    public string ScanLabel => IsBusy ? $"{ScanPercent}%" : "Scan Now";

    private string _headline = "";
    private string _fullHeadline = "";
    public string Headline { get => _headline; private set => Set(ref _headline, value); }

    private string _sleepVerdict = "The answer shows here after Scan Now.";
    public string SleepVerdict { get => _sleepVerdict; private set => Set(ref _sleepVerdict, value); }

    private string _sleepFacts = "";
    public string SleepFacts { get => _sleepFacts; private set => Set(ref _sleepFacts, value); }

    private string _readNote = "";
    /// <summary>Which logs couldn't be read, or "" when all could.</summary>
    public string ReadNote { get => _readNote; private set => Set(ref _readNote, value); }

    private string _findingsEmpty = "Likely causes show here after Scan Now.";
    public string FindingsEmpty { get => _findingsEmpty; private set => Set(ref _findingsEmpty, value); }

    // Step 1: What's happening? Remembered.
    private TroubleSymptom _symptom = ToolMemory.Get("troubleshoot.symptom", TroubleSymptom.NotSure);
    public TroubleSymptom Symptom
    {
        get => _symptom;
        set
        {
            if (!Set(ref _symptom, value)) return;
            ToolMemory.Put("troubleshoot.symptom", value);
            foreach (var p in new[] { nameof(NotSure), nameof(WontSleep), nameof(NetworkDrops), nameof(Crashes) }) OnPropertyChanged(p);
            Tab("events");   // What Happened shows every power, network and crash event first (Power and Sleep, Ted 2026-12-23)
            if (_signs is not null) Show(Troubleshooter.Analyze(_signs, _settings, _requests, From, value));
        }
    }
    public bool NotSure { get => Symptom == TroubleSymptom.NotSure; set { if (value) Symptom = TroubleSymptom.NotSure; } }
    public bool WontSleep { get => Symptom == TroubleSymptom.WontSleep; set { if (value) Symptom = TroubleSymptom.WontSleep; } }
    public bool NetworkDrops { get => Symptom == TroubleSymptom.NetworkDrops; set { if (value) Symptom = TroubleSymptom.NetworkDrops; } }
    public bool Crashes { get => Symptom == TroubleSymptom.Crashes; set { if (value) Symptom = TroubleSymptom.Crashes; } }

    // What Happened | Likely Causes | Does It Really Sleep? | Timeline (Advanced)
    private string _tab = "events";

    private bool _hasResult;
    /// <summary>Scan Now has run, so the results show under the button (nothing shows there before).</summary>
    public bool HasResult { get => _hasResult; private set => Set(ref _hasResult, value); }
    public bool ShowEvents { get => IsSimple || _tab == "events"; set { if (value) Tab("events"); } }
    public bool ShowCauses { get => IsAdvanced && _tab == "causes"; set { if (value) Tab("causes"); } }
    public bool ShowSleep { get => IsAdvanced && _tab == "sleep"; set { if (value) Tab("sleep"); } }
    public bool ShowTimeline { get => IsAdvanced && _tab == "timeline"; set { if (value) Tab("timeline"); } }
    private void Tab(string key)
    {
        _tab = key;
        foreach (var p in new[] { nameof(ShowEvents), nameof(ShowCauses), nameof(ShowSleep), nameof(ShowTimeline) }) OnPropertyChanged(p);
    }

    // Advanced: Look Back, remembered.
    // Shared with Crash and Wake History, which reads the same logs (LogLookBack, one job, one owner: Ted, 2026-12-26).
    public int Days
    {
        get => LogLookBack.Days;
        set
        {
            if (value == Days) return;
            LogLookBack.Days = value;
            if (_watchSince is null) _ = LoadAsync(report: true);
        }
    }
    public bool Days1 { get => Days == 1; set { if (value) Days = 1; } }
    public bool Days7 { get => Days == 7; set { if (value) Days = 7; } }
    public bool Days30 { get => Days == 30; set { if (value) Days = 30; } }
    public bool Days90 { get => Days == 90; set { if (value) Days = 90; } }
    private void OnLookBackChanged() { foreach (var p in new[] { nameof(Days), nameof(Days1), nameof(Days7), nameof(Days30), nameof(Days90) }) OnPropertyChanged(p); }

    // Advanced: Watch from Now. Kept in Tool Choices so it survives a restart (the PC may restart during the test).
    private DateTime? _watchSince = ReadWatch();
    private static DateTime? ReadWatch() =>
        long.TryParse(ToolMemory.Get("troubleshoot.watch", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out var t) && t > 0 && t < DateTime.Now.Ticks
            ? new DateTime(t, DateTimeKind.Local) : null;
    public bool IsWatching => _watchSince is not null;
    public string WatchButton => IsWatching ? "Stop Watching" : "Watch from Now";
    public string WatchText => _watchSince is { } w
        ? $"Watching since {w.ToString("g", CultureInfo.CurrentCulture)}. Scan Now reads only what happened after that. Leave the PC alone for longer than its sleep time, or wait for the problem, then press Scan Now."
        : "Testing sleep or a drop that comes and goes? Press this, leave the PC alone (or wait for the problem), then press Scan Now: it reads only what happened since.";
    private DateTime From => _watchSince ?? DateTime.Now.AddDays(-Days);

    private void ToggleWatch()
    {
        _watchSince = _watchSince is null ? DateTime.Now : null;
        ToolMemory.Put("troubleshoot.watch", _watchSince?.Ticks.ToString(CultureInfo.InvariantCulture) ?? "");
        ActivityLog.Write(Tool, _watchSince is null ? "Stopped watching" : "Watching from now");
        foreach (var p in new[] { nameof(IsWatching), nameof(WatchButton), nameof(WatchText) }) OnPropertyChanged(p);
        if (_watchSince is null) _ = LoadAsync();
        else
        {
            Findings.Clear();
            Timeline.Clear();
            Events.Clear();
            EventsSummary = "";
            _signs = null;
            _last = null;
            _raw = null;
            DismissedNote = "";
            Headline = "Watching from now. Come back after the problem happens (or after the PC should have slept) and press Scan Now.";
            SleepVerdict = "";
            SleepFacts = "";
        }
    }

    private bool _showRoutine = ToolMemory.Get("troubleshoot.routine", false);
    /// <summary>Starts, shutdowns, sleeps, wakes, connections and driver installs in the timeline.</summary>
    public bool ShowRoutine { get => _showRoutine; set { if (Set(ref _showRoutine, value)) { ToolMemory.Put("troubleshoot.routine", value); TimelineView.Refresh(); } } }

    private bool _loaded;
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        // Opening a tool doesn't scan; only its button does (Ted, 2026-12-23 22:43Z: "only scan when you click the button").
        if (_watchSince is null) Headline = "Pick what's happening, then press Scan Now.";
        else ToggleWatchText();
    }

    private void ToggleWatchText() =>
        Headline = "Watching since " + _watchSince!.Value.ToString("g", CultureInfo.CurrentCulture) + ". Press Scan Now when you're ready.";

    private List<TroubleSign>? _signs;
    private SleepSettings _settings = SleepSettings.Unknown;
    private List<AwakeRequest>? _requests;

    /// <param name="report">Save a report (Scan Now and a new look-back; not the read when the page opens).</param>
    private async Task LoadAsync(bool report = false)
    {
        if (IsBusy) return;
        ScanPercent = 0;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Reading Windows' Logs");
        var step = new Progress<int>(p => ScanPercent = p);
        try
        {
            var from = From;
            var now = DateTime.Now;
            bool admin = Elevation.IsAdministrator;
            var (signs, settings, requests, missing) = await Task.Run(async () =>
            {
                var all = new List<TroubleSign>();
                int unread = 0;
                var queries = Troubleshooter.Queries(from, now).ToList();
                int total = queries.Count + 3 + (admin ? 1 : 0), done = 0;
                void Next() => ((IProgress<int>)step).Report(Troubleshooter.ScanPercent(++done, total));
                foreach (var q in queries)
                {
                    var (ok, xml) = await ReadTool("wevtutil.exe", q);
                    Next();
                    if (!ok && q[1] is "System" or "Application") unread++;
                    all.AddRange(Troubleshooter.Parse(xml));
                }
                var sleep = Troubleshooter.ParseTimer((await ReadTool("powercfg.exe", Troubleshooter.SleepTimerArgs)).Text);
                Next();
                var screen = Troubleshooter.ParseTimer((await ReadTool("powercfg.exe", Troubleshooter.ScreenTimerArgs)).Text);
                Next();
                var (modern, classic) = Troubleshooter.ParseSleepStates((await ReadTool("powercfg.exe", Troubleshooter.SleepStatesArgs)).Text);
                Next();
                var set = new SleepSettings(sleep.Ac, sleep.Dc, screen.Ac, screen.Dc, modern, classic, HasBattery());
                List<AwakeRequest>? req = admin ? CrashHistory.ParseRequests((await ReadTool("powercfg.exe", ["/requests"])).Text) : null;
                if (admin) Next();
                // Two copies of one entry (the same log read twice) count once.
                var distinct = all.DistinctBy(s => (s.When, s.Kind, s.Source, s.Detail)).ToList();
                return (distinct, set, req, unread);
            });
            _signs = signs;
            _settings = settings;
            _requests = requests;
            ReadNote = missing > 0 ? "Some of Windows' logs couldn't be read, so this may be missing entries. Restarting as administrator can help." : "";
            var r = Troubleshooter.Analyze(signs, settings, requests, from, Symptom);
            ScanPercent = 100;
            Show(r);
            ActivityLog.Write(Tool, $"Read {signs.Count} log entries since {from:g}: {r.Findings.Count(f => f.Score >= 10)} likely causes");
            if (report)
                ToolReports.Save(Tool, "Scan Now", Troubleshooter.ReportLines(r, routine: true));
        }
        finally { IsBusy = false; }
    }

    private TroubleResult? _raw;

    private void Show(TroubleResult all)
    {
        _raw = all;
        var r = Troubleshooter.WithoutDismissed(all, _dismissed, DateTime.Now);
        _last = r;
        _fullHeadline = r.Headline;
        Headline = IsSimple ? Troubleshooter.ShortHeadline(r.Headline) : r.Headline;
        HasResult = true;
        SleepVerdict = r.Sleep.Verdict;
        SleepFacts = r.Sleep.FactsText;
        Findings.Clear();
        foreach (var f in r.Findings) Findings.Add(new TroubleFindingRow(f, key => OpenTool(key)));
        Timeline.Clear();
        foreach (var s in r.Signs) Timeline.Add(s);
        var allEvents = Troubleshooter.Events(r.Signs, r.Sleep);
        var events = allEvents.Where(e => !Troubleshooter.IsDismissed(e, _dismissed)).ToList();
        int hidden = allEvents.Count - events.Count + all.Findings.Count - r.Findings.Count;
        DismissedNote = hidden == 0 ? "" : hidden == 1
            ? "1 dismissed item is hidden. Advanced lists it with Show Again."
            : $"{hidden} dismissed items are hidden. Advanced lists them with Show Again.";
        Events.Clear();
        foreach (var e in events) Events.Add(e);
        string span = _watchSince is null ? (Days == 1 ? "the last day" : $"the last {Days} days") : "the time you've been watching";
        EventsSummary = Troubleshooter.EventsSummary(events, span);
        EventsEmptyTitle = "Nothing Serious";
        EventsEmpty = $"Nothing serious happened in {span}: no blue screens, hard shutdowns, driver resets or network drops while the PC was awake.";
        TimelineView.Refresh();
        FindingsEmpty = _watchSince is null
            ? $"Nothing pointed to a cause in the last {(Days == 1 ? "day" : Days + " days")}. Choose more days in Advanced, or use Watch from Now."
            : "Nothing pointed to a cause since you started watching.";
        CommandManager.InvalidateRequerySuggested();
    }

    private static async Task<(bool Ok, string Text)> ReadTool(string exe, string[] args)
    {
        try
        {
            var r = await IntegrityCheck.RunAsync(exe, args, new Progress<string>(), new Progress<int>(), CancellationToken.None);
            var text = string.Join("\n", r.Lines);
            // wevtutil says "No events were found" on stderr-free success; a missing log exits non-zero.
            return (r.ExitCode == 0, r.ExitCode == 0 ? text : "");
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { return (false, ""); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus { public byte AcLine, BatteryFlag, BatteryPercent, SystemStatus; public int LifeTime, FullLifeTime; }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    /// <summary>True when Windows reports a battery (flag 128 = no system battery, 255 = unknown).</summary>
    private static bool HasBattery()
    {
        try { return GetSystemPowerStatus(out var s) && s.BatteryFlag is not (128 or 255); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }
}
