using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using KodiakCleaner.App.ViewModels;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Check for Updates as one button that shows what it is doing in its own space (Ted, 2026-12-06: "make the button more animated
/// while it checks... a progress indicator along the edge as it downloads... everything stays in its own place"). Its width never
/// changes (set where it is used), so a longer label never moves anything. While checking, the arrows turn and a soft fill sweeps
/// across; while an update downloads, a line runs round the button's edge as far as the download has got; up to date, the arrows
/// become a tick that springs in. The turning and the sweep run only while checking and while the button is on screen, and not at
/// all with animations off (<see cref="Motion.Enabled"/>): then the button still says what it's doing, and the edge still fills.
/// </summary>
public sealed class UpdateButton : Button
{
    public static readonly DependencyProperty PhaseProperty = DependencyProperty.Register(nameof(Phase), typeof(UpdatePhase), typeof(UpdateButton),
        new PropertyMetadata(UpdatePhase.Idle, (d, e) => ((UpdateButton)d).PhaseChanged((UpdatePhase)e.OldValue)));

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(nameof(Progress), typeof(double), typeof(UpdateButton),
        new PropertyMetadata(0.0, (d, _) => ((UpdateButton)d).DrawEdge()));

    /// <summary>The glyph the button shows now (arrows, download arrow, tick, restart).</summary>
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(UpdateButton),
        new PropertyMetadata(Sync));

    public UpdatePhase Phase { get => (UpdatePhase)GetValue(PhaseProperty); set => SetValue(PhaseProperty, value); }
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public string Glyph { get => (string)GetValue(GlyphProperty); private set => SetValue(GlyphProperty, value); }

    internal const string Sync = "", Download = "", Tick = "", Restart = "";

    private FrameworkElement? _icon, _sweep;
    private Rectangle? _edge;
    private readonly RotateTransform _turn = new();
    /// <summary>The download arrow dropping while an update downloads (Ted, 2026-12-10).</summary>
    private readonly TranslateTransform _drop = new();
    private readonly TransformGroup _moves = new();
    private readonly ScaleTransform _fill = new(0, 1);

    public UpdateButton()
    {
        _moves.Children.Add(_turn);
        _moves.Children.Add(_drop);
        IsVisibleChanged += (_, _) => Loop();
        Unloaded += (_, _) => Loop();
        Loaded += (_, _) => { Loop(); DrawEdge(); };
        SizeChanged += (_, _) => DrawEdge();
        Motion.Instance.PropertyChanged += (_, _) => Dispatcher.BeginInvoke(Loop);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _icon = GetTemplateChild("Icon") as FrameworkElement;
        _sweep = GetTemplateChild("Sweep") as FrameworkElement;
        _edge = GetTemplateChild("Edge") as Rectangle;
        if (_icon is not null) { _icon.RenderTransformOrigin = new Point(0.5, 0.5); _icon.RenderTransform = _moves; }
        if (_sweep is not null) { _sweep.RenderTransformOrigin = new Point(0, 0.5); _sweep.RenderTransform = _fill; }
        PhaseChanged(Phase);
    }

    private void PhaseChanged(UpdatePhase was)
    {
        Glyph = Phase switch
        {
            UpdatePhase.Downloading => Download,
            UpdatePhase.Current => Tick,
            UpdatePhase.Ready => Restart,
            _ => Sync,
        };
        Loop();
        DrawEdge();
        // The tick (and the restart arrow once the download is in) springs in once.
        if (Phase is UpdatePhase.Current or UpdatePhase.Ready && was != Phase && _icon is not null && Motion.Instance.Enabled && IsVisible)
        {
            var pop = new ScaleTransform(0.4, 0.4);
            _icon.RenderTransform = pop;
            var grow = new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(360)) { EasingFunction = MotionFx.Glide };
            grow.Completed += (_, _) => { if (_icon.RenderTransform == pop) _icon.RenderTransform = _moves; };
            pop.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            pop.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        }
    }

    /// <summary>
    /// The only repeating motions: while checking, the arrows turn and a soft fill sweeps across; while an update downloads (from
    /// this button, the update banner or the automatic check), the download arrow keeps dropping into place and the same soft
    /// sweep runs under the edge line (Ted, 2026-12-10: "animates, indicating that a new build is being downloaded"). On only
    /// while on screen with animations on, removed (not paused) otherwise.
    /// </summary>
    private void Loop()
    {
        bool on = IsLoaded && IsVisible && Motion.Instance.Enabled;
        bool checking = on && Phase == UpdatePhase.Checking;
        bool downloading = on && Phase == UpdatePhase.Downloading;
        if (checking)
            _turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever });
        else
        {
            _turn.BeginAnimation(RotateTransform.AngleProperty, null);
            _turn.Angle = 0;
        }
        if (downloading)
        {
            var drop = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromMilliseconds(1100) };
            drop.KeyFrames.Add(new DiscreteDoubleKeyFrame(-5, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            drop.KeyFrames.Add(new EasingDoubleKeyFrame(1.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(650)), MotionFx.Soft));
            drop.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900)), MotionFx.Soft));
            drop.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1100))));
            _drop.BeginAnimation(TranslateTransform.YProperty, drop);
            _icon?.BeginAnimation(OpacityProperty, Blink());
        }
        else
        {
            _drop.BeginAnimation(TranslateTransform.YProperty, null);
            _drop.Y = 0;
            _icon?.BeginAnimation(OpacityProperty, null);
        }
        if (checking || downloading)
        {
            var sweep = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromMilliseconds(1400) };
            sweep.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            sweep.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1100)), MotionFx.Soft));
            sweep.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1400))));
            _fill.BeginAnimation(ScaleTransform.ScaleXProperty, sweep);
            _sweep?.BeginAnimation(OpacityProperty, Fade());
        }
        else
        {
            _fill.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _sweep?.BeginAnimation(OpacityProperty, null);
            // With animations off the check still shows: a still, half-filled button.
            _fill.ScaleX = Phase == UpdatePhase.Checking ? 0.5 : 0;
        }
    }

    /// <summary>The arrow fades in as it drops in, so the motion reads as "coming down".</summary>
    private static DoubleAnimationUsingKeyFrames Blink()
    {
        var a = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromMilliseconds(1100) };
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.2, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400))));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1100))));
        return a;
    }

    private static DoubleAnimationUsingKeyFrames Fade()
    {
        var a = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromMilliseconds(1400) };
        a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1000))));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1400))));
        return a;
    }

    /// <summary>The edge line: as long as the download has got, round the button from its top left corner.</summary>
    private void DrawEdge()
    {
        if (_edge is null) return;
        bool show = Phase is UpdatePhase.Downloading or UpdatePhase.Ready;
        _edge.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        double w = _edge.ActualWidth, h = _edge.ActualHeight, t = Math.Max(0.5, _edge.StrokeThickness);
        if (!show || w <= 0 || h <= 0) return;
        double r = Math.Min(_edge.RadiusX, Math.Min(w, h) / 2);
        double perimeter = 2 * (w + h) - (8 - 2 * Math.PI) * r;
        double length = perimeter / t; // dash lengths count in stroke widths
        double part = Phase == UpdatePhase.Ready ? 1 : Math.Clamp(Progress, 0, 1);
        _edge.StrokeDashArray = new DoubleCollection { length, length };
        _edge.StrokeDashOffset = length * (1 - part);
    }
}
