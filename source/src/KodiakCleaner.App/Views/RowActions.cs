using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Clicking, Shift-clicking and the right-click menu's selection actions on every table and tick-box list (Ted, 2026-12-01),
/// switched on with <see cref="ListSelect"/> by the shared styles:
/// <list type="bullet">
/// <item>A plain click anywhere on a table row ticks or unticks it (and highlights it). Buttons, links, edit boxes and switches in
/// the row keep their own clicks; a double-click keeps its own action and doesn't untick the row again.</item>
/// <item>Shift-click gives every row from the last clicked one to this one the last clicked row's tick.</item>
/// <item>Ctrl-click only highlights (Ted's choice): it picks rows for the right-click menu without changing the ticks.</item>
/// <item>The right-click menu keeps the page's own actions on top and adds, under a line: Select All, Select None, Invert
/// Selection, Tick/Untick Highlighted (two or more highlighted rows), Copy, and Copy Path and Open File Location for rows that are
/// files or folders (unless the page has its own). Ctrl+A ticks every row, Ctrl+C copies the highlighted rows.</item>
/// <item>Tables marked <c>RowActions.SelectAll="False"</c> (Drive Wiper, Driver Cleaner, Duplicate Finder) never tick every row at
/// once from the menu or Ctrl+A: one slip would wipe, remove or delete everything.</item>
/// </list>
/// Many rows are ticked through the page's <see cref="ITickRows"/> so the tick totals update once (the tick rule, 2026-10-24).
/// </summary>
public static class RowActions
{
    public static readonly DependencyProperty SelectAllProperty = DependencyProperty.RegisterAttached(
        "SelectAll", typeof(bool), typeof(RowActions), new PropertyMetadata(true));

    public static bool GetSelectAll(DependencyObject d) => (bool)d.GetValue(SelectAllProperty);
    public static void SetSelectAll(DependencyObject d, bool value) => d.SetValue(SelectAllProperty, value);

    /// <summary>The row (table) or tick box (list) a Shift-click counts from.</summary>
    private static readonly DependencyProperty AnchorProperty = DependencyProperty.RegisterAttached(
        "Anchor", typeof(object), typeof(RowActions), new PropertyMetadata(null));

    private static readonly object Added = new();   // Tag on the menu entries added here, so they're rebuilt on each opening

    // ---------------------------------------------------------------- tables

    internal static void Attach(DataGrid grid)
    {
        Detach(grid);
        grid.PreviewMouseRightButtonDown += RightDown;
        grid.ContextMenuOpening += Opening;
        grid.PreviewKeyDown += Keys;
        if (grid.ContextMenu is null && grid.ReadLocalValue(FrameworkElement.ContextMenuProperty) == DependencyProperty.UnsetValue)
            grid.ContextMenu = new ContextMenu { Tag = Added };
    }

    internal static void Detach(DataGrid grid)
    {
        grid.PreviewMouseRightButtonDown -= RightDown;
        grid.ContextMenuOpening -= Opening;
        grid.PreviewKeyDown -= Keys;
    }

    private static void RightDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);

    /// <summary>
    /// A plain click on a row (not on its tick box, which ticks itself): ticks or unticks it. With Shift: the range from the last
    /// clicked row. Called by ListSelect when the mouse is let go without a drag.
    /// </summary>
    internal static bool RowClicked(DataGrid grid, DataGridRow row)
    {
        if (row.Item is not { } item || item == CollectionView.NewItemPlaceholder) return false;
        var mods = Keyboard.Modifiers;
        if ((mods & ModifierKeys.Control) != 0) return false;          // Ctrl-click highlights only (Ted's choice)
        if (Tick(grid) is not var (tick, canTick)) return false;
        if ((mods & ModifierKeys.Shift) != 0) return ShiftClicked(grid, item, tick, canTick);
        grid.SetValue(AnchorProperty, item);
        if (canTick?.GetValue(item) is false) return false;
        Set(grid, new[] { item }, _ => tick.GetValue(item) is not true);
        return true;
    }

    /// <summary>A click on a row's own tick box: remembered for Shift-click; with Shift it ticks the range instead.</summary>
    internal static bool BoxClicked(DataGrid grid, CheckBox box)
    {
        if (Ancestor<DataGridRow>(box) is not { Item: { } item }) return false;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && Tick(grid) is var (tick, canTick))
            return ShiftClicked(grid, item, tick, canTick);
        grid.SetValue(AnchorProperty, item);
        return false;
    }

    private static bool ShiftClicked(DataGrid grid, object item, PropertyInfo tick, PropertyInfo? canTick)
    {
        var anchor = grid.GetValue(AnchorProperty);
        var from = anchor is null ? -1 : grid.Items.IndexOf(anchor);
        var to = grid.Items.IndexOf(item);
        if (to < 0) return false;
        if (from < 0)
        {
            grid.SetValue(AnchorProperty, item);
            from = to;
        }
        var on = from == to ? tick.GetValue(item) is not true : tick.GetValue(grid.Items[from]) is true;
        var rows = new List<object>();
        for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++)
            if (grid.Items[i] is { } r && r != CollectionView.NewItemPlaceholder && canTick?.GetValue(r) is not false) rows.Add(r);
        Set(grid, rows, _ => on);
        return true;
    }

    private static void Keys(object sender, KeyEventArgs e)
    {
        if (sender is not DataGrid grid || e.OriginalSource is TextBoxBase || Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.C && grid.SelectedItems.Count > 0)
        {
            CopyRows(grid);
            e.Handled = true;
        }
        else if (e.Key == Key.A && GetSelectAll(grid) && Tick(grid) is not null)
        {
            SelectAll(grid, true);
            e.Handled = true;
        }
    }

    /// <summary>Space with several highlighted rows: ticks them all, or unticks them when they're all ticked.</summary>
    internal static bool SpaceOnHighlighted(DataGrid grid)
    {
        if (Tick(grid) is not var (tick, canTick)) return false;
        var rows = Tickable(grid.SelectedItems, canTick);
        if (rows.Count == 0) return false;
        var on = !rows.All(r => tick.GetValue(r) is true);
        Set(grid, rows, _ => on);
        return true;
    }

    private static void Opening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not DataGrid grid || grid.ContextMenu is not { } menu) return;
        // Our own menu on a table that had none: not over the column headings, and only once the table has rows.
        var ours = menu.Tag == Added;
        if (ours && (grid.Items.Count == 0 || (e.OriginalSource is DependencyObject d && Ancestor<DataGridColumnHeader>(d) is not null)))
        {
            e.Handled = true;
            return;
        }
        Build(grid, menu);
        if (menu.Items.Count == 0) e.Handled = true;
    }

    private static void Build(DataGrid grid, ContextMenu menu)
    {
        foreach (var old in menu.Items.OfType<FrameworkElement>().Where(i => i.Tag == Added).ToList()) menu.Items.Remove(old);
        var own = menu.Items.OfType<MenuItem>().Select(i => i.Header as string).ToHashSet();
        var entries = new List<Control>();
        var highlighted = grid.SelectedItems.Cast<object>().Where(i => i != CollectionView.NewItemPlaceholder).ToList();

        if (Tick(grid) is var (tick, canTick))
        {
            if (GetSelectAll(grid))
            {
                entries.Add(Item("Select All", "", () => SelectAll(grid, true), "Ctrl+A"));
                entries.Add(Item("Select None", "", () => SelectAll(grid, false)));
                entries.Add(Item("Invert Selection", "", () =>
                {
                    var rows = Tickable(grid.Items, canTick);
                    Set(grid, rows, r => tick.GetValue(r) is not true);
                }));
            }
            else entries.Add(Item("Select None", "", () => SelectAll(grid, false)));
            var pick = Tickable(highlighted, canTick);
            if (pick.Count > 1)
            {
                entries.Add(Item($"Tick Highlighted ({pick.Count:N0})", "", () => Set(grid, pick, _ => true)));
                entries.Add(Item($"Untick Highlighted ({pick.Count:N0})", "", () => Set(grid, pick, _ => false)));
            }
        }
        if (highlighted.Count > 0)
        {
            if (entries.Count > 0) entries.Add(new Separator { Tag = Added });
            entries.Add(Item(highlighted.Count > 1 ? $"Copy ({highlighted.Count:N0} Rows)" : "Copy", "", () => CopyRows(grid), "Ctrl+C"));
            var paths = highlighted.Select(PathOf).Where(p => p is not null).Cast<string>().ToList();
            if (paths.Count > 0 && !own.Contains("Copy Path"))
                entries.Add(Item(paths.Count > 1 ? "Copy Paths" : "Copy Path", "", () => SetClipboard(string.Join(Environment.NewLine, paths))));
            if (paths.Count > 0 && !own.Contains("Open File Location") && !own.Contains("Open Folder") && (File.Exists(paths[0]) || Directory.Exists(paths[0])))
                entries.Add(Item("Open File Location", "", () => OpenLocation(paths[0])));
        }
        if (entries.Count == 0) return;
        if (menu.Items.Count > 0) menu.Items.Add(new Separator { Tag = Added });
        foreach (var entry in entries) menu.Items.Add(entry);
    }

    private static MenuItem Item(string header, string glyph, Action run, string? keys = null)
    {
        var item = new MenuItem
        {
            Header = header, Tag = Added, InputGestureText = keys ?? "",
            Icon = new TextBlock { Text = glyph, FontSize = 14 },
        };
        if (item.TryFindResource("Icon") is Style icon) ((TextBlock)item.Icon).Style = icon;
        else ((TextBlock)item.Icon).SetResourceReference(FrameworkElement.StyleProperty, "Icon");
        item.Click += (_, _) => run();
        return item;
    }

    /// <summary>Select All / Select None: the table's own Select All box when it has one (so the page's rules apply), else every row.</summary>
    private static void SelectAll(DataGrid grid, bool on)
    {
        var header = grid.Columns.Select(c => c.Header).OfType<CheckBox>().FirstOrDefault();
        if (header is not null && BindingOperations.GetBindingExpression(header, ToggleButton.IsCheckedProperty) is { } binding)
        {
            header.SetCurrentValue(ToggleButton.IsCheckedProperty, on);
            binding.UpdateSource();
            binding.UpdateTarget();
            return;
        }
        if (Tick(grid) is var (_, canTick)) Set(grid, Tickable(grid.Items, canTick), _ => on);
    }

    private static List<object> Tickable(IEnumerable rows, PropertyInfo? canTick) => rows.Cast<object>()
        .Where(r => r is not null && r != CollectionView.NewItemPlaceholder && canTick?.GetValue(r) is not false).ToList();

    /// <summary>Ticks rows as one change through the page (<see cref="ITickRows"/>), or row by row on a short list.</summary>
    private static void Set(DataGrid grid, IReadOnlyList<object> rows, Func<object, bool> want)
    {
        if (rows.Count == 0 || Tick(grid) is not var (tick, _)) return;
        if (grid.DataContext is ITickRows page && page.SetTicks(rows, want)) return;
        foreach (var row in rows)
        {
            var on = want(row);
            if (tick.GetValue(row) is not bool now || now != on) tick.SetValue(row, on);
        }
    }

    // ---------------------------------------------------------------- copy

    /// <summary>The highlighted rows as text, one per line with tabs between the columns (and the column names first when there are several).</summary>
    internal static string RowsText(DataGrid grid)
    {
        var columns = grid.Columns.Where(c => c.Visibility == Visibility.Visible && c.Header is string { Length: > 0 })
            .OrderBy(c => c.DisplayIndex).ToList();
        var rows = grid.Items.Cast<object>().Where(grid.SelectedItems.Contains).ToList();   // in the table's order, not the click order
        var text = new StringBuilder();
        if (rows.Count > 1) text.AppendLine(string.Join("\t", columns.Select(c => (string)c.Header)));
        foreach (var row in rows)
            text.AppendLine(string.Join("\t", columns.Select(c => CellText(c, row))));
        return text.ToString().TrimEnd('\r', '\n');
    }

    private static void CopyRows(DataGrid grid) => SetClipboard(RowsText(grid));

    private static string CellText(DataGridColumn column, object row)
    {
        var path = (column as DataGridBoundColumn)?.Binding is Binding b ? b.Path?.Path : null;
        if (string.IsNullOrEmpty(path) && column.ClipboardContentBinding is Binding cb) path = cb.Path?.Path;
        if (string.IsNullOrEmpty(path) && column is DataGridTemplateColumn t) path = TemplateText(t);
        if (string.IsNullOrEmpty(path)) path = column.SortMemberPath;
        if (string.IsNullOrEmpty(path)) return "";
        var value = Read(row, path);
        return (value?.ToString() ?? "").Replace('\t', ' ').Replace("\r", " ").Replace("\n", " ");
    }

    /// <summary>A template column's first TextBlock binding (Cleaner's Item column shows Name, then Description).</summary>
    private static string? TemplateText(DataGridTemplateColumn column)
    {
        if (column.CellTemplate?.LoadContent() is not DependencyObject content) return null;
        foreach (var block in LogicalTreeHelper.GetChildren(content).OfType<object>().Prepend(content).OfType<TextBlock>())
            if (BindingOperations.GetBinding(block, TextBlock.TextProperty)?.Path?.Path is { Length: > 0 } p) return p;
        return null;
    }

    private static object? Read(object? item, string path)
    {
        foreach (var part in path.Split('.'))
        {
            if (item is null || part.Contains('[')) return null;
            item = item.GetType().GetProperty(part)?.GetValue(item);
        }
        return item;
    }

    private static readonly string[] PathNames = { "FullPath", "Path", "FilePath", "File.Path", "Location" };

    /// <summary>The file or folder a row stands for, when it is one (a full path that is rooted).</summary>
    internal static string? PathOf(object row)
    {
        foreach (var name in PathNames)
            if (Read(row, name) is string { Length: > 3 } p && System.IO.Path.IsPathFullyQualified(p) && p.IndexOfAny(System.IO.Path.GetInvalidPathChars()) < 0)
                return p;
        return null;
    }

    private static void SetClipboard(string text)
    {
        if (text.Length > 0) ClipboardHelper.TryCopy(text);
    }

    private static void OpenLocation(string path)
    {
        try { Elevation.ShowInExplorer(path); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    // ---------------------------------------------------------------- lists of tick boxes

    /// <summary>A tick-box list on a card gets the same Select All / Select None / Invert Selection menu, unless something around it has one.</summary>
    internal static void Attach(ItemsControl list, FrameworkElement? card)
    {
        if (card is null || list.ContextMenu is not null) return;
        for (DependencyObject? d = list; d is not null; d = System.Windows.Media.VisualTreeHelper.GetParent(d))
        {
            if (d != list && d is FrameworkElement { ContextMenu: not null }) return;
            if (d == card) break;
        }
        list.ContextMenu = new ContextMenu { Tag = Added };
        list.ContextMenuOpening += ListOpening;
    }

    internal static void Detach(ItemsControl list)
    {
        list.ContextMenuOpening -= ListOpening;
        if (list.ContextMenu is { Tag: var tag } && tag == Added) list.ClearValue(FrameworkElement.ContextMenuProperty);
    }

    private static void ListOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ItemsControl list || list.ContextMenu is not { } menu) return;
        // A text box or drop-down inside the list keeps its own menu (Cut, Copy, Paste).
        if (e.OriginalSource is DependencyObject d && (Ancestor<TextBoxBase>(d) is not null || Ancestor<ComboBox>(d) is not null)) return;
        var boxes = ListSelect.Boxes(list).Where(b => b.IsEnabled).ToList();
        menu.Items.Clear();
        // The row's own actions first (IRowMenu), like a table's page actions above the selection entries.
        var row = (e.OriginalSource as FrameworkElement ?? Ancestor<FrameworkElement>(e.OriginalSource as DependencyObject))?.DataContext as IRowMenu;
        if (row is not null)
            foreach (var (header, glyph, run) in row.MenuActions) menu.Items.Add(Item(header, glyph, run));
        if (boxes.Count < 2)
        {
            if (menu.Items.Count == 0) e.Handled = true;
            return;
        }
        if (menu.Items.Count > 0) menu.Items.Add(new Separator { Tag = Added });
        if (GetSelectAll(list)) menu.Items.Add(Item("Select All", "", () => { foreach (var b in boxes) ListSelect.Press(b, true); }));
        menu.Items.Add(Item("Select None", "", () => { foreach (var b in boxes) ListSelect.Press(b, false); }));
        if (GetSelectAll(list))
            menu.Items.Add(Item("Invert Selection", "", () =>
            {
                var flip = boxes.Select(b => (b, on: b.IsChecked != true)).ToList();
                foreach (var (b, on) in flip) ListSelect.Press(b, on);
            }));
    }

    /// <summary>Shift-click in a tick-box list: every box from the last clicked one to this one takes the last one's tick.</summary>
    internal static bool ListBoxClicked(ItemsControl list, CheckBox box)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0 || list.GetValue(AnchorProperty) is not CheckBox anchor || anchor == box)
        {
            list.SetValue(AnchorProperty, box);
            return false;
        }
        // In screen order, down each column (Registry's Look For is A to Z down three columns), not the order the items were added.
        var boxes = ListSelect.Boxes(list).Where(b => b.IsVisible)
            .Select(b => (Box: b, At: b.TranslatePoint(new Point(0, 0), list)))
            .OrderBy(p => Math.Round(p.At.X / 24)).ThenBy(p => p.At.Y).Select(p => p.Box).ToList();
        var (from, to) = (boxes.IndexOf(anchor), boxes.IndexOf(box));
        if (from < 0 || to < 0)
        {
            list.SetValue(AnchorProperty, box);
            return false;
        }
        var on = anchor.IsChecked == true;
        for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++) ListSelect.Press(boxes[i], on);
        return true;
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>The row property a table's tick boxes are bound to, and the one that greys some out (from ListSelect).</summary>
    private static (PropertyInfo Tick, PropertyInfo? CanTick)? Tick(DataGrid grid) => ListSelect.TickPropertiesOf(grid);

    private static T? Ancestor<T>(DependencyObject? d) where T : DependencyObject
    {
        for (; d is not null; d = d is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
                 ? System.Windows.Media.VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is T found) return found;
        return null;
    }
}
