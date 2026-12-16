using System.IO;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App;

/// <summary>Remove Old Driver Versions (Driver Backup's Advanced): which driver store copies are older versions of the same driver.</summary>
public static partial class DriverTools
{
    /// <summary>
    /// Each oemNN.inf's driver store folder (such as nvlddmkm.inf_amd64_8f2e...), from Windows' own lookup. The registry's driver
    /// database isn't used: on build 26300 it has no InfName value and lists only some of the packages (Ted's PC, 2026-12-16). Read-only.
    /// </summary>
    public static Dictionary<string, string> StoreFolders()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var inf in Directory.EnumerateFiles(InfFolder, "oem*.inf"))
            {
                var path = new char[1024];
                if (!SetupGetInfDriverStoreLocation(inf, 0, null, path, path.Length, out int length) || length < 2) continue;
                if (Path.GetFileName(Path.GetDirectoryName(new string(path, 0, length - 1))) is { Length: > 0 } folder)
                    map[Path.GetFileName(inf).ToLowerInvariant()] = folder;
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException) { }
        return map;
    }

    [System.Runtime.InteropServices.DllImport("setupapi.dll", EntryPoint = "SetupGetInfDriverStoreLocationW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupGetInfDriverStoreLocation(string fileName, nint platformInfo, string? locale, [System.Runtime.InteropServices.Out] char[] buffer, int size, out int length);

    /// <summary>The older, unused driver versions, each with its driver store folder's size (Driver Backup's page and /driverbackup oldversions).</summary>
    public static List<OldDriverVersion> OldVersions(IReadOnlyList<DriverPackage> packages)
    {
        var folders = StoreFolders();
        var originalOf = folders.ToDictionary(f => f.Key, f => DriverVersions.OriginalName(f.Value), StringComparer.OrdinalIgnoreCase);
        var idsOf = new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in packages)
        {
            try { idsOf[p.PublishedName] = InfReader.HardwareIds(File.ReadAllText(Path.Combine(InfFolder, p.PublishedName))); }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { } // unknown devices: never offered
        }
        return DriverVersions.Old(packages, originalOf, idsOf, AllPackagesInUse())
            .Select(o => o with { Bytes = folders.TryGetValue(o.PublishedName, out var f) ? FolderSize.Of(StoreFolderPath(f)) : 0 })
            .ToList();
    }

    /// <summary>A driver store folder's full path (C:\Windows\System32\DriverStore\FileRepository\...).</summary>
    public static string StoreFolderPath(string folder) => Path.Combine(Environment.SystemDirectory, "DriverStore", "FileRepository", folder);

    /// <summary>Every driver package any device uses right now (InfPath under every device class, not only the Driver Cleaner's).</summary>
    public static HashSet<string> AllPackagesInUse()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var classes = Registry.LocalMachine.OpenSubKey(ClassRoot.TrimEnd('\\'));
            if (classes is null) return used;
            foreach (var guid in classes.GetSubKeyNames())
            {
                try
                {
                    using var cls = classes.OpenSubKey(guid);
                    if (cls is null) continue;
                    foreach (var name in cls.GetSubKeyNames().Where(n => n.All(char.IsDigit)))
                    {
                        using var k = cls.OpenSubKey(name);
                        if (k?.GetValue("InfPath") is string inf) used.Add(inf);
                    }
                }
                catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return used;
    }

    /// <summary>
    /// Removes an unused package from the driver store, without /uninstall or /force: Windows refuses when a device still uses it.
    /// Done when its oemNN.inf is gone.
    /// </summary>
    public static (bool Ok, string Output) DeleteUnusedPackage(string publishedName)
    {
        int code = Pnputil($"/delete-driver {publishedName}", out var output);
        bool gone = !File.Exists(Path.Combine(InfFolder, publishedName));
        return (code == 0 && gone, output.Trim());
    }
}
