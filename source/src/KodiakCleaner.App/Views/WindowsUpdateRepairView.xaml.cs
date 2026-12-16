using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace KodiakCleaner.App.Views;

public partial class WindowsUpdateRepairView : UserControl
{
    public WindowsUpdateRepairView() => InitializeComponent();

    /// <summary>Clicking a step's words ticks it, as clicking a tick box's label would.</summary>
    private void StepText_Click(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ViewModels.UpdateRepairStepRow row) row.IsChecked = !row.IsChecked;
    }

    /// <summary>The wheel over a table scrolls the page once the table can't scroll further (as Network Repair).</summary>
    private void Inner_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var inner = FindScrollViewer((DependencyObject)sender);
        bool innerCanScroll = inner is not null && (e.Delta > 0 ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight);
        if (innerCanScroll) return;
        e.Handled = true;
        Page.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = sender });
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer sv) return sv;
            if (FindScrollViewer(child) is { } found) return found;
        }
        return null;
    }
}
