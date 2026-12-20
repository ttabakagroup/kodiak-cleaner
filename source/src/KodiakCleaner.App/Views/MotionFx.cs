using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KodiakCleaner.App.Views;

/// <summary>
/// The app-wide motion (Ted, 2026-12-06: "animation polish for each tool", and nothing may move the layout). Ted, 2026-12-07:
/// the highlight "bounces up instead of transitioning smoothly", so nothing overshoots any more: every move eases out smoothly
/// (<see cref="Glide"/>), and the sidebar highlight glides from the old page to the new one instead of growing in place.
/// Every effect here is a short one-off: it animates only opacity and render transforms (never size or position in the layout),
/// lasts well under half a second, and hands the element back untouched when done, so nothing keeps the window redrawing once
/// it is idle (see the idle busy bar lesson in Controls.xaml). Each one is skipped when <see cref="Motion.Enabled"/> is off
/// (Settings › Appearance › Animations, or Windows' Animation effects).
/// <list type="bullet">
/// <item>A page fades in while drifting up 6 px; its cards follow 30 ms apart (first <see cref="MaxStagger"/>).</item>
/// <item>A pop-up window's content grows from 98% and fades in.</item>
/// <item>A switch's knob slides across instead of jumping.</item>
/// <item>The sidebar's accent bar glides from the old page to the new one while the highlights cross-fade; a choice card's dot grows in.</item>
/// <item>A button presses in to 97% while held.</item>
/// </list>
/// </summary>
public static class MotionFx
{
    /// <summary>How many cards on a page rise in one after another; the rest simply appear with the page.</summary>
    public const int MaxStagger = 8;
    // Animation Speed (Ted, 2026-12-20, from Kodiak Snap): every time here is the Medium time, scaled by Motion.Instance.Speed.
    public static TimeSpan EnterTime => Ms(320);
    public static TimeSpan FadeTime => Ms(240);
    public static TimeSpan StaggerStep => Ms(30);
    public static TimeSpan GlideTime => Ms(260);

    /// <summary>A Medium time in milliseconds at the chosen Animation Speed (Fast, Medium or Slow).</summary>
    public static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms * Motion.Instance.Speed);

    /// <summary>Starts quickly and settles gently into place, never past it (no bounce: Ted, 2026-12-07).</summary>
    public static IEasingFunction Glide { get; } = Freeze(new QuarticEase { EasingMode = EasingMode.EaseOut });
    public static IEasingFunction Soft { get; } = Freeze(new CubicEase { EasingMode = EasingMode.EaseOut });

    private static IEasingFunction Freeze(EasingFunctionBase e) { e.Freeze(); return e; }

    private static bool _registered;

    /// <summary>Hooks the class-wide effects (pop-ups, switches, sidebar, choice cards, button press). Called once at start-up.</summary>
    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(WindowLoaded));
        EventManager.RegisterClassHandler(typeof(CheckBox), ToggleButton.CheckedEvent, new RoutedEventHandler(SwitchFlipped));
        EventManager.RegisterClassHandler(typeof(CheckBox), ToggleButton.UncheckedEvent, new RoutedEventHandler(SwitchFlipped));
        EventManager.RegisterClassHandler(typeof(RadioButton), ToggleButton.UncheckedEvent, new RoutedEventHandler(RadioLeft));
        EventManager.RegisterClassHandler(typeof(RadioButton), ToggleButton.CheckedEvent, new RoutedEventHandler(RadioPicked));
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(PressIn), true);
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(PressOut), true);
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.MouseLeaveEvent, new MouseEventHandler(PressOut), true);
    }

    // ---- Pages ----------------------------------------------------------------------------------------------------------------

    /// <summary>The page fades in as it drifts up into place, then its first cards follow one after another. Nothing in the layout moves.</summary>
    public static void EnterPage(FrameworkElement page)
    {
        if (!Motion.Instance.Enabled || !page.IsLoaded) return;
        Rise(page, TimeSpan.Zero, 6);
        int i = 0;
        foreach (var card in Cards(page))
        {
            if (i >= MaxStagger) break;
            Rise(card, Ms(30) + StaggerStep * i, 4);
            i++;
        }
    }

    /// <summary>The visible cards of a page, top to bottom then left to right, without looking inside lists and tables.</summary>
    internal static List<FrameworkElement> Cards(FrameworkElement page)
    {
        var found = new List<FrameworkElement>();
        var card = Application.Current?.TryFindResource("Card") as Style;
        if (card is null) return found;
        void Walk(DependencyObject d, int depth)
        {
            if (depth > 40 || found.Count > 40) return;
            for (int c = 0; c < VisualTreeHelper.GetChildrenCount(d); c++)
            {
                var child = VisualTreeHelper.GetChild(d, c);
                if (child is ItemsControl or DataGrid) continue; // rows animate on their own terms, if at all
                if (child is Border b && b.Style == card && b.IsVisible && b.ActualHeight > 0) { found.Add(b); continue; }
                Walk(child, depth + 1);
            }
        }
        Walk(page, 0);
        try
        {
            return found.Select(f => (f, at: f.TranslatePoint(new Point(0, 0), page)))
                        .OrderBy(x => Math.Round(x.at.Y / 8)).ThenBy(x => x.at.X).Select(x => x.f).ToList();
        }
        catch (InvalidOperationException) { return found; } // not in the same tree any more
    }

    /// <summary>Fades the element in while it rises <paramref name="from"/> px into place, starting after <paramref name="delay"/>.</summary>
    public static void Rise(FrameworkElement el, TimeSpan delay, double from)
    {
        if (!Motion.Instance.Enabled) return;
        // Only when nobody else is moving it: a transform set by the page itself stays its own.
        if (el.RenderTransform is not null && el.RenderTransform != Transform.Identity && el.RenderTransform is not TranslateTransform { IsFrozen: false }) return;
        var move = el.RenderTransform as TranslateTransform ?? new TranslateTransform();
        el.RenderTransform = move;
        var fade = new DoubleAnimation(0, 1, FadeTime) { BeginTime = delay, EasingFunction = Soft, FillBehavior = FillBehavior.HoldEnd };
        var rise = new DoubleAnimation(from, 0, EnterTime) { BeginTime = delay, EasingFunction = Glide, FillBehavior = FillBehavior.HoldEnd };
        // Hidden until its turn comes, then handed back: no animation keeps running and the text is crisp again.
        el.Opacity = 0;
        move.Y = from;
        rise.Completed += (_, _) =>
        {
            el.BeginAnimation(UIElement.OpacityProperty, null);
            move.BeginAnimation(TranslateTransform.YProperty, null);
            el.Opacity = 1;
            move.Y = 0;
            if (el.RenderTransform == move) el.RenderTransform = Transform.Identity;
        };
        el.BeginAnimation(UIElement.OpacityProperty, fade);
        move.BeginAnimation(TranslateTransform.YProperty, rise);
    }

    // ---- Pop-up windows -------------------------------------------------------------------------------------------------------

    private static void WindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window w || w is MainWindow || w.Content is not FrameworkElement content || !Motion.Instance.Enabled) return;
        if (content.RenderTransform is not null && content.RenderTransform != Transform.Identity) return;
        var scale = new ScaleTransform(0.98, 0.98);
        content.RenderTransformOrigin = new Point(0.5, 0.5);
        content.RenderTransform = scale;
        var grow = new DoubleAnimation(0.98, 1, GlideTime) { EasingFunction = Glide };
        grow.Completed += (_, _) => { scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null); content.RenderTransform = Transform.Identity; };
        content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(180)) { EasingFunction = Soft, FillBehavior = FillBehavior.Stop });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    // ---- Switches -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The template already puts the knob at its new end (so the layout is right at once and with animations off); this slides it
    /// there smoothly from where it was, by animating a render offset back to zero.
    /// </summary>
    private static void SwitchFlipped(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box || !box.IsLoaded || !box.IsVisible || !Motion.Instance.Enabled) return;
        if (box.Template?.FindName("Knob", box) is not FrameworkElement knob || box.Template.FindName("Track", box) is not FrameworkElement track) return;
        double travel = Math.Max(0, track.ActualWidth - knob.ActualWidth - 9); // 3 px gap each side + the track's border
        if (travel <= 0) return;
        var shift = new TranslateTransform(box.IsChecked == true ? -travel : travel, 0);
        knob.RenderTransform = shift;
        var slide = new DoubleAnimation(shift.X, 0, Ms(220)) { EasingFunction = Glide };
        slide.Completed += (_, _) => { shift.BeginAnimation(TranslateTransform.XProperty, null); knob.RenderTransform = Transform.Identity; };
        shift.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    // ---- Sidebar and choice cards ---------------------------------------------------------------------------------------------

    /// <summary>The sidebar item that was just left, so the accent bar can glide from it to the new one.</summary>
    private static WeakReference<RadioButton>? _leftNav;

    private static void RadioLeft(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton r || r.Template?.FindName("Hl", r) is not FrameworkElement hl) return;
        _leftNav = new WeakReference<RadioButton>(r);
        if (!r.IsLoaded || !r.IsVisible || !Motion.Instance.Enabled) return;
        // The old highlight fades out instead of vanishing (the trigger has already set it to 0 underneath).
        hl.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, FadeTime) { EasingFunction = Soft, FillBehavior = FillBehavior.Stop });
    }

    private static void RadioPicked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton r || !r.IsLoaded || !r.IsVisible || !Motion.Instance.Enabled || r.Template is null) return;
        if (r.Template.FindName("Pill", r) is FrameworkElement pill && r.Template.FindName("Hl", r) is FrameworkElement hl)
        {
            // Sidebar: the new highlight fades in while the accent bar glides over from the page that was open.
            hl.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, FadeTime) { EasingFunction = Soft, FillBehavior = FillBehavior.Stop });
            double dy = 0;
            if (_leftNav is not null && _leftNav.TryGetTarget(out var old) && old != r && old.IsVisible && Window.GetWindow(old) == Window.GetWindow(r))
            {
                try { dy = old.TranslatePoint(new Point(0, 0), r).Y; } catch (InvalidOperationException) { dy = 0; }
            }
            _leftNav = null;
            if (dy == 0 || Math.Abs(dy) > 700) return; // nothing to glide from (or far off screen): the fade is enough
            var move = new TranslateTransform(0, dy);
            pill.RenderTransform = move;
            var glide = new DoubleAnimation(dy, 0, GlideTime) { EasingFunction = Glide };
            glide.Completed += (_, _) => { move.BeginAnimation(TranslateTransform.YProperty, null); pill.RenderTransform = Transform.Identity; };
            move.BeginAnimation(TranslateTransform.YProperty, glide);
            return;
        }
        // Choice card: the dot grows in smoothly.
        if (r.Template.FindName("Dot", r) is not FrameworkElement dot) return;
        var scale = new ScaleTransform(0.4, 0.4);
        dot.RenderTransformOrigin = new Point(0.5, 0.5);
        dot.RenderTransform = scale;
        var grow = new DoubleAnimation(0.4, 1, Ms(220)) { EasingFunction = Glide };
        grow.Completed += (_, _) => { scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null); dot.RenderTransform = Transform.Identity; };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    // ---- Button press ---------------------------------------------------------------------------------------------------------

    private static readonly DependencyProperty PressScaleProperty =
        DependencyProperty.RegisterAttached("PressScale", typeof(ScaleTransform), typeof(MotionFx));

    private static void PressIn(object sender, MouseButtonEventArgs e)
    {
        // Plain buttons only: a link, a sidebar item or a tick box stays put, and a button the page moves itself is left alone.
        if (sender is not Button b || !b.IsEnabled || !Motion.Instance.Enabled || b.Style == LinkStyle) return;
        if (b.RenderTransform is not null && b.RenderTransform != Transform.Identity && b.GetValue(PressScaleProperty) is null) return;
        var scale = b.GetValue(PressScaleProperty) as ScaleTransform ?? new ScaleTransform();
        b.SetValue(PressScaleProperty, scale);
        b.RenderTransformOrigin = new Point(0.5, 0.5);
        b.RenderTransform = scale;
        Animate(scale, 0.97, 90, Soft, null);
    }

    private static void PressOut(object sender, MouseEventArgs e)
    {
        if (sender is not Button b || b.GetValue(PressScaleProperty) is not ScaleTransform scale) return;
        Animate(scale, 1, 200, Glide, () =>
        {
            if (b.RenderTransform == scale) b.RenderTransform = Transform.Identity;
            b.ClearValue(PressScaleProperty);
        });
    }

    private static Style? _link;
    private static Style? LinkStyle => _link ??= Application.Current?.TryFindResource("LinkButton") as Style;

    private static void Animate(ScaleTransform scale, double to, int ms, IEasingFunction ease, Action? done)
    {
        var a = new DoubleAnimation(to, Ms(ms)) { EasingFunction = ease };
        if (done is not null) a.Completed += (_, _) =>
        {
            if (scale.ScaleX != to && Math.Abs(scale.ScaleX - to) > 0.001) return; // pressed again meanwhile
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleX = scale.ScaleY = to;
            done();
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }
}
