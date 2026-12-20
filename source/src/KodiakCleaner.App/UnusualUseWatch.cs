using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// "Is This Normal?" (Ted, 2026-12-07): half a minute after Kodiak Cleaner starts, and every hour while it's open or in the tray,
/// Resource Watch's history is checked for programs using more than they usually do (<see cref="ResourceTrends"/>). Any it finds
/// pop up in <see cref="UnusualUseWindow"/> when the window is open, or as a notification by the clock when it isn't. Each program
/// is asked about once a day at most. Only while Resource Watch and Warn Me About Unusual Use are on.
/// </summary>
public static class UnusualUseWatch
{
    private static readonly TimeSpan FirstLook = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Every = TimeSpan.FromHours(1);
    public static readonly TimeSpan AskAgainAfter = TimeSpan.FromDays(1);
    private static DispatcherTimer? _timer;
    private static bool _checking;

    public static void Start()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = FirstLook };
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = Every;
            await CheckAsync(showAll: false);
        };
        _timer.Start();
    }

    private static bool WindowShown =>
        Application.Current?.MainWindow is { IsVisible: true, WindowState: not WindowState.Minimized };

    /// <summary>Reads the history off the UI thread and lists what changed. <paramref name="showAll"/>: Check Now (ignores once a day).</summary>
    public static async Task<List<AppTrend>> FindAsync(bool showAll)
    {
        var s = Settings.Current;
        var watcher = ResourceWatchService.Watcher;
        var apps = watcher.Programs.Values.ToList();
        var accepted = TrendAccepted.Parse(s.ResourceNormal);
        var trusted = s.ResourceTrusted.ToHashSet();
        var limits = s.ResourceLimits;
        var now = DateTime.UtcNow;
        var found = await Task.Run(() =>
        {
            var hours = watcher.History.ReadHours(now - ResourceTrends.Usual - ResourceTrends.Recent, now.AddMinutes(1));
            return ResourceTrends.Find(hours, apps, accepted, trusted, now, limits);
        });
        if (showAll) return found;
        var asked = AskedTimes();
        return found.Where(t => !asked.TryGetValue(t.App.Id, out var when) || now - when >= AskAgainAfter).ToList();
    }

    public static async Task CheckAsync(bool showAll)
    {
        var s = Settings.Current;
        if (_checking || !s.ResourceWatch || (!s.ResourceUnusual && !showAll)) return;
        if (!showAll && GameModeWatch.Playing is not null) return; // Game Mode: a game uses more than usual on purpose; ask later
        _checking = true;
        try
        {
            var found = await FindAsync(showAll);
            if (found.Count == 0)
            {
                if (showAll) Dialogs.Info("Every program Resource Watch has seen is using about what it usually does.", "Is This Normal?");
                return;
            }
            MarkAsked(found.Select(t => t.App.Id));
            ActivityLog.Write("Resource Watch", "Unusual use: " + string.Join(", ", found.Select(t => t.App.Name)));
            if (WindowShown || showAll) UnusualUseWindow.Ask(found);
            else (Application.Current as App)?.NotifyFromTray(
                (found.Count == 1 ? $"{found[0].App.Name} is using more than usual" : $"{found.Count} programs are using more than usual") +
                ". Is this normal? Click to see.",
                () => UnusualUseWindow.Ask(found), KodiakCleaner.Core.Util.NoticeTopic.ResourceWatch, KodiakCleaner.Core.Util.NoticeKind.Warning);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            ActivityLog.Write("Resource Watch", "Couldn't check for unusual use: " + e.Message);
        }
        finally { _checking = false; }
    }

    /// <summary>"That's Normal": remember today's levels for these programs.</summary>
    public static void Accept(IEnumerable<AppTrend> trends)
    {
        var s = Settings.Current;
        var accepted = TrendAccepted.Parse(s.ResourceNormal);
        var names = new List<string>();
        foreach (var t in trends) { accepted.Accept(t); names.Add(t.App.Name); }
        s.ResourceNormal = accepted.ToEntries();
        s.Save();
        if (names.Count > 0) ActivityLog.Write("Resource Watch", "Marked as normal: " + string.Join(", ", names));
    }

    /// <summary>Settings' Forget What's Normal: every program is compared with its own history again.</summary>
    public static void ForgetAll()
    {
        Settings.Current.ResourceNormal = new();
        Settings.Current.ResourceAsked = new();
        Settings.Current.Save();
    }

    private static Dictionary<string, DateTime> AskedTimes()
    {
        var d = new Dictionary<string, DateTime>();
        foreach (var e in Settings.Current.ResourceAsked)
        {
            int eq = e.IndexOf('=');
            if (eq > 0 && DateTime.TryParseExact(e[(eq + 1)..], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var when))
                d[e[..eq]] = when;
        }
        return d;
    }

    private static void MarkAsked(IEnumerable<string> ids)
    {
        var now = DateTime.UtcNow;
        var d = AskedTimes();
        foreach (var id in ids) d[id] = now;
        // Only the last week is kept, so the list never grows.
        Settings.Current.ResourceAsked = d.Where(kv => now - kv.Value < TimeSpan.FromDays(7))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{kv.Key}={kv.Value.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture)}").ToList();
        Settings.Current.Save();
    }
}
