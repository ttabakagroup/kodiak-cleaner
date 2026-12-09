namespace KodiakCleaner.Core.Util;

/// <summary>
/// The Settings search box (Ted, 0.8.45): a page matches when every word typed appears somewhere in its title, description or
/// the labels on the page, in any order and case ("dark mode" finds Appearance's "light or dark mode").
/// </summary>
public static class SettingsSearch
{
    public static bool Matches(string? query, IEnumerable<string> phrases)
    {
        var words = Words(query);
        if (words.Length == 0) return true;
        var all = string.Join("\n", phrases);
        return words.All(w => all.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>
    /// Every typed word appears, itself or as one of its related words (<see cref="SettingsRelated"/>): "night mode" finds
    /// Light or Dark. True for an exact match too.
    /// </summary>
    public static bool MatchesRelated(string? query, IEnumerable<string> phrases)
    {
        var words = RelatedWords(query);
        if (words.Length == 0) return true;
        var all = string.Join("\n", phrases);
        // Related words count only in short lines (names, choices, buttons), not in long help sentences, where common words
        // like "every" or "time" would make nearly everything similar.
        var names = string.Join("\n", all.Split('\n').Where(l => l.Length <= ShortLabel + 20));
        return words.All(w => all.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                              || SettingsRelated.For(w).Any(r => ContainsWord(names, r)));
    }

    /// <summary>Up to <paramref name="max"/> of the page's own labels that contain a typed word, shown under the page name.</summary>
    public static IReadOnlyList<string> Hints(string? query, IEnumerable<string> labels, int max = 2)
    {
        var words = Words(query);
        if (words.Length == 0) return [];
        // Setting names first; the longer help sentences only when no name matches.
        return labels.Where(l => words.Any(w => l.Contains(w, StringComparison.CurrentCultureIgnoreCase)))
                     .Distinct(StringComparer.CurrentCultureIgnoreCase)
                     .OrderBy(l => l.Length > ShortLabel).Take(max).ToList();
    }

    private const int ShortLabel = 40;

    /// <summary>A related word only counts as a whole word ("tint" doesn't find "printing").</summary>
    private static bool ContainsWord(string text, string word)
    {
        for (var at = text.IndexOf(word, StringComparison.CurrentCultureIgnoreCase); at >= 0;
             at = text.IndexOf(word, at + 1, StringComparison.CurrentCultureIgnoreCase))
        {
            var before = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
            var end = at + word.Length;
            var after = end >= text.Length || !char.IsLetterOrDigit(text[end]) || (text[end] == 's' && (end + 1 >= text.Length || !char.IsLetterOrDigit(text[end + 1])));
            if (before && after) return true;
        }
        return false;
    }

    /// <summary>The typed words, keeping a phrase from the related-word groups ("notification area", "dark mode") as one.</summary>
    private static string[] RelatedWords(string? query)
    {
        var text = " " + (query ?? "").ToLowerInvariant() + " ";
        var phrases = new List<string>();
        foreach (var phrase in SettingsRelated.Groups.SelectMany(g => g).Where(m => m.Contains(' ')).Distinct().OrderByDescending(m => m.Length))
            if (text.Contains(" " + phrase + " "))
            {
                phrases.Add(phrase);
                text = text.Replace(" " + phrase + " ", " ");
            }
        return phrases.Concat(Words(text)).ToArray();
    }

    private static string[] Words(string? query) =>
        (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>What a part of a settings card is, for <see cref="SettingsPageFilter"/>.</summary>
public enum SettingsPart
{
    /// <summary>The card's title (or the row that holds it): shown whenever the card is.</summary>
    Header,
    /// <summary>A line between settings.</summary>
    Divider,
    /// <summary>A small heading inside the card that starts a group of settings (like Command Line's "Tools").</summary>
    Heading,
    /// <summary>Loose help text: shown when a setting near it is.</summary>
    Text,
    /// <summary>One setting: its name, help text, buttons and choices.</summary>
    Row,
    /// <summary>A list of settings (each tool on Tools, each switch on Command Line), filtered one by one.</summary>
    List,
}

/// <summary>One part of a settings card. <paramref name="Entries"/> holds each entry's text for a <see cref="SettingsPart.List"/>.</summary>
public sealed record SettingsCardPart(SettingsPart Part, string Text, IReadOnlyList<string>? Entries = null);

/// <summary>Which parts of a card stay on screen: <see cref="Parts"/> by index, and each list's <see cref="Entries"/>.</summary>
public sealed record SettingsCardView(bool Shown, bool[] Parts, bool[]?[] Entries)
{
    public bool HidesAnything => !Shown || Parts.Any(p => !p) || Entries.Any(e => e is not null && e.Any(x => !x));
}

/// <summary>
/// Hide what doesn't match (Ted, 2026-12-09: "hide any settings that don't match the search term"): while the Settings search has
/// words in it, the page on screen shows only the settings that hold every word, with their card's title. A card whose title
/// matches, or a page whose name matches, keeps everything. Lines between settings show only between two settings still shown.
/// </summary>
public static class SettingsPageFilter
{
    /// <summary>One card. <paramref name="context"/> is the page's own name and description; a match there keeps the whole card.</summary>
    public static SettingsCardView Card(string? query, string context, string title, IReadOnlyList<SettingsCardPart> parts, bool related = false)
    {
        // Related words (the Similar Settings) count in a setting's own words only, never through the card's or page's title, so
        // a related word in a title ("background" for "tray") doesn't keep every setting of the card.
        bool Matches(string? q, string[] phrases) =>
            SettingsSearch.Matches(q, phrases) || (related && SettingsSearch.MatchesRelated(q, [phrases[^1]]));
        var n = parts.Count;
        var shown = new bool[n];
        var entries = new bool[]?[n];
        for (var i = 0; i < n; i++)
            if (parts[i].Entries is { } list) entries[i] = new bool[list.Count];

        if (!HasWords(query) || SettingsSearch.Matches(query, [context, title]))
        {
            for (var i = 0; i < n; i++) { shown[i] = true; if (entries[i] is { } e) Array.Fill(e, true); }
            return new SettingsCardView(true, shown, entries);
        }

        // Groups run from one line or small heading to the next; a heading that matches keeps its whole group.
        var start = 0;
        while (start < n)
        {
            var end = start;
            while (end < n && parts[end].Part != SettingsPart.Divider && (end == start || parts[end].Part != SettingsPart.Heading)) end++;
            var heading = parts[start].Part == SettingsPart.Heading ? parts[start].Text : "";
            var keepAll = heading.Length > 0 && SettingsSearch.Matches(query, [context, title, heading]);
            var any = false;
            for (var i = start; i < end; i++)
            {
                var p = parts[i];
                if (p.Part == SettingsPart.Row)
                    any |= shown[i] = keepAll || Matches(query, [context, title, heading, p.Text]);
                else if (p.Part == SettingsPart.List)
                {
                    var e = entries[i]!;
                    for (var j = 0; j < e.Length; j++)
                        e[j] = keepAll || Matches(query, [context, title, heading, p.Text, p.Entries![j]]);
                    any |= shown[i] = e.Any(x => x);
                }
            }
            for (var i = start; i < end; i++)
                if (parts[i].Part is SettingsPart.Heading or SettingsPart.Text)
                    any |= shown[i] = any || keepAll || Matches(query, [context, title, heading, parts[i].Text]);
            // Help text that matched on its own brings back the group's heading too.
            if (any && parts[start].Part == SettingsPart.Heading) shown[start] = true;
            start = end == start ? end + 1 : end;
            if (end < n && parts[end].Part == SettingsPart.Divider) start = end + 1;
        }

        var cardShown = Enumerable.Range(0, n).Any(i => shown[i] && parts[i].Part is not (SettingsPart.Header or SettingsPart.Divider));
        for (var i = 0; i < n; i++)
        {
            if (parts[i].Part == SettingsPart.Header) shown[i] = cardShown;
            else if (parts[i].Part == SettingsPart.Divider)
                shown[i] = cardShown && Content(parts, shown, i, -1) && Content(parts, shown, i, +1);
        }
        // Two lines left next to each other (settings between them hidden): keep only the first.
        var lastWasLine = false;
        for (var i = 0; i < n; i++)
        {
            if (!shown[i] || parts[i].Part == SettingsPart.Header) continue;
            var line = parts[i].Part == SettingsPart.Divider;
            if (line && lastWasLine) shown[i] = false;
            else lastWasLine = line;
        }
        return new SettingsCardView(cardShown, shown, entries);
    }

    public static bool HasWords(string? query) => !string.IsNullOrWhiteSpace(query);

    /// <summary>A setting still shown on this side of line <paramref name="at"/> (the card's title doesn't count).</summary>
    private static bool Content(IReadOnlyList<SettingsCardPart> parts, bool[] shown, int at, int step)
    {
        for (var i = at + step; i >= 0 && i < parts.Count; i += step)
            if (shown[i] && parts[i].Part is not (SettingsPart.Header or SettingsPart.Divider)) return true;
        return false;
    }
}
