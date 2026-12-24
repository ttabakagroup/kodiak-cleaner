using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KodiakCleaner.App.Views;

/// <summary>
/// The progress ring around the Troubleshooter's Scan Now (Ted, 2026-12-24 04:18Z: "a little more animation ... a progress bar
/// that fills as the scan progresses, along with a percentage"). A thin track circle with an arc that fills clockwise from the
/// top as <see cref="Percent"/> rises; it glides to each new value, fades in when a scan starts and out after it finishes.
/// While <see cref="Busy"/>, the <see cref="Searcher"/> (the magnifier) circles gently, as if looking. Nothing loops while the
/// scan isn't running, the page is hidden, or Animations are off (then the ring just jumps to each value).
/// </summary>
public sealed class ScanRing : FrameworkElement
{
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(nameof(Percent), typeof(int), typeof(ScanRing),
        new PropertyMetadata(0, (d, _) => ((ScanRing)d).GlideToPercent()));
    public static readonly DependencyProperty BusyProperty = DependencyProperty.Register(nameof(Busy), typeof(bool), typeof(ScanRing),
        new PropertyMetadata(false, (d, _) => ((ScanRing)d).BusyChanged()));
    public static readonly DependencyProperty SearcherProperty = DependencyProperty.Register(nameof(Searcher), typeof(UIElement), typeof(ScanRing));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(ScanRing),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(ScanRing),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(ScanRing),
        new FrameworkPropertyMetadata(5.0, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>What is drawn, 0 to 1 (animated toward Percent / 100).</summary>
    public static readonly DependencyProperty ShownProperty = DependencyProperty.Register(nameof(Shown), typeof(double), typeof(ScanRing),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public int Percent { get => (int)GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public bool Busy { get => (bool)GetValue(BusyProperty); set => SetValue(BusyProperty, value); }
    public UIElement? Searcher { get => (UIElement?)GetValue(SearcherProperty); set => SetValue(SearcherProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public double Shown { get => (double)GetValue(ShownProperty); set => SetValue(ShownProperty, value); }

    private readonly TranslateTransform _look = new();

    public ScanRing()
    {
        IsHitTestVisible = false;
        Opacity = 0;
        IsVisibleChanged += (_, _) => { if (!IsVisible) StopLooking(); else if (Busy) StartLooking(); };
    }

    private void GlideToPercent()
    {
        double to = Math.Clamp(Percent, 0, 100) / 100.0;
        if (!Motion.Instance.Enabled || to < Shown)
        {
            BeginAnimation(ShownProperty, null);
            Shown = to;
            return;
        }
        BeginAnimation(ShownProperty, new DoubleAnimation(to, MotionFx.Ms(320)) { EasingFunction = MotionFx.Glide });
    }

    private void BusyChanged()
    {
        bool motion = Motion.Instance.Enabled;
        if (Busy)
        {
            BeginAnimation(ShownProperty, null);
            Shown = 0;
            Fade(1, motion ? MotionFx.FadeTime : TimeSpan.Zero, TimeSpan.Zero);
            StartLooking();
        }
        else
        {
            StopLooking();
            // Let the full ring show for a moment, then fade it away.
            Fade(0, motion ? MotionFx.Ms(420) : TimeSpan.Zero, motion ? MotionFx.Ms(500) : TimeSpan.Zero);
            if (motion && Searcher is FrameworkElement el) Pop(el);
        }
    }

    private void Fade(double to, TimeSpan time, TimeSpan after)
    {
        if (time == TimeSpan.Zero) { BeginAnimation(OpacityProperty, null); Opacity = to; return; }
        BeginAnimation(OpacityProperty, new DoubleAnimation(to, time) { BeginTime = after, EasingFunction = MotionFx.Soft });
    }

    /// <summary>The magnifier circles about 3 px around its place: two eased sine moves a quarter turn apart.</summary>
    private void StartLooking()
    {
        if (!Busy || !IsVisible || !Motion.Instance.Enabled || Searcher is null) return;
        Searcher.RenderTransform = _look;
        var half = MotionFx.Ms(600);
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        _look.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-3, 3, half) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
        _look.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-3, 3, half) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease,
                                               BeginTime = TimeSpan.FromTicks(-half.Ticks / 2) });
    }

    private void StopLooking()
    {
        _look.BeginAnimation(TranslateTransform.XProperty, null);
        _look.BeginAnimation(TranslateTransform.YProperty, null);
        _look.X = _look.Y = 0;
    }

    /// <summary>A small grow-and-settle of the magnifier when the scan finishes (no overshoot past 1.12, no bounce).</summary>
    private static void Pop(FrameworkElement el)
    {
        var scale = new ScaleTransform(1, 1, el.ActualWidth / 2, el.ActualHeight / 2);
        el.RenderTransform = scale;
        var a = new DoubleAnimationUsingKeyFrames { Duration = MotionFx.Ms(420) };
        a.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromPercent(0.4), MotionFx.Soft));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), MotionFx.Glide));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double t = Thickness, r = Math.Min(ActualWidth, ActualHeight) / 2 - t / 2;
        if (r <= 0) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        if (Track is not null) dc.DrawEllipse(null, new Pen(Track, t), c, r, r);
        double f = Math.Clamp(Shown, 0, 1);
        if (Fill is null || f <= 0) return;
        var pen = new Pen(Fill, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (f >= 0.9999) { dc.DrawEllipse(null, pen, c, r, r); return; }
        double a = f * 2 * Math.PI;
        var start = new Point(c.X, c.Y - r);
        var end = new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.ArcTo(end, new Size(r, r), 0, f > 0.5, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }
}
