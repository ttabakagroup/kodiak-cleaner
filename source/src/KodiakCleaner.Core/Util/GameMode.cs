namespace KodiakCleaner.Core.Util;

/// <summary>What Game Mode looks at: the program in front, whether it fills its screen, and what Windows itself says.</summary>
/// <param name="ExePath">The full path of the program that owns the window in front, or null when it can't be read.</param>
/// <param name="CoversScreen">True when that window covers its whole monitor (a full-screen or borderless game, or a video).</param>
/// <param name="IsDesktop">True for the desktop, the taskbar and the Start menu, which cover the screen but are never games.</param>
/// <param name="WindowsSaysFullScreen">True when Windows reports a full-screen app, a Direct3D game or presentation mode
/// (SHQueryUserNotificationState on Windows, the same thing Windows' own Do Not Disturb uses).</param>
public sealed record GameModeLook(string? ExePath, bool CoversScreen, bool IsDesktop, bool WindowsSaysFullScreen);

/// <summary>
/// Game Mode (Ted, 2026-12-20, from Kodiak Snap): while a game, or anything else full screen, is the program in front, Kodiak
/// Cleaner steps aside. Pop-ups and notifications wait, and scheduled cleanings, Tools That Are Due and update installs wait
/// until it ends. One switch (on by default); the details are sub-settings: full-screen programs, programs from game stores,
/// and two lists of program file names (Always and Never) with * for any letters. The same rules on Windows, Linux and Mac.
/// </summary>
public static class GameMode
{
    /// <summary>How often a held pop-up or a waiting scheduled run looks again.</summary>
    public static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(15);

    /// <summary>A scheduled run waits this long at most; if the game is still going, that run is skipped (the next one comes).</summary>
    public static readonly TimeSpan LongestWait = TimeSpan.FromHours(4);

    /// <summary>Folders game stores install games into. A program inside one counts as a game (Games Installed by Game Stores).</summary>
    public static readonly IReadOnlyList<string> StoreFolders =
    [
        @"\steamapps\common\", @"\Epic Games\", @"\GOG Galaxy\Games\", @"\GOG Games\", @"\XboxGames\",
        @"\Ubisoft Game Launcher\games\", @"\EA Games\", @"\Electronic Arts\", @"\Riot Games\", @"\Battle.net\",
        @"\Amazon Games\Library\", @"\itch\apps\",
    ];

    /// <summary>
    /// The name of the game Kodiak Cleaner is stepping aside for, or null when nothing counts. Never wins over Always, Always
    /// over the rest; the desktop and Kodiak Cleaner itself never count.
    /// </summary>
    public static string? GameFor(GameModeLook look, bool on, bool fullScreen, bool gameStores,
        IReadOnlyCollection<string> always, IReadOnlyCollection<string> never, string ownExe)
    {
        if (!on || string.IsNullOrWhiteSpace(look.ExePath) || look.IsDesktop) return null;
        var file = FileName(look.ExePath);
        if (file.Length == 0 || file.Equals(FileName(ownExe), StringComparison.OrdinalIgnoreCase)) return null;
        if (never.Any(p => Matches(file, p))) return null;
        if (always.Any(p => Matches(file, p))) return Shown(file);
        if (gameStores && FromGameStore(look.ExePath)) return Shown(file);
        if (fullScreen && (look.CoversScreen || look.WindowsSaysFullScreen)) return Shown(file);
        return null;
    }

    /// <summary>True when the program sits in a game store's library folder (either slash, any letter case).</summary>
    public static bool FromGameStore(string exePath)
    {
        var path = exePath.Replace('/', '\\');
        return StoreFolders.Any(f => path.Contains(f, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A file name against a list entry: whole name, any letter case, * for any letters. An entry may be a full path.</summary>
    public static bool Matches(string fileName, string pattern)
    {
        var p = FileName(pattern.Trim());
        if (p.Length == 0) return false;
        return System.Text.RegularExpressions.Regex.IsMatch(fileName,
            "^" + System.Text.RegularExpressions.Regex.Escape(p).Replace(@"\*", ".*") + "$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    /// <summary>Normalizes one list entry (a picked program or a typed name) to its file name; empty when it isn't one.</summary>
    public static string Entry(string text)
    {
        var name = FileName(text.Trim().Trim('"'));
        return name.IndexOfAny(['|', '<', '>', '"', ':', '?']) >= 0 ? "" : name;
    }

    /// <summary>Lists are saved as file names joined with | (file names can't contain it).</summary>
    public static string Format(IEnumerable<string> list) => string.Join("|", list.Select(Entry).Where(e => e.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase));

    public static List<string> Parse(string? saved) => (saved ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(Entry).Where(e => e.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>What the notice and the activity log say once the game ends and held pop-ups show.</summary>
    public static string HeldText(int count) => count == 1 ? "1 pop-up waited while you played." : $"{count} pop-ups waited while you played.";

    private static string FileName(string path)
    {
        var cut = path.Replace('/', '\\').TrimEnd('\\');
        var slash = cut.LastIndexOf('\\');
        return slash >= 0 ? cut[(slash + 1)..] : cut;
    }

    /// <summary>The program's name as shown: its file name without .exe or .app.</summary>
    private static string Shown(string file) =>
        file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
}
