using System.IO;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>Keep Backups For (Ted, 2026-12-19): deletes backups older than the chosen time at start and when the setting changes.</summary>
public static class BackupKeep
{
    public static void PruneNow()
    {
        var days = Settings.Current.KeepBackupsDays;
        if (days == BackupRetention.Forever) return;
        try
        {
            var gone = BackupRetention.Prune(Settings.Data.Backups, DateTime.Now, days);
            if (gone > 0) ActivityLog.Write("Backups", $"Deleted {gone:N0} backup file(s) older than {BackupRetention.Label(days).ToLowerInvariant()} (Keep Backups For). The newest in each folder was kept.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
