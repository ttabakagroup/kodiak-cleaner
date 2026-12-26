using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Tools That Are Due (Ted, 2026-12-06). A minute after Kodiak Cleaner starts, and every hour while it's open or in the tray, the
/// watched tools (Check My PC, Drive Health, Integrity Check, Registry) are compared with how often each should run
/// (Settings > Tools). The ones that are due either pop up in <see cref="DueToolsWindow"/> (on unless turned off, once a day at
/// most) or, with Run Them Automatically on (off unless turned on), simply run in the background, one after another. Every run
/// only reads: nothing is fixed, cleaned or removed. A tool counts as run whenever it finishes, however it was started.
/// </summary>
public static class DueToolsWatch
{
    private static readonly TimeSpan FirstLook = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Every = TimeSpan.FromHours(1);
    private static DispatcherTimer? _timer;
    private static MainViewModel? _vm;
    private static bool _running;

    /// <summary>A tool finished, so its last-run time changed (Settings' list follows it).</summary>
    public static event Action? Changed;

    public static bool IsRunning => _running;

    public static void Start(MainViewModel vm)
    {
        _vm = vm;
        var s = Settings.Current;
        if (s.DueTools.TrackingSinceUtc is null)
        {
            s.DueTools.TrackingSinceUtc = DateTime.UtcNow;
            s.Save();
        }
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = FirstLook };
        _timer.Tick += (_, _) =>
        {
            _timer.Interval = Every;
            _ = CheckAsync();
            _ = KeepListWatch.CheckAsync(); // Keep List review (Ted, 2026-12-06) shares this timer
        };
        _timer.Start();
    }

    /// <summary>Called by each watched tool when it finishes (the page, a schedule or this watcher started it).</summary>
    public static void Ran(string key)
    {
        var s = Settings.Current;
        s.DueTools.Record(key, DateTime.UtcNow);
        KodiakCleaner.Core.Util.ErrorLog.Step($"Finished {(Application.Current?.MainWindow?.DataContext as ViewModels.MainViewModel)?.TitleOf(key) ?? key}");
        s.Usage.CountTool(key, DateTime.UtcNow); // Tools Run, for a Usage Report the person chooses to send (Ted, 2026-12-11)
        s.Save();
        Changed?.Invoke();
    }

    /// <summary>
    /// The watched tools that already run on their own schedule, so Tools That Are Due steps aside for them (one job, one owner: Ted,
    /// 2026-12-26). Today that's Drive Health while its Quick Scan or Deep Scan schedule is on.
    /// </summary>
    public static IReadOnlySet<string> OwnSchedules()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Settings.Current.DriveScanQuick || Settings.Current.DriveScanDeep) set.Add("drivehealth");
        return set;
    }

    private static bool WindowShown =>
        Application.Current?.MainWindow is { IsVisible: true, WindowState: not WindowState.Minimized };

    private static async Task CheckAsync()
    {
        if (_running || _vm is null) return;
        if (GameModeWatch.Playing is not null) return; // Game Mode: neither asks nor runs during a game; the next hourly look does
        var s = Settings.Current.DueTools;
        var now = DateTime.UtcNow;
        var due = DueTools.Find(s, now, ownSchedule: OwnSchedules());
        if (due.Count == 0) return;
        if (s.AutoRun)
        {
            await RunAsync(due.Select(d => d.Tool.Key), automatic: true);
            return;
        }
        if (!DueTools.MayAsk(s, now)) return;
        // Asked at most once a day, whatever the answer: the hourly look never nags.
        s.QuietUntilUtc = now + DueTools.QuietAfterAsking;
        Settings.Current.Save();
        ActivityLog.Write("Tools That Are Due", "Due: " + DueTools.Join(due.Select(d => d.Tool.Name).ToList()));
        if (WindowShown) DueToolsWindow.Ask(due);
        else (Application.Current as App)?.NotifyFromTray(
            (due.Count == 1 ? $"{due[0].Tool.Name} hasn't run" : $"{due.Count} tools haven't run") + " for a while. Click to see them.",
            () => DueToolsWindow.Ask(DueTools.Find(Settings.Current.DueTools, DateTime.UtcNow, ownSchedule: OwnSchedules())), KodiakCleaner.Core.Util.NoticeTopic.DueTools);
    }

    /// <summary>Settings' Check Now: the tools that are due now, including any that haven't run yet.</summary>
    public static void ShowNow()
    {
        var due = DueTools.Find(Settings.Current.DueTools, DateTime.UtcNow, includeNew: true, ownSchedule: OwnSchedules());
        if (due.Count == 0) Dialogs.Info("Every watched tool has run within its time. Nothing is due.", "Tools That Are Due");
        else DueToolsWindow.Ask(due);
    }

    /// <summary>
    /// Runs the tools one after another, the quick ones first and Integrity Check last (it can take a while). Each shows its own
    /// progress in the corner card. With <paramref name="automatic"/> a notice says what ran when they're done.
    /// </summary>
    public static async Task RunAsync(IEnumerable<string> keys, bool automatic)
    {
        if (_running || _vm is not { } vm) return;
        _running = true;
        var ran = new List<string>();
        try
        {
            foreach (var key in keys.OrderBy(k => k == "integrity").ThenBy(k => k, StringComparer.Ordinal))
            {
                if (DueTools.ByKey(key) is not { } tool) continue;
                try
                {
                    await (key switch
                    {
                        "checkup" => vm.Checkup.CheckNowAsync(),
                        "drivehealth" => vm.DriveHealth.ScanNowAsync(),
                        "integrity" => vm.Integrity.CheckEverythingNowAsync(),
                        "registry" => vm.Registry.ScanNowAsync(),
                        _ => Task.CompletedTask,
                    });
                    ran.Add(tool.Name);
                }
                catch (Exception e) { ActivityLog.Error("Tools That Are Due", e); }
            }
        }
        finally { _running = false; }
        if (ran.Count == 0) return;
        ActivityLog.Write("Tools That Are Due", (automatic ? "Ran by themselves: " : "Ran from the pop-up: ") + DueTools.Join(ran));
        (Application.Current as App)?.Notify(DueTools.RanNotice(ran), DueTools.All.First(t => t.Name == ran[0]).Key, KodiakCleaner.Core.Util.NoticeTopic.DueTools, KodiakCleaner.Core.Util.NoticeKind.Good);
    }
}
