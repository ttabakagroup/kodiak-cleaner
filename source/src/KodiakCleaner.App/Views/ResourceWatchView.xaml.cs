using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace KodiakCleaner.App.Views;

public partial class ResourceWatchView : UserControl
{
    public ResourceWatchView() => InitializeComponent();

    /// <summary>Ctrl-click, Shift-click and dragging highlight several rows.</summary>
    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is ViewModels.ResourceWatchViewModel vm && sender is DataGrid grid)
            vm.Highlighted = grid.SelectedItems.OfType<ViewModels.ResourceRowViewModel>().ToList();
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);

    /// <summary>The wheel over a Hidden Activity table scrolls the page once the table can't scroll further.</summary>
    private void Inner_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var inner = FindScrollViewer((DependencyObject)sender);
        bool innerCanScroll = inner is not null && inner.ScrollableHeight > 0
            && (e.Delta > 0 ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight);
        if (innerCanScroll) return;
        e.Handled = true;
        HiddenPage.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = sender });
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
