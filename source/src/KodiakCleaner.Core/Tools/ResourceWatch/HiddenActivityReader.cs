// Windows only: the app calls this on Windows. Reads only; nothing here changes the PC.
#pragma warning disable CA1416
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using SafeProcessHandle = KodiakCleaner.Core.Tools.TaskManager.SafeProcessHandle;
using KodiakCleaner.Core.Tools.TaskManager;

namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>
/// Reads what Hidden Activity needs from Windows (Ted, 2026-12-09): services with their process and when each appeared, a cross-check
/// of the process list against every process number, command lines and network ports for the miner check, and which programs
/// Windows recorded using screen capture, the microphone or the camera. No administrator rights needed (some parts see more with them);
/// nothing is sent anywhere.
/// </summary>
public static class HiddenActivityReader
{
    // ---- Services ----

    /// <summary>Every Win32 service with its program, process, account, and when its registry key and program file were made.</summary>
    public static List<ServiceSeen> Services()
    {
        var list = new List<ServiceSeen>();
        using var searcher = new ManagementObjectSearcher("SELECT Name, DisplayName, PathName, StartMode, DelayedAutoStart, State, ProcessId, StartName FROM Win32_Service");
        using var services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
        foreach (ManagementObject o in searcher.Get())
            using (o)
            {
                var name = o["Name"] as string ?? "";
                if (name.Length == 0) continue;
                bool delayed = false;
                try { delayed = o["DelayedAutoStart"] is true; } catch (ManagementException) { }
                var program = WindowsServices.ProgramOf(o["PathName"] as string);
                DateTime? keyTime = null, fileTime = null;
                try
                {
                    using var key = services?.OpenSubKey(name);
                    if (key is not null) keyTime = KeyWritten(key);
                }
                catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
                try { if (program.Length > 0 && File.Exists(program)) fileTime = File.GetCreationTimeUtc(program); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                int pid = 0;
                try { pid = Convert.ToInt32(o["ProcessId"] ?? 0); } catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException) { }
                list.Add(new ServiceSeen(name, o["DisplayName"] as string ?? name, program,
                    WindowsServices.StartText(WindowsServices.ParseStart(o["StartMode"] as string, delayed)), o["State"] as string ?? "", pid,
                    o["StartName"] as string ?? "", keyTime, fileTime));
            }
        return list;
    }

    /// <summary>"A service was installed in the system" (System log 7045) in the last <paramref name="days"/> days, by service name.</summary>
    public static Dictionary<string, DateTime> InstallEvents(int days) =>
        NewServices.ParseInstallEvents(IntegrityCheck.QueryEvents([
            "qe", "System", $"/q:*[System[(EventID=7045) and TimeCreated[timediff(@SystemTime) <= {(long)days * 86_400_000}]]]",
            "/f:xml", "/rd:true", "/c:2000",
        ]));

    private static DateTime? KeyWritten(RegistryKey key)
    {
        if (RegQueryInfoKeyW(key.Handle, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                IntPtr.Zero, IntPtr.Zero, out var ft) != 0) return null;
        return ft > 0 ? DateTime.FromFileTimeUtc(ft) : null;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegQueryInfoKeyW(SafeRegistryHandle key, StringBuilder? cls, IntPtr clsLen, IntPtr reserved, IntPtr subKeys,
        IntPtr maxSubKeyLen, IntPtr maxClassLen, IntPtr values, IntPtr maxValueNameLen, IntPtr maxValueLen, IntPtr securityDescriptor, out long lastWrite);

    // ---- Hidden processes ----

    /// <summary>
    /// Tries every process number Windows could hand out and keeps the ones that belong to a running process yet are missing from the
    /// process list, both before and after the sweep (so a process that just started or ended isn't counted), and again on a second
    /// try. Malware that hides itself from the list usually can't hide from being opened by number. Takes well under a second.
    /// </summary>
    public static List<HiddenProcess> FindHidden(ProcessSampler sampler)
    {
        var before = Listed(sampler);
        int top = Math.Max(65_536, (before.Count == 0 ? 0 : before.Max()) + 8192);
        var candidates = new List<(int Pid, bool Denied)>();
        for (int pid = 8; pid <= top; pid += 4)
        {
            if (before.Contains(pid)) continue;
            if (Probe(pid) is { } denied) candidates.Add((pid, denied));
        }
        if (candidates.Count == 0) return new();
        Thread.Sleep(200);
        var after = Listed(sampler);
        var found = new List<HiddenProcess>();
        foreach (var (pid, denied) in candidates)
        {
            if (after.Contains(pid)) continue;
            if (Probe(pid) is not { } stillDenied) continue; // gone: it was ending
            string path = "";
            using (var h = OpenRaw(pid, ProcessQueryLimitedInformation))
                if (h is not null) path = ImagePath(h) ?? "";
            found.Add(new HiddenProcess(pid, path, denied && stillDenied));
        }
        return found;
    }

    private static HashSet<int> Listed(ProcessSampler sampler)
    {
        try { return sampler.Take(null, null).Processes.Select(p => p.Pid).Append(0).ToHashSet(); }
        catch (System.ComponentModel.Win32Exception) { return new(); }
    }

    /// <summary>null: no running process has this number. false: one does (opened, still running). true: one does but refused to open.</summary>
    private static bool? Probe(int pid)
    {
        using var h = OpenRaw(pid, ProcessQueryLimitedInformation);
        if (h is null)
        {
            int err = Marshal.GetLastWin32Error();
            return err == 5 ? true : null; // 5 = access denied: the number is in use; 87 = invalid: nothing there
        }
        // A process that has ended but whose handle someone still holds can be opened too: only a running one counts.
        return GetExitCodeProcess(h, out var code) && code == StillActive ? false : null;
    }

    private static SafeProcessHandle? OpenRaw(int pid, uint access)
    {
        var h = OpenProcess(access, false, pid);
        if (!h.IsInvalid) return h;
        int err = Marshal.GetLastWin32Error();
        h.Dispose();
        Marshal.SetLastPInvokeError(err);
        return null;
    }

    private static string? ImagePath(SafeProcessHandle h)
    {
        var sb = new StringBuilder(1024);
        int size = sb.Capacity;
        return QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint StillActive = 259;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(SafeProcessHandle h, out uint code);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle h, int flags, StringBuilder name, ref int size);

    // ---- Miner check ----

    /// <summary>A process's command line, or "" when Windows won't give it (protected processes).</summary>
    public static string CommandLine(int pid)
    {
        using var h = OpenRaw(pid, ProcessQueryLimitedInformation);
        return h is null ? "" : ProcessDetails.CommandLine(h) ?? "";
    }

    /// <summary>Remote ports each process is connected to (TCP, from Windows' own table; never looked up).</summary>
    public static Dictionary<int, HashSet<int>> RemotePorts()
    {
        var map = new Dictionary<int, HashSet<int>>();
        try
        {
            foreach (var c in ProcessNetwork.List())
                if (c.Protocol.StartsWith("TCP", StringComparison.OrdinalIgnoreCase) && c.RemotePort > 0 && c.RemoteAddress is not null)
                {
                    if (!map.TryGetValue(c.Pid, out var set)) map[c.Pid] = set = new();
                    set.Add(c.RemotePort);
                }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException) { }
        return map;
    }

    // ---- AI tools and watching ----

    private const string ConsentStore = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";

    /// <summary>Programs Windows recorded using screen capture, the microphone or the camera (this user's and the PC's records).</summary>
    public static List<CapabilityUse> CapabilityUses()
    {
        var list = new List<CapabilityUse>();
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            foreach (var cap in AiWatchers.Capabilities.Keys)
            {
                try
                {
                    using var key = hive.OpenSubKey(ConsentStore + "\\" + cap);
                    if (key is null) continue;
                    foreach (var sub in key.GetSubKeyNames())
                    {
                        if (sub.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase))
                        {
                            using var np = key.OpenSubKey(sub);
                            if (np is null) continue;
                            foreach (var prog in np.GetSubKeyNames())
                                using (var p = np.OpenSubKey(prog))
                                    if (p is not null) list.Add(Use(cap, prog, p));
                        }
                        else
                            using (var p = key.OpenSubKey(sub))
                                if (p is not null) list.Add(Use(cap, sub, p));
                    }
                }
                catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            }
        return list.Where(u => u.LastStartUtc is not null).ToList();
    }

    private static CapabilityUse Use(string cap, string program, RegistryKey key)
    {
        static DateTime? Time(object? v) => v is long l && l > 0 ? DateTime.FromFileTimeUtc(l) : null;
        return new CapabilityUse(cap, program, Time(key.GetValue("LastUsedTimeStart")), Time(key.GetValue("LastUsedTimeStop")));
    }

    /// <summary>True when Windows Recall has saved snapshots for this user (its snapshot folder exists and isn't empty).</summary>
    public static bool RecallSnapshots()
    {
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var folder = Path.Combine(local, "CoreAIPlatform.00", "UKP");
            return Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
