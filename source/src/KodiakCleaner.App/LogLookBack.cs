namespace KodiakCleaner.App;

/// <summary>
/// How many days of Windows' logs the Troubleshooter and Crash and Wake History read (one job, one owner: Ted, 2026-12-26). They read
/// the same logs, so they share one Look Back: change it on either page and the other follows. 1, 7, 30 or 90 days; 7 at first.
/// The old per-page choices (troubleshoot.days, crashwake.days) are read once when this one hasn't been set yet.
/// </summary>
public static class LogLookBack
{
    private const string Key = "logs.days";
    public static readonly int[] Choices = [1, 7, 30, 90];

    /// <summary>Raised after the days change, so the other page updates its segment and reads again when it's next shown.</summary>
    public static event Action? Changed;

    public static int Days
    {
        get
        {
            var d = ToolMemory.Get(Key, 0);
            if (Choices.Contains(d)) return d;
            var old = ToolMemory.Get("troubleshoot.days", 0);
            if (!Choices.Contains(old)) old = ToolMemory.Get("crashwake.days", 0);
            return Choices.Contains(old) ? old : 7;
        }
        set
        {
            if (!Choices.Contains(value) || ToolMemory.Get(Key, 0) == value) return;
            ToolMemory.Put(Key, value);
            Changed?.Invoke();
        }
    }
}
