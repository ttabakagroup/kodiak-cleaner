using System.Windows.Controls;

namespace KodiakCleaner.App.Views;

public partial class OptimizeView : UserControl
{
    public OptimizeView() => InitializeComponent();

    // Right-click picks the row under the mouse; Tick Highlighted then Optimize works on several drives (Ted, 2026-12-06).
    private void Drives_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is ViewModels.OptimizeViewModel vm && sender is DataGrid grid) vm.Highlighted = grid.SelectedItems.Cast<object>().ToList();
    }

    private void Drives_PreviewMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);
}
