using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace KodiakCleaner.App;

/// <summary>
/// Keeps Open Kodiak Cleaner on the Recycle Bin menu while Kodiak Cleaner is open or in the tray (Ted, 2026-12-05). On Ted's PC the
/// entry was removed twice while Kodiak Cleaner ran, with no installer running and nothing in Kodiak Cleaner turning it off. Windows
/// tells this thread the moment anything changes the Recycle Bin's menu keys (RegNotifyChangeKeyValue); when the setting is on and the
/// entry is gone, it is put back, and the activity log says when, with every program started in the minutes before, so whatever
/// removed it can be found. Kodiak Cleaner's own removals (the switch, Remove Windows Changes, uninstall) are never undone.
/// </summary>
public static class RecycleBinMenuWatch
{
    private const int NotifyChangeName = 0x1, NotifyChangeLastSet = 0x4;
    private static readonly TimeSpan RecentStarts = TimeSpan.FromMinutes(5);
    private static Thread? _thread;

    [DllImport("advapi32.dll")]
    private static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool watchSubtree, int filter, SafeWaitHandle evt, bool asynchronous);

    /// <summary>Starts watching once (SyncAll calls it after the entry was put in step with the setting).</summary>
    public static void Start()
    {
        if (_thread is not null) return;
        _thread = new Thread(Watch) { IsBackground = true, Name = "Recycle Bin menu watch", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    private static void Watch()
    {
        for (int failures = 0; failures < 20;)
        {
            try
            {
                // Created when missing, so a removed parent key doesn't end the watch.
                using var key = Registry.CurrentUser.CreateSubKey(Integration.RecycleBinShellParent, writable: false);
                using var changed = new AutoResetEvent(false);
                while (true)
                {
                    if (RegNotifyChangeKeyValue(key.Handle, true, NotifyChangeName | NotifyChangeLastSet, changed.SafeWaitHandle, true) != 0)
                        throw new InvalidOperationException("Windows wouldn't watch the Recycle Bin menu.");
                    CheckAndRepair();
                    changed.WaitOne();
                    Thread.Sleep(500); // let whatever is changing it finish
                    if (!Integration.RecycleBinMenuExists() && !KeyStillThere()) break; // the parent went too: reopen it
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException
                                          or InvalidOperationException or ObjectDisposedException)
            {
                failures++;
                Thread.Sleep(TimeSpan.FromSeconds(5));
            }
        }
    }

    private static bool KeyStillThere()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Integration.RecycleBinShellParent);
        return key is not null;
    }

    private static void CheckAndRepair()
    {
        var s = Settings.Current;
        if (Settings.LoadProblem is not null || !s.RecycleBinMenu || Integration.RecentlyRemovedOnPurpose || Integration.RecycleBinMenuExists()) return;
        ActivityLog.Write("Windows", "The Recycle Bin menu entry was removed by another program while Kodiak Cleaner was running; putting it back. " +
                                     "Programs started in the last 5 minutes: " + RecentPrograms());
        try
        {
            Integration.SetRecycleBinMenu(true, "put back after another program removed it");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            ActivityLog.Write("Windows", "The Recycle Bin menu entry couldn't be put back: " + e.Message);
        }
    }

    /// <summary>"name (PID 1234, 11:51:28, C:\path\app.exe)" for every process started in the last few minutes, newest first.</summary>
    private static string RecentPrograms()
    {
        var since = DateTime.Now - RecentStarts;
        var found = new List<(DateTime Start, string Text)>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                var start = p.StartTime;
                if (start < since) continue;
                string path;
                try { path = p.MainModule?.FileName ?? ""; } catch (Exception) { path = ""; }
                found.Add((start, $"{p.ProcessName} (PID {p.Id}, {start:HH:mm:ss}{(path.Length > 0 ? ", " + path : "")})"));
            }
            catch (Exception) { } // access denied or already gone
            finally { p.Dispose(); }
        }
        return found.Count == 0 ? "none found" : string.Join("; ", found.OrderByDescending(f => f.Start).Select(f => f.Text));
    }
}
