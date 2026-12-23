namespace KodiakCleaner.Core.Util;

/// <summary>How the window leaves the screen it is on while Snap to Screen Edges is on (Settings › General › Window).</summary>
public enum SnapHold
{
    /// <summary>A short push past the edge lets it go onto the next screen.</summary>
    Easy,
    /// <summary>A longer push past the edge lets it go (the default).</summary>
    Firm,
    /// <summary>It stays on its screen; holding Shift while dragging is the only way to move it to another one.</summary>
    Locked,
}

/// <summary>
/// Snap to Screen Edges (Ted, 2026-12-11: "lock a window's edges to the monitor so it snaps to the screen edges ... prevent it from
/// overlapping or moving to another monitor. It shouldn't take too many pixels before it starts to lock"). While the window is
/// dragged or resized, an edge that comes within <see cref="DefaultDistance"/> pixels of its screen's edge (the work area, so the
/// taskbar is never covered) jumps to it and sticks there. Pushing on past the edge holds the window at the edge until the push is
/// longer than the <see cref="SnapHold"/> distance; then it lets go, so a deliberate drag still reaches another screen.
/// Holding Shift while dragging turns all of it off for that drag. Pure math on pixel rectangles so it can be tested; the
/// window hooks are in the App (MainWindowSize.Guard).
/// </summary>
public static class WindowSnap
{
    /// <summary>A rectangle in screen pixels, right and bottom exclusive (like Windows' RECT).</summary>
    public readonly record struct Box(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left;
        public int Height => Bottom - Top;
        public Box Offset(int dx, int dy) => new(Left + dx, Top + dy, Right + dx, Bottom + dy);
    }

    /// <summary>How close an edge must come before it snaps, in pixels at 100% scaling. Small on purpose (Ted: "not too many pixels").</summary>
    public const int DefaultDistance = 12;

    /// <summary>The snap distances offered, smallest to largest.</summary>
    public static readonly IReadOnlyList<(int Pixels, string Label)> Distances = new[]
    {
        (6, "Small (6 Pixels)"),
        (12, "Medium (12 Pixels)"),
        (24, "Large (24 Pixels)"),
    };

    /// <summary>The choices for Moving to Another Screen, in the order they show.</summary>
    public static readonly IReadOnlyList<(SnapHold Hold, string Label)> Holds = new[]
    {
        (SnapHold.Easy, "Push a Little Past the Edge"),
        (SnapHold.Firm, "Push Well Past the Edge"),
        (SnapHold.Locked, "Only While Holding Shift"),
    };

    /// <summary>A saved distance that isn't one of the choices becomes the default.</summary>
    public static int NormalizeDistance(int pixels) => Distances.Any(d => d.Pixels == pixels) ? pixels : DefaultDistance;

    public static SnapHold ParseHold(string? text) =>
        Enum.TryParse<SnapHold>(text?.Trim(), true, out var h) && Enum.IsDefined(h) ? h : SnapHold.Firm;

    /// <summary>How far past the edge (pixels at 100%) the window is held before it lets go.</summary>
    public static int HoldPixels(SnapHold hold) => hold switch
    {
        SnapHold.Easy => 60,
        SnapHold.Locked => Locked,
        _ => 160,
    };

    /// <summary>Held for good: no drag is long enough.</summary>
    public const int Locked = int.MaxValue / 4;

    /// <summary>A pixel count at 100% scaled for the screen (<paramref name="scale"/> 1.5 at 150%).</summary>
    public static int Scaled(int pixels, double scale) =>
        pixels >= Locked ? Locked : (int)Math.Round(pixels * (double.IsFinite(scale) && scale > 0 ? scale : 1));

    /// <summary>
    /// While the window is dragged: <paramref name="shown"/> is where Windows is about to put what shows of the window (no invisible
    /// resize edges), <paramref name="home"/> the work area of the screen the drag started on. Returns how far to move it so its
    /// edges snap and hold to that screen, and for each direction whether it was pushed far enough past to let go.
    /// </summary>
    public static (int Dx, int Dy, bool FreeX, bool FreeY) Move(Box shown, Box home, int distance, int hold)
    {
        var dx = Axis(shown.Left, shown.Right, home.Left, home.Right, distance, hold, out var freeX);
        var dy = Axis(shown.Top, shown.Bottom, home.Top, home.Bottom, distance, hold, out var freeY);
        return (dx, dy, freeX, freeY);
    }

    /// <summary>
    /// Once the window has been pushed off its own screen: it still snaps (without holding) to the edges of the screen the pointer
    /// is on now, so it lines up there too. Only the directions that let go are moved.
    /// </summary>
    public static (int Dx, int Dy) SnapOnto(Box shown, Box area, int distance, bool x, bool y)
    {
        var dx = x ? Axis(shown.Left, shown.Right, area.Left, area.Right, distance, 0, out _) : 0;
        var dy = y ? Axis(shown.Top, shown.Bottom, area.Top, area.Bottom, distance, 0, out _) : 0;
        return (dx, dy);
    }

    /// <summary>One direction of a drag: the shift that puts the near edge on the screen's edge, 0 when neither edge is close.</summary>
    private static int Axis(int low, int high, int areaLow, int areaHigh, int distance, int hold, out bool free)
    {
        var inLow = low - areaLow;    // > 0: the low edge is inside the screen by this much; < 0: past it
        var inHigh = areaHigh - high; // the same for the high edge
        free = inLow < -hold || inHigh < -hold;
        var snapLow = inLow >= -hold && inLow <= distance;
        var snapHigh = inHigh >= -hold && inHigh <= distance;
        if (snapLow && snapHigh)
        {
            // As big as the screen (or bigger): the left or top edge wins so the title bar stays put.
            if (inLow + inHigh <= 0) return -inLow;
            return Math.Abs(inLow) <= Math.Abs(inHigh) ? -inLow : inHigh;
        }
        if (snapLow) return -inLow;
        if (snapHigh) return inHigh;
        return 0;
    }

    /// <summary>Which edges a resize moves (Windows' WMSZ_ values: 1 left, 2 right, 3 top, 4 top-left, 5 top-right, 6 bottom,
    /// 7 bottom-left, 8 bottom-right).</summary>
    public static (bool Left, bool Top, bool Right, bool Bottom) Edges(int wmsz) => (
        wmsz is 1 or 4 or 7,
        wmsz is 3 or 4 or 5,
        wmsz is 2 or 5 or 8,
        wmsz is 6 or 7 or 8);

    /// <summary>
    /// While an edge is dragged to resize: each moving edge that comes within <paramref name="distance"/> of the screen's edge,
    /// or is pushed past it by no more than <paramref name="hold"/>, is put on the screen's edge. The edges that aren't moving
    /// stay where they are. Returns the new rectangle of what shows.
    /// </summary>
    public static Box Resize(Box shown, int wmsz, Box area, int distance, int hold)
    {
        var (l, t, r, b) = Edges(wmsz);
        var left = shown.Left; var top = shown.Top; var right = shown.Right; var bottom = shown.Bottom;
        if (l && Near(left - area.Left, distance, hold)) left = area.Left;
        if (r && Near(area.Right - right, distance, hold)) right = area.Right;
        if (t && Near(top - area.Top, distance, hold)) top = area.Top;
        if (b && Near(area.Bottom - bottom, distance, hold)) bottom = area.Bottom;
        return new Box(left, top, right, bottom);
    }

    /// <summary>
    /// Where the window goes back to as a normal window (Ted, 2026-12-23: "When you maximize ... I want to make sure that it remembers
    /// if it snaps to a particular requirement or screen and reverts back to that"; and after the tray, 2026-12-15). <paramref name="last"/>
    /// is what showed the last time it was a normal window, on a screen whose work area was <paramref name="lastArea"/>; it goes back
    /// onto <paramref name="area"/>, the work area it comes back on. Edges that were on the work area's edges go on them again (both
    /// edges: it fills that way); the other edges keep their distance from the left and top. On another screen, or when the work area
    /// changed, it is never bigger than the work area and is kept inside it. Returns what will show.
    /// </summary>
    public static Box BackTo(Box last, Box lastArea, Box area, bool left, bool top, bool right, bool bottom)
    {
        if (area.Width <= 0 || area.Height <= 0) return last;
        var moved = area != lastArea;
        var (l, r) = Side(last.Left, last.Right, lastArea.Left, area.Left, area.Right, left, right, moved);
        var (t, b) = Side(last.Top, last.Bottom, lastArea.Top, area.Top, area.Bottom, top, bottom, moved);
        return new Box(l, t, r, b);
    }

    private static (int Low, int High) Side(int low, int high, int lastStart, int start, int end, bool onLow, bool onHigh, bool moved)
    {
        var size = high - low;
        if (moved) size = Math.Min(size, end - start);
        if (onLow && onHigh) return (start, end);
        if (onLow) return (start, start + size);
        if (onHigh) return (end - size, end);
        var from = start + (low - lastStart);
        if (moved) from = Math.Clamp(from, start, end - size);
        return (from, from + size);
    }

    private static bool Near(int inside, int distance, int hold) => inside >= -hold && inside <= distance;
}
