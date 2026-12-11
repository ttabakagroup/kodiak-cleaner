using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Makes a notice hide by itself (Ted, 2026-12-10; every notice, 2026-12-11) after Settings › General › Notifications' time (2 minutes
/// unless changed, 10 seconds to 1 hour; Until I Restart Kodiak Cleaner and Never Hide Them turn it off, and Keep Warnings Until I Close
/// Them does for warnings). The time only counts while the notice can be seen: not while Kodiak Cleaner is hidden or minimized, and not
/// while the mouse is over the notice or the keyboard is in it. A new or changed notice starts again. With Clear Notices When the
/// Window Closes or Minimizes on, every notice goes as the window does (<see cref="WindowWentAway"/>). Its one-second timer runs only
/// while the notice is on screen.
/// </summary>
public sealed class AutoHideNotice
{
    private static readonly List<WeakReference<AutoHideNotice>> All = new();

    /// <summary>Notices that aren't a bar (the update status line) clear themselves here when the window goes away.</summary>
    public static event Action? Away;

    private readonly FrameworkElement _notice;
    private readonly Action _hide;
    private readonly Func<bool> _mayHide;
    private readonly Func<NoticeKind> _kind;
    private readonly NoticeCountdown _countdown = new();
    private readonly DispatcherTimer _timer;
    private bool _hiding;

    /// <param name="notice">The notice itself; its visibility tells when it shows.</param>
    /// <param name="hide">What Dismiss does.</param>
    /// <param name="mayHide">False while the notice must stay (an update downloading); the time waits.</param>
    /// <param name="kind">What the notice is (Keep Warnings Until I Close Them); Info when not given.</param>
    /// <param name="restartWhenShown">
    /// False for a line on a page (the update status on About): coming back to the page doesn't start its time again, only a change does.
    /// </param>
    public AutoHideNotice(FrameworkElement notice, Action hide, Func<bool>? mayHide = null, Func<NoticeKind>? kind = null, bool restartWhenShown = true)
    {
        _notice = notice;
        _hide = hide;
        _mayHide = mayHide ?? (() => true);
        _kind = kind ?? (() => NoticeKind.Info);
        _timer = new DispatcherTimer(DispatcherPriority.Background, notice.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
        notice.IsVisibleChanged += (_, _) =>
        {
            if (notice.IsVisible) { if (restartWhenShown) Restart(); _timer.Start(); }
            else _timer.Stop();
        };
        lock (All) { All.RemoveAll(w => !w.TryGetTarget(out _)); All.Add(new(this)); }
    }

    /// <summary>The notice changed: count from the start again.</summary>
    public void Restart()
    {
        _countdown.Restart();
        if (_hiding) { _notice.BeginAnimation(UIElement.OpacityProperty, null); _hiding = false; }
        if (_notice.IsVisible) _timer.Start();
    }

    /// <summary>
    /// The main window went to the tray or was minimized: with Clear Notices When the Window Closes or Minimizes on (Ted, 2026-12-11),
    /// every notice that may go goes now, as if Dismiss had been clicked.
    /// </summary>
    public static void WindowWentAway()
    {
        if (!Settings.Current.Notices.ClearWhenAway) return;
        Away?.Invoke();
        List<AutoHideNotice> live;
        lock (All) live = All.Select(w => w.TryGetTarget(out var n) ? n : null).OfType<AutoHideNotice>().ToList();
        foreach (var n in live)
            if (n._mayHide()) n.HideNow();
    }

    private void HideNow()
    {
        _timer.Stop();
        _countdown.Restart();
        if (_hiding) { _notice.BeginAnimation(UIElement.OpacityProperty, null); _hiding = false; }
        _hide();
    }

    private void Tick()
    {
        if (_hiding) return;
        var window = Window.GetWindow(_notice);
        bool paused = !_notice.IsVisible || _notice.IsMouseOver || _notice.IsKeyboardFocusWithin || !_mayHide()
            || window is not { IsVisible: true, WindowState: not WindowState.Minimized };
        if (!_countdown.Tick(_timer.Interval.TotalSeconds, paused, Settings.Current.Notices.SecondsFor(_kind()))) return;
        _timer.Stop();
        _countdown.Restart();
        if (!Motion.Instance.Enabled) { _hide(); return; }
        // A short fade, then the notice goes exactly as Dismiss would take it.
        _hiding = true;
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(250)) { FillBehavior = FillBehavior.Stop };
        fade.Completed += (_, _) =>
        {
            if (!_hiding) return; // the notice changed while it faded
            _hiding = false;
            _hide();
        };
        _notice.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}
