namespace KodiakCleaner.Core.Util;

/// <summary>One fixed drive's space, as the Low Space Alert sees it.</summary>
public sealed record DriveSpace(string Name, long FreeBytes, long TotalBytes);

/// <summary>
/// Low Space Alert (clarity review feature, 0.9.43): a fixed drive with less free space than Settings > General > Pop-Ups and Alerts > Warn Me When a
/// Drive Is Almost Full allows gets one notification, and no other until its free space has gone back above the limit and dropped
/// again, so the alert never nags.
/// </summary>
public static class LowSpace
{
    /// <summary>The limits offered, in GB (A to Z by size); 10 GB unless changed.</summary>
    public static readonly int[] ChoicesGb = { 5, 10, 20, 50 };
    public const int DefaultGb = 10;

    public static int Normalize(int gb) => ChoicesGb.Contains(gb) ? gb : DefaultGb;

    public static long LimitBytes(int gb) => (long)Normalize(gb) * 1024 * 1024 * 1024;

    /// <summary>
    /// The drives to warn about now. <paramref name="warned"/> holds the drives already warned about: a drive drops out of it once
    /// it has room again, so the next time it fills up it's warned about again. Drives under 1 GB in total (card readers, tiny
    /// partitions) are left out.
    /// </summary>
    public static List<DriveSpace> ToWarn(IEnumerable<DriveSpace> drives, int limitGb, ISet<string> warned)
    {
        var limit = LimitBytes(limitGb);
        var result = new List<DriveSpace>();
        foreach (var d in drives)
        {
            if (d.TotalBytes < 1L << 30) continue;
            var low = d.FreeBytes < Math.Min(limit, d.TotalBytes / 5); // a small drive warns at a fifth free, not at 10 GB
            if (!low) { warned.Remove(d.Name); continue; }
            if (warned.Add(d.Name)) result.Add(d);
        }
        return result;
    }

    /// <summary>"C: is almost full: 4.2 GB free of 476 GB. Click to see what you can clean."</summary>
    public static string Message(DriveSpace d) =>
        $"{d.Name.TrimEnd('\\')} is almost full: {ByteSize.Format(d.FreeBytes)} free of {ByteSize.Format(d.TotalBytes)}. Click to see what you can clean.";
}
