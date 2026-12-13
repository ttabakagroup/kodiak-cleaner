using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Opening Kodiak Cleaner while it already runs in the system tray (Start menu, desktop shortcut, jump list) took several seconds on
/// Ted's PC (2026-12-13): the new copy loaded its settings and WPF, and with Skip UAC on it first started a third copy through Task
/// Scheduler, only for that one to find the open copy and hand over. Now a plain start (<see cref="StartHandOff"/>) checks for an
/// open copy first thing in <see cref="Program.Main"/>, before settings, WPF or any elevation, and hands over straight away.
/// </summary>
public static class EarlyHandOff
{
    /// <summary>True when an open copy took this start over (or was left as it is), so this process can end.</summary>
    public static bool TryHandOff(string[] args)
    {
        if (!StartHandOff.IsPlainStart(args) || !SingleInstance.IsRunning) return false;
        var (send, leave) = StartHandOff.Decide(args);
        if (leave) return true; // a sign-in start or a lone --tray/--minimized: leave the open copy where it is
        // Not reached (the copy may be closing): start as usual instead.
        return SingleInstance.SendToFirst(StartHandOff.WithLaunched(send, LaunchTick()));
    }

    /// <summary>The system tick count when this process began (Environment.TickCount is the same clock in every process).</summary>
    private static int LaunchTick()
    {
        try
        {
            var ran = DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime;
            return unchecked(Environment.TickCount - (int)Math.Clamp(ran.TotalMilliseconds, 0, 60_000));
        }
        catch (Exception) { return Environment.TickCount; }
    }
}
