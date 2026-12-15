using System.Windows.Controls;
using System.Windows.Input;

namespace KodiakCleaner.App.Views;

public partial class DriverBackupView : UserControl
{
    public DriverBackupView() => InitializeComponent();

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is ViewModels.DriverBackupViewModel vm && sender is DataGrid grid)
            vm.Highlighted = grid.SelectedItems.OfType<KodiakCleaner.Core.Tools.DriverPackage>().ToList();
        CommandManager.InvalidateRequerySuggested();
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);
}
