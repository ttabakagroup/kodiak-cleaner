namespace KodiakCleaner.Core.Util;

/// <summary>Settings › Appearance › Size (Ted, 2026-12-10): how much room Kodiak Cleaner takes.</summary>
public enum AppSize { Compact, Medium, Large }

/// <summary>
/// Settings › Appearance › Size (Ted, 2026-12-10: "shrink the app size a bit more... it still takes up too much room" on a small
/// screen, with "sufficient spacing between elements"). Three sizes:
/// Compact draws everything a little smaller (<see cref="CompactScale"/>, on top of Text Size) and uses tighter page margins, so
/// every tool fits a smaller window or screen with the same spacing between its parts;
/// Medium is the size every tool was laid out at (the default);
/// Large grows the main window's content with the window (<see cref="LargeScale"/>), so a big or maximized window is filled
/// instead of leaving the page small in the middle of it.
/// </summary>
public static class AppSizes
{
    public const AppSize Default = AppSize.Medium;

    /// <summary>Compact's scale, multiplied into Text Size for every window (so dialogs, menus and tooltips match).</summary>
    public const double CompactScale = 0.88;

    /// <summary>The biggest Large grows to, and the step it grows by (steps keep it from re-laying out on every pixel of a drag).</summary>
    public const double LargeMax = 1.4, LargeStep = 0.05;

    public static IReadOnlyList<(AppSize Size, string Name)> All { get; } =
        [(AppSize.Compact, "Compact"), (AppSize.Medium, "Medium"), (AppSize.Large, "Large")];

    public static string Name(AppSize size) => All.FirstOrDefault(a => a.Size == size).Name ?? "Medium";

    /// <summary>A saved value read back: the name (any case) or Medium for anything else.</summary>
    public static AppSize Parse(string? text) =>
        Enum.TryParse<AppSize>(text?.Trim(), ignoreCase: true, out var s) && Enum.IsDefined(s) ? s : Default;

    /// <summary>The fixed part of the size, applied with Text Size to every window: smaller for Compact, 1 otherwise.</summary>
    public static double Scale(AppSize size) => size == AppSize.Compact ? CompactScale : 1;

    /// <summary>
    /// Large's extra scale for the main window's content, from the room it has (in the window's own units, Text Size already
    /// out): 1 at the comfortable size (<see cref="WindowSize.ComfortableWidth"/> by <see cref="WindowSize.ComfortableHeight"/>)
    /// or smaller, growing with whichever side has less room to spare, in steps of <see cref="LargeStep"/>, up to <see cref="LargeMax"/>.
    /// Never below 1, so a small window is never shrunk by Large (that's what Compact is for).
    /// </summary>
    public static double LargeScale(double width, double height)
    {
        if (!(width > 0) || !(height > 0) || !double.IsFinite(width) || !double.IsFinite(height)) return 1;
        var fit = Math.Min(width / WindowSize.ComfortableWidth, height / WindowSize.ComfortableHeight);
        var stepped = Math.Floor(fit / LargeStep + 1e-9) * LargeStep;
        return Math.Round(Math.Clamp(stepped, 1, LargeMax), 2);
    }

    /// <summary>The page area's margin (left, top, right, bottom) at this size: tighter for Compact.</summary>
    public static (double Left, double Top, double Right, double Bottom) PageMargin(AppSize size) =>
        size == AppSize.Compact ? (20, 16, 20, 14) : (32, 28, 32, 24);

    /// <summary>The Time Guide line's padding (left/right, top/bottom) at this size.</summary>
    public static (double Sides, double TopBottom) GuidePadding(AppSize size) =>
        size == AppSize.Compact ? (20, 6) : (32, 10);
}
