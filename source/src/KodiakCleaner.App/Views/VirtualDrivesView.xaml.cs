using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;

namespace KodiakCleaner.App.Views;

public partial class VirtualDrivesView : UserControl
{
    public VirtualDrivesView() => InitializeComponent();

    private VirtualDrivesViewModel? Vm => DataContext as VirtualDrivesViewModel;

    private void DriveGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Vm is { } vm && sender is DataGrid grid) vm.HighlightedDrives = grid.SelectedItems.OfType<MountedRow>().ToList();
    }

    private void DriveGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm is { } vm && vm.OpenDriveCommand.CanExecute(null)) vm.OpenDriveCommand.Execute(null);
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);

    // A disc or disk image dropped anywhere on the page is mounted.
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
