namespace KodiakCleaner.Core.Appearance;

/// <summary>
/// Concentric corners: a shape drawn inside another, a set distance in from its edge, looks right only when its corner radius is
/// the outer radius minus that distance (and a ring drawn around a shape is its radius plus the distance). Matching radii on nested
/// shapes leave the gap fat at the corners. ThemeManager adds the radii below to each scheme from its own Radius.
/// </summary>
public static class Concentric
{
    /// <summary>How far a segment's highlight sits inside its host: the host's 1px border, 2px padding and the segment's 2px margin.</summary>
    public const double SegmentInset = 5;

    /// <summary>How far the keyboard focus ring's outer edge sits outside a control (FocusVisual's Margin="-4").</summary>
    public const double FocusOutset = 4;

    /// <summary>How far the sidebar's focus ring sits outside an item's highlight (NavFocusVisual Margin 8 vs the highlight's 10).</summary>
    public const double NavFocusOutset = 2;

    /// <summary>The smallest inner radius kept, so an inner shape never turns fully square while the outer one is round.</summary>
    public const double MinInner = 2;

    /// <summary>The radius for a shape <paramref name="inset"/> pixels inside a shape with radius <paramref name="outer"/>.</summary>
    public static double Inner(double outer, double inset) => outer <= 0 ? 0 : Math.Max(MinInner, outer - inset);

    /// <summary>The radius for a ring whose outer edge is <paramref name="outset"/> pixels outside a shape with radius <paramref name="inner"/>.</summary>
    public static double Outer(double inner, double outset) => inner <= 0 ? 0 : inner + outset;
}
