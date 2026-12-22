using System.Windows;
using System.Windows.Controls;
using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Media;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Shows the open page and keeps the pages already visited, hidden, so going back to one shows it straight away with its
/// lists, scroll position and sorting as they were. A ContentControl threw each page away and built it again from scratch
/// on every visit, which was the short pause when switching pages (Ted, 2026-10-23). Hidden pages are Collapsed, so they
/// take no layout or drawing, and the busy bars stop moving while hidden (they only move while visible).
/// Each page sits in a vertical scroll area (Ted, 2026-11-27): it fills the window as before, but never gets shorter than its
/// own MinHeight (or <see cref="DefaultFloor"/>); a shorter window scrolls the page instead of squeezing its lists until
/// they overlap. A page's own lists and scroll areas keep a fixed height, so they still scroll and virtualize as before.
/// </summary>
public sealed class PageHost : Grid
{
    /// <summary>The shortest any page gets before it scrolls, when the page doesn't set a MinHeight of its own.</summary>
    public const double DefaultFloor = 480;

    public static readonly DependencyProperty PageProperty = DependencyProperty.Register(nameof(Page), typeof(object), typeof(PageHost),
        new PropertyMetadata(null, (d, e) => ((PageHost)d).Show(e.NewValue)));

    /// <summary>The page's view model; its view comes from the DataTemplates in MainWindow.xaml.</summary>
    public object? Page { get => GetValue(PageProperty); set => SetValue(PageProperty, value); }

    private readonly Dictionary<object, ScrollViewer> _built = new();

    private static readonly DependencyPropertyDescriptor MinHeightWatch =
        DependencyPropertyDescriptor.FromProperty(MinHeightProperty, typeof(FrameworkElement));

    private void Show(object? page)
    {
        ScrollViewer? shown = page is null ? null : Build(page);
        bool changed = shown is not null && shown != _current;
        _current = shown;
        foreach (var child in _built.Values)
        {
            // The page being left may hold the keyboard focus (opened from the corner card or a jump list): let it go, so
            // keys never go to a hidden page.
            if (child != shown && child.IsKeyboardFocusWithin) Keyboard.ClearFocus();
            child.Visibility = child == shown ? Visibility.Visible : Visibility.Collapsed;
        }
        // The page rises into place and its cards follow (Ted, 2026-12-06); only render transforms and opacity, so nothing in the
        // layout moves, and nothing runs once it has arrived. After layout, so a page built just now has its cards.
        if (changed && shown!.Content is FrameworkElement content)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => MotionFx.EnterPage(content));
    }

    private ScrollViewer? _current;

    /// <summary>The page shown now (its view model), or null.</summary>
    public object? CurrentPage => _current is null ? null : _built.FirstOrDefault(b => b.Value == _current).Key;

    /// <summary>Whether a page's view has been built (and is kept).</summary>
    public bool IsBuilt(object page) => _built.ContainsKey(page);

    /// <summary>The page view models whose views are built.</summary>
    public IReadOnlyList<object> BuiltPages => _built.Keys.ToList();

    private readonly Dictionary<ScrollViewer, (FrameworkElement View, EventHandler Handler)> _minWatches = new();

    /// <summary>Makes the page's view (once) and adds it, collapsed, to the kept pages.</summary>
    private ScrollViewer Build(object page)
    {
        if (_built.TryGetValue(page, out var built)) return built;
        var presenter = new ContentPresenter { Content = page, Margin = new Thickness(4, 4, BarReach, 0) }; // focus rings inside the clip
        var sv = new ScrollViewer
        {
            // The scroll bar sits in the middle of the gap right of the page (Ted, 2026-11-27): the viewer reaches past the
            // page's right edge by BarReach, and the page keeps its usual right edge whether the bar shows or not.
            Content = presenter, Focusable = false, Margin = new Thickness(-4, -4, -BarReach, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Visibility = Visibility.Collapsed,
        };
        sv.SizeChanged += (_, _) => Fit(sv, presenter);
        sv.PreviewMouseWheel += (_, e) => WheelPage(sv, e);
        sv.ScrollChanged += (_, _) => PlaceBar(sv, presenter);
        sv.Loaded += (_, _) => PlaceBar(sv, presenter);
        presenter.Loaded += (_, _) =>
        {
            if (View(presenter) is { } view && !_minWatches.ContainsKey(sv))
            {
                EventHandler h = (_, _) => Fit(sv, presenter);
                MinHeightWatch.AddValueChanged(view, h);
                _minWatches[sv] = (view, h);
            }
            Fit(sv, presenter);
        };
        _built[page] = sv;
        Children.Add(sv);
        return sv;
    }

    /// <summary>
    /// Ready Tools (Ted, 2026-12-10): builds a page that isn't open yet, so opening it later shows it at once. It is laid out
    /// hidden (Visibility Hidden takes part in layout, so the page's templates are made and measured, but nothing is drawn and it
    /// can't be clicked or focused), then collapsed. Returns false when it was built already.
    /// </summary>
    public bool Prepare(object page)
    {
        if (_built.ContainsKey(page)) return false;
        var sv = Build(page);
        sv.IsHitTestVisible = false;
        sv.Visibility = Visibility.Hidden;
        sv.UpdateLayout(); // builds and measures it now, while Ready Tools has the time
        if (sv != _current) sv.Visibility = Visibility.Collapsed;
        sv.IsHitTestVisible = true;
        return true;
    }

    /// <summary>
    /// Ready Tools: lets a page that isn't open go, to give its memory back. The view model (and what the page holds) stays; the
    /// view is built again the next time the page is opened or got ready. Its sorting lives in the list's own view, so it stays too.
    /// </summary>
    public bool DropPage(object page)
    {
        if (!_built.TryGetValue(page, out var sv) || sv == _current) return false;
        if (sv.IsKeyboardFocusWithin) Keyboard.ClearFocus();
        if (_minWatches.Remove(sv, out var watch)) MinHeightWatch.RemoveValueChanged(watch.View, watch.Handler);
        // Content null first: views that follow their view model in DataContextChanged let go of it (no leaks, no double handling).
        if (sv.Content is ContentPresenter presenter) presenter.Content = null;
        Children.Remove(sv);
        _built.Remove(page);
        return true;
    }


    /// <summary>How far the page viewer reaches into the 32 px gap right of the page: the 10 px bar ends up centered in it.</summary>
    internal const double BarReach = 21;
    private const double BarWidth = 10;

    private static void PlaceBar(ScrollViewer sv, ContentPresenter presenter)
    {
        var right = sv.ComputedVerticalScrollBarVisibility == Visibility.Visible ? BarReach - BarWidth : BarReach;
        if (presenter.Margin.Right != right) presenter.Margin = new Thickness(4, 4, right, 0);
    }

    /// <summary>
    /// The wheel scrolls the page wherever the mouse is (Ted, 2026-11-27: over an empty list nothing moved): a list or scroll
    /// area under the mouse that can still scroll that way gets it; otherwise the page scrolls.
    /// </summary>
    private static void WheelPage(ScrollViewer page, MouseWheelEventArgs e)
    {
        if (e.Handled || page.ScrollableHeight <= 0) return;
        for (var o = e.OriginalSource as DependencyObject; o is not null && !ReferenceEquals(o, page); o = UpParent(o))
        {
            // Inner first (Ted, 2026-11-27): a list or scroll area under the mouse scrolls until it reaches its end, then the page
            // takes over. A row that scrolls sideways (the toolbar's Scrolling Row) works the same way.
            if (o is ScrollViewer inner && inner.ScrollableHeight > 0 &&
                (e.Delta > 0 ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight - 0.5)) return;
            if (o is ScrollViewer side && side.ScrollableHeight <= 0 && side.ScrollableWidth > 0 && side.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled &&
                (e.Delta > 0 ? side.HorizontalOffset > 0 : side.HorizontalOffset < side.ScrollableWidth - 0.5)) return;
            if (o is ComboBox { IsDropDownOpen: true } or TextBox { AcceptsReturn: true }) return;
        }
        page.ScrollToVerticalOffset(page.VerticalOffset - e.Delta);
        e.Handled = true;
    }

    private static DependencyObject? UpParent(DependencyObject o) =>
        o is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) ?? LogicalTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);

    private static FrameworkElement? View(ContentPresenter presenter) =>
        VisualTreeHelper.GetChildrenCount(presenter) > 0 ? VisualTreeHelper.GetChild(presenter, 0) as FrameworkElement : null;

    /// <summary>The page fills the scroll area's height, but never less than its floor; past that it scrolls.</summary>
    private static void Fit(ScrollViewer sv, ContentPresenter presenter)
    {
        if (sv.ActualHeight <= 0) return;
        var own = View(presenter)?.MinHeight ?? 0;
        var floor = own > 0 ? own : DefaultFloor;
        presenter.Height = Math.Max(sv.ActualHeight - presenter.Margin.Top, floor);
    }
}
