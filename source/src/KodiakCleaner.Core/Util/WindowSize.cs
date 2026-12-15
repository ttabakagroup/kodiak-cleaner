using System.Globalization;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// The main window's size (Ted, 2026-11-28: "set the application's resolution to something comfortable for all the tools").
/// Every page was measured at nine sizes from 1180x760 to 1734x1016: at 1600x960 (<see cref="ComfortableWidth"/>) every tool lays
/// out without squeezed step tiles, a scrolling page or cut-off choices (USB Writer's Windows Setup Choices, Duplicate Finder's
/// options and Resource Watch's table were the tightest), and it fits a 1920x1080 screen at 100% with room to spare. A first start opens at that size when it fits the screen (with room
/// around it), and maximized when it doesn't, so a small laptop screen gets all the room it has. After that the window opens at
/// the size and place it was closed at (<see cref="Placement"/>), kept on a screen that is there now.
/// </summary>
public static class WindowSize
{
    /// <summary>The comfortable size, in the window's own units (before Text Size).</summary>
    public const double ComfortableWidth = 1600, ComfortableHeight = 960;

    /// <summary>The smallest size the window can be made (before Text Size); below it pages would be cut off.</summary>
    public const double MinWidth = 960, MinHeight = 640;

    /// <summary>Room left between the window and the screen's edges for the window to count as fitting.</summary>
    public const double ScreenMargin = 24;

    /// <summary>A normal (not maximized) window never starts bigger than this share of the screen.</summary>
    public const double MaxScreenShare = 0.92;

    /// <summary>The size a first start opens at on a screen with this much room (the work area, in the window's units), at this
    /// Text Size scale. When the comfortable size fits, it is returned before Text Size (the window grows by the scale once it is
    /// shown). When it doesn't, the window opens maximized, and the size returned is its final restored size (Text Size already
    /// in): as near the comfortable size as the screen allows.</summary>
    public static (double Width, double Height, bool Maximized) Default(double areaWidth, double areaHeight, double scale = 1)
    {
        if (!double.IsFinite(scale) || scale <= 0) scale = 1;
        if (!(areaWidth > 0) || !(areaHeight > 0)) return (ComfortableWidth, ComfortableHeight, false);
        var fits = ComfortableWidth * scale <= areaWidth - 2 * ScreenMargin && ComfortableHeight * scale <= areaHeight - 2 * ScreenMargin;
        if (fits) return (ComfortableWidth, ComfortableHeight, false);
        var width = Math.Min(Math.Floor(areaWidth * MaxScreenShare), ComfortableWidth * scale);
        var height = Math.Min(Math.Floor(areaHeight * MaxScreenShare), ComfortableHeight * scale);
        return (width, height, true);
    }

    /// <summary>
    /// The smallest size the window can be dragged to on one screen (Ted, 2026-11-28), along one side, in pixels: the designed
    /// minimum (<paramref name="designed"/>, Text Size and display scaling already in) when it fits the screen's work area;
    /// on a screen too small for it, half the work area (a quarter of the screen), so the window can still be made smaller
    /// than the screen.
    /// </summary>
    public static int SmallestOn(int designed, int area) =>
        area <= 0 ? Math.Max(0, designed) : designed <= area ? Math.Max(0, designed) : Math.Max(1, area / 2);

    /// <summary>
    /// Keeps the title bar where it can be grabbed (Ted, 2026-11-28): <paramref name="grabX"/>, <paramref name="grabY"/> is a point
    /// in the middle of the title bar and <paramref name="area"/> the work area of the screen nearest to it, both in pixels.
    /// Returns how far to move the window so the point is inside that work area, at least <paramref name="inset"/> pixels in from
    /// its edges (0, 0 when it already is).
    /// </summary>
    public static (int Dx, int Dy) KeepGrabbable(int grabX, int grabY, (int Left, int Top, int Width, int Height) area, int inset = 0)
    {
        if (area.Width <= 0 || area.Height <= 0) return (0, 0);
        inset = Math.Clamp(inset, 0, Math.Min(area.Width, area.Height) / 2);
        var x = Math.Clamp(grabX, area.Left + inset, area.Left + area.Width - 1 - inset);
        var y = Math.Clamp(grabY, area.Top + inset, area.Top + area.Height - 1 - inset);
        return (x - grabX, y - grabY);
    }

    /// <summary>Where and how big the window was when it was closed, in screen pixels (<c>[Layout] Window</c>:
    /// "left,top,width,height" plus ",max" when it was maximized). The size is the restored one, so a maximized window still
    /// comes back to its own size when it is restored.</summary>
    public readonly record struct Placement(int Left, int Top, int Width, int Height, bool Maximized)
    {
        /// <summary>Smaller than any real window: a saved value this small is a mistake and is ignored.</summary>
        public const int Smallest = 200;

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Left},{Top},{Width},{Height}{(Maximized ? ",max" : "")}");

        public static Placement? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var parts = text.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length is not (4 or 5)) return null;
            var numbers = new int[4];
            for (var i = 0; i < 4; i++)
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out numbers[i])) return null;
            var maximized = parts.Length == 5 && string.Equals(parts[4], "max", StringComparison.OrdinalIgnoreCase);
            if (parts.Length == 5 && !maximized) return null;
            if (numbers[2] < Smallest || numbers[3] < Smallest) return null;
            return new Placement(numbers[0], numbers[1], numbers[2], numbers[3], maximized);
        }

        /// <summary>The saved place moved and shrunk onto a screen whose work area is given (in pixels), so the whole window,
        /// title bar included, can be seen and grabbed. A window that still fits keeps its exact place.</summary>
        /// <param name="hangSide">How far the window's invisible resize edge may reach past the left and right of the work area
        /// (each side), and <paramref name="hangBottom"/> past its bottom (Ted, 2026-12-15): a window snapped to the screen's edges
        /// has what shows on the edge and that invisible border just past it, so it comes back exactly where it was instead of a
        /// few pixels in from the edge.</param>
        public Placement KeptOn(int areaLeft, int areaTop, int areaWidth, int areaHeight, int hangSide = 0, int hangBottom = 0)
        {
            if (areaWidth <= 0 || areaHeight <= 0) return this;
            hangSide = Math.Max(0, hangSide);
            hangBottom = Math.Max(0, hangBottom);
            var width = Math.Min(Width, areaWidth + 2 * hangSide);
            var height = Math.Min(Height, areaHeight + hangBottom);
            var left = Math.Clamp(Left, areaLeft - hangSide, areaLeft + areaWidth + hangSide - width);
            var top = Math.Clamp(Top, areaTop, areaTop + areaHeight + hangBottom - height);
            return this with { Left = left, Top = top, Width = width, Height = height };
        }
    }
}
