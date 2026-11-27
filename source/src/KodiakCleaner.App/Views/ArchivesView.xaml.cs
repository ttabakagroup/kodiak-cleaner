using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;

namespace KodiakCleaner.App.Views;

public partial class ArchivesView : UserControl
{
    public ArchivesView() => InitializeComponent();

    private ArchivesViewModel? Vm => DataContext as ArchivesViewModel;

    /// <summary>New and Save As open their format list under the button.</summary>
    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button) return;
        menu.DataContext = DataContext;
        menu.PlacementTarget = GroupToolbar.AnchorFor(button); // in a closed pop-out panel or behind More, under what stands in for it
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void FileGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Vm is { } vm && sender is DataGrid grid) vm.Highlighted = grid.SelectedItems.OfType<ArchiveRow>().ToList();
    }

    private async void FileGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm is not { } vm || RowUnder(e.OriginalSource as DependencyObject) is not { Item: ArchiveRow row }) return;
        try { await vm.OpenRowAsync(row); }
        catch (Exception ex) { Dialogs.Error(ex.Message); }
    }

    /// <summary>Enter opens, Backspace goes up a folder, Delete takes the highlighted items out (on Save).</summary>
    private async void FileGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (e.Key == Key.Enter && vm.Highlighted.Count == 1)
        {
            e.Handled = true;
            try { await vm.OpenRowAsync(vm.Highlighted[0]); }
            catch (Exception ex) { Dialogs.Error(ex.Message); }
        }
        else if (e.Key == Key.Back && vm.UpCommand.CanExecute(null)) { e.Handled = true; vm.UpCommand.Execute(null); }
        else if (e.Key == Key.Delete && vm.DeleteCommand.CanExecute(null)) { e.Handled = true; vm.DeleteCommand.Execute(null); }
        else if (e.Key == Key.F2 && vm.RenameCommand.CanExecute(null)) { e.Handled = true; vm.RenameCommand.Execute(null); }
    }

    /// <summary>Left and right arrows fold and unfold the folder tree, as in File Explorer.</summary>
    private void FolderGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Vm is not { } vm || vm.SelectedFolder is not { } row) return;
        if (e.Key == Key.Right && row.HasChildren && !row.IsExpanded || e.Key == Key.Left && row.IsExpanded)
        {
            e.Handled = true;
            vm.ToggleFolderCommand.Execute(row);
        }
    }

    private void DriveGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Vm is { } vm && sender is DataGrid grid) vm.HighlightedDrives = grid.SelectedItems.OfType<MountedRow>().ToList();
    }

    private void DriveGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm is { } vm && vm.OpenDriveCommand.CanExecute(null)) vm.OpenDriveCommand.Execute(null);
    }

    private static DataGridRow? RowUnder(DependencyObject? d)
    {
        for (; d is not null; d = System.Windows.Media.VisualTreeHelper.GetParent(d))
            if (d is DataGridRow row) return row;
        return null;
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);

    // Files dropped anywhere on the page: one archive opens (or mounts, on Virtual Drives); otherwise they're added.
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
