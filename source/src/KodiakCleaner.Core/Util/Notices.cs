namespace KodiakCleaner.Core.Util;

/// <summary>
/// What a notice is about (Ted, 2026-12-10): good news gets a green circle with a white checkmark, never the warning sign, so
/// "You have the latest version" no longer looks like an error. Only real problems get the warning sign.
/// </summary>
public enum NoticeKind
{
    /// <summary>Something finished or is fine: You have the latest version, tools that were due ran.</summary>
    Good,
    /// <summary>Just so you know: an update is downloading or ready, a page is hidden from the sidebar.</summary>
    Info,
    /// <summary>Something needs a look: a drive is almost full, unusual activity, a cleaning stopped for safety.</summary>
    Warning,
}

/// <summary>
/// What a notification is about (Ted, 2026-12-14: "show specific notifications ... such as showing Updates notifications or not").
/// Each one has its own switch in Settings › General › Notifications; <see cref="Notices.Topics"/> lists them A to Z.
/// </summary>
public enum NoticeTopic
{
    CleaningSafety,
    DriveSpace,
    DriveHealth,
    ResourceWatch,
    StartupReview,
    StillRunning,
    DueTools,
    Updates,
    Guards,
}

/// <summary>One kind of notification as the Notifications pop-up lists it: its saved key, name, what it covers and its badge.</summary>
public sealed record NoticeTopicInfo(NoticeTopic Topic, string Key, string Label, string Caption, NoticeKind Badge);

/// <summary>
/// The person's choices from Settings › General › Notifications (Ted, 2026-12-10, a pop-up rather than a switch; 2026-12-14 a
/// one-touch Show Notifications switch and a switch for each kind of notification): whether Kodiak Cleaner shows notifications by
/// itself, which ones, and how long a notice stays before it hides by itself.
/// </summary>
/// <param name="HideAfterSeconds">
/// Seconds a notice stays on screen before it hides by itself; <see cref="Notices.UntilRestart"/> keeps it until it's closed or
/// Kodiak Cleaner starts again, <see cref="Notices.NeverHide"/> (0) keeps it until it's closed, even after a restart.
/// </param>
/// <param name="On">Show Notifications: off, Kodiak Cleaner shows nothing by itself; answers to a click still show.</param>
/// <param name="Off">The kinds of notification turned off one by one.</param>
/// <param name="ClearWhenAway">
/// Clear Notices When the Window Closes or Minimizes (Ted, 2026-12-11): notices still showing are dismissed as Kodiak Cleaner goes
/// to the tray or is minimized, so the window comes back clean. On by default.
/// </param>
/// <param name="KeepWarnings">Keep Warnings Until I Close Them: real problems never hide by themselves. Off by default.</param>
public sealed record NoticeChoices(int HideAfterSeconds, bool On = true, IReadOnlySet<NoticeTopic>? Off = null, bool ClearWhenAway = true, bool KeepWarnings = false)
{
    public static NoticeChoices Default { get; } = new(Notices.DefaultSeconds);

    private static readonly IReadOnlySet<NoticeTopic> None = new HashSet<NoticeTopic>();

    /// <summary>The kinds turned off one by one (never null).</summary>
    public IReadOnlySet<NoticeTopic> TurnedOff => Off ?? None;

    /// <summary>
    /// Whether a notification about <paramref name="topic"/> shows. An answer to something the person just asked for
    /// (<paramref name="asked"/>, like Check for Updates in the tray menu) always shows, so a click is never met with silence.
    /// </summary>
    public bool Shows(NoticeTopic topic, bool asked = false) => asked || (On && !TurnedOff.Contains(topic));

    /// <summary>Whether a notification of any kind can show by itself.</summary>
    public bool ShowsAny => On && Notices.Topics.Any(t => !TurnedOff.Contains(t.Topic));

    public bool HidesByItself => HideAfterSeconds > 0;

    /// <summary>Seconds before a notice of this kind hides by itself; 0 = it stays until it's closed.</summary>
    public int SecondsFor(NoticeKind kind) => !HidesByItself || (KeepWarnings && kind == NoticeKind.Warning) ? 0 : HideAfterSeconds;

    /// <summary>Never Hide Them: a notice still showing when Kodiak Cleaner closes shows again when it next opens.</summary>
    public bool KeepsAcrossRestarts => HideAfterSeconds == Notices.NeverHide;
}

public static class Notices
{
    /// <summary>Every kind of notification, A to Z by name (Ted's sort rule), as the Notifications pop-up lists them.</summary>
    public static IReadOnlyList<NoticeTopicInfo> Topics { get; } =
    [
        new(NoticeTopic.CleaningSafety, "cleaning-safety", "Cleaning Stopped for Safety",
            "A scheduled or start-up cleaning stopped because it was much bigger than usual. Best left on.", NoticeKind.Warning),
        new(NoticeTopic.DriveSpace, "drive-space", "Drive Almost Full",
            "A drive dropped below the free space picked in Warn Me When a Drive Is Almost Full.", NoticeKind.Warning),
        new(NoticeTopic.DriveHealth, "drive-health", "Drive Health Problems",
            "A scheduled Drive Health scan found a drive that needs a look. Best left on.", NoticeKind.Warning),
        new(NoticeTopic.Guards, "guards", "Guard My Choices",
            "A guard put back something you chose, or found a change to the hosts file or a browser to look at.", NoticeKind.Info),
        new(NoticeTopic.ResourceWatch, "resource-watch", "Resource Watch Alerts",
            "A program is using more than usual, or Hidden Activity found a crypto miner or a hidden process.", NoticeKind.Warning),
        new(NoticeTopic.StartupReview, "startup-review", "Startup Items to Review",
            "Startup items you turned off a while ago are ready to look at again.", NoticeKind.Info),
        new(NoticeTopic.StillRunning, "still-running", "Still Running in the Tray",
            "The one-time reminder by the clock, the very first time you close the window, that Kodiak Cleaner keeps running there.", NoticeKind.Info),
        new(NoticeTopic.DueTools, "due-tools", "Tools That Are Due",
            "Tools that haven't run for a while, and tools that ran by themselves.", NoticeKind.Good),
        new(NoticeTopic.Updates, "updates", "Updates",
            "A new version found by the automatic or scheduled check, its download, and Restart to Update. Check for Updates still answers when you click it.", NoticeKind.Info),
    ];

    /// <summary>A topic's entry in <see cref="Topics"/>.</summary>
    public static NoticeTopicInfo Info(NoticeTopic topic) => Topics.First(t => t.Topic == topic);

    /// <summary>The kinds turned off, as saved: their keys joined by commas ("" = every kind on).</summary>
    public static string SaveOff(IEnumerable<NoticeTopic> off) =>
        string.Join(",", Topics.Where(t => off.Contains(t.Topic)).Select(t => t.Key));

    /// <summary>The saved keys read back; unknown keys are skipped.</summary>
    public static IReadOnlySet<NoticeTopic> ReadOff(string? saved) =>
        (saved ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(k => Topics.FirstOrDefault(t => string.Equals(t.Key, k, StringComparison.OrdinalIgnoreCase)))
            .Where(t => t is not null).Select(t => t!.Topic).ToHashSet();

    /// <summary>
    /// 0.9.75 replaced the Good News / Updates and Progress / Warnings switches with one switch per kind; a kind someone had turned
    /// off before stays off.
    /// </summary>
    public static IReadOnlySet<NoticeTopic> FromOldSwitches(bool good, bool info, bool warnings) =>
        Topics.Where(t => t.Badge switch { NoticeKind.Good => !good, NoticeKind.Info => !info, _ => !warnings }).Select(t => t.Topic).ToHashSet();

    /// <summary>Two minutes, Ted's example.</summary>
    public const int DefaultSeconds = 120;

    /// <summary>
    /// The choices in the Notices pop-up, shortest first (Ted, 2026-12-11: "from 10 seconds to an hour", default 2 minutes); 0 means
    /// the notice stays until it's closed.
    /// </summary>
    public static IReadOnlyList<(int Seconds, string Label)> HideChoices { get; } =
    [
        (10, "10 Seconds"),
        (30, "30 Seconds"),
        (60, "1 Minute"),
        (120, "2 Minutes"),
        (300, "5 Minutes"),
        (600, "10 Minutes"),
        (900, "15 Minutes"),
        (1800, "30 Minutes"),
        (3600, "1 Hour"),
        (UntilRestart, "Until I Restart Kodiak Cleaner"),
        (NeverHide, "Never Hide Them"),
    ];

    /// <summary>Stays until it's closed or Kodiak Cleaner starts again (Ted, 2026-12-11).</summary>
    public const int UntilRestart = -1;

    /// <summary>Stays until it's closed, even after a restart (was Until I Close Them, which didn't last past a restart).</summary>
    public const int NeverHide = 0;

    /// <summary>The shortest and longest times a notice can stay before it hides by itself.</summary>
    public const int ShortestSeconds = 10, LongestSeconds = 3600;

    /// <summary>A saved value as one of the choices: 0 and -1 stay, anything else goes to the nearest time, junk to the default.</summary>
    public static int Normalize(int seconds)
    {
        if (seconds is NeverHide or UntilRestart) return seconds;
        if (seconds < 0) return DefaultSeconds;
        return HideChoices.Where(c => c.Seconds > 0).OrderBy(c => Math.Abs(c.Seconds - seconds)).ThenBy(c => c.Seconds).First().Seconds;
    }

    /// <summary>"2 minutes", "30 seconds" or "until you close them", for sentences.</summary>
    public static string HideText(int seconds) => Normalize(seconds) switch
    {
        NeverHide => "until you close them, even after a restart",
        UntilRestart => "until you close them or Kodiak Cleaner restarts",
        var s and < 60 => $"{s} seconds",
        60 => "1 minute",
        3600 => "1 hour",
        var s => $"{s / 60} minutes",
    };

    /// <summary>The line under Notifications in Settings: what shows and how long it stays.</summary>
    public static string Summary(NoticeChoices c)
    {
        if (!c.On) return "Off: Kodiak Cleaner doesn't show notifications by itself. Answers to something you click still show.";
        var off = Topics.Where(t => c.TurnedOff.Contains(t.Topic)).Select(t => t.Label).ToList();
        var on = Topics.Where(t => !c.TurnedOff.Contains(t.Topic)).Select(t => t.Label).ToList();
        string what = off.Count switch
        {
            0 => "Every notification is on",
            _ when on.Count == 0 => "Only answers to something you click are shown",
            <= 3 => $"On, except {Join(off)}",
            _ => $"Only {Join(on)} {(on.Count == 1 ? "is" : "are")} on",
        };
        string stay = c.HidesByItself ? $"they hide by themselves after {HideText(c.HideAfterSeconds)}" : $"they stay {HideText(c.HideAfterSeconds)}";
        string warnings = c.KeepWarnings && c.HidesByItself ? " Warnings stay until you close them." : "";
        string away = c.ClearWhenAway ? " They're cleared when the window closes or minimizes." : "";
        return $"{what}; {stay}.{warnings}{away}";
    }

    /// <summary>"A", "A and B", "A, B and C".</summary>
    private static string Join(IReadOnlyList<string> items) => items.Count switch
    {
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1],
    };
}

/// <summary>
/// The countdown for a notice that hides by itself. It counts from when the notice appears, in the tray too (Ted, 2026-12-11), and
/// waits only while someone is reading it or it must stay.
/// </summary>
public sealed class NoticeCountdown
{
    private double _shown;

    /// <summary>Seconds the notice has been on screen since it last appeared or changed.</summary>
    public double Shown => _shown;

    /// <summary>A new or changed notice starts the count again.</summary>
    public void Restart() => _shown = 0;

    /// <summary>
    /// Adds <paramref name="seconds"/> unless <paramref name="paused"/>; true once the notice has been seen for
    /// <paramref name="hideAfterSeconds"/> (never when that is 0, Until I Close Them).
    /// </summary>
    public bool Tick(double seconds, bool paused, int hideAfterSeconds)
    {
        if (!paused) _shown += seconds;
        return hideAfterSeconds > 0 && _shown >= hideAfterSeconds;
    }
}
