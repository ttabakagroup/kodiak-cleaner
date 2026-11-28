using System.Windows;
using System.Windows.Controls;

namespace KodiakCleaner.App.Views;

/// <summary>
/// One row that shows only the items that fit whole, left to right; the rest are hidden, never cut off or wrapped (Ted, 2026-11-28:
/// the drive names used before "should collapse or disappear" when the window is small). Used as an ItemsControl's ItemsPanel;
/// <see cref="AnyShownProperty"/> on the ItemsControl says whether any fit, so a label beside them can hide too.
/// </summary>
public sealed class FitRow : Panel
{
    public static readonly DependencyProperty AnyShownProperty = DependencyProperty.RegisterAttached("AnyShown", typeof(bool), typeof(FitRow),
        new PropertyMetadata(false));
    public static bool GetAnyShown(DependencyObject d) => (bool)d.GetValue(AnyShownProperty);
    public static void SetAnyShown(DependencyObject d, bool value) => d.SetValue(AnyShownProperty, value);

    protected override Size MeasureOverride(Size available)
    {
        double used = 0, height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, available.Height));
            if (used + child.DesiredSize.Width > available.Width) break;
            used += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(double.IsInfinity(available.Width) ? used : Math.Min(used, available.Width), height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0;
        int shown = 0;
        bool full = false;
        foreach (UIElement child in InternalChildren)
        {
            var w = child.DesiredSize.Width;
            if (full || x + w > final.Width + 0.5) { full = true; child.Arrange(new Rect(0, 0, 0, 0)); child.Visibility = Visibility.Hidden; continue; }
            child.Visibility = Visibility.Visible;
            child.Arrange(new Rect(x, 0, w, final.Height));
            x += w;
            shown++;
        }
        if (ItemsControl.GetItemsOwner(this) is { } owner && GetAnyShown(owner) != shown > 0) SetAnyShown(owner, shown > 0);
        return final;
    }
}
