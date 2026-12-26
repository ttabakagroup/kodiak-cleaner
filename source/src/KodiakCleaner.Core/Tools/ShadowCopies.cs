using System.Management;
using System.Runtime.Versioning;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// Counts and deletes the Windows drive's shadow copies through Windows' own Volume Shadow Copy provider (WMI Win32_ShadowCopy),
/// for the Windows Shadow Copies cleaning task. Used instead of running vssadmin (2026-12-25): vssadmin's delete command line is
/// what ransomware runs, so having it inside KodiakCleaner.exe made a virus scanner flag the app. Same result: every copy but the
/// newest is deleted, oldest first, and the newest is never touched.
/// </summary>
public static class ShadowCopies
{
    public sealed record Copy(string Id, DateTime Made);

    /// <summary>The copies to delete: all but the newest, oldest first. Empty when there are one or none.</summary>
    public static IReadOnlyList<Copy> AllButNewest(IEnumerable<Copy> copies)
    {
        var sorted = copies.OrderBy(c => c.Made).ToList();
        return sorted.Count <= 1 ? Array.Empty<Copy>() : sorted.Take(sorted.Count - 1).ToList();
    }

    /// <summary>Windows' own name for the volume on <paramref name="drive"/> ("C:"), as Win32_ShadowCopy.VolumeName gives it.</summary>
    [SupportedOSPlatform("windows")]
    private static string? VolumeOf(string drive)
    {
        using var search = new ManagementObjectSearcher(@"root\cimv2",
            $"SELECT DeviceID FROM Win32_Volume WHERE DriveLetter = '{drive.TrimEnd('\\').Replace("'", "")}'");
        foreach (ManagementObject v in search.Get())
            using (v) return v["DeviceID"] as string;
        return null;
    }

    /// <summary>The shadow copies of <paramref name="drive"/>, or null when Windows can't list them (no administrator rights).</summary>
    [SupportedOSPlatform("windows")]
    public static List<Copy>? List(string drive)
    {
        try
        {
            if (VolumeOf(drive) is not { } volume) return null;
            using var search = new ManagementObjectSearcher(@"root\cimv2", "SELECT ID, InstallDate, VolumeName FROM Win32_ShadowCopy");
            var list = new List<Copy>();
            foreach (ManagementObject s in search.Get())
                using (s)
                {
                    if (!string.Equals(s["VolumeName"] as string, volume, StringComparison.OrdinalIgnoreCase) || s["ID"] is not string id) continue;
                    var made = s["InstallDate"] is string d ? ManagementDateTimeConverter.ToDateTime(d) : DateTime.MinValue;
                    list.Add(new Copy(id, made));
                }
            return list;
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return null; }
    }

    /// <summary>Deletes every shadow copy of <paramref name="drive"/> but the newest. 0 when done, -1 when the list couldn't be read,
    /// otherwise the Windows error code of the first copy that couldn't be deleted.</summary>
    [SupportedOSPlatform("windows")]
    public static int DeleteAllButNewest(string drive, CancellationToken ct)
    {
        if (List(drive) is not { } copies) return -1;
        foreach (var copy in AllButNewest(copies))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var item = new ManagementObject(@"root\cimv2", $"Win32_ShadowCopy.ID='{copy.Id.Replace("'", "")}'", null);
                item.Delete();
            }
            catch (ManagementException e) { return (int)e.ErrorCode; }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                return e.HResult;
            }
        }
        return 0;
    }
}
