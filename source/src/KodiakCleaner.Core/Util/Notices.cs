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
/// The person's choices from Settings › General › Notices (Ted, 2026-12-10, a pop-up rather than a switch): which kinds of notice
/// Kodiak Cleaner shows by itself, and how long a notice in the window stays before it hides by itself.
/// </summary>
/// <param name="HideAfterSeconds">
/// Seconds a notice stays on screen before it hides by itself; <see cref="Notices.UntilRestart"/> keeps it until it's closed or
/// Kodiak Cleaner starts again, <see cref="Notices.NeverHide"/> (0) keeps it until it's closed, even after a restart.
/// </param>
/// <param name="ClearWhenAway">
/// Clear Notices When the Window Closes or Minimizes (Ted, 2026-12-11): notices still showing are dismissed as Kodiak Cleaner goes
/// to the tray or is minimized, so the window comes back clean. On by default (Ted, 2026-12-11: "it should also ensure that it
/// disappears when minimized to the tray").
/// </param>
/// <param name="KeepWarnings">Keep Warnings Until I Close Them: real problems never hide by themselves. Off by default.</param>
public sealed record NoticeChoices(int HideAfterSeconds, bool Good, bool Info, bool Warnings, bool ClearWhenAway = true, bool KeepWarnings = false)
{
    public static NoticeChoices Default { get; } = new(Notices.DefaultSeconds, true, true, true);

    /// <summary>
    /// Whether a notice of this kind shows. An answer to something the person just asked for (<paramref name="asked"/>, like
    /// Check for Updates in the tray menu) always shows, so a click is never met with silence.
    /// </summary>
    public bool Shows(NoticeKind kind, bool asked = false) => asked || kind switch
    {
        NoticeKind.Good => Good,
        NoticeKind.Info => Info,
        _ => Warnings,
    };

    public bool HidesByItself => HideAfterSeconds > 0;

    /// <summary>Seconds before a notice of this kind hides by itself; 0 = it stays until it's closed.</summary>
    public int SecondsFor(NoticeKind kind) => !HidesByItself || (KeepWarnings && kind == NoticeKind.Warning) ? 0 : HideAfterSeconds;

    /// <summary>Never Hide Them: a notice still showing when Kodiak Cleaner closes shows again when it next opens.</summary>
    public bool KeepsAcrossRestarts => HideAfterSeconds == Notices.NeverHide;
}

public static class Notices
{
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

    /// <summary>The line under Notices in Settings: what shows and how long it stays.</summary>
    public static string Summary(NoticeChoices c)
    {
        var kinds = new List<string>();
        if (c.Good) kinds.Add("good news");
        if (c.Info) kinds.Add("updates and progress");
        if (c.Warnings) kinds.Add("warnings");
        string what = kinds.Count switch
        {
            0 => "Only answers to something you asked for are shown",
            3 => "Good news, updates and progress, and warnings are shown",
            1 => $"Only {kinds[0]} {(kinds[0] == "warnings" ? "are" : "is")} shown",
            _ => $"{char.ToUpperInvariant(kinds[0][0])}{kinds[0][1..]} and {kinds[1]} are shown",
        };
        string stay = c.HidesByItself ? $"they hide by themselves after {HideText(c.HideAfterSeconds)}" : $"they stay {HideText(c.HideAfterSeconds)}";
        string warnings = c.KeepWarnings && c.HidesByItself && c.Warnings ? " Warnings stay until you close them." : "";
        string away = c.ClearWhenAway ? " They're cleared when the window closes or minimizes." : "";
        return $"{what}; {stay}.{warnings}{away}";
    }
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
