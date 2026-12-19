using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Remember How Lists Are Sorted (Ted, 2026-12-19; Settings › Tools › Lists and Tables): every table keeps the column it was last
/// sorted by. On for every DataGrid through the shared style. A table's key is its page (the UserControl it sits in) plus its
/// x:Name, or its place among that page's tables, unless <see cref="KeyProperty"/> names it. The saved sort is put back the way a
/// click on the heading does it, so pages with their own sorting (Task Manager's tree, the Cleaner's groups) sort their own way.
/// </summary>
public static class SortMemory
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(SortMemory), new PropertyMetadata(false, OnIsEnabledChanged));
    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    /// <summary>A fixed key for a table whose place on its page can change.</summary>
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
        "Key", typeof(string), typeof(SortMemory), new PropertyMetadata(null));
    public static string? GetKey(DependencyObject d) => (string?)d.GetValue(KeyProperty);
    public static void SetKey(DependencyObject d, string? value) => d.SetValue(KeyProperty, value);

    private static readonly DependencyProperty ApplyingProperty = DependencyProperty.RegisterAttached(
        "Applying", typeof(bool), typeof(SortMemory), new PropertyMetadata(false));

    private static readonly MethodInfo? OnSorting = typeof(DataGrid).GetMethod("OnSorting", BindingFlags.Instance | BindingFlags.NonPublic);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DataGrid grid) return;
        if ((bool)e.NewValue)
        {
            grid.Loaded += Grid_Loaded;
            grid.Sorting += Grid_Sorting;
            DependencyPropertyDescriptor.FromProperty(ItemsControl.ItemsSourceProperty, typeof(DataGrid))?.AddValueChanged(grid, ItemsSourceChanged);
        }
        else
        {
            grid.Loaded -= Grid_Loaded;
            grid.Sorting -= Grid_Sorting;
            DependencyPropertyDescriptor.FromProperty(ItemsControl.ItemsSourceProperty, typeof(DataGrid))?.RemoveValueChanged(grid, ItemsSourceChanged);
        }
    }

    private static void Grid_Loaded(object sender, RoutedEventArgs e) => Restore((DataGrid)sender);

    // A page that hands the table a new list loses the sort; it is put back once the list is in.
    private static void ItemsSourceChanged(object? sender, EventArgs e)
    {
        if (sender is DataGrid grid && grid.IsLoaded)
            grid.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Restore(grid));
    }

    private static void Grid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        var grid = (DataGrid)sender;
        if ((bool)grid.GetValue(ApplyingProperty) || !Settings.Current.RememberSorts) return;
        var column = e.Column;
        // The new direction is set once the click has been handled.
        grid.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (column.SortDirection is not { } dir || KeyOf(grid) is not { } key || ColumnId(column) is not { } id) return;
            var value = ListSorts.Write(id, dir == ListSortDirection.Descending);
            if (Settings.Current.Sorts.TryGetValue(key, out var old) && old == value) return;
            Settings.Current.Sorts[key] = value;
            Settings.Current.Save();
        });
    }

    private static void Restore(DataGrid grid)
    {
        if (!Settings.Current.RememberSorts || OnSorting is null || KeyOf(grid) is not { } key) return;
        if (!Settings.Current.Sorts.TryGetValue(key, out var saved) || ListSorts.Read(saved) is not { } sort) return;
        var column = grid.Columns.FirstOrDefault(c => string.Equals(ColumnId(c), sort.Column, StringComparison.OrdinalIgnoreCase));
        if (column is null || !column.CanUserSort) return;
        var want = sort.Descending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        if (column.SortDirection == want && grid.Items.SortDescriptions.Count > 0) return;
        grid.SetValue(ApplyingProperty, true);
        try
        {
            foreach (var c in grid.Columns) c.SortDirection = null;
            // As a heading click: once, and once more if that went the other way (some columns start Z to A).
            OnSorting.Invoke(grid, [new DataGridSortingEventArgs(column)]);
            if (column.SortDirection != want) OnSorting.Invoke(grid, [new DataGridSortingEventArgs(column)]);
        }
        catch (Exception ex) when (ex is TargetInvocationException or InvalidOperationException) { }
        finally { grid.SetValue(ApplyingProperty, false); }
    }

    private static string? ColumnId(DataGridColumn c) =>
        !string.IsNullOrEmpty(c.SortMemberPath) ? c.SortMemberPath : c.Header as string;

    private static string? KeyOf(DataGrid grid)
    {
        if (GetKey(grid) is { Length: > 0 } fixedKey) return fixedKey;
        UserControl? page = null;
        for (DependencyObject? d = grid; d is not null; d = VisualTreeHelper.GetParent(d))
            if (d is UserControl uc) { page = uc; break; }
        if (page is null) return null;
        var name = page.GetType().Name.Replace("View", "", StringComparison.Ordinal).Replace("Tab", "", StringComparison.Ordinal);
        if (grid.Name.Length > 0) return $"{name}.{grid.Name}";
        int index = 0;
        foreach (var g in Descendants<DataGrid>(page))
        {
            if (ReferenceEquals(g, grid)) return index == 0 ? name : $"{name}.{index}";
            index++;
        }
        return name;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        // Logical tree: tables on tabs or pages not shown yet still count, so a table's place never depends on what's open.
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T t) yield return t;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }
}
