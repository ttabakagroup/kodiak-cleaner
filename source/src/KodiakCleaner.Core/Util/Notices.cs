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
public sealed record NoticeChoices(int HideAfterSeconds, bool Good, bool Info, bool Warnings)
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
}

public static class Notices
{
    /// <summary>Two minutes, Ted's example.</summary>
    public const int DefaultSeconds = 120;

    /// <summary>The choices in the Notices pop-up, shortest first; 0 means the notice stays until it's closed.</summary>
    public static IReadOnlyList<(int Seconds, string Label)> HideChoices { get; } =
    [
        (30, "30 Seconds"),
        (60, "1 Minute"),
        (120, "2 Minutes"),
        (300, "5 Minutes"),
        (600, "10 Minutes"),
        (0, "Until I Close Them"),
    ];

    /// <summary>A saved value as one of the choices: 0 stays 0, anything else goes to the nearest choice, junk to the default.</summary>
    public static int Normalize(int seconds)
    {
        if (seconds == 0) return 0;
        if (seconds < 0) return DefaultSeconds;
        return HideChoices.Where(c => c.Seconds > 0).OrderBy(c => Math.Abs(c.Seconds - seconds)).ThenBy(c => c.Seconds).First().Seconds;
    }

    /// <summary>"2 minutes", "30 seconds" or "until you close them", for sentences.</summary>
    public static string HideText(int seconds) => Normalize(seconds) switch
    {
        0 => "until you close them",
        var s and < 60 => $"{s} seconds",
        60 => "1 minute",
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
        string stay = c.HidesByItself ? $"they hide by themselves after {HideText(c.HideAfterSeconds)}" : "they stay until you close them";
        return $"{what}; {stay}.";
    }
}

/// <summary>
/// The countdown for a notice that hides by itself. It only counts while the notice can be seen and nobody is pointing at it, so a
/// notice that appears while Kodiak Cleaner is in the tray is still there when the window comes back.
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
