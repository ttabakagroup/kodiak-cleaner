using System.Windows.Controls;

namespace KodiakCleaner.App.Views;

public partial class CleaningReportsView : UserControl
{
    public CleaningReportsView() => InitializeComponent();

    /// <summary>Ctrl-click two cleanings to compare them with each other (Ted, 2026-12-06).</summary>
    private void Runs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is ViewModels.CleaningReportsViewModel vm && sender is DataGrid grid) vm.Highlighted = grid.SelectedItems;
    }

    private void Runs_PreviewMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);
}
