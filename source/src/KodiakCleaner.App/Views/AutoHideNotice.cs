using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Makes a notice hide by itself (Ted, 2026-12-10; every notice, 2026-12-11) after Settings › General › Notifications' time (2 minutes
/// unless changed, 10 seconds to 1 hour; Until I Restart Kodiak Cleaner and Never Hide Them turn it off, and Keep Warnings Until I Close
/// Them does for warnings). The time runs from when the notice appears, also while Kodiak Cleaner is in the tray or minimized (Ted,
/// 2026-12-11); it only waits while someone is reading it (the pointer moved onto it in the last 15 s) or it must stay. A new or
/// changed notice starts again. With Clear Notices When the Window Closes or Minimizes on (the default), every notice goes as the
/// window does (<see cref="WindowWentAway"/>). Its one-second timer runs only while a notice is up.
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

    /// <param name="notice">The notice itself; its own Visibility tells when it's up.</param>
    /// <param name="hide">What Dismiss does.</param>
    /// <param name="mayHide">False while the notice must stay (an update downloading); the time waits.</param>
    /// <param name="kind">What the notice is (Keep Warnings Until I Close Them); Info when not given.</param>
    public AutoHideNotice(FrameworkElement notice, Action hide, Func<bool>? mayHide = null, Func<NoticeKind>? kind = null)
    {
        _notice = notice;
        _hide = hide;
        _mayHide = mayHide ?? (() => true);
        _kind = kind ?? (() => NoticeKind.Info);
        _timer = new DispatcherTimer(DispatcherPriority.Background, notice.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
        // The time runs from when the notice appears, whether or not the window is on screen (Ted, 2026-12-11: the banner "should
        // disappear after the default two-minute interval" and "when minimized to the tray"), so it follows the notice's own
        // Visibility, not IsVisible (which is false while the window is in the tray or minimized).
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, notice.GetType())
            .AddValueChanged(notice, (_, _) => { if (IsUp) Restart(); else _timer.Stop(); });
        notice.MouseMove += (_, _) => _pointerMoved = DateTime.UtcNow;
        notice.MouseEnter += (_, _) => _pointerMoved = DateTime.UtcNow;
        if (IsUp) _timer.Start();
        lock (All) { All.RemoveAll(w => !w.TryGetTarget(out _)); All.Add(new(this)); }
    }

    private bool IsUp => _notice.Visibility == Visibility.Visible;
    private DateTime _pointerMoved = DateTime.MinValue;

    /// <summary>The pointer is on the notice and was moved there lately: someone is reading it. A pointer left resting there doesn't hold it.</summary>
    private bool BeingRead => _notice.IsMouseOver && DateTime.UtcNow - _pointerMoved < PointerRest;

    /// <summary>How long a pointer resting on a notice keeps it up.</summary>
    public static readonly TimeSpan PointerRest = TimeSpan.FromSeconds(15);

    /// <summary>The notice is gone for good (its pop-up closed): stop counting.</summary>
    public void Stop() => _timer.Stop();

    /// <summary>The notice changed: count from the start again.</summary>
    public void Restart()
    {
        _countdown.Restart();
        if (_hiding) { _notice.BeginAnimation(UIElement.OpacityProperty, null); _hiding = false; }
        if (IsUp) _timer.Start();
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
        if (!IsUp) { _timer.Stop(); return; }
        bool paused = BeingRead || !_mayHide();
        if (!_countdown.Tick(_timer.Interval.TotalSeconds, paused, Settings.Current.Notices.SecondsFor(_kind()))) return;
        _timer.Stop();
        _countdown.Restart();
        if (!Motion.Instance.Enabled || !_notice.IsVisible) { _hide(); return; }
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
