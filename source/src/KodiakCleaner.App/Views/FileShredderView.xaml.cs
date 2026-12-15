using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace KodiakCleaner.App.Views;

public partial class FileShredderView : UserControl
{
    public FileShredderView() => InitializeComponent();

    private ViewModels.FileShredderViewModel? Vm => DataContext as ViewModels.FileShredderViewModel;

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Vm is { } vm && sender is DataGrid grid) vm.Highlighted = grid.SelectedItems.OfType<ViewModels.ShredRow>().ToList();
        CommandManager.InvalidateRequerySuggested();
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);

    private void Page_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void Page_Drop(object sender, DragEventArgs e)
    {
        if (Vm is not { } vm || e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        e.Handled = true;
        try { await vm.DropAsync(paths); }
        catch (Exception ex) { Dialogs.Error(ex.Message); }
    }
}
