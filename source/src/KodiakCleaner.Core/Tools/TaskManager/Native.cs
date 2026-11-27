using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KodiakCleaner.Core.Tools.TaskManager;

/// <summary>A process handle that closes itself.</summary>
public sealed class SafeProcessHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafeProcessHandle() : base(true) { }
    protected override bool ReleaseHandle() => Native.CloseHandle(handle);
}

/// <summary>The Windows calls the Task Manager uses (kernel32, ntdll, advapi32). Sampling stays in Resource Watch.</summary>
internal static class Native
{
    public const uint PROCESS_TERMINATE = 0x0001, PROCESS_VM_READ = 0x0010, PROCESS_SET_INFORMATION = 0x0200,
        PROCESS_SUSPEND_RESUME = 0x0800, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, SYNCHRONIZE = 0x00100000;

    /// <summary>Opens a process, or null (GetLastWin32Error says why).</summary>
    public static SafeProcessHandle? Open(int pid, uint access)
    {
        var h = OpenProcess(access, false, (uint)pid);
        if (!h.IsInvalid) return h;
        h.Dispose();
        return null;
    }

    /// <summary>The process's start time as FILETIME ticks (the same value Resource Watch keys processes by).</summary>
    public static long? CreationTime(SafeProcessHandle h) =>
        GetProcessTimes(h, out var created, out _, out _, out _) ? created : null;

    public static string? ImagePath(SafeProcessHandle h)
    {
        var sb = new StringBuilder(1024);
        int size = sb.Capacity;
        return QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr h);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool TerminateProcess(SafeProcessHandle h, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern uint WaitForSingleObject(SafeProcessHandle h, uint ms);

    [DllImport("ntdll.dll")]
    public static extern int NtSuspendProcess(SafeProcessHandle h);

    [DllImport("ntdll.dll")]
    public static extern int NtResumeProcess(SafeProcessHandle h);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetPriorityClass(SafeProcessHandle h, uint priority);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern uint GetPriorityClass(SafeProcessHandle h);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetProcessAffinityMask(SafeProcessHandle h, out UIntPtr process, out UIntPtr system);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetProcessAffinityMask(SafeProcessHandle h, UIntPtr mask);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool IsProcessCritical(SafeProcessHandle h, out bool critical);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetProcessTimes(SafeProcessHandle h, out long created, out long exited, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle h, uint flags, StringBuilder name, ref int size);

    /// <summary>ProcessCommandLineInformation (60, Windows 8.1 and later): needs only limited query rights.</summary>
    [DllImport("ntdll.dll")]
    public static extern int NtQueryInformationProcess(SafeProcessHandle h, int infoClass, IntPtr info, int length, out int returned);

    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern bool OpenProcessToken(SafeProcessHandle h, uint access, out SafeAccessTokenHandleLite token);

    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern bool GetTokenInformation(SafeAccessTokenHandleLite token, int infoClass, IntPtr info, int length, out int returned);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);
}

/// <summary>A token handle that closes itself.</summary>
public sealed class SafeAccessTokenHandleLite : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafeAccessTokenHandleLite() : base(true) { }
    protected override bool ReleaseHandle() => Native.CloseHandle(handle);
}
