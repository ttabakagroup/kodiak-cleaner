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
        ScrollViewer? shown = null;
        if (page is not null && !_built.TryGetValue(page, out shown))
        {
            var presenter = new ContentPresenter { Content = page, Margin = new Thickness(4, 4, BarReach, 0) }; // focus rings inside the clip
            shown = new ScrollViewer
            {
                // The scroll bar sits in the middle of the gap right of the page (Ted, 2026-11-27): the viewer reaches past the
                // page's right edge by BarReach, and the page keeps its usual right edge whether the bar shows or not.
                Content = presenter, Focusable = false, Margin = new Thickness(-4, -4, -BarReach, 0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            var sv = shown;
            sv.SizeChanged += (_, _) => Fit(sv, presenter);
            sv.PreviewMouseWheel += (_, e) => WheelPage(sv, e);
            sv.ScrollChanged += (_, _) => PlaceBar(sv, presenter);
            sv.Loaded += (_, _) => PlaceBar(sv, presenter);
            presenter.Loaded += (_, _) =>
            {
                if (View(presenter) is { } view) MinHeightWatch.AddValueChanged(view, (_, _) => Fit(sv, presenter));
                Fit(sv, presenter);
            };
            _built[page] = shown;
            Children.Add(shown);
        }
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
