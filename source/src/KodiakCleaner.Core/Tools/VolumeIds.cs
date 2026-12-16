using System.Runtime.InteropServices;
using System.Text;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// Which drive a folder is really on (audit 2026-12-15): a drive letter made with subst points into another drive, and a drive mounted
/// into a folder sits under another drive's letter, so letters alone can't say whether two folders share a drive. Windows' own volume
/// name (\\?\Volume{...}\) can. Network folders are never the same drive as a local one.
/// </summary>
public static class VolumeIds
{
    /// <summary>The volume a path is on, "remote:\\server\share" for a network folder, or null when Windows can't say.</summary>
    public static string? Of(string path)
    {
        if (!OperatingSystem.IsWindows())
            return Path.GetPathRoot(Path.GetFullPath(path));
        try
        {
            var full = Unsubst(Path.GetFullPath(path));
            var root = Path.GetPathRoot(full) ?? "";
            if (full.StartsWith(@"\\", StringComparison.Ordinal) && !full.StartsWith(@"\\?\", StringComparison.Ordinal) && !full.StartsWith(@"\\.\", StringComparison.Ordinal))
                return "remote:" + root.TrimEnd('\\').ToLowerInvariant();
            if (root.Length >= 2 && GetDriveType(root.Length == 2 ? root + "\\" : root) == DriveRemote)
                return "remote:" + root.TrimEnd('\\').ToLowerInvariant();
            var mount = new StringBuilder(1024);
            if (!GetVolumePathName(full, mount, mount.Capacity)) return null;
            var name = new StringBuilder(64);
            return GetVolumeNameForVolumeMountPoint(mount.ToString(), name, name.Capacity) ? name.ToString().ToLowerInvariant() : null;
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { return null; }
    }

    /// <summary>X:\folder on a subst letter becomes the real C:\real\folder (QueryDosDevice reports "\??\C:\real" for it).</summary>
    internal static string Unsubst(string full)
    {
        if (full.Length < 2 || full[1] != ':') return full;
        var target = new StringBuilder(1024);
        if (QueryDosDevice(full[..2], target, target.Capacity) == 0) return full;
        return SubstTarget(full, target.ToString());
    }

    /// <summary>Applies a QueryDosDevice answer: only "\??\" targets are subst letters; a real drive answers \Device\HarddiskVolumeN.</summary>
    internal static string SubstTarget(string full, string device)
    {
        if (!device.StartsWith(@"\??\", StringComparison.Ordinal)) return full;
        var real = device[4..].TrimEnd('\\');
        return real + full[2..];
    }

    private const uint DriveRemote = 4;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetVolumePathNameW")]
    private static extern bool GetVolumePathName(string fileName, StringBuilder volumePathName, int bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetVolumeNameForVolumeMountPointW")]
    private static extern bool GetVolumeNameForVolumeMountPoint(string mountPoint, StringBuilder volumeName, int bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "QueryDosDeviceW")]
    private static extern uint QueryDosDevice(string deviceName, StringBuilder targetPath, int max);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetDriveTypeW")]
    private static extern uint GetDriveType(string rootPathName);
}
