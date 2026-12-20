using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.Views;

/// <summary>One toolbar group: its big button (Header, Icon) and the commands it opens.</summary>
[ContentProperty(nameof(Items))]
public sealed class ToolGroup
{
    public string Key { get; set; } = "";
    public string Header { get; set; } = "";
    public string Icon { get; set; } = "";
    public string? ToolTip { get; set; }
    public List<UIElement> Items { get; } = [];

    /// <summary>A single command shown as its own big button next to the groups (Close, Ted 2026-11-27), not a group that opens.
    /// Its one item is never shown: the button takes that item's command (binding included) and runs it when clicked.</summary>
    public bool IsCommand { get; set; }

    /// <summary>The commands laid out under the group button (none for a command button).</summary>
    internal IEnumerable<UIElement> Shown => IsCommand ? [] : Items;

    internal ToggleButton Button = null!;
    internal Panel? Panel;
    internal Popup? Popup;
}

/// <summary>
/// A grouped toolbar that never runs off a narrow window (Ted, 2026-11-27: the Archives and Discs toolbar wrapped onto a second
/// row and an opened group spilled off the edge; "we could try all five options"). The groups and their commands are declared
/// once; <see cref="Layout"/> lays them out as pop-out panels, one row with a More button, one row that shrinks to icons, a
/// scrolling row or a side rail. Right-click the toolbar (or Settings, Appearance) to switch; the choice is saved.
/// </summary>
[ContentProperty(nameof(Groups))]
public sealed class GroupToolbar : ContentControl
{
    public List<ToolGroup> Groups { get; } = [];

    public static readonly DependencyProperty OpenGroupProperty = DependencyProperty.Register(nameof(OpenGroup), typeof(string), typeof(GroupToolbar),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((GroupToolbar)d).SyncOpen()));

    /// <summary>The group whose commands are open ("" = none). One at a time.</summary>
    public string OpenGroup { get => (string)GetValue(OpenGroupProperty) ?? ""; set => SetValue(OpenGroupProperty, value ?? ""); }

    public static readonly DependencyProperty LayoutProperty = DependencyProperty.Register(nameof(Layout), typeof(ToolbarLayout), typeof(GroupToolbar),
        new PropertyMetadata(ToolbarLayouts.Default, (d, _) => ((GroupToolbar)d).Rebuild()));

    public ToolbarLayout Layout { get => (ToolbarLayout)GetValue(LayoutProperty); set => SetValue(LayoutProperty, value); }

    /// <summary>Set (inherited) while the buttons show icons only; the tile styles shrink on it.</summary>
    public static readonly DependencyProperty CompactProperty = DependencyProperty.RegisterAttached("Compact", typeof(bool), typeof(GroupToolbar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetCompact(DependencyObject d) => (bool)d.GetValue(CompactProperty);
    public static void SetCompact(DependencyObject d, bool value) => d.SetValue(CompactProperty, value);

    /// <summary>Set (inherited) in the side rail; the tile styles lay the icon beside the name.</summary>
    public static readonly DependencyProperty RailProperty = DependencyProperty.RegisterAttached("Rail", typeof(bool), typeof(GroupToolbar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetRail(DependencyObject d) => (bool)d.GetValue(RailProperty);
    public static void SetRail(DependencyObject d, bool value) => d.SetValue(RailProperty, value);

    /// <summary>Set on a group button that runs one command instead of opening a group; the tile style hides its arrow.</summary>
    public static readonly DependencyProperty PlainProperty = DependencyProperty.RegisterAttached("Plain", typeof(bool), typeof(GroupToolbar),
        new FrameworkPropertyMetadata(false));
    public static bool GetPlain(DependencyObject d) => (bool)d.GetValue(PlainProperty);
    public static void SetPlain(DependencyObject d, bool value) => d.SetValue(PlainProperty, value);

    /// <summary>Wine draws see-through pop-up windows badly (an X error closed the app in screenshot runs), so there the panel
    /// is a plain window. Real Windows always gets the rounded, see-through panel.</summary>
    internal static readonly bool WineCheck = RunsOnWine();

    private static bool RunsOnWine()
    {
        try { var ntdll = GetModuleHandle("ntdll.dll"); return ntdll != IntPtr.Zero && GetProcAddress(ntdll, "wine_get_version") != IntPtr.Zero; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string name);

    [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Ansi, BestFitMapping = false)]
    private static extern IntPtr GetProcAddress(IntPtr module, string name);

    private static readonly ConditionalWeakTable<UIElement, GroupToolbar> Owners = new();
    private readonly Dictionary<UIElement, double> _fullWidth = [];
    private bool _ready;
    private Window? _window;
    private string _closedKey = "";
    private long _closedAt;
    private OverflowRow? _overflow;
    private Button? _more;
    private ScrollViewer? _scroller;
    private Button? _left, _right;

    public GroupToolbar()
    {
        Focusable = false;
        Loaded += (_, _) =>
        {
            Prepare();
            if (Layout != Settings.Current.ArchivesToolbar) Layout = Settings.Current.ArchivesToolbar; // Settings may have changed it
            else if (Content is null) Rebuild();
            if (ToolbarLayouts.OpensPopOut(Layout)) OpenGroup = ""; // nothing floats open when the page appears
            if (Window.GetWindow(this) is { } w && !ReferenceEquals(_window, w))
            {
                _window = w;
                // A click anywhere else in the window, or the window moving or losing focus, closes an open panel (as well as the
                // panel's own StaysOpen, which Wine doesn't always honor).
                w.PreviewMouseDown += (_, e) =>
                {
                    if (!ToolbarLayouts.OpensPopOut(Layout) || OpenGroup == "") return;
                    if (e.OriginalSource is DependencyObject o && Groups.Any(g => IsInside(o, g.Button))) return; // the header handles it
                    // A click inside the open panel reaches here too (the panel belongs to this window): let its button run.
                    if (e.OriginalSource is DependencyObject inner && Groups.Any(g => g.Popup?.Child is { } c && IsInside(inner, c))) return;
                    OpenGroup = "";
                };
                // Wine activates the panel's own window when it's clicked, which deactivates this one; a click on the panel itself
                // must still reach its button, so the panel only closes when the pointer isn't over it.
                w.Deactivated += (_, _) =>
                {
                    if (ToolbarLayouts.OpensPopOut(Layout) && !Groups.Any(g => g.Popup is { } p && (p.IsKeyboardFocusWithin || p.Child?.IsMouseOver == true)))
                        OpenGroup = "";
                };
                w.LocationChanged += (_, _) => { if (ToolbarLayouts.OpensPopOut(Layout)) OpenGroup = ""; };
            }
        };
        Unloaded += (_, _) => { if (ToolbarLayouts.OpensPopOut(Layout)) OpenGroup = ""; };
        IsVisibleChanged += (_, e) => { if (e.NewValue is false && ToolbarLayouts.OpensPopOut(Layout)) OpenGroup = ""; };
        SizeChanged += (_, _) => FitPopups();
        ContextMenu = StyleMenu();
        ContextMenuOpening += (_, _) =>
        {
            foreach (var mi in ContextMenu?.Items.OfType<MenuItem>() ?? []) if (mi.Tag is ToolbarLayout l) mi.IsChecked = l == Layout;
        };
    }

    /// <summary>Where a command's own list (New, Save As) should open: under the button, or under whatever stands in for it when
    /// the button sits in a closed pop-out panel or behind More.</summary>
    public static UIElement AnchorFor(UIElement button)
    {
        if (!Owners.TryGetValue(button, out var bar)) return button;
        if (ToolbarLayouts.OpensPopOut(bar.Layout))
            return bar.Groups.FirstOrDefault(g => g.Items.Contains(button))?.Button ?? button;
        if (bar.Layout == ToolbarLayout.More && bar._overflow?.Hidden.Contains(button) == true && bar._more is { } more) return more;
        return button;
    }

    // ------------------------------------------------------------------ building

    private void Prepare()
    {
        if (_ready) return;
        _ready = true;
        foreach (var g in Groups)
        {
            var b = new ToggleButton { Content = g.Header, Tag = g.Icon, ToolTip = g.ToolTip is null ? g.Header : $"{g.Header}: {g.ToolTip}" };
            b.SetResourceReference(StyleProperty, "GroupTile");
            AutomationProperties.SetName(b, g.IsCommand ? g.Header : g.Header + " Commands");
            var group = g;
            b.Click += (_, _) => HeaderClicked(group);
            g.Button = b;
            if (g.IsCommand && g.Items.FirstOrDefault() is ButtonBase source)
            {
                SetPlain(b, true);
                if (BindingOperations.GetBindingBase(source, ButtonBase.CommandProperty) is { } binding) b.SetBinding(ButtonBase.CommandProperty, binding);
                else b.Command = source.Command;
                b.CommandParameter = source.CommandParameter;
                if (source.ToolTip is { } tip) b.ToolTip = tip;
                continue;
            }
            foreach (var item in g.Items)
            {
                Owners.AddOrUpdate(item, this);
                // Icons-only buttons still say what they are.
                if (item is ButtonBase { ToolTip: null, Content: string name } bb) bb.ToolTip = name.TrimEnd('…');
            }
        }
    }

    private void Rebuild()
    {
        if (!_ready) return;
        foreach (var g in Groups)
        {
            if (g.Popup is { } p) { p.IsOpen = false; p.Child = null; }
            g.Popup = null;
            Detach(g.Button);
            foreach (var item in g.Items) { Detach(item); item.Visibility = Visibility.Visible; }
            g.Panel?.Children.Clear();
            g.Panel = null;
            g.Button.HorizontalAlignment = HorizontalAlignment.Left;
            g.Button.Margin = new Thickness(0);
        }
        _overflow = null; _more = null; _scroller = null; _left = _right = null;
        Content = null;
        ClearValue(CompactProperty);
        SetRail(this, Layout == ToolbarLayout.Rail);

        Content = Layout switch
        {
            ToolbarLayout.PopOut or ToolbarLayout.PopOutIcons => BuildPopOut(),
            ToolbarLayout.More => BuildMore(),
            ToolbarLayout.Scroll => BuildScroll(),
            ToolbarLayout.Rail => BuildRail(),
            _ => BuildInline(new GapWrapPanel()),
        };
        if (Parent is FrameworkElement host)
        {
            DockPanel.SetDock(host, Layout == ToolbarLayout.Rail ? Dock.Left : Dock.Top);
            host.Margin = Layout == ToolbarLayout.Rail ? new Thickness(0, 0, 12, 0) : new Thickness(0, 0, 0, 12);
        }
        SyncOpen();
        InvalidateMeasure();
    }

    /// <summary>1: the group buttons in a row; a group's commands float in a panel under its button.</summary>
    private UIElement BuildPopOut()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var g in Groups)
        {
            g.Button.Margin = new Thickness(0, 0, 12, 0);
            row.Children.Add(g.Button);
            if (g.IsCommand) continue;
            var wrap = new GapWrapPanel();
            foreach (var item in g.Items) wrap.Children.Add(item);
            var card = new Border { Padding = new Thickness(10, 10, 4, 10), Child = wrap };
            card.SetResourceReference(StyleProperty, "Card");
            SetCompact(card, false); // full-size commands in the panel, whatever the group buttons do
            var group = g;
            card.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => { if (OpenGroup == group.Key) OpenGroup = ""; }));
            card.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                OpenGroup = "";
                group.Button.Focus();
                e.Handled = true;
            };
            var pop = new Popup
            {
                Child = card, PlacementTarget = this, Placement = PlacementMode.Bottom, VerticalOffset = 6, // offset set in PlacePopup StaysOpen = false,
                AllowsTransparency = !WineCheck, PopupAnimation = Motion.Instance.Enabled ? PopupAnimation.Fade : PopupAnimation.None,
            };
            pop.Closed += (_, _) =>
            {
                _closedKey = group.Key;
                _closedAt = Environment.TickCount64;
                if (OpenGroup == group.Key) OpenGroup = "";
            };
            g.Popup = pop;
            row.Children.Add(pop);
        }
        FitPopups();
        return row;
    }

    /// <summary>3 (and the old layout): each group button with its commands sliding open beside it.</summary>
    private UIElement BuildInline(Panel row)
    {
        foreach (var g in Groups)
        {
            var pair = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 4) };
            pair.Children.Add(g.Button);
            if (g.IsCommand) { row.Children.Add(pair); continue; }
            var cmds = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0) };
            SlideOpen.SetEnabled(cmds, true);
            foreach (var item in g.Items) cmds.Children.Add(item);
            g.Panel = cmds;
            pair.Children.Add(cmds);
            row.Children.Add(pair);
        }
        return row;
    }

    /// <summary>2: one row; what doesn't fit goes behind a More button at the end.</summary>
    private UIElement BuildMore()
    {
        var row = new OverflowRow();
        foreach (var g in Groups)
        {
            g.Button.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(g.Button);
            foreach (var item in g.Shown) row.Children.Add(item);
        }
        var more = new Button { Content = "More", Tag = "", ToolTip = "Shows the commands that don't fit." };
        more.SetResourceReference(StyleProperty, "ToolTile");
        more.Click += (_, _) => ShowMore();
        row.Children.Add(more);
        row.More = more;
        _overflow = row;
        _more = more;
        return row;
    }

    /// <summary>4: one row that scrolls sideways, with arrows that show when it doesn't fit.</summary>
    private UIElement BuildScroll()
    {
        var row = (Panel)BuildInline(new StackPanel { Orientation = Orientation.Horizontal });
        row.Margin = new Thickness(3); // focus rings inside the scroller's clip
        var sv = new ScrollViewer
        {
            Content = row, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        _left = Arrow("", "Scroll Left", () => sv.ScrollToHorizontalOffset(sv.HorizontalOffset - 180));
        _right = Arrow("", "Scroll Right", () => sv.ScrollToHorizontalOffset(sv.HorizontalOffset + 180));
        sv.ScrollChanged += (_, _) => UpdateArrows();
        sv.PreviewMouseWheel += (_, e) =>
        {
            if (sv.ExtentWidth <= sv.ViewportWidth + 1) return; // nothing to scroll: the page scrolls
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta);
            e.Handled = true;
        };
        _scroller = sv;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(sv, 1);
        Grid.SetColumn(_right, 2);
        _left.Margin = new Thickness(0, 0, 6, 0);
        _right.Margin = new Thickness(6, 0, 0, 0);
        grid.Children.Add(_left);
        grid.Children.Add(sv);
        grid.Children.Add(_right);
        UpdateArrows();
        return grid;
    }

    /// <summary>5: a column down the left of the page; a group's commands open below its button.</summary>
    private UIElement BuildRail()
    {
        var col = new StackPanel { Margin = new Thickness(3) };
        foreach (var g in Groups)
        {
            g.Button.HorizontalAlignment = HorizontalAlignment.Stretch;
            g.Button.Margin = new Thickness(0, 0, 0, 6);
            col.Children.Add(g.Button);
            if (g.IsCommand) continue;
            var cmds = new StackPanel { Margin = new Thickness(12, 0, 0, 8) };
            foreach (var item in g.Items) cmds.Children.Add(item);
            g.Panel = cmds;
            col.Children.Add(cmds);
        }
        return new ScrollViewer
        {
            Content = col, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false, MinWidth = 170,
        };
    }

    // ------------------------------------------------------------------ opening and closing

    private void HeaderClicked(ToolGroup g)
    {
        if (g.IsCommand) // runs its command (ButtonBase does that); it never stays lit or opens anything
        {
            g.Button.IsChecked = false;
            if (OpenGroup != "") OpenGroup = "";
            return;
        }
        // The pop-out panel closes itself as the mouse goes down outside it, its own button included: that click means "close".
        var justClosed = _closedKey == g.Key && Environment.TickCount64 - _closedAt < 300;
        OpenGroup = g.Button.IsChecked == true && !justClosed ? g.Key : "";
        if (OpenGroup == g.Key && g.Popup is { } && InputManager.Current.MostRecentInputDevice is KeyboardDevice) // opened from the keyboard: go into the panel
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => g.Items.FirstOrDefault(i => i.IsEnabled && i.Focusable)?.Focus());
    }

    private void SyncOpen()
    {
        if (!_ready) return;
        var open = OpenGroup;
        foreach (var g in Groups)
        {
            var isOpen = g.Key == open;
            g.Button.IsChecked = isOpen;
            if (g.Popup is { } p)
            {
                if (isOpen && IsVisible && !p.IsOpen) PlacePopup(g);
                p.IsOpen = isOpen && IsVisible;
            }
            else if (g.Panel is { } panel) panel.Visibility = isOpen ? Visibility.Visible : Visibility.Collapsed;
            else foreach (var item in g.Shown) item.Visibility = isOpen ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_scroller is { } && Groups.FirstOrDefault(g => g.Key == open)?.Panel is { } shown) BringIntoViewLater(shown);
    }

    private async void BringIntoViewLater(FrameworkElement panel)
    {
        await Task.Delay(Motion.Instance.Enabled ? 300 : 30); // after it has slid open
        if (panel.IsVisible) panel.BringIntoView();
    }

    private void ShowMore()
    {
        if (_overflow is null || _more is null) return;
        var menu = new ContextMenu { PlacementTarget = _more, Placement = PlacementMode.Bottom };
        foreach (var el in _overflow.Hidden)
        {
            if (Groups.FirstOrDefault(g => g.Button == el && !g.IsCommand) is { } g)
            {
                if (menu.Items.Count > 0) menu.Items.Add(new Separator());
                var mi = new MenuItem { Header = g.Header, IsCheckable = true, IsChecked = OpenGroup == g.Key, Icon = Glyph(g.Icon) };
                mi.Click += (_, _) => OpenGroup = OpenGroup == g.Key ? "" : g.Key;
                menu.Items.Add(mi);
            }
            else if (el is ButtonBase b)
            {
                if (menu.Items.Count > 0 && Groups.Any(g => g.Button == el)) menu.Items.Add(new Separator());
                var mi = new MenuItem { Header = b.Content, IsEnabled = b.IsEnabled, Icon = Glyph(b.Tag as string), ToolTip = b.ToolTip };
                mi.Click += (_, _) => Press(b);
                menu.Items.Add(mi);
            }
        }
        menu.IsOpen = true;
    }

    /// <summary>Does what clicking the button does: its Click handlers, then its command.</summary>
    private static void Press(ButtonBase b)
    {
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b));
        if (b.Command is { } c && c.CanExecute(b.CommandParameter)) c.Execute(b.CommandParameter);
    }

    /// <summary>Right-click: a heading, then every style with the current one checked.</summary>
    private ContextMenu StyleMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = "Toolbar Style", IsEnabled = false, FontWeight = FontWeights.SemiBold });
        menu.Items.Add(new Separator());
        foreach (var (layout, name) in ToolbarLayouts.All)
        {
            var mi = new MenuItem { Header = name, IsCheckable = true, IsChecked = Layout == layout, Tag = layout };
            var l = layout;
            mi.Click += (_, _) => Choose(l);
            menu.Items.Add(mi);
        }
        return menu;
    }

    /// <summary>Switches the style and remembers it ([Appearance] ArchivesToolbar).</summary>
    public void Choose(ToolbarLayout layout)
    {
        Layout = layout;
        if (Settings.Current.ArchivesToolbar == layout) return;
        Settings.Current.ArchivesToolbar = layout;
        try { Settings.Current.Save(); }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or System.IO.IOException) { }
    }

    // ------------------------------------------------------------------ sizes

    /// <summary>Clear, but there: right-clicks on the empty part of the toolbar reach it (and open Toolbar Style).</summary>
    protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

    protected override Size MeasureOverride(Size constraint)
    {
        if (_ready && ToolbarLayouts.CanShrink(Layout) && double.IsFinite(constraint.Width))
        {
            var full = 0.0;
            foreach (var g in Groups)
            {
                full += FullWidth(g.Button) + (Layout == ToolbarLayout.Icons ? 10 : 0);
                if (Layout == ToolbarLayout.Icons && g.Key == OpenGroup) full += 6 + g.Items.Where(i => i.Visibility != Visibility.Collapsed).Sum(FullWidth);
            }
            var compact = full > constraint.Width;
            if (GetCompact(this) != compact) SetCompact(this, compact);
        }
        return base.MeasureOverride(constraint);
    }

    /// <summary>A button's width at full size (icon above name), measured once and remembered.</summary>
    private double FullWidth(UIElement el)
    {
        if (_fullWidth.TryGetValue(el, out var w)) return w;
        el.SetValue(CompactProperty, false);
        el.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        w = el.DesiredSize.Width;
        el.ClearValue(CompactProperty);
        el.InvalidateMeasure();
        if (w > 0) _fullWidth[el] = w;
        return w;
    }

    private void FitPopups()
    {
        foreach (var g in Groups)
            if (g.Popup?.Child is Border { Child: GapWrapPanel wrap }) wrap.MaxWidth = Math.Max(280, ActualWidth - 16);
    }

    /// <summary>Under its group button, moved left as far as needed to keep the panel inside the toolbar (so it never hangs off the
    /// window's edge); a panel wider than the toolbar wraps onto more rows.</summary>
    private void PlacePopup(ToolGroup g)
    {
        if (g.Popup?.Child is not FrameworkElement card) return;
        FitPopups();
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var x = g.Button.TranslatePoint(new Point(0, 0), this).X;
        g.Popup.HorizontalOffset = Math.Max(0, Math.Min(x, ActualWidth - card.DesiredSize.Width));
    }

    private void UpdateArrows()
    {
        if (_scroller is not { } sv || _left is null || _right is null) return;
        var scrolls = sv.ExtentWidth > sv.ViewportWidth + 1;
        _left.Visibility = _right.Visibility = scrolls ? Visibility.Visible : Visibility.Collapsed;
        _left.IsEnabled = sv.HorizontalOffset > 0.5;
        _right.IsEnabled = sv.HorizontalOffset < sv.ScrollableWidth - 0.5;
    }

    // ------------------------------------------------------------------ helpers

    private Button Arrow(string glyph, string name, Action scroll)
    {
        var b = new Button { Content = Glyph(glyph), ToolTip = name, Padding = new Thickness(0), MinWidth = 0, Width = 30, VerticalAlignment = VerticalAlignment.Stretch };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => scroll();
        return b;
    }

    private TextBlock? Glyph(string? glyph)
    {
        if (string.IsNullOrEmpty(glyph)) return null;
        var t = new TextBlock { Text = glyph, FontSize = 14 };
        t.SetResourceReference(StyleProperty, "Icon");
        return t;
    }

    private static void Detach(UIElement el)
    {
        switch (LogicalTreeHelper.GetParent(el) ?? VisualTreeHelper.GetParent(el))
        {
            case Panel p: p.Children.Remove(el); break;
            case Decorator d when d.Child == el: d.Child = null; break;
            case ContentControl c when c.Content == el: c.Content = null; break;
            case Popup pop when pop.Child == el: pop.Child = null; break;
        }
    }

    private static bool IsInside(DependencyObject? o, DependencyObject container)
    {
        for (; o is not null; o = o is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o))
            if (ReferenceEquals(o, container)) return true;
        return false;
    }
}

/// <summary>The More style's row: buttons left to right, and whatever doesn't fit is left out (listed in <see cref="Hidden"/>)
/// with room kept for <see cref="More"/> at the end.</summary>
internal sealed class OverflowRow : Panel
{
    public UIElement? More { get; set; }
    public List<UIElement> Hidden { get; } = [];

    protected override Size MeasureOverride(Size available)
    {
        var shown = new List<UIElement>();
        var height = 0.0;
        foreach (UIElement c in InternalChildren)
        {
            c.Measure(new Size(double.PositiveInfinity, available.Height));
            if (c != More && c.Visibility != Visibility.Collapsed) shown.Add(c);
            height = Math.Max(height, c.DesiredSize.Height);
        }
        var moreWidth = More?.DesiredSize.Width ?? 0;
        var fit = ToolbarLayouts.FitCount(shown.Select(c => c.DesiredSize.Width).ToList(), available.Width, moreWidth);
        Hidden.Clear();
        Hidden.AddRange(shown.Skip(fit));
        var width = shown.Take(fit).Sum(c => c.DesiredSize.Width) + (Hidden.Count > 0 ? moreWidth : 0);
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var x = 0.0;
        foreach (UIElement c in InternalChildren)
        {
            var show = c == More ? Hidden.Count > 0 : c.Visibility != Visibility.Collapsed && !Hidden.Contains(c);
            if (!show) { c.Arrange(new Rect(0, 0, 0, 0)); continue; }
            c.Arrange(new Rect(x, 0, c.DesiredSize.Width, final.Height));
            x += c.DesiredSize.Width;
        }
        return final;
    }
}
