namespace KodiakCleaner.Core.Util;

/// <summary>
/// Which Archives and Discs tabs stay in the tab bar (Ted, 2026-11-29: right-click a tab to pin it, so it isn't behind More… every
/// time). Saved as <c>[Archives] PinnedTabs=open,usb</c>. Archives and Images is always pinned; the rest can be pinned or unpinned.
/// Unknown keys are dropped; nothing saved (or an empty value) means the default, Archives and Images and USB Writer.
/// </summary>
public static class TabPins
{
    /// <summary>Every tab key in bar order: Archives and Images first, then A to Z by name.</summary>
    public static readonly IReadOnlyList<string> Order = ["open", "audio", "burn", "sectors", "usb", "drives", "image"];

    /// <summary>The tab that can't be unpinned.</summary>
    public const string Always = "open";

    public static readonly IReadOnlyList<string> Default = ["open", "usb"];

    public static List<string> Parse(string? saved)
    {
        if (string.IsNullOrWhiteSpace(saved)) return [.. Default];
        var keys = saved.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        keys.Add(Always);
        return Order.Where(keys.Contains).ToList();
    }

    public static string Save(IEnumerable<string> pinned) => string.Join(",", Parse(string.Join(",", pinned)));

    public static List<string> Pin(IEnumerable<string> pinned, string key) => Parse(string.Join(",", pinned.Append(key)));

    public static List<string> Unpin(IEnumerable<string> pinned, string key) =>
        key == Always ? Parse(string.Join(",", pinned)) : Parse(string.Join(",", pinned.Where(k => k != key).DefaultIfEmpty(Always)));
}
