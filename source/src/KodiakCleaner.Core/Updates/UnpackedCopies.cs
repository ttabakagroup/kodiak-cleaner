namespace KodiakCleaner.Core.Updates;

/// <summary>
/// Tidies the folders .NET unpacks Kodiak Cleaner's built-in Windows parts to (%TEMP%\.net\KodiakCleaner\&lt;build&gt;). Each version
/// unpacks its own copy (about 10 MB) the first time it runs, and .NET never deletes the old ones, so every update left one behind
/// (size and speed review, Ted 2026-12-09). Only the folder the running copy uses is kept. A folder another running copy is using
/// can't be deleted and is simply left for next time; a folder changed in the last <see cref="MinimumAge"/> is left too, in case a
/// newer copy is unpacking right now.
/// </summary>
public static class UnpackedCopies
{
    public static readonly TimeSpan MinimumAge = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The folder the running copy was unpacked to: the one of .NET's native search folders that sits inside
    /// <paramref name="appFolder"/> (%TEMP%\.net\&lt;exe name&gt;). Null when this copy wasn't unpacked (a normal build or a test run).
    /// </summary>
    public static string? CurrentFolder(string appFolder, string? nativeSearchFolders)
    {
        if (string.IsNullOrEmpty(nativeSearchFolders)) return null;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appFolder));
        foreach (var part in nativeSearchFolders.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string full;
            try { full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(part)); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { continue; }
            if (string.Equals(Path.GetDirectoryName(full), root, StringComparison.OrdinalIgnoreCase)) return full;
        }
        return null;
    }

    /// <summary>
    /// Deletes every unpacked copy in <paramref name="appFolder"/> except <paramref name="currentFolder"/>; returns how many folders
    /// and bytes were removed. Does nothing without a current folder, so a run that wasn't unpacked never touches anything.
    /// </summary>
    public static (int Folders, long Bytes) CleanUp(string appFolder, string? currentFolder, DateTime nowUtc, TimeSpan? minimumAge = null)
    {
        if (currentFolder is null || !Directory.Exists(appFolder)) return (0, 0);
        var age = minimumAge ?? MinimumAge;
        var keep = Path.TrimEndingDirectorySeparator(Path.GetFullPath(currentFolder));
        int folders = 0;
        long bytes = 0;
        foreach (var dir in Directory.EnumerateDirectories(appFolder))
        {
            if (string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)), keep, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var info = new DirectoryInfo(dir);
                // A link or junction is never followed or deleted: .NET only ever makes plain folders here.
                if (info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                var files = info.EnumerateFiles("*", SearchOption.AllDirectories).ToList();
                var newest = files.Select(f => f.LastWriteTimeUtc).Append(info.LastWriteTimeUtc).Max();
                if (nowUtc - newest < age) continue;
                long size = files.Sum(f => f.Length);
                info.Delete(recursive: true);
                folders++;
                bytes += size;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // in use by another copy: next start
        }
        return (folders, bytes);
    }
}
