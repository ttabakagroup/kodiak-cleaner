namespace KodiakCleaner.Core.Appearance;

/// <summary>
/// The last check before a theme is used (WCAG 2.1 AA audit, Ted 2026-12-22): text keeps 4.5:1 on every ground it sits on in the
/// app, not only the page and cards. The selected-row and hover tint (AccentTint, RowHover) sit under the same gray captions as a
/// plain row, so Muted text in a selected Medium row read 3.5:1, and a custom accent or Night Light moves the tint again. Any text
/// color below 4.5:1 on one of <see cref="GroundKeys"/> is darkened (light mode) or lightened (dark and Medium) only as far as it takes,
/// keeping its hue, as <see cref="AccentShades"/> does for accents; a color that already passes is kept exactly. White or black labels
/// on the Success fill (the Healthy chips in Drive Health, Integrity Check and Drive Wiper) get 4.5:1 the same way, by moving the fill, which also keeps ticked boxes 3:1 on a card.
/// The same rule is in themes.readable_tokens (Linux) and Theme.readable (Mac).
/// </summary>
public static class ReadableColors
{
    /// <summary>Text colors that appear in rows, cards and the sidebar.</summary>
    public static readonly IReadOnlyList<string> TextKeys = new[] { "Text", "Muted", "Link", "AccentText", "WarnText", "Danger" };

    /// <summary>Grounds that text sits on; translucent ones (the tints) are measured on top of Surface.</summary>
    public static readonly IReadOnlyList<string> GroundKeys = new[] { "Bg", "Surface", "SurfaceAlt", "RowAlt", "RowHover", "AccentTint" };

    /// <summary>
    /// The colors (key to #RRGGBB or #AARRGGBB) that need a new shade, with that shade as #RRGGBB. Keys that are missing or
    /// translucent are left alone. <paramref name="dark"/> is true for Dark and Medium.
    /// </summary>
    public static Dictionary<string, string> Fit(IReadOnlyDictionary<string, string> colors, bool dark)
    {
        var changed = new Dictionary<string, string>();
        if (!colors.TryGetValue("Surface", out var surface) || IsTranslucent(surface)) return changed;
        var grounds = GroundKeys.Where(colors.ContainsKey).Select(k => Solid(colors[k], surface)).ToList();
        foreach (var key in TextKeys)
        {
            if (!colors.TryGetValue(key, out var hex) || IsTranslucent(hex)) continue;
            var against = key == "WarnText" && colors.TryGetValue("WarnBg", out var warnBg) ? grounds.Append(Solid(warnBg, surface)).ToArray() : grounds.ToArray();
            var fit = AccentShades.FitAgainstAll(Solid(hex, surface), against, 4.5, !dark);
            // A color that can't reach 4.5:1 on every ground (it would end at black or white) stays as the scheme made it.
            if (fit != Solid(hex, surface) && against.All(g => AccentShades.Contrast(fit, g) >= 4.5)) changed[key] = fit;
        }
        // Labels on button fills (accent and danger): Night Light can leave one a hair under 4.5:1; the fill moves away from its label.
        foreach (var (labelKey, fillKey) in new[] { ("OnPrimary", "Primary"), ("DangerFg", "DangerBg") })
        {
            if (!colors.TryGetValue(labelKey, out var lab) || !colors.TryGetValue(fillKey, out var fil) || IsTranslucent(lab) || IsTranslucent(fil)) continue;
            string l = Solid(lab, surface), f = Solid(fil, surface);
            if (AccentShades.Contrast(l, f) >= 4.5) continue;
            bool light = AccentShades.Contrast(l, "#000000") > AccentShades.Contrast(l, "#FFFFFF");
            var moved = AccentShades.FitAgainst(f, l, 4.5, light);
            if (AccentShades.Contrast(l, moved) >= 4.5) changed[fillKey] = moved;
        }
        if (colors.TryGetValue("Success", out var success) && colors.TryGetValue("OnSuccess", out var onSuccess)
            && !IsTranslucent(success) && !IsTranslucent(onSuccess))
        {
            // Ticked boxes are this fill on a card, so it keeps 3:1 there (Night Light can take a light scheme's fill just under it);
            // then the label moves away from the fill (darker or lighter), and only a white or black label that can't moves the fill.
            var fill0 = Solid(success, surface);
            var label0 = Solid(onSuccess, surface);
            bool lightLabel = AccentShades.Contrast(label0, "#000000") > AccentShades.Contrast(label0, "#FFFFFF");
            var fill = AccentShades.FitAgainst(fill0, surface, 3, !dark);
            var label = AccentShades.FitAgainst(label0, fill, 4.5, !lightLabel);
            if (AccentShades.Contrast(label, fill) < 4.5)
            {
                var moved = AccentShades.FitAgainst(fill, label, 4.5, lightLabel);
                // The room between both needs can be narrower than one lightness step (Glacier light under Warmest Night Light):
                // then the nearest color that meets both is used.
                fill = AccentShades.Contrast(moved, surface) >= 3 ? moved : Nearest(fill, c => AccentShades.Contrast(c, label) >= 4.5 && AccentShades.Contrast(c, surface) >= 3) ?? moved;
            }
            if (AccentShades.Contrast(label, fill) >= 4.5)
            {
                if (fill != fill0) changed["Success"] = fill;
                if (label != label0) changed["OnSuccess"] = label;
            }
        }
        return changed;
    }

    /// <summary>The color within 16 steps per channel of <paramref name="hex"/> (#RRGGBB) that meets <paramref name="ok"/>, closest first.</summary>
    private static string? Nearest(string hex, Func<string, bool> ok)
    {
        var h = hex.TrimStart('#');
        int r = Convert.ToInt32(h[..2], 16), g = Convert.ToInt32(h[2..4], 16), b = Convert.ToInt32(h[4..6], 16);
        string? best = null;
        int bestDistance = int.MaxValue;
        for (int dr = -16; dr <= 16; dr++)
            for (int dg = -16; dg <= 16; dg++)
                for (int db = -16; db <= 16; db++)
                {
                    int distance = Math.Abs(dr) + Math.Abs(dg) + Math.Abs(db);
                    if (distance >= bestDistance) continue;
                    int nr = r + dr, ng = g + dg, nb = b + db;
                    if (nr is < 0 or > 255 || ng is < 0 or > 255 || nb is < 0 or > 255) continue;
                    var c = $"#{nr:X2}{ng:X2}{nb:X2}";
                    if (ok(c)) { best = c; bestDistance = distance; }
                }
        return best;
    }

    private static bool IsTranslucent(string hex)
    {
        var h = hex.TrimStart('#');
        return h.Length == 8 && !h.StartsWith("FF", StringComparison.OrdinalIgnoreCase);
    }

    private static string Solid(string hex, string surface) => IsTranslucent(hex) ? WindowLooks.Over(hex, surface) : WindowLooks.Over(hex, "#000000");
}
