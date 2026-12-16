using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// A page whose running task can be paused when Kodiak Cleaner closes and resumed at the next start (Ted, 2026-12-16).
/// Only reading, scanning, checking and hashing are paused; a task part way through changing or removing things returns null
/// and is stopped instead.
/// </summary>
public interface IPausableTask
{
    /// <summary>What it takes to carry on with <paramref name="task"/> later, or null when it can't be paused safely.</summary>
    PausedTask? SaveForLater(RunningTask task);

    /// <summary>Starts the saved task again. The page is already open.</summary>
    Task ResumeAsync(PausedTask saved);
}

/// <summary>
/// Offers the tasks paused at the last close once the window is shown: Resume, Not Now (asked again next start) or Forget Them,
/// or resumes them straight away with Resume Paused Tasks Right Away on. Tasks older than Keep Paused Tasks For are dropped.
/// </summary>
public static class PausedTaskService
{
    public static void Offer(MainViewModel vm)
    {
        var root = Settings.Data.Root;
        var all = PausedTasks.Load(root);
        if (all.Count == 0) return;
        var tasks = PausedTasks.Fresh(all, DateTime.UtcNow, Settings.Current.PausedTaskKeepDays)
            .Where(t => vm.PageFor(t.Page) is IPausableTask).ToList();
        if (tasks.Count != all.Count) PausedTasks.Save(root, tasks);
        if (tasks.Count == 0) return;
        if (!Settings.Current.ResumePausedRightAway)
        {
            var lines = string.Join("\n", tasks.Select(t => "• " + t.Line + $" (paused {t.SavedUtc.ToLocalTime():g})"));
            int pick = Dialogs.Choose(MessageKind.Info, tasks.Count == 1 ? "Resume the Paused Task?" : "Resume the Paused Tasks?",
                $"{(tasks.Count == 1 ? "This was" : "These were")} paused when {AppInfo.Name} closed:\n{lines}",
                "Not Now asks again the next time it opens. Forget Them removes them from the list.",
                new[] { "Resume", "Not Now", "Forget Them" }, defaultButton: 0, cancelButton: 1);
            if (pick == 2) { PausedTasks.Save(root, Array.Empty<PausedTask>()); ActivityLog.Write("Running Tasks", "Forgot the paused tasks"); return; }
            if (pick != 0) return;
        }
        // Taken off the list before they start, so a task that fails can't come back at every start.
        PausedTasks.Save(root, Array.Empty<PausedTask>());
        // Each runs side by side, as they did before; the first one's page is the one shown.
        foreach (var t in tasks.AsEnumerable().Reverse()) vm.Navigate(t.Page);
        foreach (var t in tasks) _ = ResumeOne(vm, t); // not waited for: the start-up pop-ups go on meanwhile
    }

    private static async Task ResumeOne(MainViewModel vm, PausedTask t)
    {
        if (vm.PageFor(t.Page) is not IPausableTask page) return;
        ActivityLog.Write("Running Tasks", $"Resumed {t.Title}");
        try { await page.ResumeAsync(t); }
        catch (Exception e) when (e is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            Dialogs.Error($"{t.Title} couldn't be resumed: {e.Message}");
        }
    }
}
