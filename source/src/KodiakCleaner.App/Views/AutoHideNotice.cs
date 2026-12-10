using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Makes a dismissible notice bar hide by itself (Ted, 2026-12-10) after Settings › General › Notifications' time (2 minutes unless
/// changed; Until I Close Them turns it off). The time only counts while the notice can be seen: not while Kodiak Cleaner is hidden
/// or minimized, and not while the mouse is over the notice or the keyboard is in it. A new or changed notice starts again.
/// Its one-second timer runs only while the notice is on screen.
/// </summary>
public sealed class AutoHideNotice
{
    private readonly FrameworkElement _notice;
    private readonly Action _hide;
    private readonly Func<bool> _mayHide;
    private readonly NoticeCountdown _countdown = new();
    private readonly DispatcherTimer _timer;
    private bool _hiding;

    /// <param name="notice">The bar itself; its visibility tells when it shows.</param>
    /// <param name="hide">What Dismiss does.</param>
    /// <param name="mayHide">False while the notice must stay (an update downloading); the time waits.</param>
    public AutoHideNotice(FrameworkElement notice, Action hide, Func<bool>? mayHide = null)
    {
        _notice = notice;
        _hide = hide;
        _mayHide = mayHide ?? (() => true);
        _timer = new DispatcherTimer(DispatcherPriority.Background, notice.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
        notice.IsVisibleChanged += (_, _) =>
        {
            if (notice.IsVisible) { Restart(); _timer.Start(); }
            else _timer.Stop();
        };
    }

    /// <summary>The notice changed: count from the start again.</summary>
    public void Restart()
    {
        _countdown.Restart();
        if (_hiding) { _notice.BeginAnimation(UIElement.OpacityProperty, null); _hiding = false; }
        if (_notice.IsVisible) _timer.Start();
    }

    private void Tick()
    {
        if (_hiding) return;
        var window = Window.GetWindow(_notice);
        bool paused = !_notice.IsVisible || _notice.IsMouseOver || _notice.IsKeyboardFocusWithin || !_mayHide()
            || window is not { IsVisible: true, WindowState: not WindowState.Minimized };
        if (!_countdown.Tick(_timer.Interval.TotalSeconds, paused, Settings.Current.NoticeSeconds)) return;
        _timer.Stop();
        if (!Motion.Instance.Enabled) { _hide(); return; }
        // A short fade, then the bar goes exactly as Dismiss would take it.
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
