using KodiakCleaner.Core.Updates;
using System.Windows;
using WinForms = System.Windows.Forms;

namespace KodiakCleaner.App;

/// <summary>
/// The icon by the clock: "Minimize to System Tray" and "Close to System Tray" hide the window there, and Always Show the Tray Icon
/// (Ted, 2026-12-06, on by default) keeps it the whole time Kodiak Cleaner runs. A click brings the window forward.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Window _window;
    private WinForms.NotifyIcon? _icon;

    /// <summary>The main window's icon (Settings turns Always Show the Tray Icon on and off through it).</summary>
    public static TrayIcon? Current { get; private set; }

    public TrayIcon(Window window)
    {
        _window = window;
        _window.StateChanged += OnStateChanged;
        _window.Closing += OnClosing;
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
        Show();
        _window.Hide();
        IdleMemory.WindowHidden();
        if (!_toldAboutTray && _icon is not null)
        {
            _toldAboutTray = true;
            _icon.ShowBalloonTip(4000, AppInfo.Name, $"{AppInfo.Name} is still running here. Right-click the icon and choose Exit to quit.", WinForms.ToolTipIcon.None);
        }
    }

    private WindowState _restoreState = WindowState.Normal;

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (_window.WindowState != WindowState.Minimized) _restoreState = _window.WindowState; // comes back maximized if it was
        if (_window.WindowState != WindowState.Minimized || !Settings.Current.MinimizeToTray) return;
        Show();
        _window.Hide();
        IdleMemory.WindowHidden();
    }

    private void Show()
    {
        if (_icon is not null) { _icon.Visible = true; return; }
        _icon = new WinForms.NotifyIcon
        {
            Text = AppInfo.Name,
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Integration.ExePath),
            Visible = true,
            ContextMenuStrip = TrayMenu.Create(TrayMenuTheme.Current),
        };
        // Ted (2026-12-05): the everyday jobs from the tray: open, run a clean, fix the registry, exit. Drawn in the app's own
        // scheme (Ted, 2026-12-06), with the same icons as the app's buttons.
        var menu = _icon.ContextMenuStrip;
        TrayMenu.Add(menu, $"Open {AppInfo.Name}", "\uE8A7", Reopen);
        TrayMenu.Add(menu, "Show Running Tasks", "\uE9F5", ShowRunningTasks);
        TrayMenu.Line(menu);
        TrayMenu.Add(menu, "Run Cleaner Now", "\uE74D", () => Task.Run(AutoClean.RunFromTray));
        TrayMenu.Add(menu, "Fix Registry Issues Now", "\uE943", () => Task.Run(AutoClean.RunRegistry));
        TrayMenu.Line(menu);
        TrayMenu.Add(menu, "Exit", "\uE7E8", () =>
        {
            if (!MainWindow.ConfirmExit()) return; // something is still running and the person chose Keep Open
            _exiting = true;
            Application.Current.Shutdown();
        });
        _icon.MouseClick += (_, e) => { if (e.Button == WinForms.MouseButtons.Left) Reopen(); };
        _icon.DoubleClick += (_, _) => Reopen();
        _icon.BalloonTipClicked += (_, _) => { var a = _onBalloonClick; OnBalloonClosed(); a?.Invoke(); };
        _icon.BalloonTipClosed += (_, _) => OnBalloonClosed();
    }

    /// <summary>Start Kodiak Cleaner When Windows Starts with Start in the System Tray: the window stays hidden until opened.</summary>
    public void StartHidden()
    {
        _toldAboutTray = true; // the person chose this; no "still running" balloon
        Show();
        IdleMemory.WindowHidden();
    }

    private Action? _onBalloonClick;
    private bool _iconOnlyForBalloon;

    /// <summary>
    /// A Windows notification (Resource Watch alerts). Shown through the tray icon; when the icon isn't there (the window is open) it
    /// appears just for the notification and goes again afterwards. Clicking the notification runs <paramref name="onClick"/>.
    /// </summary>
    public void Notify(string title, string text, Action? onClick)
    {
        if (_icon is null || !_icon.Visible)
        {
            Show();
            _iconOnlyForBalloon = _window.IsVisible;
        }
        _onBalloonClick = onClick;
        _icon!.ShowBalloonTip(10000, title, text, WinForms.ToolTipIcon.Warning);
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
    public void Reopen()
    {
        bool wasAway = !_window.IsVisible || _window.WindowState == WindowState.Minimized;
        Restore();
        if (wasAway) (_window as MainWindow)?.Returned();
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
        _window.Activate();
        if (_icon is not null && !Settings.Current.AlwaysShowTrayIcon) _icon.Visible = false;
    }

    public void Dispose()
    {
        if (Current == this) Current = null;
        _window.StateChanged -= OnStateChanged;
        _window.Closing -= OnClosing;
        if (_icon is null) return;
        _icon.Visible = false;
        _icon.Dispose();
    }
}
