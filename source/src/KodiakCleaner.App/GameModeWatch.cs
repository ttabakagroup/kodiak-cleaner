using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Game Mode (Ted, 2026-12-20, from Kodiak Snap; rules in Core <see cref="GameMode"/>). <see cref="Playing"/> looks at the window in
/// front each time it's asked (a few quick Windows calls, no timer while nothing waits). <see cref="Hold"/> keeps a pop-up or
/// notification back while a game plays and shows it once the game ends; <see cref="WaitWhilePlaying"/> holds a scheduled run
/// started by Windows (a cleaning, the update check, the move kit) for up to <see cref="GameMode.LongestWait"/>.
/// </summary>
public static class GameModeWatch
{
    private static readonly List<(string Key, Action Show)> Held = new();
    private static DispatcherTimer? _timer;

    /// <summary>The game Kodiak Cleaner is stepping aside for right now, or null.</summary>
    public static string? Playing
    {
        get
        {
            var s = Settings.Current;
            if (!s.GameMode) return null;
            try { return GameMode.GameFor(Look(), true, s.GameModeFullScreen, s.GameModeStores, s.GameModeAlways, s.GameModeNever, Integration.ExePath); }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or ExternalException) { return null; }
        }
    }

    /// <summary>
    /// Shows <paramref name="show"/> now, or, while a game plays, once it ends (true when held). A second pop-up with the same
    /// <paramref name="key"/> replaces the one already waiting, so a game never ends in a pile of the same pop-up.
    /// </summary>
    public static bool Hold(string key, Action show)
    {
        if (Playing is not { } game) return false;
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return false;
        dispatcher.Invoke(() =>
        {
            var had = Held.RemoveAll(h => h.Key == key) > 0;
            Held.Add((key, show));
            if (!had) ActivityLog.Write("Game Mode", $"Waiting while {game} plays: {key}.");
            _timer ??= NewTimer();
            _timer.Start();
        });
        return true;
    }

    /// <summary>True when a held pop-up of this kind is waiting (it shows when the game ends).</summary>
    public static bool IsHolding(string key) => Held.Any(h => h.Key == key);

    private static DispatcherTimer NewTimer()
    {
        var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = GameMode.LookEvery };
        t.Tick += (_, _) =>
        {
            if (Playing is not null) return;
            t.Stop();
            var due = Held.ToList();
            Held.Clear();
            ActivityLog.Write("Game Mode", "The game ended. " + GameMode.HeldText(due.Count));
            foreach (var (key, show) in due)
            {
                try { show(); }
                catch (Exception e) { ActivityLog.Error("Game Mode: " + key, e); }
            }
        };
        return t;
    }

    /// <summary>
    /// For a run Windows started on a schedule: waits while a game plays. True to go ahead; false when the game was still going
    /// after <see cref="GameMode.LongestWait"/> (the run is skipped and logged; the next scheduled one comes as usual).
    /// </summary>
    public static bool WaitWhilePlaying(string what)
    {
        if (Playing is not { } game) return true;
        ActivityLog.Write("Game Mode", $"{what} is waiting while {game} plays.");
        var until = DateTime.UtcNow + GameMode.LongestWait;
        while (DateTime.UtcNow < until)
        {
            Thread.Sleep(GameMode.LookEvery);
            if (Playing is null) { ActivityLog.Write("Game Mode", $"{what} goes ahead: the game ended."); return true; }
        }
        ActivityLog.Write("Game Mode", $"{what} was skipped: a game was still playing after {GameMode.LongestWait.TotalHours:0} hours.");
        return false;
    }

    /// <summary>The same wait for a run inside the open copy, without blocking the window.</summary>
    public static async Task<bool> WaitWhilePlayingAsync(string what)
    {
        if (Playing is not { } game) return true;
        ActivityLog.Write("Game Mode", $"{what} is waiting while {game} plays.");
        var until = DateTime.UtcNow + GameMode.LongestWait;
        while (DateTime.UtcNow < until)
        {
            await Task.Delay(GameMode.LookEvery);
            if (Playing is null) { ActivityLog.Write("Game Mode", $"{what} goes ahead: the game ended."); return true; }
        }
        ActivityLog.Write("Game Mode", $"{what} was skipped: a game was still playing after {GameMode.LongestWait.TotalHours:0} hours.");
        return false;
    }

    // ---- What's in front ----

    private static GameModeLook Look()
    {
        var says = SHQueryUserNotificationState(out var state) == 0 && state is QunsBusy or QunsD3dFullScreen or QunsPresentation;
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return new GameModeLook(null, false, false, says);
        var cls = new StringBuilder(64);
        GetClassName(hwnd, cls, cls.Capacity);
        var desktop = cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow";
        return new GameModeLook(ExeOf(hwnd), Covers(hwnd), desktop, says);
    }

    private static string? ExeOf(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == Environment.ProcessId) return null;
        var process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero) return null;
        try
        {
            var size = 1024;
            var path = new StringBuilder(size);
            return QueryFullProcessImageName(process, 0, path, ref size) ? path.ToString() : null;
        }
        finally { CloseHandle(process); }
    }

    private static bool Covers(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var r)) return false;
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return false;
        var m = info.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    private const int QunsBusy = 2, QunsD3dFullScreen = 3, QunsPresentation = 4;
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
