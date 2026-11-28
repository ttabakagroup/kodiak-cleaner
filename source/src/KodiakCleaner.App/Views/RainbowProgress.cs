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
/// <summary>Done (Ted, 2026-11-28): the whole border glows and pulses on the finished-job message until it's clicked or the log opened.</summary>
public enum RainbowPart { Fill, Edge, Done }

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
    /// <summary>No percentage yet: a glowing piece of border runs round the card and a soft band of color sweeps across it.</summary>
    public bool IsIndeterminate { get => (bool)GetValue(IsIndeterminateProperty); set => SetValue(IsIndeterminateProperty, value); }
    public RainbowPart Part { get => (RainbowPart)GetValue(PartProperty); set => SetValue(PartProperty, value); }
    public CornerRadius CornerRadius { get => (CornerRadius)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }

    private double _phase, _pulse = 1, _spin, _doneBeat;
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
        if (!want) { _phase = 0; _pulse = 1; _spin = 0; }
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
        _doneBeat = t * 2 * Math.PI / 1.4;                       // Done pulses about every 1.4 s
        _spin = t / 3 % 1;                                      // with no percentage, the glowing piece goes round every 3 s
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
            var clip = new RectangleGeometry(new Rect(0, 0, w, h), r, r);
            if (IsIndeterminate)
            {
                // A soft band a quarter of the card wide, sweeping left to right (standing in the middle with animations off).
                double band = w * 0.25, cx = Motion.Instance.Enabled ? -band + (w + 2 * band) * _spin : w / 2;
                byte a = (byte)(RainbowShades.FillAlpha(dark) * 2);
                var sweep = new LinearGradientBrush { StartPoint = new Point(cx - band, 0), EndPoint = new Point(cx + band, 0), MappingMode = BrushMappingMode.Absolute };
                sweep.GradientStops.Add(new GradientStop(C(_phase, 0, dark), 0));
                sweep.GradientStops.Add(new GradientStop(C(_phase + 0.15, a, dark), 0.5));
                sweep.GradientStops.Add(new GradientStop(C(_phase + 0.3, 0, dark), 1));
                dc.PushClip(clip);
                dc.DrawRectangle(sweep, null, new Rect(0, 0, w, h));
                dc.Pop();
                return;
            }
            if (p <= 0) return;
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

        if (Part == RainbowPart.Done)
        {
            // The whole ring, its glow breathing fast and deep so it reads as "finished, look here".
            double ins = 1;
            var ring = RainbowShades.Outline(w - 2 * ins, h - 2 * ins, Math.Max(0, r - ins), 6);
            double len = 0;
            var ls = new double[ring.Count];
            for (int i = 1; i < ring.Count; i++) ls[i] = len += Dist(ring[i - 1], ring[i]);
            double beat = Motion.Instance.Enabled ? 0.5 + 0.5 * Math.Sin(_doneBeat) : 1;
            dc.PushTransform(new TranslateTransform(ins, ins));
            foreach (var (thick, opacity) in new (double, double)[] { (14, 0.22 * beat), (8, 0.45 * beat), (2.5, 0.6 + 0.4 * beat) })
            {
                dc.PushOpacity(opacity);
                Trace(dc, ring, ls, len, 0, len, thick, dark);
                dc.Pop();
            }
            dc.Pop();
            return;
        }

        // Edge: the border drawn along the card's outline from the top middle as far as the progress has got. Before there's a
        // percentage, a glowing piece a third of the way round runs round and round instead (Ted, 2026-11-28: it should trace).
        double inset = 1;
        var pts = RainbowShades.Outline(w - 2 * inset, h - 2 * inset, Math.Max(0, r - inset), 6);
        double total = 0;
        var lengths = new double[pts.Count];
        for (int i = 1; i < pts.Count; i++) lengths[i] = total += Dist(pts[i - 1], pts[i]);
        double from = IsIndeterminate ? total * _spin : 0;
        double to = IsIndeterminate ? from + total / 3 : total * p;
        if (to <= from) return;
        // Each piece is drawn solid and the whole pass is faded once (PushOpacity), so where pieces overlap nothing doubles up.
        // Drawing each piece see-through made beads at every joint (Ted, 2026-11-28: "spheres popping up").
        double glow = (dark ? 0.36 : 0.28) * _pulse;
        var passes = new (double Thick, double Opacity)[] { (12, glow * 0.45), (7, glow), (2.5, 1) };
        dc.PushTransform(new TranslateTransform(inset, inset));
        foreach (var (thick, opacity) in passes)
        {
            dc.PushOpacity(opacity);
            Trace(dc, pts, lengths, total, from, Math.Min(to, total), thick, dark);
            if (to > total) Trace(dc, pts, lengths, total, 0, to - total, thick, dark); // the running piece wraps past the top middle
            dc.Pop();
        }
        dc.Pop();
    }

    /// <summary>Draws the outline from length <paramref name="from"/> to <paramref name="to"/>, each piece in its own rainbow color.</summary>
    private void Trace(DrawingContext dc, List<(double X, double Y)> pts, double[] lengths, double total, double from, double to, double thick, bool dark)
    {
        for (int i = 1; i < pts.Count; i++)
        {
            double l0 = lengths[i - 1], l1 = lengths[i];
            if (l1 <= from) continue;
            if (l0 >= to) break;
            var (a, b) = (pts[i - 1], pts[i]);
            double seg = Math.Max(1e-6, l1 - l0);
            var s0 = l0 < from ? Lerp(a, b, (from - l0) / seg) : a;
            var s1 = l1 > to ? Lerp(a, b, (to - l0) / seg) : b;
            var pen = new Pen(new SolidColorBrush(C(Math.Max(l0, from) / total + _phase, 255, dark)), thick)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(pen, new Point(s0.X, s0.Y), new Point(s1.X, s1.Y));
        }
    }

    private static (double X, double Y) Lerp((double X, double Y) a, (double X, double Y) b, double f) => (a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);

    private static double Dist((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
