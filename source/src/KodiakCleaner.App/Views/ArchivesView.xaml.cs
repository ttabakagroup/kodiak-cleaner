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

    /// <summary>Below this width the Folders pane goes above the file list (Ted, 2026-11-27), so neither is squeezed or cut off.</summary>
    private const double StackBelow = 620, SideBySideFrom = 660;
    private bool _stacked;
    private GridLength _foldersWidth, _filesWidth;

    /// <summary>Side by side when there's room, stacked (Folders above, the file list below) when the page is narrow; the page
    /// grows taller to fit both and scrolls (PageHost).</summary>
    private void Panes_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var w = Panes.ActualWidth;
        if (w <= 0 || (_stacked ? w < SideBySideFrom : w >= StackBelow)) return;
        _stacked = !_stacked;
        if (_stacked)
        {
            _foldersWidth = FoldersColumn.Width;
            _filesWidth = FilesColumn.Width;
            FoldersColumn.Width = new GridLength(1, GridUnitType.Star);
            FoldersColumn.MinWidth = 0;
            GapColumn.Width = FilesColumn.Width = new GridLength(0);
            FilesColumn.MinWidth = 0;
            FoldersRow.Height = new GridLength(1, GridUnitType.Star);
            FoldersRow.MinHeight = 140;
            GapRow.Height = new GridLength(12);
            FilesRow.Height = new GridLength(2, GridUnitType.Star);
            FilesRow.MinHeight = 240;
            Grid.SetColumn(FilePane, 0);
            Grid.SetRow(FilePane, 2);
            PaneSplit.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(OpenTitle, Dock.Bottom);
            OpenTitle.Margin = new Thickness(0, 6, 0, 0);
            OpenTitle.HorizontalAlignment = HorizontalAlignment.Left;
            Panes.MinHeight = 392;
            MinHeight = 860;
        }
        else
        {
            FoldersColumn.Width = _foldersWidth;
            FoldersColumn.MinWidth = 200;
            GapColumn.Width = new GridLength(16);
            FilesColumn.Width = _filesWidth;
            FilesColumn.MinWidth = 320;
            FoldersRow.Height = new GridLength(1, GridUnitType.Star);
            FoldersRow.MinHeight = 0;
            GapRow.Height = FilesRow.Height = new GridLength(0);
            FilesRow.MinHeight = 0;
            Grid.SetColumn(FilePane, 2);
            Grid.SetRow(FilePane, 0);
            PaneSplit.Visibility = Visibility.Visible;
            DockPanel.SetDock(OpenTitle, Dock.Right);
            OpenTitle.Margin = new Thickness(12, 0, 0, 0);
            OpenTitle.HorizontalAlignment = HorizontalAlignment.Stretch;
            Panes.MinHeight = 240;
            MinHeight = 700;
        }
    }

    /// <summary>New and Save As open their format list under the button.</summary>
    /// <summary>More…: opens the list of the other tabs under it; it stays checked only while one of them is open.</summary>
    private void MoreTabs_Click(object sender, RoutedEventArgs e)
    {
        MoreTabs.IsChecked = Vm?.ShowMore == true;
        if (MoreTabs.ContextMenu is not { } menu) return;
        menu.DataContext = DataContext;
        menu.PlacementTarget = MoreTabs;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    // ===== Pinned tabs (Ted, 2026-11-29): right-click any tab, a tab under More… or More… itself for one list of every tab with a
    // tick for each one in the tab bar. Ticking pins, unticking unpins, and the list stays open (Ted: the one-item menu that closed
    // felt disjointed), so several can be changed at once and it's always clear which tab is which. =====

    private void Tab_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ShowPinList((sender as FrameworkElement)?.Tag as string);
    }

    private void MoreItem_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (MoreTabs.ContextMenu is { } more) more.IsOpen = false;
        ShowPinList((sender as MenuItem)?.CommandParameter as string);
    }

    private void MoreTabs_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ShowPinList(null);
    }

    /// <summary>Show in the Tab Bar: every tab with a tick, staying open; the right-clicked tab gets the keyboard focus.</summary>
    private void ShowPinList(string? focusKey)
    {
        if (Vm is not { } vm) return;
        // Anchored to the whole bar, so the list doesn't move or close when the tab it came from leaves the bar.
        var menu = new ContextMenu { PlacementTarget = TabBar, Placement = PlacementMode.Bottom, DataContext = DataContext };
        menu.Items.Add(new MenuItem { Header = "Show in the Tab Bar", IsEnabled = false, FontWeight = FontWeights.SemiBold });
        menu.Items.Add(new Separator());
        MenuItem? focus = null;
        foreach (var key in KodiakCleaner.Core.Util.TabPins.Order)
        {
            var always = key == KodiakCleaner.Core.Util.TabPins.Always;
            var item = new MenuItem
            {
                Header = ArchivesViewModel.TabNames[key],
                IsCheckable = true,
                IsChecked = vm.IsPinned(key),
                IsEnabled = !always,
                StaysOpenOnClick = true,
                ToolTip = always ? "Archives and Images always stays in the tab bar." : "Ticked tabs show in the tab bar; the rest are under More….",
            };
            if (always) ToolTipService.SetShowOnDisabled(item, true);
            item.Checked += (_, _) => vm.Pin(key);
            item.Unchecked += (_, _) => vm.Unpin(key);
            menu.Items.Add(item);
            if (key == focusKey && !always) focus = item;
        }
        if (focus is not null) menu.Opened += (_, _) => focus.Focus();
        menu.IsOpen = true;
    }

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
