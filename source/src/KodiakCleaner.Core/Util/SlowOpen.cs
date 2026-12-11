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

    /// <summary>
    /// The log line with where the time went (Ted, 2026-12-11: still a few seconds after the first fix), e.g. "The window took 9.5 s to
    /// appear (waiting 0.1 s, showing 0.3 s, page 0.2 s, laying out 8.4 s, drawing 0.5 s)". Parts under 0.05 s are left out.
    /// </summary>
    public static string? Line(string what, long ms, IEnumerable<(string Part, long Ms)> parts)
    {
        if (Line(what, ms) is not { } line) return null;
        var shown = parts.Where(p => p.Ms >= 50).Select(p => $"{p.Part} {p.Ms / 1000.0:0.0} s").ToList();
        return shown.Count == 0 ? line : $"{line} ({string.Join(", ", shown)})";
    }

    /// <summary>Milliseconds from <paramref name="startTick"/> to <paramref name="nowTick"/> (Windows tick counts, which wrap).</summary>
    public static long Elapsed(int startTick, int nowTick) => unchecked((uint)(nowTick - startTick));
}
