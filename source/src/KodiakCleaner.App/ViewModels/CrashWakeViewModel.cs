using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>A device that may wake the PC, with its switch (turning it off runs powercfg /devicedisablewake).</summary>
public sealed class WakeDeviceRow(WakeDevice device, Func<WakeDeviceRow, bool, Task> change) : ObservableObject
{
    public string Name { get; } = device.Name;
    private bool _canWake = device.CanWake;
    /// <summary>Bound to the row's switch: changing it asks Windows; it flips back when Windows refuses.</summary>
    public bool CanWake
    {
        get => _canWake;
        set { if (_canWake != value) _ = change(this, value); }
    }
    internal void Show(bool canWake) { _canWake = canWake; OnPropertyChanged(nameof(CanWake)); }
}

/// <summary>
/// Crash and Wake History (Ted, 2026-12-15): blue screens, unexpected shutdowns and program crashes, then sleep, wake and what woke the
/// PC, and what keeps it awake now, from Windows' own logs and powercfg. One button reads it all; Advanced picks how far back and turns
/// devices' wake permission off or on.
/// </summary>
public sealed class CrashWakeViewModel : ObservableObject, ILoadOnFirstVisit
{
    public CrashWakeViewModel()
    {
        CheckCommand = new RelayCommand(() => LoadAsync(report: true), () => !IsBusy);
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open(ReportsTool));
        LogLookBack.Changed += OnLookBackChanged;
        CrashView = CollectionViewSource.GetDefaultView(Events);
        CrashView.Filter = o => o is CrashEvent e && ShowCrashes == e.IsCrash && (ShowProgramCrashes || e.Kind is not (CrashKind.ProgramCrash or CrashKind.ProgramHang));
    }

    public ObservableCollection<CrashEvent> Events { get; } = new();
    public ICollectionView CrashView { get; }
    public ObservableCollection<AwakeRequest> Awake { get; } = new();
    public ObservableCollection<WakeDeviceRow> Devices { get; } = new();
    public ObservableCollection<string> WakeTimers { get; } = new();
    public ICommand CheckCommand { get; }
    public ICommand OpenReportsCommand { get; }
    /// <summary>Opens the Troubleshooter, which finds the likely cause from the same logs (Ted, 2026-12-26).</summary>
    public ICommand FindCauseCommand { get; } = new RelayCommand(() => (System.Windows.Application.Current as App)?.ShowPage("troubleshoot"));
    private const string Tool = "Crash and Wake History";
    /// <summary>Reports go with the Troubleshooter's, the owner of reading Windows' logs (Ted, 2026-12-26), so one folder has them all.</summary>
    private const string ReportsTool = "Troubleshooter";

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private string _eventsEmpty = "Crashes, shutdowns, sleeps and wakes from the chosen days show here after Check Now.";
    /// <summary>The list's empty message: before a check it says how to fill it; after one, that nothing was logged (audit 2026-12-15).</summary>
    public string EventsEmpty { get => _eventsEmpty; private set => Set(ref _eventsEmpty, value); }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private string _lastWake = "";
    /// <summary>powercfg /lastwake in plain words.</summary>
    public string LastWake { get => _lastWake; private set => Set(ref _lastWake, value); }

    private string _awakeNote = "";
    public string AwakeNote { get => _awakeNote; private set => Set(ref _awakeNote, value); }

    private bool _showAdvanced;
    public bool ShowAdvanced { get => _showAdvanced; set => Set(ref _showAdvanced, value); }

    private bool _hasChecked;
    /// <summary>A check has run, so the results show (nothing below Check Now until then, as the Troubleshooter; Ted, 2026-12-24).</summary>
    public bool HasChecked { get => _hasChecked; private set => Set(ref _hasChecked, value); }

    // Crashes | Sleep and Wake | Keeping It Awake
    private string _tab = "crashes";
    public bool ShowCrashes { get => _tab == "crashes"; set { if (value) Tab("crashes"); } }
    public bool ShowSleep { get => _tab == "sleep"; set { if (value) Tab("sleep"); } }
    public bool ShowAwake { get => _tab == "awake"; set { if (value) Tab("awake"); } }
    public bool ShowEvents => _tab != "awake";

    private void Tab(string key)
    {
        _tab = key;
        foreach (var p in new[] { nameof(ShowCrashes), nameof(ShowSleep), nameof(ShowAwake), nameof(ShowEvents) }) OnPropertyChanged(p);
        CrashView.Refresh();
    }

    // Shared with the Troubleshooter, which reads the same logs (LogLookBack, one job, one owner: Ted, 2026-12-26).
    /// <summary>How far back the logs are read: 1, 7, 30 or 90 days.</summary>
    public int Days { get => LogLookBack.Days; set { if (value == Days) return; LogLookBack.Days = value; _ = LoadAsync(report: true); } }
    public bool Days1 { get => Days == 1; set { if (value) Days = 1; } }
    public bool Days7 { get => Days == 7; set { if (value) Days = 7; } }
    public bool Days30 { get => Days == 30; set { if (value) Days = 30; } }
    public bool Days90 { get => Days == 90; set { if (value) Days = 90; } }
    private void OnLookBackChanged() { foreach (var p in new[] { nameof(Days), nameof(Days1), nameof(Days7), nameof(Days30), nameof(Days90) }) OnPropertyChanged(p); }

    private bool _showProgramCrashes = ToolMemory.Get("crashwake.programcrashes", true);
    public bool ShowProgramCrashes { get => _showProgramCrashes; set { if (Set(ref _showProgramCrashes, value)) { ToolMemory.Put("crashwake.programcrashes", value); CrashView.Refresh(); } } }

    private bool _loaded;
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        // Opening a tool doesn't scan; only its button does (Ted, 2026-12-23 22:43Z: "only scan when you click the button").
        if (Summary.Length == 0) Summary = "Press Check Now to read the PC's crashes, sudden shutdowns, sleeps and wakes.";
    }

    /// <param name="report">Save a report (Check What Happened and a new look-back; not the read when the page opens).</param>
    private async Task LoadAsync(bool report = false)
    {
        if (IsBusy) return;
        IsBusy = true;
        HasChecked = true;
        using var task = BackgroundTasks.Start(this, "Reading Crash and Wake History");
        try
        {
            int days = Days;
            var (events, requests, devices, timers, lastWake) = await Task.Run(async () =>
            {
                // Seven reads; each one done moves the filling progress on (Ted, 2026-12-24).
                const int reads = 7;
                var done = 0;
                async Task<string> Read(string exe, string[] args)
                {
                    try { return await ReadTool(exe, args); }
                    finally { task.Step(++done, reads); }
                }
                var sys = await Read("wevtutil.exe", CrashHistory.SystemQuery(days));
                var app = await Read("wevtutil.exe", CrashHistory.ApplicationQuery(days));
                var ev = CrashHistory.Parse(sys).Concat(CrashHistory.Parse(app)).OrderByDescending(e => e.When).ToList();
                var req = Elevation.IsAdministrator ? CrashHistory.ParseRequests(await Read("powercfg.exe", ["/requests"])) : [];
                if (!Elevation.IsAdministrator) task.Step(++done, reads);
                var dev = CrashHistory.Devices(CrashHistory.ParseDevices(await Read("powercfg.exe", ["/devicequery", "wake_programmable"])),
                                               CrashHistory.ParseDevices(await Read("powercfg.exe", ["/devicequery", "wake_armed"])));
                var tim = (await Read("powercfg.exe", ["/waketimers"])).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                var last = (await Read("powercfg.exe", ["/lastwake"])).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                return (ev, req, dev, tim, last);
            });
            Events.Clear();
            foreach (var e in events) Events.Add(e);
            Awake.Clear();
            foreach (var r in requests) Awake.Add(r);
            Devices.Clear();
            foreach (var d in devices) Devices.Add(new WakeDeviceRow(d, ChangeWakeAsync));
            WakeTimers.Clear();
            foreach (var t in timers) WakeTimers.Add(t);
            LastWake = lastWake.Count == 0 ? "" : "Last wake: " + string.Join(" ", lastWake.Skip(1).Take(4));
            Summary = CrashHistory.Summary(events, days);
            EventsEmpty = $"Nothing of this kind was logged in the last {days} days. Choose more days in Advanced to look further back.";
            AwakeNote = !Elevation.IsAdministrator ? "Windows lists what keeps the PC awake only to administrators."
                : requests.Count == 0 ? "Nothing is keeping the PC or the screen awake right now." : "";
            CrashView.Refresh();
            if (report)
                ToolReports.Save(ReportsTool, "Crash and Wake Check Now", CrashHistory.ReportLines($"{Summary} (last {days} days)", LastWake, events, requests, devices, timers));
        }
        finally { IsBusy = false; }
    }

    private const string PowerCfg = "powercfg.exe";

    private static async Task<string> ReadTool(string exe, string[] args)
    {
        try
        {
            var r = await IntegrityCheck.RunAsync(exe, args, new Progress<string>(), new Progress<int>(), CancellationToken.None);
            return string.Join("\n", r.Lines);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { return ""; }
    }

    private async Task ChangeWakeAsync(WakeDeviceRow row, bool canWake)
    {
        if (!Elevation.IsAdministrator)
        {
            row.Show(!canWake); // put the switch back
            Elevation.OfferRestart("Changing which devices can wake the PC needs administrator rights.");
            return;
        }
        var r = await IntegrityCheck.RunAsync(PowerCfg, [canWake ? "/deviceenablewake" : "/devicedisablewake", row.Name],
            new Progress<string>(), new Progress<int>(), CancellationToken.None);
        if (r.ExitCode == 0)
        {
            row.Show(canWake);
            ActivityLog.Write("Crash and Wake History", $"{row.Name}: {(canWake ? "may wake the PC again" : "can no longer wake the PC")}");
        }
        else
        {
            row.Show(!canWake);
            Summary = $"Windows didn't change {row.Name}: " + (r.Lines.LastOrDefault(l => l.Trim().Length > 0) ?? $"code {r.ExitCode}");
        }
    }
}
