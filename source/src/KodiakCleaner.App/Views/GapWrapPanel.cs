using System.Windows;
using System.Windows.Controls;

namespace KodiakCleaner.App.Views;

/// <summary>
/// A left-to-right wrap panel that leaves room between rows (Ted, 2026-12-20: "add more negative space between buttons and
/// similar elements ... no buttons overlap or appear overly consolidated"). WPF's WrapPanel stacks wrapped rows with no gap,
/// so a button row that wraps in a narrow window put one button straight on top of another. This one adds
/// <see cref="RowGap"/> between rows (never above the first or below the last), minus any bottom margin the row's items
/// already carry, so rows that had their own bottom margins don't get a double gap. Every wrap in the app uses it
/// (SpacingTests.Wrapped_rows_leave_room).
/// </summary>
public class GapWrapPanel : Panel
{
    /// <summary>The usual room between wrapped rows, and between buttons (the default Button style's right margin).</summary>
    public const double Room = 12;

    public static readonly DependencyProperty RowGapProperty = DependencyProperty.Register(
        nameof(RowGap), typeof(double), typeof(GapWrapPanel),
        new FrameworkPropertyMetadata(Room, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double RowGap { get => (double)GetValue(RowGapProperty); set => SetValue(RowGapProperty, value); }

    private readonly record struct Row(int First, int Count, double Height, double Gap);

    private List<Row> Rows(double width)
    {
        var rows = new List<Row>();
        int first = 0, count = 0;
        double x = 0, height = 0, bottom = double.MaxValue;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            if (child.Visibility == Visibility.Collapsed) { if (count == 0) first = i + 1; else count++; continue; }
            var size = child.DesiredSize;
            if (count > 0 && x + size.Width > width + 0.5)
            {
                rows.Add(new Row(first, count, height, Gap(bottom)));
                first = i; count = 0; x = 0; height = 0; bottom = double.MaxValue;
            }
            x += size.Width;
            height = Math.Max(height, size.Height);
            if (size.Width > 0) bottom = Math.Min(bottom, (child as FrameworkElement)?.Margin.Bottom ?? 0);
            count++;
        }
        if (count > 0) rows.Add(new Row(first, count, height, 0));
        return rows;
    }

    private double Gap(double bottomMargin) => Math.Max(0, RowGap - (bottomMargin == double.MaxValue ? 0 : bottomMargin));

    protected override Size MeasureOverride(Size available)
    {
        var childLimit = new Size(available.Width, double.PositiveInfinity);
        double widest = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(childLimit);
            widest = Math.Max(widest, child.DesiredSize.Width);
        }
        var rows = Rows(available.Width);
        double width = 0, height = 0;
        foreach (var row in rows)
        {
            double w = 0;
            for (int i = row.First; i < row.First + row.Count; i++) w += InternalChildren[i].DesiredSize.Width;
            width = Math.Max(width, w);
            height += row.Height + row.Gap;
        }
        return new Size(double.IsInfinity(available.Width) ? width : Math.Min(width, available.Width), height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double y = 0;
        foreach (var row in Rows(final.Width))
        {
            double x = 0;
            for (int i = row.First; i < row.First + row.Count; i++)
            {
                var child = InternalChildren[i];
                var size = child.DesiredSize;
                child.Arrange(new Rect(x, y, size.Width, row.Height));
                x += size.Width;
            }
            y += row.Height + row.Gap;
        }
        return final;
    }
}
