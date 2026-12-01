using System.Globalization;

namespace KodiakCleaner.Core.Updates;

/// <summary>How often the Windows task that starts Kodiak Cleaner to check for updates runs (Ted, 2026-12-01).</summary>
public enum UpdateTaskEvery { Day = 1, ThreeDays = 3, Week = 7, TwoWeeks = 14, ThirtyDays = 30 }

/// <summary>
/// Scheduled Update Check (Ted, 2026-12-01): a Windows task starts Kodiak Cleaner with no window on a schedule, checks the
/// website, notes changes for Update History, and closes. Off by default; it is the only part of Kodiak Cleaner that goes
/// online while it isn't open.
/// </summary>
public static class UpdateTaskSchedule
{
    /// <summary>The choices, shortest to longest.</summary>
    public static readonly IReadOnlyList<(UpdateTaskEvery Every, string Label)> Options =
    [
        (UpdateTaskEvery.Day, "Every Day"), (UpdateTaskEvery.ThreeDays, "Every 3 Days"), (UpdateTaskEvery.Week, "Every Week"),
        (UpdateTaskEvery.TwoWeeks, "Every 2 Weeks"), (UpdateTaskEvery.ThirtyDays, "Every 30 Days"),
    ];

    /// <summary>The hours of the day, 12:00 AM to 11:00 PM, as this PC writes times.</summary>
    public static IReadOnlyList<(int Hour, string Label)> Hours(CultureInfo? culture = null) =>
        Enumerable.Range(0, 24).Select(h => (h, DateTime.Today.AddHours(h).ToString("t", culture ?? CultureInfo.CurrentCulture))).ToList();

    public const int DefaultHour = 12;

    /// <summary>The task's first run: today at <paramref name="hour"/>, or tomorrow when that has passed.</summary>
    public static DateTime FirstRun(DateTime now, int hour)
    {
        var today = now.Date.AddHours(Math.Clamp(hour, 0, 23));
        return today > now.AddMinutes(1) ? today : today.AddDays(1);
    }

    /// <summary>The next run at or after <paramref name="now"/> for a task that first ran at <paramref name="start"/>.</summary>
    public static DateTime NextRun(DateTime start, UpdateTaskEvery every, DateTime now)
    {
        if (start >= now) return start;
        int days = Math.Max(1, (int)every);
        var periods = (int)Math.Ceiling((now - start).TotalDays / days);
        var next = start.AddDays((double)periods * days);
        return next < now ? next.AddDays(days) : next;
    }

    /// <summary>"Next check: Tue, Dec 1 at 12:00 PM".</summary>
    public static string NextText(DateTime start, UpdateTaskEvery every, DateTime now, CultureInfo? culture = null)
    {
        var c = culture ?? CultureInfo.CurrentCulture;
        var next = NextRun(start, every, now);
        return $"Next check: {next.ToString("ddd, MMM d", c)} at {next.ToString("t", c)}.";
    }
}
