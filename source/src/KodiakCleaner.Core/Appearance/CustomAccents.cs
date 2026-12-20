using System.Globalization;

namespace KodiakCleaner.Core.Appearance;

/// <summary>
/// Your own accent colors (Ted, 2026-12-20): the + after the accent swatches adds a swatch of any color. Each is kept as #RRGGBB,
/// in the order added, up to <see cref="Max"/> (the oldest goes when a new one would pass that). A custom accent is saved in
/// [Appearance] Accent as its #RRGGBB, so the swatch names (Blue, Teal...) and a custom color never clash. Shades still come from
/// <see cref="AccentShades.For"/>, so any color stays readable in every scheme and mode.
/// </summary>
public static class CustomAccents
{
    /// <summary>The most custom swatches kept, so the row stays one or two lines.</summary>
    public const int Max = 8;

    /// <summary>"#RRGGBB" in capitals for "#rrggbb", "rrggbb", "#rgb" or "rgb" (spaces ignored); null for anything else.</summary>
    public static string? Normalize(string? text)
    {
        var h = (text ?? "").Trim().TrimStart('#');
        if (h.Length == 3) h = string.Concat(h.Select(c => new string(c, 2)));
        if (h.Length != 6 || !int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) return null;
        return "#" + h.ToUpperInvariant();
    }

    /// <summary>True when an accent name is a custom color (#RRGGBB) rather than a swatch name.</summary>
    public static bool IsCustom(string? name) => name is { Length: > 0 } && name[0] == '#' && Normalize(name) is not null;

    /// <summary>The saved list ("#AABBCC,#112233"): bad entries and repeats dropped, at most <see cref="Max"/>, newest kept.</summary>
    public static List<string> Parse(string? saved)
    {
        var list = new List<string>();
        foreach (var part in (saved ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (Normalize(part) is { } hex && !list.Contains(hex)) list.Add(hex);
        return list.Count > Max ? list.Skip(list.Count - Max).ToList() : list;
    }

    public static string Format(IEnumerable<string> list) => string.Join(",", list);

    /// <summary>The list with <paramref name="hex"/> added at the end (a color already there just stays where it is).
    /// Returns the normalized color, or null when the text isn't a color.</summary>
    public static string? Add(List<string> list, string hex)
    {
        if (Normalize(hex) is not { } color) return null;
        if (list.Contains(color)) return color;
        list.Add(color);
        while (list.Count > Max) list.RemoveAt(0);
        return color;
    }

    /// <summary>Takes a color off the list. When it was the accent in use, the scheme's own accent ("") takes over.</summary>
    public static string Remove(List<string> list, string hex, string currentAccent)
    {
        var color = Normalize(hex);
        if (color is null) return currentAccent;
        list.Remove(color);
        return Normalize(currentAccent) == color && IsCustom(currentAccent) ? "" : currentAccent;
    }

    /// <summary>The color as the picker's hue (0-360), saturation and lightness (0-100), for its sliders.</summary>
    public static (double Hue, double Saturation, double Lightness) ToHsl(string hex)
    {
        var c = Normalize(hex) ?? "#000000";
        double r = Convert.ToInt32(c[1..3], 16) / 255.0, g = Convert.ToInt32(c[3..5], 16) / 255.0, b = Convert.ToInt32(c[5..7], 16) / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, h = 0, s = 0;
        if (max != min)
        {
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
            h /= 6;
        }
        return (Math.Round(h * 360, 1), Math.Round(s * 100, 1), Math.Round(l * 100, 1));
    }

    /// <summary>#RRGGBB from hue (0-360), saturation and lightness (0-100).</summary>
    public static string FromHsl(double hue, double saturation, double lightness)
    {
        double h = (((hue % 360) + 360) % 360) / 360, s = Math.Clamp(saturation, 0, 100) / 100, l = Math.Clamp(lightness, 0, 100) / 100;
        double r, g, b;
        if (s == 0) r = g = b = l;
        else
        {
            double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
            double F(double t)
            {
                t = ((t % 1) + 1) % 1;
                return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p;
            }
            r = F(h + 1.0 / 3); g = F(h); b = F(h - 1.0 / 3);
        }
        static string X(double v) => ((int)Math.Floor(v * 255 + 0.5)).ToString("X2", CultureInfo.InvariantCulture);
        return "#" + X(r) + X(g) + X(b);
    }

    /// <summary>
    /// The plain words shown under the picker's preview: whether the color is used exactly or made a little darker or lighter so
    /// text and buttons stay readable (AccentShades fits it per scheme and mode).
    /// </summary>
    public static string AdjustNote(string picked, AccentShadeSet shades)
    {
        var p = Normalize(picked);
        return p == shades.Accent && p == shades.Primary
            ? "Used exactly as picked."
            : "Made a little darker or lighter where needed, so text and buttons stay easy to read in this color scheme.";
    }
}
