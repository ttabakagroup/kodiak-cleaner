using System.Runtime.InteropServices;

namespace KodiakCleaner.Core.Tools.TaskManager;

/// <summary>A program that has a file open.</summary>
public sealed record FileLocker(int Pid, long Started, string Name, string? ServiceName, string Kind, bool CanRestart);

/// <summary>
/// "Which process is locking this file?" (Task Manager, Ted 2026-11-27), through Windows' Restart Manager, the same service
/// installers use to find programs holding their files. No administrator rights needed for your own programs. A folder is
/// checked file by file (up to <see cref="MaxFiles"/>). Ask to Close asks the programs to close the way Windows Update does
/// (they can save first); ending the process is the forceful way. Single handles are never closed from outside: the program
/// would keep writing to a file it no longer has, which can corrupt it.
/// </summary>
public static class FileLocks
{
    public const int MaxFiles = 2000;

    /// <summary>The files to check for a dropped file or folder: the file itself, or a folder's files (subfolders too, up to
    /// <see cref="MaxFiles"/>). Returns whether the folder had more.</summary>
    public static (List<string> Files, bool Capped) FilesToCheck(IEnumerable<string> paths)
    {
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (File.Exists(p)) files.Add(p);
            else if (Directory.Exists(p))
            {
                var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
                foreach (var f in Directory.EnumerateFiles(p, "*", options))
                {
                    if (files.Count >= MaxFiles) return (files, true);
                    files.Add(f);
                }
            }
            if (files.Count >= MaxFiles) return (files, true);
        }
        return (files, false);
    }

    /// <summary>The programs holding any of <paramref name="files"/> open, A to Z.</summary>
    public static List<FileLocker> Find(IReadOnlyList<string> files)
    {
        var result = new List<FileLocker>();
        if (files.Count == 0) return result;
        var key = new char[CCH_RM_SESSION_KEY + 1];
        if (RmStartSession(out var session, 0, key) != 0) return result;
        try
        {
            if (RmRegisterResources(session, (uint)files.Count, files.ToArray(), 0, null, 0, null) != 0) return result;
            uint needed = 0, count = 0;
            uint r = RmGetList(session, out needed, ref count, null, out _);
            if (r == ERROR_MORE_DATA)
            {
                var infos = new RM_PROCESS_INFO[needed];
                count = needed;
                r = RmGetList(session, out needed, ref count, infos, out _);
                if (r != 0) return result;
                for (int i = 0; i < count; i++)
                {
                    var info = infos[i];
                    long started = ((long)info.Process.ProcessStartTime.dwHighDateTime << 32) | info.Process.ProcessStartTime.dwLowDateTime;
                    result.Add(new FileLocker(info.Process.dwProcessId, started, info.strAppName,
                        string.IsNullOrEmpty(info.strServiceShortName) ? null : info.strServiceShortName, KindName(info.ApplicationType),
                        info.bRestartable));
                }
            }
        }
        finally { RmEndSession(session); }
        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    /// <summary>Asks the programs holding <paramref name="files"/> to close, the polite way (they get the chance to save).
    /// Returns the programs still holding them afterwards.</summary>
    public static List<FileLocker> AskToClose(IReadOnlyList<string> files)
    {
        var key = new char[CCH_RM_SESSION_KEY + 1];
        if (RmStartSession(out var session, 0, key) != 0) return Find(files);
        try
        {
            if (RmRegisterResources(session, (uint)files.Count, files.ToArray(), 0, null, 0, null) == 0)
                RmShutdown(session, 0, IntPtr.Zero);
        }
        finally { RmEndSession(session); }
        return Find(files);
    }

    internal static string KindName(int type) => type switch
    {
        1 => "Program",          // RmMainWindow
        2 => "Background Program", // RmOtherWindow
        3 => "Service",
        4 => "Windows Explorer",
        5 => "Console",
        1000 => "Windows",       // RmCritical
        _ => "Program",
    };

    private const int CCH_RM_SESSION_KEY = 32, CCH_RM_MAX_APP_NAME = 255, CCH_RM_MAX_SVC_NAME = 63;
    private const uint ERROR_MORE_DATA = 234;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME_RM
    {
        public uint dwLowDateTime, dwHighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RM_UNIQUE_PROCESS
    {
        public int dwProcessId;
        public FILETIME_RM ProcessStartTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RM_PROCESS_INFO
    {
        public RM_UNIQUE_PROCESS Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_APP_NAME + 1)] public string strAppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_SVC_NAME + 1)] public string strServiceShortName;
        public int ApplicationType;
        public uint AppStatus, TSSessionId;
        [MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern uint RmStartSession(out uint session, uint flags, char[] key);

    [DllImport("rstrtmgr.dll")]
    private static extern uint RmEndSession(uint session);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern uint RmRegisterResources(uint session, uint nFiles, string[] files, uint nApps,
        RM_UNIQUE_PROCESS[]? apps, uint nServices, string[]? services);

    [DllImport("rstrtmgr.dll")]
    private static extern uint RmGetList(uint session, out uint needed, ref uint count, [In, Out] RM_PROCESS_INFO[]? infos, out uint reasons);

    [DllImport("rstrtmgr.dll")]
    private static extern uint RmShutdown(uint session, uint flags, IntPtr callback);
}
