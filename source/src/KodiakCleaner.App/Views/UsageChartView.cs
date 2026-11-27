using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KodiakCleaner.Core.Tools.ResourceWatch;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Resource Watch's bar chart: one bar per minute, five minutes or hour, the highest value labelled at the top left and the start
/// and end times underneath. Colors come from the theme (set in XAML with DynamicResource), so it follows the scheme and accent.
/// Hovering a bar shows its time and value; the whole chart has a screen-reader name with the peak.
/// </summary>
public sealed class UsageChartView : FrameworkElement
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points), typeof(IReadOnlyList<ChartPoint>),
        typeof(UsageChartView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((UsageChartView)d).Describe()));
    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(nameof(BarBrush), typeof(Brush),
        typeof(UsageChartView), new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(nameof(LineBrush), typeof(Brush),
        typeof(UsageChartView), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(nameof(TextBrush), typeof(Brush),
        typeof(UsageChartView), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty IsPercentProperty = DependencyProperty.Register(nameof(IsPercent), typeof(bool),
        typeof(UsageChartView), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<ChartPoint>? Points { get => (IReadOnlyList<ChartPoint>?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public Brush BarBrush { get => (Brush)GetValue(BarBrushProperty); set => SetValue(BarBrushProperty, value); }
    public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public bool IsPercent { get => (bool)GetValue(IsPercentProperty); set => SetValue(IsPercentProperty, value); }

    private const double Bottom = 20, Top = 18;

    public UsageChartView()
    {
        System.Windows.Controls.ToolTipService.SetInitialShowDelay(this, 0);
        MouseMove += (_, e) => ShowTip(e.GetPosition(this));
    }

    private Rect Plot => new(0, Top, Math.Max(0, ActualWidth), Math.Max(0, ActualHeight - Top - Bottom));

    private double Max(IReadOnlyList<ChartPoint> pts)
    {
        double max = pts.Count == 0 ? 0 : pts.Max(p => p.Value);
        if (IsPercent) return max <= 0 ? 10 : Math.Min(100, Math.Max(10, Math.Ceiling(max / 10) * 10));
        return max <= 0 ? 1 : max * 1.1;
    }

    private void ShowTip(Point at)
    {
        var pts = Points;
        if (pts is null || pts.Count == 0 || ActualWidth <= 0) { ToolTip = null; return; }
        int i = Math.Clamp((int)(at.X / (ActualWidth / pts.Count)), 0, pts.Count - 1);
        ToolTip = pts[i].Label;
    }

    private void Describe()
    {
        var pts = Points;
        var peak = pts?.MaxBy(p => p.Value);
        System.Windows.Automation.AutomationProperties.SetName(this,
            peak is null || peak.Value <= 0 ? "Chart, nothing recorded in this period" : $"Chart, highest {peak.Label}");
    }

    protected override void OnRender(DrawingContext dc)
    {
        var pts = Points ?? Array.Empty<ChartPoint>();
        var plot = Plot;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); // so the whole area takes the mouse
        var line = new Pen(LineBrush, 1);
        line.Freeze();
        dc.DrawLine(line, new Point(0, plot.Bottom + 0.5), new Point(plot.Right, plot.Bottom + 0.5));
        dc.DrawLine(line, new Point(0, plot.Top + 0.5), new Point(plot.Right, plot.Top + 0.5));
        double max = Max(pts);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var face = new Typeface((FontFamily)(TryFindResource("FontBody") ?? new FontFamily("Segoe UI")), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        FormattedText Text(string s) => new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 11, TextBrush, dpi);
        dc.DrawText(Text(IsPercent ? $"{max:0}%" : Core.Util.ByteSize.Format((long)max)), new Point(0, 0));
        if (pts.Count == 0 || plot.Height <= 0) return;
        double w = plot.Width / pts.Count;
        double gap = w > 6 ? Math.Min(2, w * 0.2) : 0;
        double radius = Math.Min(3, (w - gap) / 2);
        for (int i = 0; i < pts.Count; i++)
        {
            if (pts[i].Value <= 0) continue;
            double h = Math.Max(1, plot.Height * Math.Min(1, pts[i].Value / max));
            var r = new Rect(plot.Left + i * w + gap / 2, plot.Bottom - h, Math.Max(1, w - gap), h);
            dc.DrawRoundedRectangle(BarBrush, null, r, radius, radius);
        }
        static string When(string label) => label.LastIndexOf(": ", StringComparison.Ordinal) is var i and > 0 ? label[..i] : label;
        var first = Text(When(pts[0].Label));
        var last = Text(When(pts[^1].Label));
        dc.DrawText(first, new Point(0, plot.Bottom + 4));
        dc.DrawText(last, new Point(Math.Max(first.Width + 12, plot.Right - last.Width), plot.Bottom + 4));
    }

    protected override Size MeasureOverride(Size available) => new(0, double.IsInfinity(available.Height) ? 180 : Math.Min(available.Height, 180));
}
