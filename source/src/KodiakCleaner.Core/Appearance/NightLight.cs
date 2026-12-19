namespace KodiakCleaner.Core.Appearance;

/// <summary>
/// Night Light (Ted, 2026-12-19): a blue-light filter laid over Light, Dusk or Dark. Every theme color keeps its own hue family but
/// loses blue (and some green), like the light of a warm bulb, while its brightness stays as close to the original as the color
/// allows; text and control edges that lose contrast on the way are moved back until they read as well as before (or at least
/// as well as the standard asks). The Linux edition's themes.py and the Mac edition's Themes.swift do exactly the same math.
/// </summary>
public static class NightLight
{
    /// <summary>Warmth choices, gentlest first. 2 (Warm) is the default.</summary>
    public static readonly IReadOnlyList<(int Level, string Name)> Levels = new[] { (1, "Gentle"), (2, "Warm"), (3, "Warmest") };

    public const int DefaultLevel = 2;
    public const int DefaultFromHour = 21;
    public const int DefaultToHour = 7;

    /// <summary>Green and blue gains for each warmth: the color of light at about 5000 K, 4300 K and 3400 K next to daylight.</summary>
    public static (double Green, double Blue) Gains(int level) => level switch
    {
        1 => (0.93, 0.83),
        3 => (0.77, 0.53),
        _ => (0.86, 0.70),
    };

    /// <summary>Whether Night Light is showing now: always when it's on, or only between the two hours when Only at Night is on.</summary>
    public static bool IsOn(bool enabled, bool onlyAtNight, int fromHour, int toHour, DateTime now)
    {
        if (!enabled) return false;
        if (!onlyAtNight || fromHour == toHour) return true;
        int h = now.Hour;
        return fromHour < toHour ? h >= fromHour && h < toHour : h >= fromHour || h < toHour;
    }

    /// <summary>The next time Night Light's schedule switches it on or off, so the app can re-apply the colors then.</summary>
    public static DateTime NextChange(int fromHour, int toHour, DateTime now)
    {
        DateTime At(int hour) { var t = now.Date.AddHours(hour); return t > now ? t : t.AddDays(1); }
        var a = At(fromHour);
        var b = At(toHour);
        return a < b ? a : b;
    }

    /// <summary>
    /// The pairs that must stay readable, as foreground, ground and the standard's minimum (text 4.5:1, control edges 3:1),
    /// in the Windows theme key names. The same pairs as the contrast tests of all three editions.
    /// </summary>
    public static readonly IReadOnlyList<(string Fg, string Bg, double Need)> Pairs = new[]
    {
        ("Text", "Bg", 4.5), ("Text", "Surface", 4.5), ("Text", "SurfaceAlt", 4.5), ("Text", "RowAlt", 4.5),
        ("Muted", "Bg", 4.5), ("Muted", "Surface", 4.5), ("Muted", "SurfaceAlt", 4.5), ("Muted", "RowAlt", 4.5),
        ("Link", "Bg", 4.5), ("Link", "Surface", 4.5), ("Link", "SurfaceAlt", 4.5),
        ("AccentText", "Bg", 4.5), ("AccentText", "Surface", 4.5), ("OnPrimary", "Primary", 4.5),
        ("Danger", "Bg", 4.5), ("Danger", "Surface", 4.5), ("DangerFg", "DangerBg", 4.5), ("WarnText", "WarnBg", 4.5),
        ("ChipText", "ChipBg", 4.5),
        ("ControlBorder", "Surface", 3), ("ControlBorder", "SurfaceAlt", 3), ("ControlBorder", "Bg", 3),
        ("FocusRing", "Bg", 3), ("FocusRing", "Surface", 3), ("FocusRing", "SurfaceAlt", 3),
        ("ToggleOn", "Surface", 3), ("ToggleOn", "SurfaceAlt", 3), ("Success", "Surface", 3), ("OnSuccess", "Success", 3),
    };

    /// <summary>
    /// Every color of a theme (key to #RRGGBB or #AARRGGBB) warmed, with the <see cref="Pairs"/> kept readable: each pair reads at
    /// least as well as it did, or as the standard asks, whichever is lower.
    /// </summary>
    public static Dictionary<string, string> Apply(IReadOnlyDictionary<string, string> colors, int level,
                                                   IReadOnlyList<(string Fg, string Bg, double Need)>? pairs = null)
    {
        var warm = colors.ToDictionary(kv => kv.Key, kv => Warm(kv.Value, level));
        for (int pass = 0; pass < 2; pass++)
            foreach (var (fg, bg, need) in pairs ?? Pairs)
            {
                if (!warm.ContainsKey(fg) || !warm.ContainsKey(bg)) continue;
                double target = Math.Min(need, Contrast(colors[fg], colors[bg]));
                warm[fg] = Fit(warm[fg], warm[bg], target);
            }
        return warm;
    }

    /// <summary>One color warmed: green and blue turned down, then the whole color brightened back toward its old brightness as far
    /// as it goes without changing its hue. A #AARRGGBB color keeps its alpha.</summary>
    public static string Warm(string hex, int level)
    {
        var (alpha, c) = Parse(hex);
        var (gg, gb) = Gains(level);
        double before = Luminance(c);
        var lin = new[] { Lin(c[0]), Lin(c[1] * gg), Lin(c[2] * gb) };
        double after = 0.2126 * lin[0] + 0.7152 * lin[1] + 0.0722 * lin[2];
        double k = after > 0 ? before / after : 1;
        double max = lin.Max();
        if (max > 0 && max * k > 1) k = 1 / max;
        return Format(alpha, lin.Select(v => Unlin(v * k)).ToArray());
    }

    public static double Contrast(string a, string b)
    {
        double x = Luminance(Parse(a).Rgb), y = Luminance(Parse(b).Rgb);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>The foreground scaled darker (or lighter, on a darker ground) in steps, keeping its hue, until it reaches the target.</summary>
    private static string Fit(string fg, string bg, double target)
    {
        if (Contrast(fg, bg) >= target - 0.005) return fg;
        var (alpha, c) = Parse(fg);
        bool darker = Luminance(Parse(bg).Rgb) > Luminance(c);
        var lin = c.Select(v => Lin(v)).ToArray();
        string result = fg;
        for (int i = 1; i <= 100; i++)
        {
            double k = darker ? 1 - i * 0.01 : 1 + i * 0.03;
            result = Format(alpha, lin.Select(v => Unlin(Math.Min(1, Math.Max(v, darker ? 0 : 0.0005) * k))).ToArray());
            if (Contrast(result, bg) >= target - 0.005) return result;
        }
        return result;
    }

    private static (string? Alpha, double[] Rgb) Parse(string hex)
    {
        var h = hex.TrimStart('#');
        string? alpha = null;
        if (h.Length == 8) { alpha = h[..2].ToUpperInvariant(); h = h[2..]; }
        return (alpha, new double[] { Convert.ToInt32(h[..2], 16), Convert.ToInt32(h[2..4], 16), Convert.ToInt32(h[4..6], 16) });
    }

    private static string Format(string? alpha, double[] rgb) =>
        "#" + alpha + string.Concat(rgb.Select(v => ((int)Math.Floor(Math.Min(255, Math.Max(0, v)) + 0.5)).ToString("X2")));

    private static double Lin(double v) { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }

    private static double Unlin(double v) => 255 * (v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055);

    private static double Luminance(double[] c) => 0.2126 * Lin(c[0]) + 0.7152 * Lin(c[1]) + 0.0722 * Lin(c[2]);
}
