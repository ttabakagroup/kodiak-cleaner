namespace KodiakCleaner.Core.Guards;

/// <summary>The guards under Guard My Choices.</summary>
public enum GuardKind { Browser, BuiltInApps, HostsFile, Privacy }

/// <summary>One guard as Settings lists it: its saved key, name and what it does.</summary>
public sealed record GuardInfo(GuardKind Kind, string Key, string Title, string What);

/// <summary>
/// Guard My Choices (Ted, 2026-12-20: "this startup guard or guard mentality ... for other tools or settings"): the same idea as
/// Startup Guard for the other choices you make in Kodiak Cleaner. Something else changed what you chose, so a guard puts it back
/// (Privacy, Built-In Apps) or tells you and offers to (Hosts File, Browser). One switch turns them all on or off; Advanced has a
/// switch for each. A guard only ever acts on choices made in Kodiak Cleaner, and the first look only records what's there.
/// </summary>
public static class ChoiceGuards
{
    /// <summary>Every guard, A to Z by name (Ted's sort rule).</summary>
    public static IReadOnlyList<GuardInfo> All { get; } =
    [
        new(GuardKind.Browser, "browser", "Browser Guard",
            "Tells you when a browser gets a new extension, home page, start page or search engine."),
        new(GuardKind.BuiltInApps, "built-in-apps", "Built-In Apps Guard",
            "Removes again any app you removed on the Built-In Apps tab that a Windows update puts back."),
        new(GuardKind.HostsFile, "hosts-file", "Hosts File Guard",
            "Tells you when another program changes the hosts file, and can put it back the way it was."),
        new(GuardKind.Privacy, "privacy", "Privacy Guard",
            "Turns a privacy switch you turned on back on when Windows or an update turns it off."),
    ];

    public static GuardInfo Info(GuardKind kind) => All.First(g => g.Kind == kind);

    /// <summary>The guards turned off one by one, as saved: their keys joined by commas ("" = every guard on).</summary>
    public static string SaveOff(IEnumerable<GuardKind> off) => string.Join(",", All.Where(g => off.Contains(g.Kind)).Select(g => g.Key));

    /// <summary>The saved keys read back; unknown keys are skipped.</summary>
    public static HashSet<GuardKind> ReadOff(string? saved) =>
        (saved ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(k => All.FirstOrDefault(g => string.Equals(g.Key, k, StringComparison.OrdinalIgnoreCase)))
            .Where(g => g is not null).Select(g => g!.Kind).ToHashSet();

    /// <summary>How often the cheap guards look (privacy values, the hosts file, browser settings files).</summary>
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(10);

    /// <summary>How often Built-In Apps Guard reads the app list (it runs PowerShell, and only Windows updates bring apps back).</summary>
    public static readonly TimeSpan AppsEvery = TimeSpan.FromHours(6);

    /// <summary>"a, b and c" for messages.</summary>
    public static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };
}
