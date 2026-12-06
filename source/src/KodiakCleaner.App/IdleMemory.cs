using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Gives memory back to Windows while Kodiak Cleaner sits hidden in the system tray (clarity review, 2026-12-06). Kodiak Cleaner
/// often stays in the tray all day; once the window has been hidden for <see cref="Delay"/>, .NET's unused memory is compacted
/// and the pages Windows keeps in memory for the program are handed back, so it uses a fraction of its open-window memory
/// while nobody is looking at it. Nothing is closed or forgotten: pages and lists stay as they were, and Windows reads back
/// what is needed when the window opens again. Each trim writes one activity-log line with the before and after numbers.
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
        Trim("hidden in the system tray");
    }

    /// <summary>Compacts .NET's memory and hands unused pages back to Windows; returns the working set before and after, in bytes.</summary>
    public static (long Before, long After) Trim(string why)
    {
        long before = WorkingSet();
        try
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            using var me = Process.GetCurrentProcess();
            EmptyWorkingSet(me.Handle);
        }
        catch (Exception ex)
        {
            ActivityLog.Write("Memory", $"Couldn't hand memory back to Windows: {ex.Message}");
            return (before, before);
        }
        long after = WorkingSet();
        ActivityLog.Write("Memory", $"Handed memory back to Windows while {why}: {Mb(before)} -> {Mb(after)} " +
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

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyWorkingSet(IntPtr process);
}
