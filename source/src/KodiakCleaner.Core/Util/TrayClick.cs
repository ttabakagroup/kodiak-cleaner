namespace KodiakCleaner.Core.Util;

/// <summary>What a click on the tray icon does this time.</summary>
public enum TrayClickAction
{
    /// <summary>Bring the window forward (it was hidden in the tray, minimized, or behind another window).</summary>
    Show,
    /// <summary>Minimize the window (into the tray when Minimize to System Tray is on).</summary>
    Minimize,
    /// <summary>Close the window into the tray; Kodiak Cleaner keeps running by the clock.</summary>
    Close,
    /// <summary>Run the Cleaner in the background, as the tray menu's Run Cleaner Now.</summary>
    RunCleaner,
    /// <summary>Nothing.</summary>
    Nothing,
    /// <summary>Nothing: the second click of a double-click when a double-click does the same as one click.</summary>
    Ignore,
}

/// <summary>
/// The choices for Clicking the Tray Icon and Double-Clicking the Tray Icon (Ted, 2026-12-19): Settings > General > System Tray.
/// Minimize and Close toggle: they bring a hidden, minimized or covered window back and minimize or close an open one.
/// </summary>
public enum TrayClickDoes
{
    /// <summary>Minimizes the open window, into the tray when Minimize to System Tray is on (the single-click default).</summary>
    Minimize,
    /// <summary>Closes the open window into the tray: the window goes and Kodiak Cleaner keeps running by the clock.</summary>
    Close,
    /// <summary>Only brings the window forward, never hides it.</summary>
    Open,
    /// <summary>Runs the Cleaner in the background with your ticks.</summary>
    RunCleaner,
    /// <summary>Does nothing.</summary>
    Nothing,
    /// <summary>Double-click only: the same as one click, with no wait (the double-click default).</summary>
    SameAsClick,
}

/// <summary>A Clicking or Double-Clicking the Tray Icon choice in Settings.</summary>
public sealed record TrayClickOption(TrayClickDoes Value, string Label)
{
    /// <summary>The label, so a closed drop-down shows it rather than the record text (Ted 2026-12-19).</summary>
    public override string ToString() => Label;

    private static readonly TrayClickOption[] Shared =
    [
        new(TrayClickDoes.Minimize, "Minimizes the Window"),
        new(TrayClickDoes.Close, "Closes the Window"),
        new(TrayClickDoes.Open, "Only Opens the Window"),
        new(TrayClickDoes.RunCleaner, "Runs the Cleaner"),
        new(TrayClickDoes.Nothing, "Does Nothing"),
    ];

    /// <summary>Clicking the Tray Icon's choices.</summary>
    public static IReadOnlyList<TrayClickOption> Click { get; } = Shared;

    /// <summary>Double-Clicking the Tray Icon's choices: Same as One Click first, then the click choices.</summary>
    public static IReadOnlyList<TrayClickOption> DoubleClick { get; } = [new(TrayClickDoes.SameAsClick, "Same as One Click"), .. Shared];

    /// <summary>Clicking the Tray Icon read back; anything unknown (or Same as One Click) is Minimize.</summary>
    public static TrayClickDoes ParseClick(string? value)
        => Enum.TryParse<TrayClickDoes>(value, true, out var v) && Enum.IsDefined(v) && v != TrayClickDoes.SameAsClick ? v : TrayClickDoes.Minimize;

    /// <summary>Double-Clicking the Tray Icon read back; anything unknown is Same as One Click.</summary>
    public static TrayClickDoes ParseDoubleClick(string? value)
        => Enum.TryParse<TrayClickDoes>(value, true, out var v) && Enum.IsDefined(v) ? v : TrayClickDoes.SameAsClick;
}

/// <summary>
/// Left-clicking the tray icon shows or hides the window (Ted, 2026-12-19: "If I left-click the tray icon, can we make it minimize?"),
/// like a taskbar button: open and in front, a click minimizes it; hidden, minimized or behind another window, a click brings it
/// forward. Settings choose what a click and a double-click do; by default a double-click counts as one click.
/// </summary>
public static class TrayClick
{
    /// <summary>
    /// How close (ms) Kodiak Cleaner losing the foreground and the press on the icon must be for the window to count as having been in
    /// front: pressing the icon makes the taskbar the foreground window, so Kodiak Cleaner usually loses it just as the press arrives.
    /// </summary>
    public const int InFrontGraceMs = 1000;

    /// <summary>
    /// What one click (or a double-click) does now: Minimize and Close hide an open window that's in front and bring it back otherwise.
    /// </summary>
    public static TrayClickAction Resolve(TrayClickDoes does, bool visible, bool minimized, bool wasInFront)
    {
        bool open = visible && !minimized && wasInFront;
        return does switch
        {
            TrayClickDoes.Minimize => open ? TrayClickAction.Minimize : TrayClickAction.Show,
            TrayClickDoes.Close => open ? TrayClickAction.Close : TrayClickAction.Show,
            TrayClickDoes.Open => TrayClickAction.Show,
            TrayClickDoes.RunCleaner => TrayClickAction.RunCleaner,
            _ => TrayClickAction.Nothing,
        };
    }

    /// <summary>
    /// Whether a click has to wait Windows' double-click time to see if a second click follows: only when the double-click does
    /// something different. Otherwise a click acts at once and a double-click counts as one click.
    /// </summary>
    public static bool WaitsForDoubleClick(TrayClickDoes click, TrayClickDoes doubleClick)
        => doubleClick != TrayClickDoes.SameAsClick && doubleClick != click;

    /// <summary>The second click of a double-click that does the same as one click is skipped.</summary>
    public static bool IsSecondClick(long msSinceLastClick, int doubleClickMs) => msSinceLastClick >= 0 && msSinceLastClick < doubleClickMs;

    /// <summary>
    /// Whether the window was in front when the icon was pressed: Kodiak Cleaner is still the active app, or it stopped being active
    /// within <see cref="InFrontGraceMs"/> of the press (either side; Windows tick counts, which wrap).
    /// </summary>
    public static bool WasInFront(bool activeNow, int? deactivatedTick, int pressTick)
    {
        if (activeNow) return true;
        if (deactivatedTick is not int gone) return false;
        var apart = Math.Min(SlowOpen.Elapsed(gone, pressTick), SlowOpen.Elapsed(pressTick, gone));
        return apart <= InFrontGraceMs;
    }
}
