using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Liquid Glass (Window Style, Ted 2026-12-19, from Kodiak Snap): a soft light on the card under the pointer that follows it.
/// Only the one card under the pointer is touched, with one brush moved in place, so it costs nothing while the mouse is still,
/// and nothing at all in the other styles (<see cref="ThemeManager.PointerLight"/>).
/// </summary>
public static class CardLight
{
    private static bool _registered;
    private static Border? _card;
    private static RadialGradientBrush? _brush;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseMoveEvent, new MouseEventHandler(Moved), true);
        EventManager.RegisterClassHandler(typeof(Window), UIElement.MouseLeaveEvent, new MouseEventHandler((_, _) => Clear()), true);
        ThemeManager.Applied += Clear;
    }

    private static void Moved(object sender, MouseEventArgs e)
    {
        if (!ThemeManager.PointerLight) { Clear(); return; }
        var card = FindCard(e.OriginalSource as DependencyObject);
        if (card != _card) Clear();
        if (card is null) return;
        var at = e.GetPosition(card);
        if (_card is null)
        {
            if (card.TryFindResource("CardLight") is not SolidColorBrush light || card.TryFindResource("CardBg") is not Brush bg) return;
            var edge = bg is LinearGradientBrush g && g.GradientStops.Count > 0 ? g.GradientStops[0].Color : (bg as SolidColorBrush)?.Color ?? light.Color;
            _brush = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, RadiusX = 260, RadiusY = 260 };
            _brush.GradientStops.Add(new GradientStop(light.Color, 0));
            _brush.GradientStops.Add(new GradientStop(edge, 0.65));
            _card = card;
            card.Background = _brush;
        }
        _brush!.Center = at;
        _brush.GradientOrigin = at;
    }

    private static void Clear()
    {
        _card?.ClearValue(Border.BackgroundProperty);
        _card = null;
        _brush = null;
    }

    private static Border? FindCard(DependencyObject? d)
    {
        var style = Application.Current?.TryFindResource("Card") as Style;
        if (style is null) return null;
        while (d is not null)
        {
            // A card with its own background (a warning card, say) keeps it.
            if (d is Border b && b.Style == style)
                return b == _card || b.ReadLocalValue(Border.BackgroundProperty) == DependencyProperty.UnsetValue ? b : null;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }
}
