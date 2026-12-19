using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;

namespace KodiakCleaner.App.Views;

public partial class TaskManagerView : UserControl
{
    public TaskManagerView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is TaskManagerViewModel vm)
            {
                vm.SelectByPid = SelectByPid;
                vm.SortChanged += ShowSortArrow;
                vm.ColumnsChanged += ShowColumns;
                ShowColumns();
            }
        };
    }

    private TaskManagerViewModel? Vm => DataContext as TaskManagerViewModel;

    // Samples are only taken while the page is on screen.
    private void View_Loaded(object sender, RoutedEventArgs e) => Vm?.SetVisible(true);
    private void View_Unloaded(object sender, RoutedEventArgs e) => Vm?.SetVisible(false);

    /// <summary>The tree keeps its own order (a sorted DataGrid would pull children away from their parents), so a header click
    /// asks the view model to sort, and the arrow shows which way.</summary>
    private void Grid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        if (Vm is not { } vm || e.Column.SortMemberPath is not { Length: > 0 } member) return;
        vm.SortBy(member);
        foreach (var c in ProcessGrid.Columns) c.SortDirection = null;
        e.Column.SortDirection = vm.SortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending;
    }

    /// <summary>Hides the columns turned off under Options › Columns (Ted, 2026-12-19).</summary>
    private void ShowColumns()
    {
        if (Vm is not { } vm) return;
        foreach (var c in ProcessGrid.Columns)
            if (c.Header is string h && TaskManagerViewModel.HideableColumns.Contains(h))
                c.Visibility = vm.IsColumnShown(h) ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A tile set the sort: the arrow moves to its column.</summary>
    private void ShowSortArrow()
    {
        if (Vm is not { } vm) return;
        foreach (var c in ProcessGrid.Columns)
            c.SortDirection = c.SortMemberPath == vm.SortMember ? (vm.SortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending) : null;
    }

    /// <summary>Ctrl-click, Shift-click and dragging highlight several rows; the buttons and right-click menu act on all of them.</summary>
    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Vm is { } vm && sender is DataGrid grid) vm.Highlighted = grid.SelectedItems.OfType<ProcessRow>().ToList();
    }

    private void LockerGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Vm is { } vm && sender is DataGrid grid) vm.HighlightedLockers = grid.SelectedItems.OfType<LockerRow>().ToList();
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);

    /// <summary>Delete ends the highlighted processes (after the same question as the button); Left and Right fold the tree.</summary>
    private void Grid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (e.Key == Key.Delete && vm.EndCommand.CanExecute(null))
        {
            vm.EndCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key is Key.Left or Key.Right && vm.Selected is { HasChildren: true } row && row.IsExpanded != (e.Key == Key.Right))
        {
            vm.ToggleExpandCommand.Execute(row);
            e.Handled = true;
        }
    }

    private void SelectByPid(int pid)
    {
        if (Vm?.Rows.FirstOrDefault(r => r.Pid == pid) is not { } row) return;
        ProcessGrid.SelectedItem = row;
        ProcessGrid.ScrollIntoView(row);
    }

    // Files or folders dropped anywhere on the page go to Locked Files (as administrator, ElevatedFileDrop does this instead).
    private void Page_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    private void Page_Drop(object sender, DragEventArgs e)
    {
        if (Vm is { } vm && e.Data.GetData(DataFormats.FileDrop) is string[] paths) _ = vm.DropAsync(paths);
        e.Handled = true;
    }
}
