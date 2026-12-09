namespace KodiakCleaner.Core.Util;

/// <summary>What the window shows when it's opened from the tray (or started): which page, and whether Running Tasks pops up.</summary>
public readonly record struct OpenToChoice(string? Page, bool ShowRunningTasks);

/// <summary>
/// Open To (Ted, 2026-12-09): the page Kodiak Cleaner shows when it starts and every time it's opened again from the system tray,
/// instead of whatever page was left open. <c>[Layout] OpenTo</c> holds a page key (default the Cleaner) or <see cref="LastPage"/>,
/// which picks up where it was left (<c>[Layout] LastPage</c>). With Show Running Tasks First on (default) and something still
/// running, the Running Tasks pop-up comes up over that page, listing each task with its progress and a button to its page.
/// </summary>
public static class OpenToPage
{
    /// <summary>Last Page Used: the window stays on (or goes back to) the page it was on.</summary>
    public const string LastPage = "last";

    /// <summary>The Cleaner, as before Open To existed.</summary>
    public const string Default = "cleaner";

    /// <summary>A saved choice, or the default when it's missing or names a page that isn't there any more.</summary>
    public static string Normalize(string? saved, IEnumerable<string> pageKeys)
    {
        var key = (saved ?? "").Trim().ToLowerInvariant();
        if (key == LastPage) return LastPage;
        return pageKeys.Any(k => k.Equals(key, StringComparison.OrdinalIgnoreCase)) ? key : Default;
    }

    /// <summary>
    /// The page to open (null = leave the window where it is) and whether to show Running Tasks.
    /// </summary>
    /// <param name="openTo">The normalized Open To choice.</param>
    /// <param name="lastPage">The page last used (Last Page Used), or null when none is known.</param>
    /// <param name="runningTasks">How many tasks are running now.</param>
    /// <param name="showRunningFirst">Settings › General › Show Running Tasks First.</param>
    public static OpenToChoice Decide(string openTo, string? lastPage, int runningTasks, bool showRunningFirst)
    {
        string? page = openTo == LastPage ? (string.IsNullOrWhiteSpace(lastPage) ? null : lastPage.Trim().ToLowerInvariant()) : openTo;
        return new OpenToChoice(page, showRunningFirst && runningTasks > 0);
    }

    /// <summary>The heading of the Running Tasks pop-up.</summary>
    public static string Heading(int running, int unfinished) =>
        running > 0 ? (running == 1 ? "1 Task Is Running" : $"{running} Tasks Are Running")
        : unfinished > 0 ? "Some Work Isn't Finished" : "Everything Has Finished";

    /// <summary>The line under the heading.</summary>
    public static string Intro(int running, int unfinished, string openToTitle) =>
        running > 0
            ? "Still working in the background. Open a task to see it on its page, or close this to carry on with " + openToTitle + "."
            : unfinished > 0
                ? "Nothing is running, but there's work waiting for you."
                : "Nothing is running now. Close this to carry on with " + openToTitle + ".";
}
