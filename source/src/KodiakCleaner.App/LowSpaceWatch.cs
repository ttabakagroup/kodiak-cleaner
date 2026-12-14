using System.IO;
using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Low Space Alert (0.9.43): every 10 minutes while Kodiak Cleaner is open or in the tray, fixed drives are checked against
/// Settings > General > Pop-Ups and Alerts > Warn Me When a Drive Is Almost Full. A drive that's too full gets one notification (on the page, or from the
/// tray), and clicking it opens the Cleaner. Reading free space is all it does; nothing is cleaned without you.
/// </summary>
public static class LowSpaceWatch
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(10);
    private static readonly HashSet<string> Warned = new(StringComparer.OrdinalIgnoreCase);
    private static DispatcherTimer? _timer;

    public static void Start()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Every };
        _timer.Tick += (_, _) => _ = CheckAsync();
        _timer.Start();
        _ = CheckAsync();
    }

    private static List<DriveSpace> Read()
    {
        var list = new List<DriveSpace>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                list.Add(new DriveSpace(d.Name, d.AvailableFreeSpace, d.TotalSize));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // a drive that went away
        }
        return list;
    }

    private static async Task CheckAsync()
    {
        if (Settings.Current.LowSpaceAlertGb <= 0) return; // turned off
        List<DriveSpace> drives;
        try { drives = await Task.Run(Read); }
        catch (Exception e) { ActivityLog.Error("Low Space Alert", e); return; }
        foreach (var d in LowSpace.ToWarn(drives, Settings.Current.LowSpaceAlertGb, Warned))
        {
            ActivityLog.Write("Low Space Alert", $"{d.Name} has {ByteSize.Format(d.FreeBytes)} free of {ByteSize.Format(d.TotalBytes)}.");
            (Application.Current as App)?.Notify(LowSpace.Message(d), "cleaner", NoticeTopic.DriveSpace, NoticeKind.Warning);
        }
    }
}
