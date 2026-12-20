namespace KodiakCleaner.Core.Appearance;

/// <summary>
/// Liquid Glass Accent (Ted, 2026-12-20: "Liquid Glass should be available in any color, just a toggle to enable it"): a switch in
/// Settings > Appearance > Accent Color that draws buttons, switches, chips, segments and card edges as clear, pearly glass tinted
/// with the accent in use, whichever color that is. It's separate from Window Style's Liquid Glass (the window's own backdrop) and
/// works with any Window Style, scheme and mode. The look follows the mockup Ted OKed (iPhone-style glass: see-through, a lighter
/// top, an edge lit on opposite corners and a pinch of pearl), drawn here with gradients only, so it costs nothing to draw.
/// Every fill is held back until the text on it reads at 4.5:1 and a switch's knob stands 3:1 from its track.
/// The Linux (themes.liquid_accent) and Mac (Themes.liquidAccent) editions use the same numbers.
/// </summary>
public static class LiquidAccent
{
    /// <summary>The theme keys this paints. When the switch is off each one is the solid color named beside it.</summary>
    public static readonly IReadOnlyList<(string Key, string Off)> Keys = new[]
    {
        ("PrimaryFill", "Primary"), ("PrimaryEdge", "Primary"), ("ButtonFill", "Surface"), ("ButtonEdge", "Line"),
        ("ToggleOnFill", "ToggleOn"), ("ToggleOnEdge", "ToggleOn"), ("KnobOn", "Surface"), ("ChipFill", "ChipBg"),
        ("SegmentOnFill", "Surface"),
    };

    // The pearl: a faint pink, lilac and sky-blue sheen (the mockup's --pearl), and how much of it the glass takes.
    public const string PearlPink = "#FFE4F1", PearlLilac = "#ECE4FF", PearlSky = "#E0F0FF", White = "#FFFFFF";

    /// <summary>How much of the tint the glass keeps: the rest is whatever is behind (the card or window).</summary>
    public const double TintTop = 0.78, TintBottom = 0.90, ClearTop = 0.62, ClearBottom = 0.50, ChipAlpha = 0.80;

    static readonly (double X, double Y) Top = (0.5, 0), Bottom = (0.5, 1), TopLeft = (0, 0), BottomRight = (1, 1);

    /// <summary>
    /// The glass fills from the theme's colors (key to #RRGGBB or #AARRGGBB, after the accent and Night Light): Primary, OnPrimary,
    /// ToggleOn, Surface, Bg, Line, Text, ChipBg, ChipText and Accent. <paramref name="behind"/> is what the controls sit on (the card).
    /// </summary>
    public static IReadOnlyDictionary<string, LookFill> Paint(IReadOnlyDictionary<string, string> theme, bool dark)
    {
        string surface = Rgb(theme["Surface"]), text = Rgb(theme["Text"]), onPrimary = Rgb(theme["OnPrimary"]);
        string accent = Rgb(theme["Accent"]), line = Rgb(theme["Line"]);
        var grounds = new[] { surface, Rgb(theme["Bg"]) };

        // Tinted glass (filled buttons, a switch that's on): the color deepened (or, under a dark label, lightened) only as far as its
        // label needs over the lighter top, the see-through middle and the bottom.
        string basePrimary = Rgb(theme["Primary"]);
        bool lightLabel = Light(onPrimary);
        string primary = Deepen(basePrimary, c => grounds.All(g => TintStops(c, lightLabel).All(s => NightLight.Contrast(onPrimary, Over(s, g)) >= 4.5)),
                                toward: lightLabel ? "#000000" : White);
        // A switch that's on keeps a pearly white knob when the track can carry it, else the scheme's own knob color.
        string baseToggle = Rgb(theme["ToggleOn"]);
        string knob = NightLight.Contrast(Knob(dark), baseToggle) >= NightLight.Contrast(surface, baseToggle) ? Knob(dark) : surface;
        bool lightKnob = Light(knob);
        var knobs = lightKnob ? new[] { knob, WindowLooks.Mix(knob, PearlPink, 0.55), WindowLooks.Mix(knob, PearlSky, 0.55) } : new[] { knob };
        string toggle = Deepen(baseToggle, c => grounds.All(g => TintStops(c, lightKnob).All(s => knobs.All(k => NightLight.Contrast(k, Over(s, g)) >= 3))),
                               toward: lightKnob ? "#000000" : White);
        // Clear glass (plain buttons, the picked segment): the card lifted toward white, kept see-through, text held at 4.5:1.
        string clearTop = Clear(surface, ClearTop, text, grounds, dark), clearBottom = Clear(surface, ClearBottom, text, grounds, dark);

        var chipText = Rgb(theme.TryGetValue("ChipText", out var ct) ? ct : theme["Text"]);
        string chip = Rgb(theme["ChipBg"]);
        // A chip's top is lifted toward white only under dark chip text; under light text it stays the chip color.
        string chipTop = Light(chipText) ? chip : WindowLooks.Mix(chip, White, 0.86);
        double chipAlpha = ChipAlpha;
        while (chipAlpha < 1 && !grounds.All(g => new[] { chipTop, chip }.All(c => NightLight.Contrast(chipText, Over(WindowLooks.Alpha(c, chipAlpha), g)) >= 4.5)))
            chipAlpha += 0.02;
        chipAlpha = Math.Min(chipAlpha, 1);

        return new Dictionary<string, LookFill>
        {
            ["PrimaryFill"] = Tinted(primary, lightLabel),
            ["PrimaryEdge"] = Rim(dark, line, accent, tinted: true),
            ["ToggleOnFill"] = Tinted(toggle, lightKnob),
            ["ToggleOnEdge"] = Rim(dark, line, accent, tinted: true),
            ["KnobOn"] = lightKnob
                ? new LookFill(new[] { (knobs[0], 0.0), (knobs[1], 0.45), (knobs[2], 0.75), (knobs[0], 1.0) }, TopLeft, BottomRight)
                : LookFill.Solid(knob),
            ["ButtonFill"] = new LookFill(new[] { (clearTop, 0.0), (clearBottom, 0.65), (clearBottom, 1.0) }, Top, Bottom),
            ["ButtonEdge"] = Rim(dark, line, accent, tinted: false),
            ["SegmentOnFill"] = new LookFill(new[] { (clearTop, 0.0), (clearBottom, 1.0) }, Top, Bottom),
            ["ChipFill"] = new LookFill(new[] { (WindowLooks.Alpha(chipTop, chipAlpha), 0.0), (WindowLooks.Alpha(chip, chipAlpha), 1.0) }, Top, Bottom),
        };
    }

    /// <summary>A card's edge with the switch on: lit at the top left, the pearl colors round the sides, a softer light at the bottom
    /// right; in light mode the bottom keeps a trace of the line color so the card still has an edge on a white page.</summary>
    public static LookFill CardEdge(IReadOnlyDictionary<string, string> theme, bool dark) =>
        Rim(dark, Rgb(theme["Line"]), Rgb(theme["Accent"]), tinted: false);

    /// <summary>The knob of a switch that's on: pearly white, a little dimmed in dark mode so it doesn't glare.</summary>
    public static string Knob(bool dark) => dark ? "#F4F2F8" : White;

    /// <summary>Tinted glass from top to bottom: a lighter top (a fifth of white in it, or under a dark label a touch of white only),
    /// a see-through middle and a bottom that catches a little light.</summary>
    public static string[] TintStops(string c, bool lightLabel) => new[]
    {
        WindowLooks.Alpha(WindowLooks.Mix(c, White, lightLabel ? 0.80 : 0.92), TintTop),
        WindowLooks.Alpha(c, TintBottom - 0.04),
        WindowLooks.Alpha(WindowLooks.Mix(c, White, 0.92), TintBottom),
    };

    static LookFill Tinted(string c, bool lightLabel)
    {
        var s = TintStops(c, lightLabel);
        return new LookFill(new[] { (s[0], 0.0), (s[1], 0.6), (s[2], 1.0) }, Top, Bottom);
    }

    static bool Light(string hex) => NightLight.Contrast(hex, "#000000") > NightLight.Contrast(hex, White);

    static LookFill Rim(bool dark, string line, string accent, bool tinted)
    {
        string pearl1 = WindowLooks.Mix(PearlPink, accent, 0.85), pearl2 = WindowLooks.Mix(PearlSky, accent, 0.85);
        if (dark || tinted)
            return new LookFill(new[]
            {
                (WindowLooks.Alpha(White, dark ? 0.55 : 0.85), 0.0), (WindowLooks.Alpha(pearl1, dark ? 0.22 : 0.40), 0.35),
                (WindowLooks.Alpha(WindowLooks.Mix(PearlLilac, accent, 0.85), dark ? 0.12 : 0.25), 0.6),
                (WindowLooks.Alpha(pearl2, dark ? 0.38 : 0.60), 1.0),
            }, TopLeft, BottomRight);
        return new LookFill(new[]
        {
            (WindowLooks.Alpha(White, 0.95), 0.0), (WindowLooks.Alpha(WindowLooks.Mix(pearl1, line, 0.5), 0.80), 0.4),
            (WindowLooks.Alpha(WindowLooks.Mix(pearl2, line, 0.4), 0.90), 0.75), (line, 1.0),
        }, TopLeft, BottomRight);
    }

    /// <summary>The color moved a step at a time toward black (or white), hue kept, until <paramref name="ok"/> holds.</summary>
    public static string Deepen(string c, Func<string, bool> ok, string toward = "#000000")
    {
        for (double keep = 1; keep > 0.02; keep -= 0.03)
        {
            var d = WindowLooks.Mix(c, toward, keep);
            if (ok(d)) return d;
        }
        return toward;
    }

    /// <summary>Clear glass: the card lifted toward white (light) or a touch lighter (dark), see-through by <paramref name="alpha"/>,
    /// with the lift and the see-through both held back until text reads at 4.5:1 over every ground.</summary>
    static string Clear(string surface, double alpha, string text, string[] grounds, bool dark)
    {
        for (double keep = dark ? 0.90 : 0.55; keep <= 1.001; keep += 0.03)
            for (double a = alpha; a <= 1.001; a += 0.04)
            {
                var c = WindowLooks.Alpha(WindowLooks.Mix(surface, White, Math.Min(keep, 1)), Math.Min(a, 1));
                if (grounds.All(g => NightLight.Contrast(text, Over(c, g)) >= 4.5)) return c;
            }
        return surface;
    }

    static string Over(string hex, string ground) => WindowLooks.Over(hex, ground);

    static string Rgb(string hex) { var h = hex.TrimStart('#'); return "#" + (h.Length == 8 ? h[2..] : h).ToUpperInvariant(); }
}
