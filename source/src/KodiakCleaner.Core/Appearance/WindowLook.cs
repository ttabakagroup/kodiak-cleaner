namespace KodiakCleaner.Core.Appearance;

/// <summary>
/// Window Style (Ted, 2026-12-19, brought over from Kodiak Snap): how the window's background, sidebar and cards are drawn.
/// Solid is the default. Gradient adds soft accent tints. The glass styles (Supporter, Windows 11 or macOS) make the window
/// see-through to the system's frosted backdrop: Glass, Gradient Glass (frosted with tints) and Liquid Glass (rounder corners,
/// bright edges and a soft light that follows the pointer). The ini, Linux and Mac use the same names.
/// </summary>
public enum WindowLook { Solid, Gradient, Glass, GradientGlass, LiquidGlass }

/// <summary>Which system backdrop shows through a glass style on Windows 11 (Advanced): Mica (soft, tinted by the wallpaper, the
/// default, as in Kodiak Snap) or Acrylic (blurs whatever is behind the window).</summary>
public enum GlassBackdrop { Mica, Acrylic }

/// <summary>A fill: one color, or a gradient from <see cref="From"/> to <see cref="To"/> (0-1 points across the area).</summary>
public sealed record LookFill(IReadOnlyList<(string Hex, double Offset)> Stops, (double X, double Y) From, (double X, double Y) To)
{
    public bool IsSolid => Stops.Count == 1;
    public static LookFill Solid(string hex) => new(new[] { (hex, 0.0) }, (0, 0), (1, 1));
}

/// <summary>What a style changes: the window, sidebar and card fills, the card edge, corner radii (Liquid Glass only) and whether
/// the light follows the pointer.</summary>
public sealed record LookPaint(LookFill Window, LookFill Sidebar, LookFill Card, string CardBorder, double? Radius, double? RadiusCard,
                               bool PointerLight, string? PointerLightHex);

public static class WindowLooks
{
    public static readonly IReadOnlyList<(WindowLook Look, string Name, string About)> All = new[]
    {
        (WindowLook.Solid, "Solid", "Clean and opaque"),
        (WindowLook.Gradient, "Gradient", "Soft accent tints"),
        (WindowLook.Glass, "Glass", "Frosted, see-through"),
        (WindowLook.GradientGlass, "Gradient Glass", "Frosted with tints"),
        (WindowLook.LiquidGlass, "Liquid Glass", "Rounded, bright edges"),
    };

    public static readonly IReadOnlyList<(GlassBackdrop Backdrop, string Name)> Backdrops = new[]
    {
        (GlassBackdrop.Mica, "Mica (Soft)"),
        (GlassBackdrop.Acrylic, "Acrylic (See-Through)"),
    };

    public static bool IsGlass(WindowLook look) => look is WindowLook.Glass or WindowLook.GradientGlass or WindowLook.LiquidGlass;

    /// <summary>
    /// The style actually drawn. The glass styles need a Supporter code and a system that can draw glass (Windows 11 22H2 or later
    /// with transparency effects on and High Contrast off, or macOS); otherwise Gradient Glass falls back to Gradient and the others
    /// to Solid, as in Kodiak Snap.
    /// </summary>
    public static WindowLook Effective(WindowLook chosen, bool supporter, bool glassAvailable) =>
        !IsGlass(chosen) || (supporter && glassAvailable) ? chosen : chosen == WindowLook.GradientGlass ? WindowLook.Gradient : WindowLook.Solid;

    public static WindowLook Parse(string? value, WindowLook fallback = WindowLook.Solid) =>
        Enum.TryParse<WindowLook>(value?.Replace("-", "").Replace(" ", ""), ignoreCase: true, out var v) && Enum.IsDefined(v) ? v : fallback;

    // How see-through each part is with a glass style (share of the theme color kept). Kodiak Snap's numbers, with the window raised
    // from 0.70 so muted text stays at 4.5:1 over the lightest dark backdrop and the darkest light one (WindowLookTests).
    /// <summary>The system backdrop behind a glass window follows the light or dark mode; these are a little past its extremes.</summary>
    public static readonly string[] LightBackdrops = { "#FFFFFF", "#D4D4D4" }, DarkBackdrops = { "#000000", "#3A3A3A" };

    public const double GlassWindow = 0.78, GlassSidebar = 0.72, GlassCard = 0.86, LiquidCardTop = 0.90, LiquidCardBottom = 0.84;

    /// <summary>
    /// The fills for a style from the theme's own colors (key to #RRGGBB or #AARRGGBB, after the accent and Night Light are applied):
    /// Bg, Surface, Accent, Primary and Line. The sidebar is drawn on Surface.
    /// </summary>
    public static LookPaint Paint(WindowLook look, IReadOnlyDictionary<string, string> theme)
    {
        string bg = Rgb(theme["Bg"]), surface = Rgb(theme["Surface"]), accent = Rgb(theme["Accent"]), primary = Rgb(theme["Primary"]),
               line = theme["Line"];
        var texts = new[] { Rgb(theme["Text"]), Rgb(theme.TryGetValue("Muted", out var m) ? m : theme["Text"]) };
        var backdrops = NightLight.Contrast(bg, "#000000") > NightLight.Contrast(bg, "#FFFFFF") ? LightBackdrops : DarkBackdrops;
        // Every tint and every see-through fill is held back until text and muted text read at 4.5:1 on it (over the system backdrop).
        string Mix(string a, string b, double share)
        {
            for (; share < 1; share += 0.02)
            {
                var mixed = WindowLooks.Mix(a, b, share);
                if (texts.All(t => NightLight.Contrast(t, mixed) >= 4.5)) return mixed;
            }
            return a;
        }
        string Alpha(string hex, double opacity)
        {
            for (; opacity < 1; opacity += 0.02)
            {
                var see = WindowLooks.Alpha(hex, opacity);
                if (backdrops.All(b => texts.All(t => NightLight.Contrast(t, Over(see, b)) >= 4.5))) return see;
            }
            return Rgb(hex);
        }
        // Gradients run from the top right (accent light) to the bottom left (primary light), like Kodiak Snap's glows.
        (double, double) tr = (1, 0), bl = (0, 1), tl = (0, 0), br = (1, 1), top = (0.5, 0), bottom = (0.5, 1);
        switch (look)
        {
            case WindowLook.Gradient:
                return new LookPaint(
                    new LookFill(new[] { (Mix(bg, accent, 0.80), 0.0), (bg, 0.55), (Mix(bg, primary, 0.88), 1.0) }, tr, bl),
                    new LookFill(new[] { (Mix(surface, accent, 0.84), 0.0), (surface, 0.70) }, top, bottom),
                    new LookFill(new[] { (Mix(surface, accent, 0.86), 0.0), (surface, 0.60) }, tl, br),
                    line, null, null, false, null);
            case WindowLook.Glass:
                return new LookPaint(LookFill.Solid(Alpha(bg, GlassWindow)), LookFill.Solid(Alpha(surface, GlassSidebar)),
                    LookFill.Solid(Alpha(surface, GlassCard)), WindowLooks.Alpha(Rgb(line), 0.80), null, null, false, null);
            case WindowLook.GradientGlass:
                return new LookPaint(
                    new LookFill(new[] { (Alpha(Mix(bg, accent, 0.84), GlassWindow), 0.0), (Alpha(bg, GlassWindow), 0.45),
                                         (Alpha(Mix(bg, accent, 0.80), GlassWindow), 1.0) }, tl, br),
                    new LookFill(new[] { (Alpha(Mix(surface, accent, 0.86), GlassSidebar), 0.0), (Alpha(surface, GlassSidebar), 0.70) }, top, bottom),
                    new LookFill(new[] { (Alpha(Mix(surface, accent, 0.90), GlassCard), 0.0), (Alpha(surface, GlassCard), 0.55) }, tl, br),
                    WindowLooks.Alpha(Rgb(line), 0.80), null, null, false, null);
            case WindowLook.LiquidGlass:
                // Rims: a bright edge with a hint of the accent; the light that follows the pointer is the card lifted a fifth toward white
                // (less where light text needs it), fading out to the card around it.
                return new LookPaint(LookFill.Solid(Alpha(bg, GlassWindow)), LookFill.Solid(Alpha(surface, GlassSidebar)),
                    new LookFill(new[] { (Alpha(surface, LiquidCardTop), 0.0), (Alpha(surface, LiquidCardBottom), 1.0) }, tl, br),
                    WindowLooks.Alpha(WindowLooks.Mix("#FFFFFF", accent, 0.82), 0.60), 18, 30, true, Alpha(Mix(surface, "#FFFFFF", 0.80), LiquidCardTop));
            default:
                return new LookPaint(LookFill.Solid(bg), LookFill.Solid(surface), LookFill.Solid(surface), line, null, null, false, null);
        }
    }

    /// <summary>a mixed with b, keeping <paramref name="share"/> of a (like CSS color-mix(a share, b)).</summary>
    public static string Mix(string a, string b, double share)
    {
        var x = Channels(a); var y = Channels(b);
        return "#" + string.Concat(Enumerable.Range(0, 3).Select(i => Byte(x[i] * share + y[i] * (1 - share))));
    }

    /// <summary>A #RRGGBB color as #AARRGGBB with the given opacity (0-1).</summary>
    public static string Alpha(string hex, double opacity) => "#" + Byte(opacity * 255) + Rgb(hex).TrimStart('#');

    /// <summary>A #AARRGGBB (or #RRGGBB) color painted over an opaque backdrop: what the eye sees.</summary>
    public static string Over(string hex, string backdrop)
    {
        var h = hex.TrimStart('#');
        double a = h.Length == 8 ? Convert.ToInt32(h[..2], 16) / 255.0 : 1;
        return Mix(Rgb(hex), Rgb(backdrop), a);
    }

    private static string Rgb(string hex) { var h = hex.TrimStart('#'); return "#" + (h.Length == 8 ? h[2..] : h).ToUpperInvariant(); }

    private static double[] Channels(string hex)
    {
        var h = Rgb(hex).TrimStart('#');
        return new double[] { Convert.ToInt32(h[..2], 16), Convert.ToInt32(h[2..4], 16), Convert.ToInt32(h[4..6], 16) };
    }

    private static string Byte(double v) => ((int)Math.Floor(Math.Clamp(v, 0, 255) + 0.5)).ToString("X2");
}
