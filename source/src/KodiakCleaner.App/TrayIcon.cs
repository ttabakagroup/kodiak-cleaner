using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Util;
using System.Windows;

namespace KodiakCleaner.App;

/// <summary>
/// The icon by the clock: "Minimize to System Tray" and "Close to System Tray" hide the window there, and Always Show the Tray Icon
/// (Ted, 2026-12-06, on by default) keeps it the whole time Kodiak Cleaner runs. A left-click shows or hides the window (Ted, 2026-12-19).
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Window _window;
    private NativeTrayIcon? _icon;
    private System.Windows.Controls.ContextMenu? _menu;

    /// <summary>The main window's icon (Settings turns Always Show the Tray Icon on and off through it).</summary>
    public static TrayIcon? Current { get; private set; }

    public TrayIcon(Window window)
    {
        _window = window;
        _window.StateChanged += OnStateChanged;
        _window.Closing += OnClosing;
        Application.Current.Deactivated += OnAppDeactivated;
        Current = this;
        SyncWithSetting();
    }

    /// <summary>Shows the icon when Always Show the Tray Icon is on; when it's off, keeps it only while the window is hidden there.</summary>
    public void SyncWithSetting()
    {
        if (Settings.Current.AlwaysShowTrayIcon) Show();
        else if (_icon is not null && _window.IsVisible && _window.WindowState != WindowState.Minimized) _icon.Visible = false;
    }

    private bool _exiting;
    private bool _toldAboutTray;

    // Close to tray: the close button hides the window; Exit in the tray menu really quits.
    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_exiting || Application.Current.Dispatcher.HasShutdownStarted) return;
        var action = CloseActions.Decide(Settings.Current.CloseToTray, UpdateService.PendingVersion is not null);
        if (action == CloseAction.Exit) return;
        e.Cancel = true;
        if (action == CloseAction.InstallUpdate)
        {
            // A downloaded update installs now and Kodiak Cleaner opens again, like Exit in the tray menu (Ted, 2026-12-09).
            _window.Dispatcher.BeginInvoke(() =>
            {
                if (!MainWindow.ConfirmExit()) return; // something is still running and the person chose Keep Open
                _exiting = true;
                Application.Current.Shutdown();
            });
            return;
        }
        HideInTray();
        // Shown once ever, the first time the window goes to the tray, not once per session (Ted, 2026-12-18).
        if (!_toldAboutTray && !Settings.Current.TrayReminderShown && _icon is not null && Settings.Current.Notices.Shows(NoticeTopic.StillRunning))
        {
            _toldAboutTray = true;
            Settings.Current.TrayReminderShown = true;
            Settings.Current.Save();
            _icon.ShowBalloon(AppInfo.Name, $"{AppInfo.Name} is still running here. Right-click the icon and choose Exit to quit.", NoticeKind.Info);
            TakeDownLater(NoticeKind.Info);
        }
    }

    // Pressing the tray icon makes the taskbar the foreground window, so this is when Kodiak Cleaner stopped being in front.
    private void OnAppDeactivated(object? sender, EventArgs e) => _appDeactivated = Environment.TickCount;

    /// <summary>The window goes into the tray (Close to System Tray, or Clicking the Tray Icon set to Closes the Window).</summary>
    private void HideInTray()
    {
        Show();
        MainWindowSize.Hiding(_window);
        _window.Hide();
        IdleMemory.WindowHidden();
    }

    private WindowState _restoreState = WindowState.Normal;

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (_window.WindowState != WindowState.Minimized) _restoreState = _window.WindowState; // comes back maximized if it was
        if (_window.WindowState != WindowState.Minimized || !Settings.Current.MinimizeToTray) return;
        Show();
        MainWindowSize.Hiding(_window);
        _window.Hide();
        IdleMemory.WindowHidden();
    }

    private void Show()
    {
        if (_icon is not null) { _icon.Visible = true; return; }
        _icon = new NativeTrayIcon { Text = KodiakCleaner.Core.Util.InstallKinds.TrayTip(AppInfo.Name, AppInfo.VersionName, Integration.Kind) };
        _icon.SetIcon(TrayIconImages.AppIcon(), owned: true);
        _icon.Visible = true;
        // Ted (2026-12-05): the everyday jobs from the tray: open, run a clean, fix the registry, exit. Drawn in the app's own
        // scheme (Ted, 2026-12-06), with the same icons as the app's buttons.
        var menu = _menu = TrayMenu.Create(TrayMenuTheme.Current);
        TrayMenu.Add(menu, $"Open {AppInfo.Name}", "\uE8A7", Reopen);
        TrayMenu.Add(menu, "Show Running Tasks", "\uE9F5", ShowRunningTasks);
        TrayMenu.Line(menu);
        TrayMenu.Add(menu, "Run Cleaner Now", "\uE74D", () => Task.Run(AutoClean.RunFromTray));
        TrayMenu.Add(menu, "Fix Registry Issues Now", "\uE943", () => Task.Run(AutoClean.RunRegistry));
        TrayMenu.Line(menu);
        // One click checks, downloads, installs and opens Kodiak Cleaner again (Ted, 2026-12-10). The label follows the update
        // banner, so opening the menu mid-download shows how far it has got.
        var update = TrayMenu.Add(menu, TrayUpdate.CheckLabel, "\uE896", () => _ = CheckForUpdatesAsync());
        menu.Opened += (_, _) =>
        {
            var flow = UpdateFlow.Current;
            update.Header = TrayUpdate.Label(flow.Stage, flow.Progress, Integration.IsStore);
            update.IsEnabled = TrayUpdate.Step(flow.Stage, Integration.IsStore) != TrayUpdateStep.Wait;
        };
        TrayMenu.Line(menu);
        TrayMenu.Add(menu, "Exit", "\uE7E8", () =>
        {
            if (!MainWindow.ConfirmExit()) return; // something is still running and the person chose Keep Open
            _exiting = true;
            Application.Current.Shutdown();
        });
        var icon = _icon;
        // Left-click shows or hides the window, like a taskbar button (Ted, 2026-12-19); a double-click counts as one click.
        _icon.Click += () => LeftClicked(icon);
        _icon.RightClick += () =>
        {
            var steps = new SlowSteps(icon.LastClickTick);
            steps.MarkAt("waiting", icon.LastPressArrived); // press to Kodiak Cleaner hearing of it
            steps.Mark("button held");
            NativeTrayIcon.ShowMenu(menu);
            steps.Mark("opening");
            NoteIfSlow("The tray menu", steps);
        };
        PrepareMenuLater(menu);
        _icon.BalloonClicked += () => { var a = _onBalloonClick; OnBalloonClosed(); a?.Invoke(); };
        _icon.BalloonClosed += OnBalloonClosed;
    }

    /// <summary>
    /// Gets the tray menu ready a few seconds after start, once Kodiak Cleaner is idle, so the first right-click doesn't wait for it to be
    /// built (Ted, 2026-12-13: 3.4 s the first time after an update restart).
    /// </summary>
    private static void PrepareMenuLater(System.Windows.Controls.ContextMenu menu)
    {
        var wait = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(3) };
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            if (TrayMenuWindow.IsShowing(menu)) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { TrayMenu.Prepare(menu); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException)
            {
                ActivityLog.Write("Speed", "Couldn't get the tray menu ready: " + e.Message);
                return;
            }
            ActivityLog.Write("Speed", $"Got the tray menu ready in {clock.Elapsed.TotalSeconds:0.0} s");
        };
        wait.Start();
    }

    /// <summary>
    /// The tray menu's Check for Updates: asks the website, downloads what it finds with the banner showing its progress, checks it,
    /// then closes, installs and opens Kodiak Cleaner again. Something still running is asked about first (Keep Open waits for the
    /// next close). Each answer shows in Kodiak Cleaner's own pop-up by the clock (`TrayNoticeWindow`): "You're Up to Date" with the
    /// green checkmark (Ted, 2026-12-10), even while Windows' notifications are off.
    /// </summary>
    private static async Task CheckForUpdatesAsync()
    {
        var flow = UpdateFlow.Current;
        switch (TrayUpdate.Step(flow.Stage, Integration.IsStore))
        {
            case TrayUpdateStep.OpenStore:
                try { Shell.OpenUrl("ms-windows-store://downloadsandupdates"); } catch (System.ComponentModel.Win32Exception) { }
                return;
            case TrayUpdateStep.InstallNow:
                UpdateFlow.RestartToUpdate(ReopenAsNow());
                return;
            case TrayUpdateStep.Wait:
                return;
        }
        flow.Checking();
        UpdateCheckResult? result = null;
        try { result = await UpdateService.CheckAsync(); }
        finally { flow.CheckDone(result); }
        ActivityLog.Write("Updates", "Tray check: " + result.Message);
        if (!result.Available || result.Info is not { } info)
        {
            TrayNoticeWindow.Show(result.Kind, result.Message);
            return;
        }
        if (!UpdateService.CanInstall(info))
        {
            flow.Found(info, result.Message);
            TrayNoticeWindow.Show(NoticeKind.Info, UpdateBanner.Available(result.Message, false, AppInfo.Name));
            return;
        }
        var version = info.Version.ToString(3);
        TrayNoticeWindow.Show(NoticeKind.Info, TrayUpdate.Downloading(AppInfo.Name, version, AppInfo.ShortName));
        if (!await flow.DownloadAsync(info))
        {
            TrayNoticeWindow.Show(NoticeKind.Warning, flow.Text);
            return;
        }
        if (MainWindow.ConfirmExit()) UpdateService.InstallPendingNow(ReopenAsNow());
        else TrayNoticeWindow.Show(NoticeKind.Info, TrayUpdate.Waiting(AppInfo.Name, version, AppInfo.ShortName));
    }

    /// <summary>Start Kodiak Cleaner When Windows Starts with Start in the System Tray: the window stays hidden until opened.</summary>
    public void StartHidden()
    {
        _toldAboutTray = true; // the person chose this; no "still running" balloon
        Show();
        IdleMemory.WindowHidden();
    }

    private Action? _onBalloonClick;
    private System.Windows.Threading.DispatcherTimer? _balloonTimer;
    private bool _iconOnlyForBalloon;

    /// <summary>An update installed from the tray menu reopens Kodiak Cleaner the way it is now (in the tray stays in the tray).</summary>
    private static string ReopenAsNow() => Application.Current?.MainWindow is not { IsVisible: true } w ? "--tray"
        : w.WindowState == WindowState.Minimized ? "--minimized" : "--window";

    /// <summary>
    /// A Windows notification (Resource Watch alerts). Shown through the tray icon; when the icon isn't there (the window is open) it
    /// appears just for the notification and goes again afterwards. Clicking the notification runs <paramref name="onClick"/>.
    /// </summary>
    public void Notify(string title, string text, Action? onClick, NoticeTopic topic, NoticeKind kind = NoticeKind.Warning, bool asked = false)
    {
        if (!Settings.Current.Notices.Shows(topic, asked)) return; // Settings › General › Notifications
        if (_icon is null || !_icon.Visible)
        {
            Show();
            _iconOnlyForBalloon = _window.IsVisible;
        }
        _onBalloonClick = onClick;
        _icon!.ShowBalloon(title, text, kind);
        TakeDownLater(kind);
    }

    /// <summary>
    /// Windows decides how long its own notifications stay; one still up after the Notifications time is taken down (every notice,
    /// Ted 2026-12-11, the "still running here" one too).
    /// </summary>
    private void TakeDownLater(NoticeKind kind)
    {
        _balloonTimer?.Stop();
        if (Settings.Current.Notices.SecondsFor(kind) is > 0 and var seconds)
        {
            _balloonTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            _balloonTimer.Tick += (_, _) => { _balloonTimer?.Stop(); _icon?.HideBalloon(); };
            _balloonTimer.Start();
        }
    }

    private void OnBalloonClosed()
    {
        _onBalloonClick = null;
        if (_iconOnlyForBalloon && _window.IsVisible && _icon is not null && !Settings.Current.AlwaysShowTrayIcon) _icon.Visible = false;
        _iconOnlyForBalloon = false;
    }

    /// <summary>
    /// The person opens Kodiak Cleaner again (tray icon, Open in its menu, or starting it while it's in the tray): when the window was
    /// hidden or minimized it goes to Open To's page, with Running Tasks over it while something runs (Ted, 2026-12-09).
    /// </summary>
    public void Reopen() => Reopen(Environment.TickCount);

    /// <param name="clickTick">When the click happened (or a second start began), so a slow opening is timed from there.</param>
    public void Reopen(int clickTick)
    {
        bool wasAway = !_window.IsVisible || _window.WindowState == WindowState.Minimized;
        var steps = new SlowSteps(clickTick);
        steps.Mark("waiting");
        Restore();
        steps.Mark("showing");
        if (wasAway)
        {
            (_window as MainWindow)?.Returned();
            steps.Mark("page");
            NoteIfSlow("The window", steps);
        }
    }

    private int? _lastLeftClick;
    private int? _appDeactivated;
    private System.Windows.Threading.DispatcherTimer? _clickWait;
    private (bool Visible, bool Minimized, bool InFront, int ClickTick) _firstClick;

    /// <summary>
    /// A left-click on the tray icon, as Settings > General > System Tray says (Ted, 2026-12-19): by default an open window in front
    /// minimizes and a hidden, minimized or covered one comes forward, and a double-click counts as one click. When Double-Clicking the
    /// Tray Icon does something else, a click waits Windows' double-click time to see whether a second one follows.
    /// </summary>
    private void LeftClicked(NativeTrayIcon icon)
    {
        var now = Environment.TickCount;
        bool activeNow = Application.Current.Windows.OfType<Window>().Any(w => w.IsActive && w.IsVisible);
        var state = (_window.IsVisible, _window.WindowState == WindowState.Minimized,
            TrayClick.WasInFront(activeNow, _appDeactivated, icon.LastPressArrived), icon.LastClickTick);
        var s = Settings.Current;
        if (!TrayClick.WaitsForDoubleClick(s.TrayClick, s.TrayDoubleClick))
        {
            long sinceLast = _lastLeftClick is int last ? SlowOpen.Elapsed(last, now) : -1;
            if (TrayClick.IsSecondClick(sinceLast, NativeTrayIcon.DoubleClickTime)) return;
            _lastLeftClick = now;
            Act(s.TrayClick, state);
            return;
        }
        if (_clickWait is { IsEnabled: true })
        {
            _clickWait.Stop(); // the second click: the double-click's job, judged by how things were at the first click
            Act(s.TrayDoubleClick, _firstClick);
            return;
        }
        _firstClick = state;
        _clickWait ??= new System.Windows.Threading.DispatcherTimer();
        _clickWait.Interval = TimeSpan.FromMilliseconds(NativeTrayIcon.DoubleClickTime);
        _clickWait.Tick -= ClickWaitOver;
        _clickWait.Tick += ClickWaitOver;
        _clickWait.Start();
    }

    private void ClickWaitOver(object? sender, EventArgs e)
    {
        _clickWait?.Stop();
        Act(Settings.Current.TrayClick, _firstClick);
    }

    private void Act(TrayClickDoes does, (bool Visible, bool Minimized, bool InFront, int ClickTick) at)
    {
        switch (TrayClick.Resolve(does, at.Visible, at.Minimized, at.InFront))
        {
            case TrayClickAction.Show: Reopen(at.ClickTick); break;
            case TrayClickAction.Close: HideInTray(); break; // into the tray, never quits
            case TrayClickAction.Minimize: _window.WindowState = WindowState.Minimized; break; // OnStateChanged hides it in the tray with Minimize to System Tray
            case TrayClickAction.RunCleaner: Task.Run(AutoClean.RunFromTray); break;
        }
    }

    /// <summary>Times each part of opening something, from the click (Ted, 2026-12-11), so a slow one shows in the log where the time went.</summary>
    private sealed class SlowSteps(int start)
    {
        private int _last = start;
        public int Start { get; } = start;
        public List<(string Part, long Ms)> Parts { get; } = new();

        public void Mark(string part) => MarkAt(part, Environment.TickCount);

        public void MarkAt(string part, int tick)
        {
            Parts.Add((part, SlowOpen.Elapsed(_last, tick)));
            _last = tick;
        }
    }

    /// <summary>
    /// Once what was clicked has been laid out and drawn, writes how long it took to the activity log if it was slow (over 1 s), so
    /// a slow tray menu or window shows in the log with its time (Ted, 2026-12-11).
    /// </summary>
    private void NoteIfSlow(string what, SlowSteps steps)
    {
        _window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            steps.Mark("laying out");
            // Then the first frame drawn after it (one frame only: the handler takes itself off at once).
            void Drawn(object? s, EventArgs e)
            {
                System.Windows.Media.CompositionTarget.Rendering -= Drawn;
                steps.Mark("drawing");
                var total = SlowOpen.Elapsed(steps.Start, Environment.TickCount);
                if (SlowOpen.Line(what, total, steps.Parts) is { } line) ActivityLog.Write("Speed", line);
            }
            System.Windows.Media.CompositionTarget.Rendering += Drawn;
        });
    }

    /// <summary>The tray menu's Show Running Tasks: the window, with the pop-up over it.</summary>
    private void ShowRunningTasks()
    {
        Restore();
        (_window as MainWindow)?.ShowRunningTasks();
    }

    public void Restore()
    {
        IdleMemory.WindowShown();
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = _restoreState;
        MainWindowSize.Returned(_window); // the same place, size and snapped edges as when it went to the tray (Ted, 2026-12-15)
        _window.Activate();
        if (_icon is not null && !Settings.Current.AlwaysShowTrayIcon) _icon.Visible = false;
    }

    public void Dispose()
    {
        if (Current == this) Current = null;
        _window.StateChanged -= OnStateChanged;
        _window.Closing -= OnClosing;
        if (Application.Current is { } app) app.Deactivated -= OnAppDeactivated;
        if (_menu is not null) TrayMenuWindow.Close(_menu);
        if (_icon is null) return;
        _icon.Dispose();
    }
}
