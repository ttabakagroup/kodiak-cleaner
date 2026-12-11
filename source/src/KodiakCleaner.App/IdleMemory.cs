using System.Diagnostics;
using System.Runtime;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Gives unused memory back to Windows while Kodiak Cleaner sits hidden in the system tray (clarity review, 2026-12-06). Once
/// the window has been hidden for <see cref="Delay"/>, .NET's memory is compacted and what it no longer needs is released.
/// Nothing is closed or forgotten. Each trim writes one activity-log line with the before and after numbers.
/// It no longer empties the whole working set (EmptyWorkingSet, 0.9.56-0.9.66): that pushed every page of the program, its code
/// and WPF's drawing included, out of memory, so after a while in the tray the tray menu took about 10 s to open and the window
/// a minute to come back or froze while Windows read it all back from disk (Ted, 2026-12-11). Windows still takes pages back by
/// itself when another program needs the memory, least used first.
/// </summary>
public static class IdleMemory
{
    /// <summary>How long the window stays hidden before memory is handed back.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(30);

    private static DispatcherTimer? _timer;

    /// <summary>The window was hidden to the tray: trim once it has stayed hidden for <see cref="Delay"/>.</summary>
    public static void WindowHidden()
    {
        _timer ??= new DispatcherTimer(DispatcherPriority.Background) { Interval = Delay };
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>The window is back on screen: no trim.</summary>
    public static void WindowShown() => _timer?.Stop();

    private static void OnTick(object? sender, EventArgs e)
    {
        _timer?.Stop();
        // Never while a tool is busy in the background (a wipe, a burn, a scan): it is using its memory.
        if (BackgroundTasks.Any) { _timer?.Start(); return; }
        // Only Open To's page stays ready (Ted, 2026-12-11); the rest is really freed, not pushed out.
        ReadyToolsService.LetGoWhileHidden();
        Trim("hidden in the system tray");
    }

    /// <summary>Compacts .NET's memory and releases what it no longer uses; returns the working set before and after, in bytes.
    /// Never empties the working set: the pages in use stay in memory, so the tray menu and the window come back at once.</summary>
    public static (long Before, long After) Trim(string why)
    {
        long before = WorkingSet();
        try
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }
        catch (Exception ex)
        {
            ActivityLog.Write("Memory", $"Couldn't hand memory back to Windows: {ex.Message}");
            return (before, before);
        }
        long after = WorkingSet();
        ActivityLog.Write("Memory", $"Gave unused memory back to Windows while {why}: {Mb(before)} -> {Mb(after)} " +
                                    $"(.NET uses {Mb(GC.GetTotalMemory(false))})");
        return (before, after);
    }

    /// <summary>Writes the memory in use to the activity log (once after start-up), so real numbers can be read from a PC's log.</summary>
    public static void LogNow(string when)
    {
        try { ActivityLog.Write("Memory", $"{when}: {Mb(WorkingSet())} in use (.NET uses {Mb(GC.GetTotalMemory(false))})"); }
        catch { /* only a note */ }
    }

    internal static string Mb(long bytes) => $"{bytes / 1048576.0:0} MB";

    private static long WorkingSet()
    {
        using var me = Process.GetCurrentProcess();
        me.Refresh();
        return me.WorkingSet64;
    }
}
