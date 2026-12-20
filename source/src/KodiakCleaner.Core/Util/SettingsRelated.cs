namespace KodiakCleaner.Core.Util;

/// <summary>
/// Related words for the Settings search (Ted, 2026-12-09: "find related terms"): typing "night" also finds Light or Dark, and
/// "notification area" finds the tray settings. The same groups are in the Linux (core/settings_search.py) and Mac
/// (KodiakCore/SettingsSearch.swift) editions; change all three together.
/// </summary>
public static class SettingsRelated
{
    public static readonly string[][] Groups =
    [
        ["dark", "night", "black", "dim", "dark mode", "night mode"],
        ["light", "bright", "white", "day", "light mode"],
        ["game mode", "game", "games", "gaming", "playing", "full screen", "fullscreen", "do not disturb", "quiet", "focus"],
        ["night light", "blue light", "blue-light", "eye strain", "eyes", "warm", "warmth", "filter", "night mode", "evening", "sleep"],
        ["medium", "dusk", "in between", "middle", "softer", "not so bright"],
        ["theme", "color scheme", "colour", "color", "colors", "appearance", "look", "skin", "style", "palette"],
        ["accent", "highlight", "tint", "color"],
        ["text size", "font", "zoom", "bigger", "smaller", "larger", "scale", "magnify", "readability", "dpi", "read"],
        ["size", "compact", "dense", "density", "small screen", "laptop", "fit", "spacing", "room", "medium", "large", "zoom", "scale"],
        ["animation", "animations", "motion", "effects", "transitions", "movement", "fade", "slide"],
        ["tray", "notification area", "system tray", "clock", "taskbar", "menu bar", "icon"],
        ["minimize", "hide", "hidden", "tray", "background"],
        ["close", "exit", "quit", "x button"],
        ["startup", "start", "starts", "boot", "sign in", "log in", "login", "launch", "windows starts", "autostart", "when you log in"],
        ["update", "updates", "upgrade", "new version", "latest", "patch", "download", "install"],
        ["automatic", "automatically", "auto", "schedule", "scheduled", "unattended", "background", "without a window"],
        ["schedule", "how often", "interval", "frequency", "daily", "weekly", "monthly", "hourly", "every", "time"],
        ["reset", "default", "factory", "start over", "restore"],
        ["backup", "back up", "backups", "copy", "save", "export", "restore", "undo"],
        ["registry", "reg", "regedit", "keys"],
        ["log", "logs", "activity", "history", "record", "journal"],
        ["report", "reports", "summary", "results", "html"],
        ["delete", "remove", "erase", "clean", "cleaning", "wipe", "clear", "purge", "trash"],
        ["recycle bin", "trash", "bin", "deleted files"],
        ["temp", "temporary", "tmp", "cache"],
        ["cookies", "sign-ins", "signed in", "stay signed in", "sites", "browser"],
        ["privacy", "private", "tracking", "telemetry", "personal"],
        ["warning", "warn", "alert", "caution", "danger", "confirm", "ask", "prompt", "notify", "notification", "remind"],
        ["admin", "administrator", "elevated", "uac", "user account control", "permission", "rights", "run as"],
        ["sidebar", "navigation", "side panel", "favorites", "pinned", "pin", "menu"],
        ["tools", "utilities", "features", "apps"],
        ["command line", "cli", "terminal", "cmd", "command prompt", "powershell", "script", "scripts", "switches", "arguments", "batch"],
        ["progress", "progress bar", "percent", "status"],
        ["space", "disk space", "storage", "full", "almost full", "low space", "free space", "gb"],
        ["drive", "disk", "ssd", "hard drive", "storage", "volume"],
        ["supporter", "support", "ko-fi", "code", "license", "perks", "badge", "thanks"],
        ["beta", "test", "preview", "notice"],
        ["what's new", "changelog", "changes", "release notes", "new version"],
        ["jump list", "taskbar", "right-click", "context menu"],
        ["right-click", "context menu", "explorer", "recycle bin menu"],
        ["window", "size", "position", "maximize", "width"],
        ["settings file", "ini", "config", "configuration", "preferences", "options", "settings"],
        ["sort", "order", "arrange", "a to z", "alphabetical"],
        ["toolbar", "buttons", "ribbon"],
        ["paperclip", "lock", "width", "resize", "drag"],
        ["safe", "safety", "safeguard", "protect", "protection", "guard"],
        ["contact", "feedback", "bug", "help", "email", "report a bug"],
        ["faq", "help", "questions", "answers", "how to"],
        ["terms", "legal", "license", "agreement"],
        ["startup programs", "new programs", "apps that start", "programs that start"],
        ["simple", "advanced", "view", "mode", "one click"],
        ["rainbow", "colorful", "colourful"],
        ["due", "reminder", "remind", "overdue", "run them"],
    ];

    /// <summary>Every word related to <paramref name="word"/>: the groups holding a word that starts with it (3 letters or more), or
    /// that it starts with (so "updates" and "updating" find "update", but "notification area" isn't "notification").</summary>
    public static IReadOnlyList<string> For(string word)
    {
        var w = word.Trim().ToLowerInvariant();
        if (w.Length < 3) return [];
        var found = new List<string>();
        foreach (var group in Groups)
            if (group.Any(m => m.StartsWith(w, StringComparison.Ordinal)
                                || (m.Length >= 4 && w.StartsWith(m, StringComparison.Ordinal) && !w[m.Length..].Contains(' '))))
                found.AddRange(group);
        return found.Distinct().Where(m => m != w).ToList();
    }
}

/// <summary>How a setting matches what was typed.</summary>
public enum SettingMatch { None, Exact, Similar }

/// <summary>One setting (or page) the Settings search can list: its page, card, name and help text.</summary>
/// <remarks><paramref name="HelpOnly"/>: a card with no settings in it (like Supporter's Free plan); its text is only searched for
/// the exact words, so a passing "light and dark" doesn't make it a Similar Setting.</remarks>
public sealed record SettingEntry(string Page, string PageTitle, string Card, string Title, string Text, bool HelpOnly = false)
{
    /// <summary>"page|title": how Recent and Most Changed remember it.</summary>
    public string Key => Page + "|" + Title;
}

/// <summary>What the Settings search shows, section by section (Ted, 2026-12-09), each with its own title.</summary>
public sealed record SettingsResults(
    IReadOnlyList<SettingEntry> Recent, IReadOnlyList<SettingEntry> MostChanged,
    IReadOnlyList<SettingEntry> Matches, IReadOnlyList<SettingEntry> Similar)
{
    public bool IsEmpty => Recent.Count + MostChanged.Count + Matches.Count + Similar.Count == 0;
}

/// <summary>Which sections the Settings search shows (Settings &gt; General &gt; Settings Search).</summary>
public sealed record SettingsSearchOptions(bool ShowRecent = true, bool ShowMostChanged = true, bool ShowSimilar = true);

public static class SettingsFinder
{
    public const int SectionMax = 5;
    public const int MatchMax = 30;
    public const int SimilarMax = 15;
    /// <summary>A setting counts as often changed from this many changes.</summary>
    public const int OftenChanged = 2;

    public static SettingMatch Match(string? query, SettingEntry e) =>
        SettingsSearch.Matches(query, [e.PageTitle, e.Card, e.Title, e.Text]) ? SettingMatch.Exact
        : SettingsSearch.MatchesRelated(query, e.HelpOnly ? [e.PageTitle, e.Card, e.Title] : [e.PageTitle, e.Card, e.Title, e.Text]) ? SettingMatch.Similar
        : SettingMatch.None;

    /// <summary>
    /// The sections, in Ted's order: Recent (settings opened from the search), Most Changed, Matches (every word typed), then
    /// Similar Settings (found through related words). With nothing typed only Recent and Most Changed have entries; while
    /// typing they keep only the settings that match. A setting shows in one section only, the first it belongs to.
    /// </summary>
    public static SettingsResults Find(string? query, IReadOnlyList<SettingEntry> entries, IReadOnlyList<string> recent,
        IReadOnlyDictionary<string, int> changed, SettingsSearchOptions options)
    {
        var typed = SettingsPageFilter.HasWords(query);
        var byKey = entries.GroupBy(e => e.Key).ToDictionary(g => g.Key, g => g.First());
        bool Fits(SettingEntry e)
        {
            if (!typed) return true;
            var m = Match(query, e);
            return m == SettingMatch.Exact || (m == SettingMatch.Similar && options.ShowSimilar);
        }
        var used = new HashSet<string>();
        List<SettingEntry> Take(IEnumerable<SettingEntry> list, int max)
        {
            var taken = new List<SettingEntry>();
            foreach (var e in list)
            {
                if (taken.Count >= max) break;
                if (Fits(e) && used.Add(e.Key)) taken.Add(e);
            }
            return taken;
        }

        var recentList = options.ShowRecent ? Take(recent.Where(byKey.ContainsKey).Select(k => byKey[k]), SettingsUsage.RecentMax) : [];
        var mostChanged = options.ShowMostChanged
            ? Take(changed.Where(c => c.Value >= OftenChanged && byKey.ContainsKey(c.Key))
                          .OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal).Select(c => byKey[c.Key]), SectionMax)
            : [];
        if (!typed) return new SettingsResults(recentList, mostChanged, [], []);

        // Names that hold the words first, then those whose help text does; the page order otherwise.
        IEnumerable<SettingEntry> Ranked(SettingMatch kind) => entries
            .Where(e => Match(query, e) == kind)
            .OrderBy(e => SettingsSearch.Matches(query, [e.Title]) ? 0 : SettingsSearch.Matches(query, [e.Title, e.Card]) ? 1 : 2);
        var matches = Take(Ranked(SettingMatch.Exact), MatchMax);
        var similar = options.ShowSimilar ? Take(Ranked(SettingMatch.Similar), SimilarMax) : [];
        return new SettingsResults(recentList, mostChanged, matches, similar);
    }
}

/// <summary>Recent and Most Changed, kept in the settings file as text (<c>[Settings Search]</c>).</summary>
public static class SettingsUsage
{
    /// <summary>Settings kept and shown under Recent (Ted, 2026-12-14: two).</summary>
    public const int RecentMax = 2;

    /// <summary>Puts <paramref name="key"/> first in the recent list (newest first, at most <see cref="RecentMax"/>).</summary>
    public static List<string> AddRecent(IEnumerable<string> recent, string key) =>
        new[] { key }.Concat(recent.Where(k => k != key)).Take(RecentMax).ToList();

    public static List<string> ParseRecent(string? text) =>
        (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(RecentMax).ToList();

    public static string FormatRecent(IEnumerable<string> recent) => string.Join(";", recent);

    /// <summary>"page|title=count" lines.</summary>
    public static Dictionary<string, int> ParseCounts(string? text)
    {
        var counts = new Dictionary<string, int>();
        foreach (var line in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var at = line.LastIndexOf('=');
            if (at > 0 && int.TryParse(line[(at + 1)..], out var n) && n > 0) counts[line[..at]] = n;
        }
        return counts;
    }

    public static string FormatCounts(IReadOnlyDictionary<string, int> counts) =>
        string.Join(";", counts.OrderByDescending(c => c.Value).Take(50).Select(c => c.Key + "=" + c.Value));
}
