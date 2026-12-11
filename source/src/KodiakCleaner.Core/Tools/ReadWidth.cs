namespace KodiakCleaner.Core.Tools;

/// <summary>
/// How many files a search reads at once (speed review, Ted 2026-12-11). SSDs, NVMe and flash drives answer several reads at
/// once and get faster; a spinning hard drive gets slower, because its head jumps back and forth between the files, so any
/// chosen place on a hard drive (or one Windows can't name) is read one file at a time.
/// </summary>
public static class ReadWidth
{
    public const int Flash = 4;

    public static int For(IEnumerable<string> folders) => For(folders, KindOf);

    internal static int For(IEnumerable<string> folders, Func<string, MediaKind?> kindOf)
    {
        foreach (var root in folders.Select(f => Path.GetPathRoot(f) ?? "").Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var kind = kindOf(root);
            if (kind is null or MediaKind.HardDrive or MediaKind.Unknown) return 1;
        }
        return Flash;
    }

    /// <summary>What a drive is made of; null when Windows doesn't say (network shares, some USB boxes). Other systems are read 4 at once.</summary>
    private static MediaKind? KindOf(string root)
    {
        if (!OperatingSystem.IsWindows()) return MediaKind.Ssd;
        if (root.StartsWith(@"\\", StringComparison.Ordinal)) return null; // a network share: the network is the limit, one at a time is kindest
        try { return DriveMedia.DiskOf(root)?.Kind; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { return null; }
    }
}
