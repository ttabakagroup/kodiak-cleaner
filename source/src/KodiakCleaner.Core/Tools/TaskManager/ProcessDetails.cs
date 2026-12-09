using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace KodiakCleaner.Core.Tools.TaskManager;

/// <summary>A Windows service running inside a process (svchost.exe holds many).</summary>
public sealed record ServiceInProcess(string Name, string DisplayName);

/// <summary>What the details pane shows for the selected process. Read only when a process is picked, never on the timer.</summary>
public sealed record ProcessDetailsInfo(
    string? Path, string? CommandLine, string? User, bool? Elevated, DateTime? Started,
    string? Description, string? Company, string? Version, ProcessPriority? Priority, bool? Critical,
    IReadOnlyList<ServiceInProcess> Services);

/// <summary>Reads one process's details: path, command line, account, start time, file details and services. Anything Windows
/// won't share without administrator rights comes back null and the pane says so.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class ProcessDetails
{
    public static ProcessDetailsInfo Read(int pid, string? knownPath, IReadOnlyDictionary<int, List<ServiceInProcess>>? services = null)
    {
        string? path = knownPath, commandLine = null, user = null;
        bool? elevated = null;
        DateTime? started = null;
        using (var h = Native.Open(pid, Native.PROCESS_QUERY_LIMITED_INFORMATION))
        {
            if (h is not null)
            {
                path ??= Native.ImagePath(h);
                commandLine = CommandLine(h);
                if (Native.CreationTime(h) is { } c and > 0) started = DateTime.FromFileTimeUtc(c).ToLocalTime();
                (user, elevated) = Account(h);
            }
        }
        string? description = null, company = null, version = null;
        if (path is { Length: > 0 } && File.Exists(path))
        {
            try
            {
                var v = FileVersionInfo.GetVersionInfo(path);
                description = Blank(v.FileDescription);
                company = Blank(v.CompanyName);
                version = Blank(v.ProductVersion?.Split('+')[0]) ?? Blank(v.FileVersion); // "1.2.3+commit" shows as 1.2.3
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        services ??= ServicesByProcess();
        return new ProcessDetailsInfo(path, commandLine, user, elevated, started, description, company, version,
            ProcessControl.GetPriority(pid), ProcessControl.IsCritical(pid),
            services.TryGetValue(pid, out var list) ? list : Array.Empty<ServiceInProcess>());
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>The full command line, from Windows' ProcessCommandLineInformation (a UNICODE_STRING followed by its text).</summary>
    internal static string? CommandLine(SafeProcessHandle h)
    {
        int size = 4096;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                int status = Native.NtQueryInformationProcess(h, 60, buffer, size, out var needed);
                if (status == unchecked((int)0xC0000004) || status == unchecked((int)0x80000005)) // too small
                {
                    size = Math.Max(needed, size * 2);
                    continue;
                }
                if (status < 0) return null;
                var length = (ushort)Marshal.ReadInt16(buffer);
                var text = Marshal.ReadIntPtr(buffer, IntPtr.Size);
                return length == 0 || text == IntPtr.Zero ? "" : Marshal.PtrToStringUni(text, length / 2);
            }
            catch (EntryPointNotFoundException) { return null; }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        return null;
    }

    private const uint TOKEN_QUERY = 0x0008;
    private const int TokenUser = 1, TokenElevation = 20;

    private static (string? User, bool? Elevated) Account(SafeProcessHandle h)
    {
        if (!Native.OpenProcessToken(h, TOKEN_QUERY, out var token)) return (null, null);
        using (token)
        {
            string? user = null;
            bool? elevated = null;
            var buffer = Marshal.AllocHGlobal(256);
            try
            {
                if (Native.GetTokenInformation(token, TokenUser, buffer, 256, out _))
                {
                    var sid = new SecurityIdentifier(Marshal.ReadIntPtr(buffer));
                    try { user = sid.Translate(typeof(NTAccount)).Value; }
                    catch (IdentityNotMappedException) { user = sid.Value; }
                }
                if (Native.GetTokenInformation(token, TokenElevation, buffer, 4, out _))
                    elevated = Marshal.ReadInt32(buffer) != 0;
            }
            catch (Exception e) when (e is SystemException) { }
            finally { Marshal.FreeHGlobal(buffer); }
            return (user, elevated);
        }
    }

    // --- Services -------------------------------------------------------------------------------------------------------

    /// <summary>Every running Windows service, grouped by the process it runs in. One quick call to the Service Control Manager.</summary>
    public static Dictionary<int, List<ServiceInProcess>> ServicesByProcess()
    {
        var result = new Dictionary<int, List<ServiceInProcess>>();
        var scm = OpenSCManagerW(null, null, SC_MANAGER_ENUMERATE_SERVICE);
        if (scm == IntPtr.Zero) return result;
        try
        {
            uint resume = 0;
            EnumServicesStatusExW(scm, 0, SERVICE_WIN32, SERVICE_ACTIVE, IntPtr.Zero, 0, out var needed, out _, ref resume, null);
            if (needed == 0) return result;
            var buffer = Marshal.AllocHGlobal((int)needed);
            try
            {
                resume = 0;
                if (!EnumServicesStatusExW(scm, 0, SERVICE_WIN32, SERVICE_ACTIVE, buffer, needed, out _, out var count, ref resume, null))
                    return result;
                // ENUM_SERVICE_STATUS_PROCESS: two string pointers, then SERVICE_STATUS_PROCESS (nine DWORDs; the process id is the 8th).
                int stride = IntPtr.Size * 2 + 9 * 4;
                stride = (stride + IntPtr.Size - 1) / IntPtr.Size * IntPtr.Size;
                for (int i = 0; i < count; i++)
                {
                    var entry = buffer + i * stride;
                    var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(entry)) ?? "";
                    var display = Marshal.PtrToStringUni(Marshal.ReadIntPtr(entry, IntPtr.Size)) ?? name;
                    var pid = Marshal.ReadInt32(entry, IntPtr.Size * 2 + 7 * 4);
                    if (pid == 0) continue;
                    if (!result.TryGetValue(pid, out var list)) result[pid] = list = new();
                    list.Add(new ServiceInProcess(name, display));
                }
                foreach (var list in result.Values) list.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        catch (EntryPointNotFoundException) { }
        finally { CloseServiceHandle(scm); }
        return result;
    }

    private const uint SC_MANAGER_ENUMERATE_SERVICE = 0x0004, SERVICE_WIN32 = 0x30, SERVICE_ACTIVE = 0x1;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenSCManagerW(string? machine, string? database, uint access);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool EnumServicesStatusExW(IntPtr scm, int infoLevel, uint type, uint state, IntPtr buffer, uint size,
        out uint needed, out uint count, ref uint resume, string? group);

    [DllImport("advapi32.dll")]
    private static extern bool CloseServiceHandle(IntPtr h);
}
