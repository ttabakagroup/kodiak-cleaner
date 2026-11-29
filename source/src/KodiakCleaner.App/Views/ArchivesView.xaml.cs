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

    // ===== Pinned tabs (Ted, 2026-11-29): right-click a tab to pin it to the bar or unpin it, so it isn't behind More… every time. =====

    /// <summary>Right-click a tab in the bar: Unpin from Tab Bar (it goes back under More…).</summary>
    private void Tab_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string key } target || Vm is not { } vm) return;
        e.Handled = true;
        ShowPinMenu(target, MenuEntry("Unpin from Tab Bar", "\uE77A", () => vm.Unpin(key)));
    }

    /// <summary>Right-click a tab in the More… list: Pin to Tab Bar.</summary>
    private void MoreItem_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not MenuItem { CommandParameter: string key } || Vm is not { } vm) return;
        e.Handled = true;
        if (MoreTabs.ContextMenu is { } more) more.IsOpen = false;
        var name = ArchivesViewModel.TabNames[key];
        ShowPinMenu(MoreTabs, MenuEntry("Open " + name, "\uE8A7", () => vm.Tab = key), MenuEntry("Pin " + name + " to Tab Bar", "\uE718", () => vm.Pin(key)));
    }

    /// <summary>Right-click More… itself: pin any of the tabs it holds.</summary>
    private void MoreTabs_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm is not { } vm) return;
        e.Handled = true;
        ShowPinMenu(MoreTabs, [.. vm.MoreKeys.Select(k => MenuEntry("Pin " + ArchivesViewModel.TabNames[k] + " to Tab Bar", "\uE718", () => vm.Pin(k)))]);
    }

    private void ShowPinMenu(FrameworkElement target, params MenuItem[] items)
    {
        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom, DataContext = DataContext };
        foreach (var item in items) menu.Items.Add(item);
        menu.IsOpen = true;
    }

    private MenuItem MenuEntry(string header, string glyph, Action click)
    {
        var item = new MenuItem { Header = header, Icon = new TextBlock { Text = glyph, Style = (Style)FindResource("Icon"), FontSize = 14 } };
        item.Click += (_, _) => click();
        return item;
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
