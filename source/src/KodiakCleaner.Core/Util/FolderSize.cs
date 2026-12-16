namespace KodiakCleaner.Core.Util;

/// <summary>How much a folder holds (Windows Update Repair's old copies, Remove Old Driver Versions).</summary>
public static class FolderSize
{
    /// <summary>The bytes of every file under <paramref name="dir"/>; folders it can't read count as 0.</summary>
    public static long Of(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        long total = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        try
        {
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", options))
            {
                try { total += f.Length; }
                catch (IOException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return total;
    }
}
