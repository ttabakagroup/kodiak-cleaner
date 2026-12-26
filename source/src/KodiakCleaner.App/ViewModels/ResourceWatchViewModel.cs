using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>The period the page shows.</summary>
public enum WatchPeriod { LastHour, Today, Week, Month }


/// <summary>One program in the Resource Watch table.</summary>
public sealed class ResourceRowViewModel : ObservableObject
{
    public ResourceRowViewModel(WatchedApp app, UsageTotal total, FlagResult flag)
    {
        App = app;
        Total = total;
        Flag = flag;
    }

    public WatchedApp App { get; }
    public UsageTotal Total { get; private set; }
    public FlagResult Flag { get; private set; }
    public string Id => App.Id;
    public string Name => App.Name.Length > 0 ? App.Name : App.Image;
    public string Path => App.Path;
    public bool HasPath => App.Path.Length > 0;

    public double CpuValue => Total.Cpu;
    public string Cpu => Percent(Total.Cpu);
    public string CpuPeak => Percent(Total.CpuPeak);
    public long MemoryValue => Total.Memory;
    public string Memory => Total.Memory > 0 ? ByteSize.Format(Total.Memory) : "";
    public long ReadsValue => Total.Reads;
    public string Reads => Total.Reads > 0 ? ByteSize.Format(Total.Reads) : "";
    public long WritesValue => Total.Writes;
    public string Writes => Total.Writes > 0 ? ByteSize.Format(Total.Writes) : "";
    public long WorstHourValue => Total.WritesWorstHour;
    public string WorstHour => Total.WritesWorstHour > 0 ? ByteSize.Format(Total.WritesWorstHour) : "";
    public double GpuValue => Total.Gpu;
    public string Gpu => Percent(Total.Gpu);
    public string LastSeen => Total.LastUtc.ToLocalTime().ToString("MMM d, h:mm tt", CultureInfo.CurrentCulture);

    /// <summary>Flagged, New, Unsigned and Trusted, in that order; empty when none applies.</summary>
    public string Badge => string.Join(" · ", new[]
    {
        Flag.Flagged ? "Flagged" : null, Flag.Trusted ? "Trusted" : null, Flag.IsNew ? "New" : null, Flag.IsUnsigned ? "Unsigned" : null,
    }.Where(b => b is not null));
    public bool IsFlagged => Flag.Flagged;
    public bool IsTrusted => Flag.Trusted;
    public string Reasons => string.Join("\n", Flag.Reasons);
    public string Signature => App.Signature switch
    {
        SignatureKind.Windows => "Part of Windows",
        SignatureKind.Signed => App.Publisher.Length > 0 ? $"Signed by {App.Publisher}" : "Signed",
        SignatureKind.Unsigned => "Not signed",
        _ => "Not checked",
    };
    public string Details => DetailText.Lines(("Name", Name), ("Program", Path.Length > 0 ? Path : App.Image), ("Signature", Signature),
        ("First Seen", App.FirstSeenUtc.ToLocalTime().ToString("f", CultureInfo.CurrentCulture)),
        ("File Created", App.FileCreatedUtc?.ToLocalTime().ToString("f", CultureInfo.CurrentCulture) ?? ""),
        ("Processor Peak", CpuPeak), ("Why It Was Flagged", Reasons));

    private System.Windows.Media.ImageSource? _icon;
    public System.Windows.Media.ImageSource? Icon { get => _icon; set { if (Set(ref _icon, value)) OnPropertyChanged(nameof(NoIcon)); } }
    public bool NoIcon => _icon is null;

    public static string Percent(double v) => v <= 0 ? "" : v < 0.1 ? "<0.1%" : v.ToString(v < 10 ? "0.0'%'" : "0'%'", CultureInfo.CurrentCulture);
}

/// <summary>A flagged program for the Flagged card.</summary>
public sealed record FlaggedItem(string Id, string Name, string Badge, string Reasons);

/// <summary>A summary tile.</summary>
public sealed record WatchTile(string Title, string Value, string Caption);

/// <summary>
/// Resource Watch (Ted, 2026-11-27): which programs used the processor, memory, disk and GPU, how much and when, from the history
/// recorded while Kodiak Cleaner runs; flags programs that went over the limits, with alerts when they start.
/// </summary>
public sealed partial class ResourceWatchViewModel : ObservableObject, ILoadOnFirstVisit
{
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMinutes(1) };
    private List<UsageRow> _rows = new();
    private bool _hourRows;
    private DateTime _from, _to;

    public ResourceWatchViewModel()
    {
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        TrustCommand = new RelayCommand(ToggleTrust, () => Selected is not null);
        OpenLocationCommand = new RelayCommand(OpenLocation, () => Selected is { HasPath: true });
        EndProgramCommand = new RelayCommand(EndProgram, () => Selected is { HasPath: true });
        ShowStartupCommand = new RelayCommand(() => (Application.Current as App)?.ShowPage("startup"));
        ClearHistoryCommand = new RelayCommand(ClearHistory, () => !IsBusy);
        ResetLimitsCommand = new RelayCommand(ResetLimits);
        TurnOnCommand = new RelayCommand(() => IsOn = true, () => !IsOn);
        SelectFlaggedCommand = new RelayCommand<FlaggedItem>(f => ShowProgram(f.Id));
        _refresh.Tick += (_, _) => { if (!IsBusy) _ = LoadAsync(); };
        ResourceWatchService.FlagsChanged += () => { if (_loaded && !IsBusy) _ = LoadAsync(); };
    }

    public ICommand RefreshCommand { get; }
    public ICommand TrustCommand { get; }
    public ICommand OpenLocationCommand { get; }
    public ICommand EndProgramCommand { get; }
    public ICommand ShowStartupCommand { get; }
    public ICommand ClearHistoryCommand { get; }
    public ICommand ResetLimitsCommand { get; }
    public ICommand TurnOnCommand { get; }
    public ICommand SelectFlaggedCommand { get; }

    public ObservableCollection<ResourceRowViewModel> Rows { get; } = new();
    public ObservableCollection<FlaggedItem> Flagged { get; } = new();
    public ObservableCollection<WatchTile> Tiles { get; } = new();

    /// <summary>Rows highlighted with Ctrl-click, Shift-click or a drag.</summary>
    public IReadOnlyList<ResourceRowViewModel> Highlighted { get; set; } = Array.Empty<ResourceRowViewModel>();

    private ResourceRowViewModel? _selected;
    public ResourceRowViewModel? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            OnPropertyChanged(nameof(TrustLabel));
            OnPropertyChanged(nameof(ChartTitle));
            UpdateChart();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private string? _pendingSelect;

    /// <summary>Picks a program (an alert or the Flagged card was clicked).</summary>
    public void ShowProgram(string id)
    {
        if (id == HiddenActivityService.HiddenActivityPageArg) { ShowHidden = true; return; }
        ShowPrograms = true;
        var row = Rows.FirstOrDefault(r => r.Id == id);
        if (row is not null) Selected = row;
        else
        {
            _pendingSelect = id;
            if (Period != WatchPeriod.Week) Period = WatchPeriod.Week; else if (_loaded) _ = LoadAsync();
        }
    }

    // ---- Recording and starting with Windows ----

    public bool IsOn
    {
        get => Settings.Current.ResourceWatch;
        set
        {
            if (value == Settings.Current.ResourceWatch) return;
            ResourceWatchService.SetOn(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(ShowOffNotice));
        }
    }

    public bool ShowOffNotice => !IsOn;

    public bool StartWithWindows
    {
        get => Settings.Current.StartWithWindows;
        set
        {
            try { Integration.SetStartWithWindows(value); }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                Dialogs.Error("Windows didn't allow the change:\n\n" + e.Message);
                OnPropertyChanged();
                return;
            }
            Settings.Current.StartWithWindows = value;
            Settings.Current.Save();
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<StartModeOption> StartModes => StartModeOption.All;

    public StartMode StartAs
    {
        get => Settings.Current.StartAs;
        set { Settings.Current.StartAs = value; Settings.Current.Save(); OnPropertyChanged(); }
    }

    /// <summary>Warn Me About Unusual Use (Ted, 2026-12-07): the Is This Normal? pop-up.</summary>
    public bool Unusual
    {
        get => Settings.Current.ResourceUnusual;
        set { Settings.Current.ResourceUnusual = value; Settings.Current.Save(); OnPropertyChanged(); }
    }

    public ICommand CheckUnusualCommand { get; } = new RelayCommand(() =>
    {
        if (!Settings.Current.ResourceWatch) { Dialogs.Info("Turn on Watch Resource Use first: the check compares each program with the history Resource Watch keeps.", "Is This Normal?"); return; }
        _ = UnusualUseWatch.CheckAsync(showAll: true);
    });

    public ICommand ForgetNormalCommand { get; } = new RelayCommand(() =>
    {
        if (!Dialogs.Delete("Forget every program you marked as normal? Each will be compared with its own history again.", "Forget What's Normal")) return;
        UnusualUseWatch.ForgetAll();
        ActivityLog.Write("Resource Watch", "Forgot what's normal");
    });

    public bool Alerts
    {
        get => Settings.Current.ResourceAlerts;
        set { Settings.Current.ResourceAlerts = value; Settings.Current.Save(); OnPropertyChanged(); }
    }

    public IReadOnlyList<string> KeepChoices { get; } = ResourceHistory.KeepChoices.Select(d => $"{d} Days").ToList();

    public string KeepHistory
    {
        get => $"{Settings.Current.ResourceKeepDays} Days";
        set
        {
            if (!int.TryParse(value?.Split(' ')[0], out var days)) return;
            Settings.Current.ResourceKeepDays = days;
            Settings.Current.Save();
            ResourceWatchService.Apply();
            OnPropertyChanged();
        }
    }

    private string _status = "";
    public string Status
    {
        get
        {
            if (!IsOn) return "Resource Watch is off. Nothing is recorded.";
            return _status;
        }
    }

    // ---- Programs or Limits and Settings ----

    // Programs, Hidden Activity (Ted, 2026-12-09) or Limits and Settings.
    private int _view;
    private void SetView(int view)
    {
        if (_view == view) return;
        _view = view;
        OnPropertyChanged(nameof(ShowPrograms));
        OnPropertyChanged(nameof(ShowHidden));
        OnPropertyChanged(nameof(ShowSettings));
        if (view == 1) EnsureHidden();
    }
    public bool ShowPrograms { get => _view == 0; set { if (value) SetView(0); } }
    public bool ShowHidden { get => _view == 1; set { if (value) SetView(1); } }
    public bool ShowSettings { get => _view == 2; set { if (value) SetView(2); else if (_view == 2) SetView(0); } }

    // ---- Period and chart ----

    private WatchPeriod _period = WatchPeriod.Today;
    public WatchPeriod Period
    {
        get => _period;
        set
        {
            if (!Set(ref _period, value)) return;
            foreach (var p in new[] { nameof(IsLastHour), nameof(IsToday), nameof(IsWeek), nameof(IsMonth) }) OnPropertyChanged(p);
            if (_loaded) _ = LoadAsync();
        }
    }
    public bool IsLastHour { get => Period == WatchPeriod.LastHour; set { if (value) Period = WatchPeriod.LastHour; } }
    public bool IsToday { get => Period == WatchPeriod.Today; set { if (value) Period = WatchPeriod.Today; } }
    public bool IsWeek { get => Period == WatchPeriod.Week; set { if (value) Period = WatchPeriod.Week; } }
    public bool IsMonth { get => Period == WatchPeriod.Month; set { if (value) Period = WatchPeriod.Month; } }

    private UsageMetric _metric = UsageMetric.DiskWrites;
    public UsageMetric Metric
    {
        get => _metric;
        set
        {
            if (!Set(ref _metric, value)) return;
            foreach (var p in new[] { nameof(IsProcessor), nameof(IsMemory), nameof(IsWrites), nameof(IsReads), nameof(IsGpu), nameof(ChartTitle), nameof(ChartIsPercent) }) OnPropertyChanged(p);
            UpdateChart();
        }
    }
    public bool IsProcessor { get => Metric == UsageMetric.Processor; set { if (value) Metric = UsageMetric.Processor; } }
    public bool IsMemory { get => Metric == UsageMetric.Memory; set { if (value) Metric = UsageMetric.Memory; } }
    public bool IsWrites { get => Metric == UsageMetric.DiskWrites; set { if (value) Metric = UsageMetric.DiskWrites; } }
    public bool IsReads { get => Metric == UsageMetric.DiskReads; set { if (value) Metric = UsageMetric.DiskReads; } }
    public bool IsGpu { get => Metric == UsageMetric.Gpu; set { if (value) Metric = UsageMetric.Gpu; } }

    public string ChartTitle => (Selected?.Name ?? "All Programs") + " · " + Metric switch
    {
        UsageMetric.Processor => "Processor",
        UsageMetric.Memory => "Memory",
        UsageMetric.DiskWrites => "Disk Writes",
        UsageMetric.DiskReads => "Disk Reads",
        _ => "GPU",
    };

    private IReadOnlyList<ChartPoint> _chart = Array.Empty<ChartPoint>();
    /// <summary>The chart's bars: one per minute (Last Hour), five minutes (Today) or hour (7 and 30 days).</summary>
    public IReadOnlyList<ChartPoint> Chart { get => _chart; private set => Set(ref _chart, value); }

    public bool GpuAvailable { get; private set; } = true;
    public bool ChartIsPercent => Metric is UsageMetric.Processor or UsageMetric.Gpu;

    // ---- Limits ----

    private ResourceLimits L => Settings.Current.ResourceLimits;

    private void SetLimits(ResourceLimits limits, string? changed)
    {
        Settings.Current.ResourceLimits = limits.Clamped();
        Settings.Current.Save();
        ResourceWatchService.Apply();
        foreach (var p in new[] { nameof(WriteLimit), nameof(CpuLimit), nameof(CpuMinutes), nameof(MemoryLimit), nameof(GpuLimit), nameof(GpuMinutes), nameof(Stricter) })
            OnPropertyChanged(p);
        if (changed is not null) ActivityLog.Write("Resource Watch", $"Changed a limit: {changed}");
        if (_loaded) _ = LoadAsync();
    }

    private static string N(double v) => v.ToString("0.##", CultureInfo.CurrentCulture);
    private static double? P(string? s) => double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out var v) ? v : null;

    public string WriteLimit { get => N(L.WriteGbPerHour); set { if (P(value) is { } v) SetLimits(L with { WriteGbPerHour = v }, $"disk writes {v} GB per hour"); else OnPropertyChanged(); } }
    public string CpuLimit { get => N(L.CpuPercent); set { if (P(value) is { } v) SetLimits(L with { CpuPercent = v }, $"processor {v}%"); else OnPropertyChanged(); } }
    public string CpuMinutes { get => N(L.CpuMinutes); set { if (P(value) is { } v) SetLimits(L with { CpuMinutes = (int)Math.Round(v) }, $"processor for {v} minutes"); else OnPropertyChanged(); } }
    public string MemoryLimit { get => N(L.MemoryGb); set { if (P(value) is { } v) SetLimits(L with { MemoryGb = v }, $"memory {v} GB"); else OnPropertyChanged(); } }
    public string GpuLimit { get => N(L.GpuPercent); set { if (P(value) is { } v) SetLimits(L with { GpuPercent = v }, $"GPU {v}%"); else OnPropertyChanged(); } }
    public string GpuMinutes { get => N(L.GpuMinutes); set { if (P(value) is { } v) SetLimits(L with { GpuMinutes = (int)Math.Round(v) }, $"GPU for {v} minutes"); else OnPropertyChanged(); } }
    public bool Stricter { get => L.Stricter; set => SetLimits(L with { Stricter = value }, value ? "stricter for new or unsigned on" : "stricter for new or unsigned off"); }

    private void ResetLimits() => SetLimits(ResourceLimits.Default, "back to the defaults");

    // ---- Loading ----

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { if (Set(ref _isBusy, value)) CommandManager.InvalidateRequerySuggested(); } }

    private bool _loaded;
    /// <summary>Drawn first, then filled (audit 2026-12-22).</summary>
    public bool LoadAfterDrawn => true;

    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        _refresh.Start();
        _ = LoadAsync();
    }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private async Task LoadAsync()
    {
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Reading Resource History");
        try
        {
            var watcher = ResourceWatchService.Watcher;
            var history = watcher.History;
            var now = DateTime.UtcNow;
            var period = Period;
            var data = await Task.Run(() =>
            {
                var (from, hourRows) = period switch
                {
                    WatchPeriod.LastHour => (now.AddHours(-1), false),
                    WatchPeriod.Today => (DateTime.Today.ToUniversalTime(), false),
                    WatchPeriod.Week => (now.AddDays(-7), true),
                    _ => (now.AddDays(-30), true),
                };
                var rows = hourRows ? history.ReadHours(from, now.AddMinutes(1)) : history.ReadMinutes(from, now.AddMinutes(1));
                var programs = history.LoadPrograms().ToDictionary(p => p.Id);
                foreach (var (id, app) in watcher.Programs) programs[id] = app; // the newest, including ones not saved yet
                var events = ResourceWatchService.RecentEvents();
                return (from, hourRows, rows, programs, events, state: history.LoadState(), size: history.Size());
            });
            _from = data.from;
            _to = now;
            _hourRows = data.hourRows;
            _rows = data.rows;
            double minutes = Math.Max(1, (now - data.from).TotalMinutes);
            var totals = ResourceHistory.Totals(data.rows, minutes, data.hourRows);

            var keepId = _pendingSelect ?? Selected?.Id;
            _pendingSelect = null;
            Rows.Clear();
            Flagged.Clear();
            foreach (var t in totals.Where(t => !AppIds.IsSpecial(t.Id)).OrderByDescending(t => t.WritesWorstHour).ThenByDescending(t => t.Cpu))
            {
                if (!data.programs.TryGetValue(t.Id, out var app)) continue;
                var flag = ResourceWatchService.Judge(app, data.events);
                Rows.Add(new ResourceRowViewModel(app, t, flag));
            }
            // Flagged programs from the last 7 days, even when they didn't run in this period.
            foreach (var app in data.programs.Values)
            {
                var flag = ResourceWatchService.Judge(app, data.events);
                if (!flag.Flagged && !(flag.Reasons.Count > 0 && (flag.IsNew || flag.IsUnsigned))) continue;
                var badge = string.Join(" · ", new[] { flag.Flagged ? "Flagged" : "Watched", flag.IsNew ? "New" : null, flag.IsUnsigned ? "Unsigned" : null }.Where(b => b is not null));
                Flagged.Add(new FlaggedItem(app.Id, app.Name.Length > 0 ? app.Name : app.Image, badge, string.Join("\n", flag.Reasons)));
            }
            var sortedFlags = Flagged.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            Flagged.Clear();
            foreach (var f in sortedFlags) Flagged.Add(f);
            OnPropertyChanged(nameof(HasFlagged));
            FileIcons.LoadInto(Rows.ToList(), r => r.Path, (r, icon) => r.Icon = icon);

            Tiles.Clear();
            var all = totals.FirstOrDefault(t => t.Id == AppIds.All);
            var drives = totals.FirstOrDefault(t => t.Id == AppIds.Drives);
            Tiles.Add(new WatchTile("Disk Writes", drives is { Writes: > 0 } ? ByteSize.Format(drives.Writes) : all is null ? "None" : ByteSize.Format(all.Writes),
                drives is { Writes: > 0 } ? $"Counted by the drives; busiest hour {ByteSize.Format(drives.WritesWorstHour)}" : "Every program and Windows together"));
            Tiles.Add(new WatchTile("Processor", all is null ? "None" : ResourceRowViewModel.Percent(all.Cpu) is { Length: > 0 } c ? c : "0%",
                all is null ? "" : $"Average; busiest moment {ResourceRowViewModel.Percent(all.CpuPeak)}"));
            Tiles.Add(new WatchTile("Memory", all is null ? "None" : ByteSize.Format(all.Memory), "The most held at one time"));
            Tiles.Add(new WatchTile("Flagged Programs", Flagged.Count(f => f.Badge.StartsWith("Flagged", StringComparison.Ordinal)).ToString(CultureInfo.CurrentCulture),
                "Over a limit in the last 7 days"));

            GpuAvailable = data.state?.GpuAvailable != false;
            OnPropertyChanged(nameof(GpuAvailable));
            _status = data.state is { } st && now - st.HeartbeatUtc < TimeSpan.FromMinutes(3)
                ? $"Watching since {st.StartedUtc.ToLocalTime():t}. History: {ByteSize.Format(data.size)}, {data.programs.Count} programs seen."
                : $"Starting. The first numbers show after a minute. History: {ByteSize.Format(data.size)}.";
            OnPropertyChanged(nameof(Status));
            Summary = Rows.Count == 0 ? "" : $"{Rows.Count} programs ran in this period, busiest hour of disk writes first.";
            Selected = keepId is null ? null : Rows.FirstOrDefault(r => r.Id == keepId);
            UpdateChart();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Summary = "The history couldn't be read: " + e.Message;
        }
        finally { IsBusy = false; }
    }

    public bool HasFlagged => Flagged.Count > 0;

    private void UpdateChart()
    {
        var id = Selected?.Id ?? AppIds.All;
        var rows = _rows.Where(r => r.Id == id).ToList();
        if (Metric is UsageMetric.DiskWrites or UsageMetric.DiskReads && Selected is null && _rows.Any(r => r.Id == AppIds.Drives))
            rows = _rows.Where(r => r.Id == AppIds.Drives).ToList();
        var step = _hourRows ? TimeSpan.FromHours(1) : Period == WatchPeriod.LastHour ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(5);
        Chart = UsageChart.Build(rows, _from, _to, step, _hourRows, Metric);
    }

    // ---- Actions ----

    public string TrustLabel => Selected?.IsTrusted == true ? "Stop Trusting" : "Trust";

    private void ToggleTrust()
    {
        if (Selected is not { } row) return;
        var list = Settings.Current.ResourceTrusted;
        if (list.Remove(row.Id)) ActivityLog.Write("Resource Watch", $"No longer trusted: {row.Name}");
        else
        {
            list.Add(row.Id);
            ActivityLog.Write("Resource Watch", $"Trusted: {row.Name}");
        }
        Settings.Current.Save();
        _ = LoadAsync();
    }

    private void OpenLocation()
    {
        if (Selected is not { HasPath: true } row) return;
        try
        {
            if (File.Exists(row.Path)) Elevation.ShowInExplorer(row.Path);
            else Dialogs.Info($"{row.Path}\n\nThis file isn't there any more.", "Open File Location");
        }
        catch (System.ComponentModel.Win32Exception e) { Dialogs.Error(e.Message); }
    }

    /// <summary>
    /// Running Programs owns ending programs (one job, one owner: Ted, 2026-12-26). Set by the window: End Program opens Running Programs
    /// on this program, where its copies, what started them and End Process are. Null (tests) ends it here as before.
    /// </summary>
    public Action<string>? ShowInRunningPrograms { get; set; }

    /// <summary>Ends every running copy of the program, after asking. Unsaved work in it is lost, so the question says so.</summary>
    private void EndProgram()
    {
        if (Selected is not { HasPath: true } row) return;
        if (ShowInRunningPrograms is { } show)
        {
            show(System.IO.Path.GetFileNameWithoutExtension(row.Path));
            return;
        }
        var running = new List<Process>();
        foreach (var p in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(row.Path)))
        {
            try
            {
                if (string.Equals(p.MainModule?.FileName, row.Path, StringComparison.OrdinalIgnoreCase)) running.Add(p);
                else p.Dispose();
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { running.Add(p); }
        }
        if (running.Count == 0)
        {
            Dialogs.Info($"{row.Name} isn't running right now.", "End Program");
            return;
        }
        if (!Dialogs.Delete($"End {row.Name} now ({running.Count} running)? Anything unsaved in it is lost.", "End Program")) return;
        int ended = 0;
        foreach (var p in running)
        {
            try { p.Kill(); ended++; }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }
            finally { p.Dispose(); }
        }
        ActivityLog.Write("Resource Watch", $"Ended {row.Name} ({ended} of {running.Count})");
        if (ended < running.Count)
        {
            if (Elevation.IsAdministrator) Dialogs.Error($"Windows didn't let {AppInfo.Name} end {running.Count - ended} of them.");
            else Elevation.OfferRestart($"Windows didn't let {AppInfo.Name} end {running.Count - ended} of them. Programs started as administrator can only be ended with administrator rights.");
        }
    }

    private void ClearHistory()
    {
        if (!Dialogs.Delete("Delete everything Resource Watch has recorded so far? Flags and charts start over.", "Clear History")) return;
        var n = ResourceWatchService.Watcher.History.Clear();
        ActivityLog.Write("Resource Watch", $"Cleared the history ({n} files)");
        _ = LoadAsync();
    }
}
