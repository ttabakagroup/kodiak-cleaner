using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Install Right Away When Running as Administrator (Ted, 2026-12-14; off by default; Core <see cref="QuietInstall"/> decides).
/// Once an update has downloaded, and only in a copy running as administrator (its installer then needs no permission prompt),
/// this looks once a minute whether now is a good time: nothing running or waiting to be saved, and the window in the tray,
/// minimized, or the PC untouched for <see cref="QuietInstall.IdleMinutes"/> minutes. Then it closes Kodiak Cleaner, the update
/// installs with no window, and the new version opens the way this one was and says so in a tray notice.
/// The timer only runs while an update is waiting; nothing ticks otherwise.
/// </summary>
public static class QuietUpdateWatch
{
    private static DispatcherTimer? _timer;

    /// <summary>Whether this copy may install on its own (switches on, administrator, a kind that installs updates).</summary>
    public static bool Allowed
    {
        get
        {
            var s = Settings.Current;
            return QuietInstall.Allowed(s.AutoUpdate, s.AutoInstall, s.InstallWhenAdmin, Elevation.IsAdministrator, Integration.Kind, Supporter.IsSupporter);
        }
    }

    /// <summary>An update finished downloading (UpdateFlow): start looking for a good time, when allowed.</summary>
    public static void UpdateReady()
    {
        if (!Allowed || UpdateService.PendingVersion is null) return;
        ActivityLog.Write("Updates", $"Update {UpdateService.PendingVersion} will install on its own once nothing is running and the window isn't in use");
        if (_timer is null)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = QuietInstall.CheckEvery };
            _timer.Tick += (_, _) => Look();
        }
        _timer.Start();
    }

    /// <summary>The switch was turned on or off in Settings.</summary>
    public static void SettingChanged()
    {
        if (Allowed) UpdateReady();
        else _timer?.Stop();
    }

    private static void Look()
    {
        if (!Allowed || UpdateService.PendingVersion is null) { _timer?.Stop(); return; }
        var window = WindowNow();
        // Game Mode: an update never closes and reinstalls Kodiak Cleaner while a game plays.
        bool busy = BackgroundTasks.Any || BackgroundTasks.Pending().Count > 0 || GameModeWatch.Playing is not null;
        if (!QuietInstall.InstallNow(true, busy, window, IdleTime())) return;
        _timer?.Stop();
        ActivityLog.Write("Updates", $"Installing update {UpdateService.PendingVersion} on its own (running as administrator, {window.ToString().ToLowerInvariant()})");
        MainWindow.SkipExitQuestion(); // nothing is running (checked above), so no question to ask
        UpdateService.InstallPendingNow(QuietInstall.ReopenSwitch(window));
    }

    /// <summary>
    /// At start: when the last copy installed this version on its own, a tray notice says so (the window may not be shown at all).
    /// The mark is cleared either way, so a failed install never claims an update later.
    /// </summary>
    public static void NoticeAfterStart(TrayIcon tray)
    {
        var s = Settings.Current;
        PerkNoticeAfterStart(tray);
        if (s.QuietUpdateTo is not { } to) return;
        s.QuietUpdateTo = null;
        try { s.Save(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (to != AppInfo.Version.ToString(3)) return; // the install didn't happen (declined or failed): say nothing
        tray.Notify(AppInfo.Name, QuietInstall.UpdatedNotice(AppInfo.Name, AppInfo.VersionName), null, NoticeTopic.Updates, NoticeKind.Good);
    }

    /// <summary>
    /// Once, for a free copy whose saved settings had updates installing themselves: they are a Supporter perk now (Ted, 2026-12-25),
    /// so the person knows to download new versions from the website. The saved switches stay as they were for when a code is entered.
    /// </summary>
    private static void PerkNoticeAfterStart(TrayIcon tray)
    {
        var s = Settings.Current;
        bool show = UpdatePerk.ShowChangeNotice(Integration.Kind, Supporter.IsSupporter, s.PerkNoticeShown,
            s.AutoUpdate && s.AutoInstall, s.ScheduledUpdateCheck && s.ScheduledUpdateInstall, s.AutoUpdate && s.AutoInstall && s.InstallWhenAdmin);
        if (!show) return;
        s.PerkNoticeShown = true;
        try { s.Save(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        ActivityLog.Write("Updates", "Told the person that updates installing themselves are now a Supporter perk");
        tray.Notify(AppInfo.Name, UpdatePerk.ChangeNotice(AppInfo.Name), null, NoticeTopic.Updates, NoticeKind.Info);
        (Application.Current?.MainWindow as MainWindow)?.ShowNotice(UpdatePerk.ChangeNotice(AppInfo.Name), NoticeKind.Info);
    }

    private static OpenMode WindowNow()
    {
        var w = Application.Current?.MainWindow;
        if (w is null || !w.IsVisible) return OpenMode.Tray;
        return w.WindowState == WindowState.Minimized ? OpenMode.Minimized : OpenMode.Window;
    }

    private static TimeSpan IdleTime()
    {
        var info = new LASTINPUTINFO { cbSize = Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return TimeSpan.Zero; // unknown: treat as in use
        return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - (uint)info.dwTime));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public int cbSize; public int dwTime; }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
}
