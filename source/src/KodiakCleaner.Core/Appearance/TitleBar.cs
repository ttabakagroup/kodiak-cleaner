namespace KodiakCleaner.Core.Appearance;

/// <summary>
/// The window title bar's color (Ted, 2026-12-19: "apply it to all modes so you can clearly distinguish the title bar from the
/// application"): the page background a step darker (7% toward black in Light, 35% in Medium), or on a near-black Dark page a
/// step lighter (8% toward white, as dark title bars usually are), with a line under it. The Linux and Mac editions use the same
/// shades for their header bars.
/// </summary>
public static class TitleBar
{
    public static string Shade(string bgHex, bool dark)
    {
        var h = bgHex.TrimStart('#');
        if (h.Length == 8) h = h[2..];
        var c = Enumerable.Range(0, 3).Select(i => (double)Convert.ToInt32(h.Substring(i * 2, 2), 16)).ToArray();
        bool nearBlack = NightLight.Contrast("#" + h, "#000000") < 1.5;
        var shaded = c.Select(v => !dark ? v * 0.93 : nearBlack ? v + (255 - v) * 0.08 : v * 0.65);
        return "#" + string.Concat(shaded.Select(v => ((int)Math.Floor(v + 0.5)).ToString("X2")));
    }
}
