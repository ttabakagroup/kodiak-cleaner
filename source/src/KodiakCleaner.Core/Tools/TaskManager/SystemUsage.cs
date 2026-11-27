namespace KodiakCleaner.Core.Tools.TaskManager;

/// <summary>The whole PC's processor and memory use for the Task Manager's summary and the tray readout. GetSystemTimes and
/// GlobalMemoryStatusEx are two cheap calls; per-process numbers come from Resource Watch's sampler.</summary>
public sealed class SystemUsage
{
    private long _idle, _kernel, _user;
    private bool _primed;

    /// <summary>Processor use since the last call, 0 to 100; null the first time.</summary>
    public double? CpuPercent()
    {
        if (!Native.GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        var (di, dk, du) = (idle - _idle, kernel - _kernel, user - _user);
        (_idle, _kernel, _user) = (idle, kernel, user);
        if (!_primed) { _primed = true; return null; }
        return Busy(di, dk, du);
    }

    /// <summary>Kernel time includes idle time, so busy = (kernel + user - idle) / (kernel + user).</summary>
    public static double Busy(long idle, long kernel, long user)
    {
        long total = kernel + user;
        if (total <= 0) return 0;
        return Math.Clamp((total - idle) * 100.0 / total, 0, 100);
    }

    /// <summary>Memory in use and installed, in bytes, and the percentage Windows reports.</summary>
    public static (ulong Used, ulong Total, int Percent)? Memory()
    {
        var m = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        if (!Native.GlobalMemoryStatusEx(ref m)) return null;
        return (m.ullTotalPhys - m.ullAvailPhys, m.ullTotalPhys, (int)m.dwMemoryLoad);
    }
}
