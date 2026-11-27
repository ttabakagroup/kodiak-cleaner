using System.ComponentModel;
using System.Runtime.InteropServices;

namespace KodiakCleaner.Core.Tools.TaskManager;

/// <summary>How much processor time Windows gives a process. Realtime is left out on purpose: it can stop the mouse and keyboard.</summary>
public enum ProcessPriority
{
    Low = 0x40,          // IDLE_PRIORITY_CLASS
    BelowNormal = 0x4000,
    Normal = 0x20,
    AboveNormal = 0x8000,
    High = 0x80,
    Realtime = 0x100,    // only ever read, never set
}

/// <summary>What happened when an action was tried on one process.</summary>
public sealed record ControlResult(int Pid, string Name, bool Done, string? Problem)
{
    public static ControlResult Ok(int pid, string name) => new(pid, name, true, null);
    public static ControlResult Failed(int pid, string name, string problem) => new(pid, name, false, problem);
}

/// <summary>
/// Ends, suspends and resumes processes and changes their priority and processor cores (Task Manager, Ted 2026-11-27). Every
/// action opens the process by number and first checks its start time, so a number Windows has since given to a different
/// process is never touched. Windows' own critical processes (ending one restarts the PC) and Kodiak Cleaner itself are refused.
/// </summary>
public static class ProcessControl
{
    /// <summary>Windows processes that must keep running: ending or pausing one crashes or freezes Windows. Checked by name
    /// as well as by Windows' own critical flag, since a standard user can't open them to ask.</summary>
    public static readonly IReadOnlySet<string> WindowsCritical = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "csrss.exe", "lsass.exe", "Memory Compression", "Registry", "Secure System", "services.exe", "smss.exe", "System",
        "System Idle Process", "wininit.exe", "winlogon.exe",
    };

    /// <summary>Pausing these leaves the screen or sign-in frozen until a restart, so Suspend refuses them too.</summary>
    public static readonly IReadOnlySet<string> NeverSuspend = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "dwm.exe", "fontdrvhost.exe", "LogonUI.exe", "sihost.exe",
    };

    /// <summary>Why <paramref name="name"/> can't be ended (or suspended), or null when it can.</summary>
    public static string? Refusal(int pid, string name, bool suspend = false, bool? critical = null)
    {
        if (pid == Environment.ProcessId) return "This is Kodiak Cleaner itself. Close it with the X instead.";
        if (pid is 0 or 4 || WindowsCritical.Contains(name) || critical == true)
            return $"{name} is part of Windows. Ending or pausing it would crash or restart the PC, so Kodiak Cleaner leaves it alone.";
        if (suspend && NeverSuspend.Contains(name))
            return $"{name} draws the screen or runs sign-in. Pausing it would freeze the display until a restart, so Kodiak Cleaner leaves it running.";
        return null;
    }

    public static ControlResult End(int pid, long created, string name)
    {
        if (Refusal(pid, name, critical: IsCritical(pid)) is { } why) return ControlResult.Failed(pid, name, why);
        return With(pid, created, name, Native.PROCESS_TERMINATE, h => Native.TerminateProcess(h, 1));
    }

    public static ControlResult Suspend(int pid, long created, string name)
    {
        if (Refusal(pid, name, suspend: true, critical: IsCritical(pid)) is { } why) return ControlResult.Failed(pid, name, why);
        return With(pid, created, name, Native.PROCESS_SUSPEND_RESUME, h => Native.NtSuspendProcess(h) >= 0);
    }

    public static ControlResult Resume(int pid, long created, string name) =>
        With(pid, created, name, Native.PROCESS_SUSPEND_RESUME, h => Native.NtResumeProcess(h) >= 0);

    public static ControlResult SetPriority(int pid, long created, string name, ProcessPriority priority)
    {
        if (priority == ProcessPriority.Realtime)
            return ControlResult.Failed(pid, name, "Realtime can stop the mouse and keyboard from answering, so Kodiak Cleaner doesn't offer it.");
        return With(pid, created, name, Native.PROCESS_SET_INFORMATION, h => Native.SetPriorityClass(h, (uint)priority));
    }

    public static ProcessPriority? GetPriority(int pid)
    {
        using var h = Native.Open(pid, Native.PROCESS_QUERY_LIMITED_INFORMATION);
        if (h is null) return null;
        var p = Native.GetPriorityClass(h);
        return p == 0 ? null : (ProcessPriority)p;
    }

    /// <summary>The cores the process may use and the cores the PC has (bit 0 = core 1), or null when it can't be read.
    /// PCs with more than 64 logical processors show the first group only, as Windows' own dialog does.</summary>
    public static (ulong Process, ulong System)? GetAffinity(int pid)
    {
        using var h = Native.Open(pid, Native.PROCESS_QUERY_LIMITED_INFORMATION);
        if (h is null) return null;
        return Native.GetProcessAffinityMask(h, out var p, out var s) ? ((ulong)p, (ulong)s) : null;
    }

    public static ControlResult SetAffinity(int pid, long created, string name, ulong mask)
    {
        if (mask == 0) return ControlResult.Failed(pid, name, "Pick at least one processor core.");
        return With(pid, created, name, Native.PROCESS_SET_INFORMATION | Native.PROCESS_QUERY_LIMITED_INFORMATION, h =>
        {
            if (!Native.GetProcessAffinityMask(h, out _, out var system)) return false;
            var allowed = mask & (ulong)system;
            if (allowed == 0) return false;
            return Native.SetProcessAffinityMask(h, (UIntPtr)allowed);
        });
    }

    /// <summary>Windows' own "critical process" flag: ending one makes Windows stop with a blue screen. Null when it can't be read.</summary>
    public static bool? IsCritical(int pid)
    {
        using var h = Native.Open(pid, Native.PROCESS_QUERY_LIMITED_INFORMATION);
        if (h is null) return null;
        try { return Native.IsProcessCritical(h, out var c) ? c : null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    /// <summary>Opens the process, checks it is still the one that started at <paramref name="created"/> (FILETIME ticks; 0 = don't
    /// check), then runs <paramref name="act"/>. Access denied becomes a plain sentence about administrator rights.</summary>
    private static ControlResult With(int pid, long created, string name, uint access, Func<SafeProcessHandle, bool> act)
    {
        using var h = Native.Open(pid, access | Native.PROCESS_QUERY_LIMITED_INFORMATION) ?? Native.Open(pid, access);
        if (h is null) return ControlResult.Failed(pid, name, Problem(Marshal.GetLastWin32Error(), name));
        if (created != 0 && Native.CreationTime(h) is { } actual && actual != created)
            return ControlResult.Failed(pid, name, $"{name} has already closed.");
        if (act(h)) return ControlResult.Ok(pid, name);
        return ControlResult.Failed(pid, name, Problem(Marshal.GetLastWin32Error(), name));
    }

    internal static string Problem(int error, string name) => error switch
    {
        5 => $"Windows didn't allow changing {name}. It belongs to another account or to Windows; restarting Kodiak Cleaner as administrator may help.",
        87 => $"{name} has already closed.",
        _ => $"{name}: {new Win32Exception(error).Message}",
    };
}
