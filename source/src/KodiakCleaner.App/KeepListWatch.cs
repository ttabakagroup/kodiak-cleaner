using System.Windows;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// The Keep List review pop-up (Ted, 2026-12-06): rides on the Tools That Are Due timer (a minute after start, then hourly). Once the
/// Keep List has turned something off, it reads what starts with Windows at most every 6 hours (to notice things that turned
/// themselves back on) and, when items are due for review, shows <see cref="KeepReviewWindow"/> (once a day at most) or a tray notice.
/// </summary>
public static class KeepListWatch
{
    private static readonly TimeSpan ReadEvery = TimeSpan.FromHours(6);
    private static DateTime _lastRead = DateTime.MinValue;
    private static bool _busy;

    public static async Task CheckAsync()
    {
        var list = KeepListTools.Current;
        if (_busy || list.TurnedOff.Count == 0 || list.ReviewDays <= 0) return;
        if (GameModeWatch.Playing is not null) return; // Game Mode: the review asks after the game
        _busy = true;
        try
        {
            var now = DateTime.Now;
            if (now - _lastRead >= ReadEvery)
            {
                _lastRead = now;
                await KeepListTools.ReadAsync();
            }
            if (!list.MayAsk(now)) return;
            var due = list.ToReview(now);
            list.AskAfter = now + TimeSpan.FromDays(1);
            KeepListTools.Save();
            ActivityLog.Write("Choose What Starts", $"Review: {due.Count} item(s) to look at.");
            if (Application.Current?.MainWindow is { IsVisible: true, WindowState: not WindowState.Minimized })
                KeepReviewWindow.Show(null, due);
            else (Application.Current as App)?.NotifyFromTray(
                (due.Count == 1 ? "One startup item was" : $"{due.Count} startup items were") + " turned off a while ago. Click to review.",
                () => KeepReviewWindow.Show(null, KeepListTools.Current.ToReview(DateTime.Now)), KodiakCleaner.Core.Util.NoticeTopic.StartupReview);
        }
        catch (Exception e) when (e is not OutOfMemoryException) { ActivityLog.Error("Choose What Starts", e); }
        finally { _busy = false; }
    }
}
