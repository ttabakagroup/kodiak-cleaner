namespace KodiakCleaner.Core.Util;

/// <summary>
/// Notes in the activity log when something the person clicked was slow to appear: the tray menu, or the window coming back from
/// the tray (Ted, 2026-12-11: the tray menu took about 10 s after a while in the tray). Quick ones write nothing, so the log only
/// shows a slow PC, with the time it took.
/// </summary>
public static class SlowOpen
{
    /// <summary>Anything quicker than this isn't noted.</summary>
    public const int NoteFromMs = 1000;

    /// <summary>The log line for <paramref name="what"/> taking <paramref name="ms"/> milliseconds, or null when it was quick.</summary>
    public static string? Line(string what, long ms) => ms < NoteFromMs ? null : $"{what} took {ms / 1000.0:0.0} s to appear";

    /// <summary>Milliseconds from <paramref name="startTick"/> to <paramref name="nowTick"/> (Windows tick counts, which wrap).</summary>
    public static long Elapsed(int startTick, int nowTick) => unchecked((uint)(nowTick - startTick));
}
