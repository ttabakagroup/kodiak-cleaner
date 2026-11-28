using System.Collections.Concurrent;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Type to find (Ted, 2026-11-28), as in File Explorer: with a table or list focused, typing a name jumps to the first entry that starts
/// with it and highlights it (tables) or moves the keyboard focus to it (lists of tick boxes, the sidebars), so a screen reader reads
/// it out. Letters typed close together make a word; the same letter again steps through the entries starting with it
/// (<see cref="TypeAheadSearch"/>). It never filters: the search boxes above tables do that.
/// <list type="bullet">
/// <item>Switched on for every DataGrid and ItemsControl by the shared styles in Controls.xaml, next to ListSelect.</item>
/// <item>A table matches the first column with a text header (its SortMemberPath or binding), else the row's Name. Set
/// <c>views:TypeAhead.Path</c> on a table or list whose names are elsewhere (Restore: Description).</item>
/// <item>A list only takes part when its rows hold a tick box, radio button or button to focus, and the row has a name (Path, or a
/// Name, Title, Label, Header, Text or DisplayName property).</item>
/// <item>Lists sharing a <c>views:TypeAhead.Group</c> in one window are searched as one, top to bottom (the main sidebar's Favorites,
/// Tools and Settings/About). Space or Enter then opens the page.</item>
/// <item>Never takes keys typed into a text box or an editable drop-down, never Ctrl or Alt shortcuts (those arrive as key presses,
/// not text), and Space only in the middle of a word, so Space still ticks the highlighted rows.</item>
/// </list>
/// </summary>
public static class TypeAhead
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(TypeAhead), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    /// <summary>The row property (dots for deeper ones, "Drive.Display") whose text is matched.</summary>
    public static readonly DependencyProperty PathProperty = DependencyProperty.RegisterAttached(
        "Path", typeof(string), typeof(TypeAhead), new PropertyMetadata(null));

    public static string? GetPath(DependencyObject d) => (string?)d.GetValue(PathProperty);
    public static void SetPath(DependencyObject d, string? value) => d.SetValue(PathProperty, value);

    /// <summary>Lists in one window with the same Group are searched together, in the order they appear from the top.</summary>
    public static readonly DependencyProperty GroupProperty = DependencyProperty.RegisterAttached(
        "Group", typeof(string), typeof(TypeAhead), new PropertyMetadata(null));

    public static string? GetGroup(DependencyObject d) => (string?)d.GetValue(GroupProperty);
    public static void SetGroup(DependencyObject d, string? value) => d.SetValue(GroupProperty, value);

    private static readonly DependencyProperty SearchProperty = DependencyProperty.RegisterAttached(
        "Search", typeof(TypeAheadSearch), typeof(TypeAhead), new PropertyMetadata(null));

    /// <summary>Names reported to tests and Narrator checks: the last entry type-ahead moved to.</summary>
    internal static object? LastFound { get; private set; }

    /// <summary>The word being typed in <paramref name="list"/> isn't finished: a Space belongs to it (ListSelect leaves it alone).</summary>
    public static bool IsTyping(ItemsControl list) =>
        SearchOf(list, create: false) is { } search && search.IsTyping(DateTime.UtcNow);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl list) return;
        list.PreviewTextInput -= TextTyped;
        list.PreviewKeyDown -= KeyPressed;
        if ((bool)e.NewValue)
        {
            list.PreviewTextInput += TextTyped;
            list.PreviewKeyDown += KeyPressed;
        }
    }

    private static TypeAheadSearch? SearchOf(ItemsControl list, bool create)
    {
        var owner = GroupLists(list) is { Count: > 1 } lists ? lists[0] : list;
        if (owner.GetValue(SearchProperty) is TypeAheadSearch search) return search;
        if (!create) return null;
        search = new TypeAheadSearch();
        owner.SetValue(SearchProperty, search);
        return search;
    }

    // ---------------------------------------------------------------- keys

    private static void TextTyped(object sender, TextCompositionEventArgs e)
    {
        var list = (ItemsControl)sender;
        if (e.Text.Length != 1 || !IsForThisList(list, e.OriginalSource)) return;
        var c = e.Text[0];
        // Space arrives as a key press first (KeyPressed); its text is never a search on its own.
        if (c == ' ')
        {
            if (IsTyping(list)) e.Handled = true;
            return;
        }
        if (Type(list, c)) e.Handled = true;
    }

    private static void KeyPressed(object sender, KeyEventArgs e)
    {
        var list = (ItemsControl)sender;
        if (Keyboard.Modifiers != ModifierKeys.None || !IsForThisList(list, e.OriginalSource)) return;
        // In the sidebars, Enter opens the page type-to-find moved to, as Space already does.
        if (e.Key == Key.Enter && e.OriginalSource is RadioButton { IsChecked: not true, IsEnabled: true } page)
        {
            page.IsChecked = true;
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Space) return;
        // Mid-word ("google c"), Space is part of the name, not a tick.
        if (IsTyping(list) && Type(list, ' ')) e.Handled = true;
    }

    /// <summary>The key was typed in this list itself (not a text box in it, nor a list nested inside it).</summary>
    private static bool IsForThisList(ItemsControl list, object source)
    {
        if (source is TextBoxBase or PasswordBox) return false;
        for (var d = source as DependencyObject; d is not null; d = Parent(d))
        {
            if (d is TextBoxBase or PasswordBox) return false;
            if (d is ComboBox { IsEditable: true }) return false;
            if (d is ItemsControl other && GetIsEnabled(other)) return other == list;
            // A drop-down or list box inside the list keeps its own type-to-find.
            if (d is ItemsControl { IsTextSearchEnabled: true }) return false;
        }
        return false;
    }

    private static DependencyObject? Parent(DependencyObject d) =>
        d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

    /// <summary>Runs one typed character against the list. True when the key belonged to the search (even with no match, so a
    /// table never starts editing a cell instead).</summary>
    private static bool Type(ItemsControl list, char c)
    {
        var now = DateTime.UtcNow;
        var lists = GroupLists(list) ?? new List<ItemsControl> { list };
        var entries = Entries(lists);
        if (entries.Count == 0) return false;
        var search = SearchOf(list, create: true)!;
        if (!search.Takes(c, now)) return false;

        var current = CurrentIndex(entries, list);
        var found = search.Next(c, entries.Count, i => entries[i].Name, current, now);
        if (found >= 0 && found != current) Go(entries[found]);
        else if (found >= 0) LastFound = entries[found].Item;
        return true;
    }

    // ---------------------------------------------------------------- what's in the list

    private readonly record struct Entry(ItemsControl List, object Item, string? Name);

    private static List<Entry> Entries(List<ItemsControl> lists)
    {
        var entries = new List<Entry>();
        foreach (var list in lists)
        {
            if (list is not DataGrid && !HasFocusableRows(list)) continue;
            var getter = NameGetter(list);
            if (getter is null) continue;
            foreach (var item in list.Items)
            {
                if (item is null || item == CollectionView.NewItemPlaceholder) continue;
                entries.Add(new Entry(list, item, getter(item)));
            }
        }
        return entries;
    }

    /// <summary>Lists of tick boxes, radio buttons or buttons take part; a list of plain text or cards doesn't.</summary>
    private static bool HasFocusableRows(ItemsControl list)
    {
        if (list.Items.Count == 0) return false;
        for (var i = 0; i < list.Items.Count; i++)
            if (list.ItemContainerGenerator.ContainerFromIndex(i) is DependencyObject container)
                return FocusTarget(container) is not null;
        return false;
    }

    /// <summary>Reads each row's name: the Path, else (tables) the first named column, else a Name-like property.</summary>
    private static Func<object, string?>? NameGetter(ItemsControl list)
    {
        var paths = new List<string>();
        if (GetPath(list) is { Length: > 0 } path) paths.Add(path);
        else
        {
            if (list is DataGrid grid && FirstNamedColumn(grid) is { } column && column.SortMemberPath is { Length: > 0 } member)
                paths.Add(member);
            paths.AddRange(NameProperties);
        }
        return item =>
        {
            if (item is string s) return s;
            foreach (var p in paths)
                if (Read(item, p, out var value)) return value?.ToString();
            return null;
        };
    }

    private static readonly string[] NameProperties = { "Name", "Title", "Label", "Header", "Text", "DisplayName" };

    /// <summary>The first shown column with a text header (the 48px tick column has a tick box or nothing as its header).</summary>
    private static DataGridColumn? FirstNamedColumn(DataGrid grid) =>
        grid.Columns.Where(c => c.Visibility == Visibility.Visible && c.Header is string { Length: > 0 })
                    .OrderBy(c => c.DisplayIndex).FirstOrDefault();

    private static readonly ConcurrentDictionary<(Type, string), PropertyInfo?> Properties = new();

    private static bool Read(object item, string path, out object? value)
    {
        value = item;
        foreach (var part in path.Split('.'))
        {
            if (value is null) return true;
            var property = Properties.GetOrAdd((value.GetType(), part), k => k.Item1.GetProperty(k.Item2, BindingFlags.Public | BindingFlags.Instance));
            if (property is null || property.GetIndexParameters().Length > 0) return false;
            value = property.GetValue(value);
        }
        return true;
    }

    /// <summary>Lists in the same window sharing this list's Group, top to bottom; null when it has none.</summary>
    private static List<ItemsControl>? GroupLists(ItemsControl list)
    {
        if (GetGroup(list) is not { Length: > 0 } group || Window.GetWindow(list) is not { } window) return null;
        var found = new List<ItemsControl>();
        Collect(window, group, found);
        return found.Where(l => l.IsVisible)
                    .OrderBy(l => l.TranslatePoint(new Point(0, 0), window).Y).ToList();
    }

    private static void Collect(DependencyObject d, string group, List<ItemsControl> found)
    {
        if (d is ItemsControl list && GetGroup(list) == group) found.Add(list);
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) Collect(VisualTreeHelper.GetChild(d, i), group, found);
    }

    // ---------------------------------------------------------------- where we are, and moving

    private static int CurrentIndex(List<Entry> entries, ItemsControl typedIn)
    {
        object? current = null;
        ItemsControl? owner = null;
        if (Keyboard.FocusedElement is DependencyObject focused)
            foreach (var list in entries.Select(e => e.List).Distinct())
            {
                if (list is DataGrid) continue;
                if (ItemsControl.ContainerFromElement(list, focused) is { } container)
                {
                    current = list.ItemContainerGenerator.ItemFromContainer(container);
                    owner = list;
                    break;
                }
            }
        if (owner is null && typedIn is DataGrid grid)
        {
            current = grid.CurrentItem ?? grid.SelectedItem;
            owner = grid;
        }
        if (owner is null || current is null) return -1;
        return entries.FindIndex(e => e.List == owner && Equals(e.Item, current));
    }

    private static void Go(Entry entry)
    {
        LastFound = entry.Item;
        if (entry.List is DataGrid grid) GoToRow(grid, entry.Item);
        else GoToListItem(entry.List, entry.Item);
    }

    /// <summary>Highlights just that row (as a click would), scrolls to it and puts the keyboard focus on it, so Narrator reads it.</summary>
    private static void GoToRow(DataGrid grid, object item)
    {
        var column = FirstNamedColumn(grid) ?? grid.Columns.OrderBy(c => c.DisplayIndex).FirstOrDefault();
        if (grid.SelectionMode == DataGridSelectionMode.Extended) grid.SelectedItems.Clear();
        grid.SelectedItem = item;
        if (column is not null) grid.CurrentCell = new DataGridCellInfo(item, column);
        grid.ScrollIntoView(item, column);
        grid.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (grid.ItemContainerGenerator.ContainerFromItem(item) is not DataGridRow row) return;
            var cell = column is null ? null : CellOf(row, column);
            if (cell is not null) cell.Focus();
            else row.Focus();
        });
    }

    private static DataGridCell? CellOf(DataGridRow row, DataGridColumn column) =>
        column.GetCellContent(row)?.Parent as DataGridCell ?? Descendants<DataGridCell>(row).FirstOrDefault(c => c.Column == column);

    private static void GoToListItem(ItemsControl list, object item)
    {
        if (list.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement container)
        {
            // A virtualized list hasn't made the row yet: scroll to it first.
            var index = list.Items.IndexOf(item);
            if (Descendants<VirtualizingPanel>(list).FirstOrDefault(p => p.IsItemsHost) is { } panel && index >= 0)
            {
                BringIndexIntoView?.Invoke(panel, new object[] { index });
                list.UpdateLayout();
            }
            if (list.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement made) return;
            container = made;
        }
        container.BringIntoView();
        if (FocusTarget(container) is { } target) target.Focus();
    }

    private static readonly MethodInfo? BringIndexIntoView =
        typeof(VirtualizingPanel).GetMethod("BringIndexIntoViewPublic", BindingFlags.Public | BindingFlags.Instance);

    /// <summary>The row's tick box, radio button or button that takes the keyboard focus.</summary>
    private static UIElement? FocusTarget(DependencyObject container) =>
        container is ButtonBase { Focusable: true, IsEnabled: true } self ? self
            : Descendants<ButtonBase>(container).FirstOrDefault(b => b.Focusable && b.IsEnabled && b.IsVisible);

    private static IEnumerable<T> Descendants<T>(DependencyObject d) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var child = VisualTreeHelper.GetChild(d, i);
            if (child is T t) yield return t;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }
}
