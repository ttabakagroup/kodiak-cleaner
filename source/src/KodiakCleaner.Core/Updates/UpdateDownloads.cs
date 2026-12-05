namespace KodiakCleaner.Core.Updates;

/// <summary>
/// Tidies the folder updates are downloaded to (%TEMP%\&lt;Id&gt;-Update). Each update left its installer there twice (the download and
/// the copy msiexec ran), about 80 MB each, so the folder kept growing (Ted, 2026-12-05). Windows Installer keeps its own copy of
/// what it installed, so these are only leftovers. Files changed in the last <see cref="MinimumAge"/> are left alone: an update
/// may still be downloading or installing.
/// </summary>
public static class UpdateDownloads
{
    public static readonly TimeSpan MinimumAge = TimeSpan.FromMinutes(10);
    private static readonly string[] Kinds = [".msi", ".zip"];

    /// <summary>Deletes leftover installers and portable downloads; returns how many files and bytes were removed.</summary>
    public static (int Files, long Bytes) CleanUp(string folder, DateTime nowUtc, TimeSpan? minimumAge = null)
    {
        var age = minimumAge ?? MinimumAge;
        int files = 0;
        long bytes = 0;
        if (!Directory.Exists(folder)) return (0, 0);
        foreach (var path in Directory.EnumerateFiles(folder))
        {
            if (!Kinds.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) continue;
            try
            {
                var info = new FileInfo(path);
                if (nowUtc - info.LastWriteTimeUtc < age) continue;
                long size = info.Length;
                info.Delete();
                files++;
                bytes += size;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // in use: next start
        }
        try { if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return (files, bytes);
    }
}
