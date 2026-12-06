using System.Windows;
using System.Windows.Media;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Black-and-yellow warning stripes (Ted, 2026-12-06), drawn across the element's width at 45 degrees, like the tape around a hazard.
/// The two colors are the theme's HazardYellow and HazardBlack, so a scheme change redraws it. Decoration only: it has no automation peer, so screen readers skip it.
/// </summary>
public sealed class HazardStripe : FrameworkElement
{
    public static readonly DependencyProperty YellowProperty = DependencyProperty.Register(nameof(Yellow), typeof(Brush), typeof(HazardStripe),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty BlackProperty = DependencyProperty.Register(nameof(Black), typeof(Brush), typeof(HazardStripe),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(nameof(CornerRadius), typeof(double), typeof(HazardStripe),
        new FrameworkPropertyMetadata(4.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public HazardStripe()
    {
        SetResourceReference(YellowProperty, "HazardYellow");
        SetResourceReference(BlackProperty, "HazardBlack");
        Height = 10;
        SnapsToDevicePixels = true;
        Focusable = false;
    }

    public Brush? Yellow { get => (Brush?)GetValue(YellowProperty); set => SetValue(YellowProperty, value); }
    public Brush? Black { get => (Brush?)GetValue(BlackProperty); set => SetValue(BlackProperty, value); }
    public double CornerRadius { get => (double)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var clip = new RectangleGeometry(new Rect(0, 0, w, h), CornerRadius, CornerRadius);
        dc.PushClip(clip);
        dc.DrawRectangle(Yellow, null, new Rect(0, 0, w, h));
        // Black bands as wide as the stripe is tall, one band's width apart, leaning right.
        var band = Math.Max(6, h);
        var stripes = new StreamGeometry();
        using (var g = stripes.Open())
        {
            for (var x = -h; x < w + h; x += band * 2)
            {
                g.BeginFigure(new Point(x, h), true, true);
                g.LineTo(new Point(x + h, 0), false, false);
                g.LineTo(new Point(x + h + band, 0), false, false);
                g.LineTo(new Point(x + band, h), false, false);
            }
        }
        stripes.Freeze();
        dc.DrawGeometry(Black, null, stripes);
        dc.Pop();
    }
}
