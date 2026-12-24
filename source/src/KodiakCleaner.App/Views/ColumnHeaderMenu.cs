using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Right-click any table's column heading for Fit Column to Contents and Put Column Widths Back: a click way to size columns as well
/// as dragging the heading's edge (WCAG 2.2 Dragging Movements, audit 2026-12-24). Registered once for every DataGrid in the app.
/// </summary>
public static class ColumnHeaderMenu
{
    // Each column's width as the page made it, noted the first time the menu opens, so Put Column Widths Back can restore it.
    private static readonly ConditionalWeakTable<DataGridColumn, StrongBox<DataGridLength>> Original = new();

    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(DataGridColumnHeader), UIElement.MouseRightButtonUpEvent, new MouseButtonEventHandler(OnRightClick));

    private static void OnRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGridColumnHeader { Column: { } column } header || header.ContextMenu is not null) return;
        if (FindGrid(header) is not { } grid) return;
        foreach (var c in grid.Columns) Original.GetValue(c, k => new StrongBox<DataGridLength>(k.Width));
        var menu = new ContextMenu { PlacementTarget = header, Placement = PlacementMode.MousePoint };
        menu.Items.Add(Item("Fit Column to Contents", () => column.Width = new DataGridLength(1, DataGridLengthUnitType.SizeToCells)));
        menu.Items.Add(Item("Put Column Widths Back", () =>
        {
            foreach (var c in grid.Columns)
                if (Original.TryGetValue(c, out var box)) c.Width = box.Value;
        }));
        menu.IsOpen = true;
        e.Handled = true;
    }

    private static MenuItem Item(string header, Action act)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => act();
        return item;
    }

    private static DataGrid? FindGrid(DependencyObject d)
    {
        for (var p = d; p is not null; p = System.Windows.Media.VisualTreeHelper.GetParent(p))
            if (p is DataGrid g) return g;
        return null;
    }
}
