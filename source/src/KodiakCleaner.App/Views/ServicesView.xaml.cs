using System.Windows.Controls;
using System.Windows.Input;

namespace KodiakCleaner.App.Views;

public partial class ServicesView : UserControl
{
    public ServicesView() => InitializeComponent();

    /// <summary>Ctrl-click and Shift-click highlight several rows; the right-click menu acts on all of them.</summary>
    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is ViewModels.ServicesViewModel vm && sender is DataGrid grid) vm.Highlighted = grid.SelectedItems.Cast<object>().ToList();
    }

    /// <summary>Double-click a service: its Service Options pop-up (Ted, 2026-12-07).</summary>
    private void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || DataContext is not ViewModels.ServicesViewModel vm) return;
        for (var d = e.OriginalSource as System.Windows.DependencyObject; d is not null; d = System.Windows.Media.VisualTreeHelper.GetParent(d))
        {
            if (d is DataGridRow { Item: KodiakCleaner.Core.Tools.ServiceInfo s })
            {
                vm.OptionsCommand.Execute(vm.Highlighted.Contains(s) ? vm.Highlighted : new List<object> { s });
                e.Handled = true;
                return;
            }
            if (d is not System.Windows.Media.Visual) return;
        }
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);
}
