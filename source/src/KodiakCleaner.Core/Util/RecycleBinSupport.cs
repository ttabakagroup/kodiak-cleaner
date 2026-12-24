namespace KodiakCleaner.Core.Util;

/// <summary>
/// Whether Windows really keeps a Recycle Bin for a path. On USB sticks, memory cards, network shares and FAT drives "move to the
/// Recycle Bin" quietly deletes for good, so the tools say so before they start (audit 2026-12-24).
/// </summary>
public static class RecycleBinSupport
{
    /// <summary>True when the drive holding <paramref name="path"/> has a Recycle Bin (a fixed NTFS or ReFS drive). Unknown counts as true.</summary>
    public static bool HasRecycleBin(string path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || path.StartsWith(@"\\", StringComparison.Ordinal)) return false; // network share
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            if (string.IsNullOrEmpty(root)) return true;
            var drive = new DriveInfo(root);
            if (!drive.IsReady) return true;
            return Supported(drive.DriveType, drive.DriveFormat);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return true; }
    }

    /// <summary>The rule on its own, for tests.</summary>
    public static bool Supported(DriveType type, string? format) =>
        type == DriveType.Fixed && format is not null &&
        (format.Equals("NTFS", StringComparison.OrdinalIgnoreCase) || format.Equals("ReFS", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The caution line for a Delete prompt when some of the paths have no Recycle Bin, or null when every one has one.
    /// </summary>
    public static string? Caution(IEnumerable<string> paths)
    {
        int without = 0, all = 0;
        foreach (var p in paths) { all++; if (!HasRecycleBin(p)) without++; }
        if (without == 0) return null;
        return without == all
            ? "This drive has no Recycle Bin (a USB drive, memory card or network folder), so Windows deletes these for good."
            : $"{without} of these {all} are on a drive with no Recycle Bin (a USB drive, memory card or network folder), so Windows deletes those for good.";
    }
}
