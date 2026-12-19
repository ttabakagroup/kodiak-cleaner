namespace KodiakCleaner.Core.Util;

/// <summary>What a left-click on the tray icon does.</summary>
public enum TrayClickAction
{
    /// <summary>Bring the window forward (it was hidden in the tray, minimized, or behind another window).</summary>
    Show,
    /// <summary>Minimize or close the window, as Clicking the Tray Icon says (<see cref="TrayClickHides"/>).</summary>
    Hide,
    /// <summary>Nothing: the second click of a double-click, so one double-click doesn't show and hide again.</summary>
    Ignore,
}

/// <summary>What Clicking the Tray Icon does to an open window (Ted, 2026-12-19): Settings > General > System Tray.</summary>
public enum TrayClickHides
{
    /// <summary>Minimizes it, into the tray when Minimize to System Tray is on (the default).</summary>
    Minimize,
    /// <summary>Closes it into the tray: the window goes and Kodiak Cleaner keeps running by the clock.</summary>
    Close,
}

/// <summary>A Clicking the Tray Icon choice in Settings.</summary>
public sealed record TrayClickOption(TrayClickHides Value, string Label)
{
    public static IReadOnlyList<TrayClickOption> All { get; } =
    [
        new(TrayClickHides.Minimize, "Minimizes the Window"),
        new(TrayClickHides.Close, "Closes the Window"),
    ];

    /// <summary>The ini value read back; anything unknown is Minimize.</summary>
    public static TrayClickHides Parse(string? value)
        => Enum.TryParse<TrayClickHides>(value, true, out var v) && Enum.IsDefined(v) ? v : TrayClickHides.Minimize;
}

/// <summary>
/// Left-clicking the tray icon shows or hides the window (Ted, 2026-12-19: "If I left-click the tray icon, can we make it minimize?"),
/// like a taskbar button: open and in front, a click minimizes it; hidden, minimized or behind another window, a click brings it
/// forward. A double-click counts as one click.
/// </summary>
public static class TrayClick
{
    /// <summary>
    /// How close (ms) Kodiak Cleaner losing the foreground and the press on the icon must be for the window to count as having been in
    /// front: pressing the icon makes the taskbar the foreground window, so Kodiak Cleaner usually loses it just as the press arrives.
    /// </summary>
    public const int InFrontGraceMs = 1000;

    public static TrayClickAction Decide(bool visible, bool minimized, bool wasInFront, long msSinceLastClick, int doubleClickMs)
    {
        if (msSinceLastClick >= 0 && msSinceLastClick < doubleClickMs) return TrayClickAction.Ignore;
        return visible && !minimized && wasInFront ? TrayClickAction.Hide : TrayClickAction.Show;
    }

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
