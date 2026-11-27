using System.Windows;
using System.Windows.Media;

namespace KodiakCleaner.App.Views;

/// <summary>
/// A small line graph of recent values (Task Manager's summary tiles and details pane, Ted 2026-11-27): the newest value at the
/// right, filled faintly below the line. Colors come from the theme through <see cref="Stroke"/> and <see cref="Fill"/>
/// (set with DynamicResource), and it redraws when <see cref="Version"/> changes. <see cref="Maximum"/> 0 scales to the biggest value.
/// </summary>
public sealed class UsageGraph : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values), typeof(ViewModels.RollingValues),
        typeof(UsageGraph), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty VersionProperty = DependencyProperty.Register(nameof(Version), typeof(object),
        typeof(UsageGraph), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(nameof(Maximum), typeof(double),
        typeof(UsageGraph), new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush),
        typeof(UsageGraph), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush),
        typeof(UsageGraph), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty CapacityProperty = DependencyProperty.Register(nameof(Capacity), typeof(int),
        typeof(UsageGraph), new FrameworkPropertyMetadata(60, FrameworkPropertyMetadataOptions.AffectsRender));

    public ViewModels.RollingValues? Values { get => (ViewModels.RollingValues?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public object? Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    /// <summary>How many values fill the width (older ones scroll off the left).</summary>
    public int Capacity { get => (int)GetValue(CapacityProperty); set => SetValue(CapacityProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // so the whole area shows its tooltip
        var values = Values?.ToArray();
        if (values is null || values.Length < 2 || w <= 0 || h <= 0) return;
        double max = Maximum > 0 ? Maximum : Math.Max(values.Max(), 1);
        double step = w / Math.Max(1, Capacity - 1);
        double x0 = w - (values.Length - 1) * step;
        Point At(int i) => new(x0 + i * step, h - 1 - Math.Clamp(values[i] / max, 0, 1) * (h - 2));
        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(At(0), false, false);
            for (int i = 1; i < values.Length; i++) g.LineTo(At(i), true, true);
        }
        line.Freeze();
        if (Fill is not null)
        {
            var area = new StreamGeometry();
            using (var g = area.Open())
            {
                g.BeginFigure(new Point(x0, h), true, true);
                for (int i = 0; i < values.Length; i++) g.LineTo(At(i), true, true);
                g.LineTo(new Point(w, h), true, true);
            }
            area.Freeze();
            dc.DrawGeometry(Fill, null, area);
        }
        if (Stroke is not null) dc.DrawGeometry(null, new Pen(Stroke, 1.5) { LineJoin = PenLineJoin.Round }, line);
    }
}
