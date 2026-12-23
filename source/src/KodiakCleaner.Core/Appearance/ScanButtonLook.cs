namespace KodiakCleaner.Core.Appearance;

/// <summary>
/// The big red round scan button (Troubleshooter's Find the Cause) as glass with a gradient outline (Ted, 2026-12-23 22:43Z: "an
/// outline for the button, maybe a gradient outline ... cleaner, better, and more beautiful, maybe glass-like"). Worked out from the
/// theme's own DangerBg and DangerFg, so every scheme, mode, accent and Night Light gets its own, with gradients only (nothing to
/// blur, so it costs nothing to draw). The label reads at 4.5:1 over the lightest part of the face. The Linux (themes.scan_button)
/// and Mac (Themes.scanButton) editions use the same numbers.
/// </summary>
public static class ScanButtonLook
{
    public const string White = "#FFFFFF", Black = "#000000";

    /// <summary>How much of the red each part keeps: the lighter top of the face, its deeper bottom, the ring's light and dark ends.</summary>
    public const double FaceTop = 0.86, FaceBottom = 0.80, RingLight = 0.62, RingDark = 0.60, SheenTop = 0.24, Halo = 0.10;

    /// <summary>ScanFace, ScanSheen, ScanRing and ScanHalo from the theme's DangerBg and DangerFg (#RRGGBB or #AARRGGBB).</summary>
    public static IReadOnlyDictionary<string, LookFill> Paint(string dangerBg, string dangerFg)
    {
        string fg = Rgb(dangerFg);
        bool lightLabel = NightLight.Contrast(fg, Black) > NightLight.Contrast(fg, White);
        string red = LiquidAccent.Deepen(Rgb(dangerBg), c => Face(c, lightLabel).All(s => NightLight.Contrast(fg, s) >= 4.5),
                                         toward: lightLabel ? Black : White);
        var face = Face(red, lightLabel);
        string pearl = WindowLooks.Mix(LiquidAccent.PearlPink, red, 0.30);
        return new Dictionary<string, LookFill>
        {
            ["ScanFace"] = new(new[] { (face[0], 0.0), (face[1], 0.55), (face[2], 1.0) }, (0.5, 0), (0.5, 1)),
            ["ScanSheen"] = new(new[] { (WindowLooks.Alpha(White, SheenTop), 0.0), (WindowLooks.Alpha(White, 0), 1.0) }, (0.5, 0), (0.5, 1)),
            ["ScanRing"] = new(new[]
            {
                (WindowLooks.Mix(red, White, RingLight), 0.0), (pearl, 0.3), (red, 0.6), (WindowLooks.Mix(red, Black, RingDark), 1.0),
            }, (0, 0), (1, 1)),
            ["ScanHalo"] = LookFill.Solid(WindowLooks.Alpha(red, Halo)),
        };
    }

    /// <summary>The face from top to bottom: lighter, the color itself, a little deeper (only a touch under a dark label, as
    /// Glacier's pale buttons have).</summary>
    public static string[] Face(string red, bool lightLabel = true) =>
        new[] { WindowLooks.Mix(red, White, FaceTop), red, WindowLooks.Mix(red, Black, lightLabel ? FaceBottom : 0.96) };

    static string Rgb(string hex) { var h = hex.TrimStart('#'); return "#" + (h.Length == 8 ? h[2..] : h).ToUpperInvariant(); }
}
