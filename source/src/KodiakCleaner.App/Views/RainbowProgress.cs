using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using KodiakCleaner.Core.Appearance;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Rainbow Progress (Ted, 2026-11-28, from his approved mockups): on a progress card, <see cref="RainbowPart.Fill"/> tints the card from
/// the left as far as the progress has got, with a brighter front edge, and <see cref="RainbowPart.Edge"/> draws a glowing rainbow
/// border around the card from the top middle, clockwise, as far as the progress has got. With animations on, the colors drift slowly
/// and the glow breathes; with animations off it's the same picture, standing still. Settings › Appearance › Rainbow Progress turns it
/// off. Colors come from Core <see cref="RainbowShades"/> (the one exception to theme-only colors). Never takes clicks.
/// </summary>
public enum RainbowPart { Fill, Edge }

public sealed class RainbowProgress : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(RainbowProgress),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty IsIndeterminateProperty = DependencyProperty.Register(nameof(IsIndeterminate), typeof(bool), typeof(RainbowProgress),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty PartProperty = DependencyProperty.Register(nameof(Part), typeof(RainbowPart), typeof(RainbowProgress),
        new FrameworkPropertyMetadata(RainbowPart.Fill, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(nameof(CornerRadius), typeof(CornerRadius), typeof(RainbowProgress),
        new FrameworkPropertyMetadata(new CornerRadius(8), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>0 to 100, as the progress bar.</summary>
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    /// <summary>No percentage yet: no fill, and the border goes all the way round, faintly.</summary>
    public bool IsIndeterminate { get => (bool)GetValue(IsIndeterminateProperty); set => SetValue(IsIndeterminateProperty, value); }
    public RainbowPart Part { get => (RainbowPart)GetValue(PartProperty); set => SetValue(PartProperty, value); }
    public CornerRadius CornerRadius { get => (CornerRadius)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }

    private double _phase, _pulse = 1;
    private DateTime _start = DateTime.UtcNow, _lastFrame;
    private bool _ticking;

    public RainbowProgress()
    {
        IsHitTestVisible = false;
        SetResourceReference(CornerRadiusProperty, "RadiusCard");
        Loaded += (_, _) => { Motion.Instance.PropertyChanged += MotionChanged; Retick(); };
        Unloaded += (_, _) => { Motion.Instance.PropertyChanged -= MotionChanged; Stop(); };
        IsVisibleChanged += (_, _) => Retick();
    }

    private void MotionChanged(object? sender, PropertyChangedEventArgs e) { Retick(); InvalidateVisual(); }

    private bool Shown => Motion.Instance.Rainbow;

    /// <summary>Animates only while shown, on screen and animations are on; otherwise stands still.</summary>
    private void Retick()
    {
        bool want = IsLoaded && IsVisible && Shown && Motion.Instance.Enabled;
        if (want && !_ticking) { CompositionTarget.Rendering += Tick; _ticking = true; }
        else if (!want) Stop();
        if (!want) { _phase = 0; _pulse = 1; }
    }

    private void Stop()
    {
        if (_ticking) CompositionTarget.Rendering -= Tick;
        _ticking = false;
    }

    private void Tick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastFrame).TotalMilliseconds < 33) return; // about 30 frames a second is plenty for a slow drift
        _lastFrame = now;
        double t = (now - _start).TotalSeconds;
        _phase = t / 8 % 1;                                    // the colors go round once every 8 s
        _pulse = 0.78 + 0.22 * Math.Sin(t * 2 * Math.PI / 2.5); // the glow breathes every 2.5 s
        InvalidateVisual();
    }

    private static Color C(double hue, byte alpha, bool dark)
    {
        var (r, g, b) = RainbowShades.At(hue, dark);
        return Color.FromArgb(alpha, r, g, b);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!Shown || ActualWidth < 8 || ActualHeight < 8) return;
        bool dark = ThemeManager.IsDark;
        double p = Math.Clamp(Value / 100, 0, 1);
        double w = ActualWidth, h = ActualHeight, r = CornerRadius.TopLeft;
        if (Part == RainbowPart.Fill)
        {
            if (IsIndeterminate || p <= 0) return;
            var clip = new RectangleGeometry(new Rect(0, 0, w, h), r, r);
            dc.PushClip(clip);
            var fill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(w, 0), MappingMode = BrushMappingMode.Absolute };
            for (int i = 0; i <= 6; i++) fill.GradientStops.Add(new GradientStop(C(i / 6.0 + _phase, RainbowShades.FillAlpha(dark), dark), i / 6.0));
            double x = w * p;
            dc.DrawRectangle(fill, null, new Rect(0, 0, x, h));
            // The front edge: brighter over the last 24 px, so the eye finds where the progress is.
            double edge = Math.Min(24, x);
            var front = new LinearGradientBrush(C(p + _phase, 0, dark), C(p + _phase, (byte)(dark ? 120 : 96), dark), 0);
            dc.DrawRectangle(front, null, new Rect(x - edge, 0, edge, h));
            dc.Pop();
            return;
        }

        // Edge: the border drawn along the card's outline as far as the progress has got (all the way round, faintly, before a percentage).
        double inset = 1;
        var pts = RainbowShades.Outline(w - 2 * inset, h - 2 * inset, Math.Max(0, r - inset), 6);
        double total = 0;
        var lengths = new double[pts.Count];
        for (int i = 1; i < pts.Count; i++) lengths[i] = total += Dist(pts[i - 1], pts[i]);
        double upTo = IsIndeterminate ? total : total * p;
        // Each piece is drawn solid and the whole pass is faded once (PushOpacity), so where pieces overlap nothing doubles up.
        // Drawing each piece see-through made beads at every joint (Ted, 2026-11-28: "spheres popping up").
        double glow = (dark ? 0.36 : 0.28) * _pulse * (IsIndeterminate ? 0.5 : 1);
        double line = IsIndeterminate ? 0.47 : 1;
        var passes = new (double Thick, double Opacity)[] { (12, glow * 0.45), (7, glow), (2.5, line) };
        dc.PushTransform(new TranslateTransform(inset, inset));
        foreach (var (thick, opacity) in passes)
        {
            dc.PushOpacity(opacity);
            for (int i = 1; i < pts.Count && lengths[i - 1] < upTo; i++)
            {
                var pen = new Pen(new SolidColorBrush(C(lengths[i - 1] / total + _phase, 255, dark)), thick)
                    { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                var a = pts[i - 1];
                var b = pts[i];
                if (lengths[i] > upTo) // the last piece stops where the progress is
                {
                    double f = (upTo - lengths[i - 1]) / Math.Max(1e-6, lengths[i] - lengths[i - 1]);
                    b = (a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
                }
                dc.DrawLine(pen, new Point(a.X, a.Y), new Point(b.X, b.Y));
            }
            dc.Pop();
        }
        dc.Pop();
    }

    private static double Dist((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
