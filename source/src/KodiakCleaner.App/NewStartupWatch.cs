using System.IO;
using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Notices programs that added themselves to startup (Ted, 0.8.53). When Kodiak Cleaner starts, and every 10 minutes while
/// it's open or in the tray, the startup list is compared with the Startup History; anything new pops up in
/// <see cref="NewStartupWindow"/>. The very first look only records what's there, so existing entries never pop up.
/// </summary>
public static class NewStartupWatch
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(10);
    private static DispatcherTimer? _timer;
    private static bool _busy;

    public static void Start()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Every };
        _timer.Tick += (_, _) => _ = CheckAsync();
        _timer.Start();
        _ = CheckAsync();
    }

    /// <summary>True for Kodiak Cleaner's own entries (Clean on Startup and the like), which never pop up. Other Kodiak apps are
    /// checked by their signature details in <see cref="KeepListTools.AllowedWithoutAsking"/>.</summary>
    /// The program that runs must be this copy's own exe (or its launcher): a name that merely starts with "Kodiak Cleaner", or a
    /// command that only mentions our path somewhere, is checked like any other entry (audit 2026-12-24).
    private static bool IsOurs(StartupItem i)
    {
        var exe = KodiakCleaner.Core.Util.CommandLine.Split(i.Command).Executable;
        return SamePath(exe, Integration.ExePath) || SamePath(exe, Integration.LaunchPath);
    }

    private static bool SamePath(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        try { return string.Equals(Path.GetFullPath(Environment.ExpandEnvironmentVariables(a)), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }

    private static async Task CheckAsync()
    {
        if (_busy || !Settings.Current.NotifyNewStartup) return;
        _busy = true;
        try
        {
            List<StartupItem> items;
            try { items = await Task.Run(StartupManager.List); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return; }

            var history = StartupHistoryStore.Current;
            var firstLook = history.Records.Count == 0;
            var fresh = firstLook ? new List<StartupItem>() : history.NotYetSeen(items).Where(i => !IsOurs(i)).ToList();
            StartupHistoryStore.Record(items); // seen now, so they pop up only once
            // Kodiak apps, programs allowed before and programs from an allowed publisher start without a question (Ted, 2026-12-20).
            var quiet = await Task.Run(() => fresh.Select(i => (Item: i, Why: KeepListTools.AllowedWithoutAsking(i))).ToList());
            foreach (var (item, why) in quiet.Where(q => q.Why is not null))
                ActivityLog.Write("Startup", $"New in startup, allowed without asking ({why}): {item.Name} ({item.Location})");
            fresh = quiet.Where(q => q.Why is null).Select(q => q.Item).ToList();
            // Programs Startup Guard already keeps off step aside here: the guard stops them again (and tells you, if its
            // Tell Me switch is on) instead of a second pop-up asking the same question (one job, one owner: Ted, 2026-12-26).
            var guarded = await Task.Run(() => fresh.Where(i => StartupGuard.BlockFor(i) is not null).ToList());
            if (guarded.Count > 0)
            {
                ActivityLog.Write("Startup", $"Put back by a program Startup Guard keeps off, stopped again: {string.Join(", ", guarded.Select(g => $"{g.Name} ({g.Location})"))}");
                fresh = fresh.Except(guarded).ToList();
                var notice = await StartupGuard.EnforceAsync(signIn: false, items);
                if (notice is not null) (Application.Current as App)?.Notify(notice, "startup", KodiakCleaner.Core.Util.NoticeTopic.StartupReview);
            }
            if (fresh.Count == 0) return;

            ActivityLog.Write("Startup", $"New in startup: {string.Join(", ", fresh.Select(f => $"{f.Name} ({f.Location})"))}");
            // Game Mode: the pop-up waits until the game ends; each look's programs wait on their own, so none are lost.
            var asking = fresh;
            if (GameModeWatch.Hold("New startup programs: " + string.Join(", ", asking.Select(StartupRecord.KeyOf)), () => NewStartupWindow.Ask(asking))) return;
            NewStartupWindow.Ask(fresh);
        }
        finally { _busy = false; }
    }
}
