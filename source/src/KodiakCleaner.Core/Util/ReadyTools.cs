using System.Globalization;

namespace KodiakCleaner.Core.Util;

/// <summary>How much of a tool is got ready ahead of time.</summary>
public enum ReadyLevel
{
    /// <summary>Only the page is built; its lists are read when it's opened (reading starts work that should only run while it's looked at).</summary>
    PageOnly,
    /// <summary>The page is built and its lists are read ahead of time.</summary>
    Lists,
    /// <summary>The page is built; its lists are read ahead only in Optimized Mode (the read is a full check that takes a while).</summary>
    ListsWhenOptimized,
}

/// <summary>A Ready Tools choice: minutes and the label shown for them.</summary>
public sealed record ReadyChoice(int Minutes, string Label)
{
    /// <summary>Drop-downs show the label (WPF ignores DisplayMemberPath for records).</summary>
    public override string ToString() => Label;
}

/// <summary>
/// Ready Tools (Ted, 2026-12-10: "a tool should be ready for use rather than waiting to load after being launched"). A few
/// seconds after Kodiak Cleaner starts, the tools a person is likely to open next are got ready in the background, one at a
/// time: the page is built and its list read, so opening it shows everything at once, like Task Manager's list. Which tools:
/// the Open To page, the most used ones (counted on this PC, older use counts less) and Favorites (<see cref="Predict"/>).
/// Hovering a tool in the sidebar gets it ready before the click. Tools that haven't been used for a while (default 30 minutes)
/// and aren't among the likely ones are let go to give the memory back (<see cref="ShouldFree"/>). Optimized Mode (Settings ›
/// Tools, off by default) gets every tool ready and keeps it ready, and can read the lists again on a schedule.
/// Settings: <c>[Performance] OptimizedMode, ReadyAhead, RefreshMinutes, FreeAfterMinutes</c>; use counts <c>[Layout] PageUses</c>.
/// </summary>
public static class ReadyTools
{
    /// <summary>How many likely tools are kept ready when Optimized Mode is off.</summary>
    public const int SmartCount = 6;

    /// <summary>Default for Free Memory From Unused Tools.</summary>
    public const int DefaultFreeAfter = 30;

    /// <summary>Default for Read the Lists Again (only when Kodiak Cleaner starts).</summary>
    public const int DefaultRefresh = 0;

    /// <summary>Optimized Mode's Read the Lists Again choices; 0 = only when Kodiak Cleaner starts.</summary>
    public static IReadOnlyList<ReadyChoice> RefreshChoices { get; } = new[]
    {
        new ReadyChoice(0, "Only at Start"), new ReadyChoice(15, "Every 15 Minutes"), new ReadyChoice(30, "Every 30 Minutes"),
        new ReadyChoice(60, "Every Hour"), new ReadyChoice(240, "Every 4 Hours"),
    };

    /// <summary>Free Memory From Unused Tools choices; 0 = never.</summary>
    public static IReadOnlyList<ReadyChoice> FreeAfterChoices { get; } = new[]
    {
        new ReadyChoice(10, "After 10 Minutes"), new ReadyChoice(30, "After 30 Minutes"), new ReadyChoice(60, "After 1 Hour"),
        new ReadyChoice(0, "Never"),
    };

    /// <summary>A saved choice, or the default when it isn't one of the choices.</summary>
    public static int Normalize(int minutes, IReadOnlyList<ReadyChoice> choices, int fallback) =>
        choices.Any(c => c.Minutes == minutes) ? minutes : fallback;

    /// <summary>
    /// How far each tool is got ready. Resource Watch starts its once-a-second refresh when its list is read, so only its page is
    /// built. Check My PC, Drive Health, Driver Cleaner, Troubleshooter and Update History run a full check when opened, so they read ahead only in
    /// Optimized Mode. Every other tool reads its list ahead.
    /// </summary>
    public static ReadyLevel LevelOf(string key) => key.ToLowerInvariant() switch
    {
        "resources" => ReadyLevel.PageOnly,
        "checkup" or "drivehealth" or "drivers" or "troubleshoot" or "updatehistory" => ReadyLevel.ListsWhenOptimized,
        _ => ReadyLevel.Lists,
    };

    /// <summary>Whether the tool's lists are read ahead of time.</summary>
    public static bool ReadsLists(string key, bool optimized) => LevelOf(key) switch
    {
        ReadyLevel.Lists => true,
        ReadyLevel.ListsWhenOptimized => optimized,
        _ => false,
    };

    // ------------------------------------------------------------------ use counts

    /// <summary>Each visit counts 1; every earlier visit is worth a little less (about half after 23 visits), so tools used lately win.</summary>
    public const double Fade = 0.97;

    /// <summary>Reads <c>[Layout] PageUses</c> ("startup:12.5,programs:3").</summary>
    public static Dictionary<string, double> ParseUses(string? text)
    {
        var uses = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = part.LastIndexOf(':');
            if (colon <= 0) continue;
            if (double.TryParse(part[(colon + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n > 0 && !double.IsInfinity(n))
                uses[part[..colon].Trim().ToLowerInvariant()] = Math.Min(n, 1000);
        }
        return uses;
    }

    /// <summary>Writes the use counts, most used first, two decimals.</summary>
    public static string FormatUses(IReadOnlyDictionary<string, double> uses) =>
        string.Join(",", uses.Where(u => u.Value > 0).OrderByDescending(u => u.Value).ThenBy(u => u.Key, StringComparer.Ordinal)
            .Select(u => u.Key + ":" + Math.Round(u.Value, 2).ToString(CultureInfo.InvariantCulture)));

    /// <summary>Counts a visit to <paramref name="key"/>: earlier visits fade, tiny ones are dropped.</summary>
    public static void Count(Dictionary<string, double> uses, string key)
    {
        key = key.Trim().ToLowerInvariant();
        if (key.Length == 0) return;
        foreach (var k in uses.Keys.ToList())
        {
            uses[k] *= Fade;
            if (uses[k] < 0.05) uses.Remove(k);
        }
        uses[key] = uses.GetValueOrDefault(key) + 1;
    }

    // ------------------------------------------------------------------ which tools

    /// <summary>
    /// The tools most likely to be opened next, most likely first: the page Kodiak Cleaner opens to (or the last page used), then
    /// the most used, then Favorites in their order. Only keys in <paramref name="available"/> (shown tools) count.
    /// </summary>
    public static IReadOnlyList<string> Predict(string openTo, string? lastPage, IReadOnlyDictionary<string, double> uses,
        IEnumerable<string> favorites, IEnumerable<string> available, int count = SmartCount)
    {
        var shown = new HashSet<string>(available, StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        void Add(string? key)
        {
            if (list.Count >= count || string.IsNullOrWhiteSpace(key)) return;
            key = key.Trim().ToLowerInvariant();
            if (shown.Contains(key) && !list.Contains(key)) list.Add(key);
        }
        Add(openTo == OpenToPage.LastPage ? lastPage : openTo);
        foreach (var u in uses.OrderByDescending(u => u.Value).ThenBy(u => u.Key, StringComparer.Ordinal)) Add(u.Key);
        foreach (var f in favorites) Add(f);
        return list;
    }

    /// <summary>
    /// The tools to get ready, in order: Optimized Mode takes every shown tool (likely ones first); otherwise the likely ones when
    /// Get Your Usual Tools Ready is on, or none.
    /// </summary>
    public static IReadOnlyList<string> Plan(bool optimized, bool readyAhead, IReadOnlyList<string> predicted, IEnumerable<string> available)
    {
        if (optimized) return predicted.Concat(available.Select(k => k.ToLowerInvariant())).Distinct().ToList();
        return readyAhead ? predicted.ToList() : Array.Empty<string>();
    }

    /// <summary>
    /// Whether a ready tool is let go now: Free Memory From Unused Tools is on (and Optimized Mode off), the tool isn't open, isn't
    /// working, isn't one of the likely ones, and hasn't been opened (or got ready) for that long.
    /// </summary>
    public static bool ShouldFree(DateTime lastUsed, DateTime now, int freeAfterMinutes, bool optimized, bool isLikely, bool isOpen, bool isBusy) =>
        !optimized && freeAfterMinutes > 0 && !isLikely && !isOpen && !isBusy && now - lastUsed >= TimeSpan.FromMinutes(freeAfterMinutes);

    /// <summary>How many of the likely tools stay ready in the system tray: Open To's page and the two most used (Ted, 2026-12-11).</summary>
    public const int KeepInTray = 3;

    /// <summary>
    /// The tools kept ready while the window is in the system tray (Ted, 2026-12-11: "keep only the primary page in memory" and
    /// "load the most popular tool first"): the page the window comes back to, then the most used ones, <see cref="KeepInTray"/> in all.
    /// </summary>
    public static IReadOnlyList<string> KeepWhileHidden(string? returnPage, IReadOnlyList<string> predicted)
    {
        var keep = new List<string>();
        foreach (var key in new[] { returnPage }.Concat(predicted))
        {
            if (keep.Count >= KeepInTray) break;
            if (string.IsNullOrWhiteSpace(key)) continue;
            var k = key.Trim().ToLowerInvariant();
            if (!keep.Contains(k)) keep.Add(k);
        }
        return keep;
    }

    /// <summary>
    /// Whether a tool is let go once the window has been in the system tray a little while: every tool but the kept ones
    /// (<see cref="KeepWhileHidden"/>), the open one and one that's working. Optimized Mode and Unused Tools Give Back Memory set to
    /// Never keep them all, as they asked.
    /// </summary>
    public static bool FreeWhileHidden(bool optimized, int freeAfterMinutes, bool isKept, bool isOpen, bool isBusy) =>
        !optimized && freeAfterMinutes > 0 && !isKept && !isOpen && !isBusy;

    /// <summary>Whether Optimized Mode reads a tool's lists again now (never for the open tool or one that's working).</summary>
    public static bool RefreshDue(DateTime lastRead, DateTime now, int refreshMinutes, bool optimized, bool isOpen, bool isBusy) =>
        optimized && refreshMinutes > 0 && !isOpen && !isBusy && now - lastRead >= TimeSpan.FromMinutes(refreshMinutes);

    /// <summary>The line under the Ready Tools card: which tools are ready now.</summary>
    public static string Summary(IReadOnlyList<string> readyTitles, bool optimized, bool readyAhead)
    {
        if (readyTitles.Count == 0)
            return optimized || readyAhead ? "Getting tools ready…" : "No tools are kept ready. Each tool reads its list when you open it.";
        var names = readyTitles.Count <= 6 ? Join(readyTitles) : Join(readyTitles.Take(5).Append($"{readyTitles.Count - 5} more").ToList());
        return (readyTitles.Count == 1 ? "1 tool is ready: " : $"{readyTitles.Count} tools are ready: ") + names + ".";
    }

    private static string Join(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
}
