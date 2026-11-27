namespace KodiakCleaner.Core.Util;

/// <summary>
/// How a grouped toolbar (Archives and Discs) fits a narrow window (Ted, 2026-11-27: "we could try all five options").
/// Each one keeps the toolbar on one row (or one column) instead of wrapping and running off the edge.
/// </summary>
public enum ToolbarLayout
{
    /// <summary>Pop-out panels, and the group buttons shrink to icons when even they don't fit. The default.</summary>
    PopOutIcons,
    /// <summary>A group's commands open in a floating panel under its button.</summary>
    PopOut,
    /// <summary>One row; whatever doesn't fit goes into a More button at the end.</summary>
    More,
    /// <summary>One row; names hide and the buttons get smaller when the row doesn't fit.</summary>
    Icons,
    /// <summary>One row that scrolls sideways, with arrows at each end.</summary>
    Scroll,
    /// <summary>A column of commands down the left of the page.</summary>
    Rail,
}

public static class ToolbarLayouts
{
    public const ToolbarLayout Default = ToolbarLayout.PopOutIcons;

    /// <summary>Every style in the order they're offered, with the name shown in menus and Settings.</summary>
    public static readonly IReadOnlyList<(ToolbarLayout Layout, string Name)> All =
    [
        (ToolbarLayout.PopOutIcons, "Pop-Out Panels and Icons"),
        (ToolbarLayout.PopOut, "Pop-Out Panels"),
        (ToolbarLayout.More, "More Button"),
        (ToolbarLayout.Icons, "Shrink to Icons"),
        (ToolbarLayout.Scroll, "Scrolling Row"),
        (ToolbarLayout.Rail, "Side Rail"),
    ];

    public static string NameOf(ToolbarLayout layout) => All.First(a => a.Layout == layout).Name;

    /// <summary>A saved value read back; anything unknown is the default.</summary>
    public static ToolbarLayout Parse(string? text) =>
        Enum.TryParse<ToolbarLayout>(text, ignoreCase: true, out var l) && Enum.IsDefined(l) ? l : Default;

    public static bool OpensPopOut(ToolbarLayout l) => l is ToolbarLayout.PopOut or ToolbarLayout.PopOutIcons;
    public static bool CanShrink(ToolbarLayout l) => l is ToolbarLayout.PopOutIcons or ToolbarLayout.Icons;

    /// <summary>
    /// The More style: how many of the buttons (widths in order) fit in <paramref name="available"/>. When they don't all fit, room
    /// is kept for the More button itself, so the ones that fit plus More never go past the edge. At least none, at most all.
    /// </summary>
    public static int FitCount(IReadOnlyList<double> widths, double available, double moreWidth)
    {
        var total = 0.0;
        foreach (var w in widths) total += Math.Max(0, w);
        if (total <= available + 0.5) return widths.Count;
        var room = available - moreWidth;
        var used = 0.0;
        for (var i = 0; i < widths.Count; i++)
        {
            used += Math.Max(0, widths[i]);
            if (used > room + 0.5) return i;
        }
        return widths.Count;
    }
}
