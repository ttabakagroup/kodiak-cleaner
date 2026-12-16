using System.IO;
using Microsoft.Win32;

namespace KodiakCleaner.App;

/// <summary>Remove Old Driver Versions (Driver Backup's Advanced): which driver store copies are older versions of the same driver.</summary>
public static partial class DriverTools
{
    /// <summary>
    /// Each oemNN.inf's driver store folder (such as nvlddmkm.inf_amd64_8f2e...), from Windows' own driver database
    /// (HKLM\SYSTEM\DriverDatabase\DriverPackages: one key per folder, its InfName value the published name). Read-only.
    /// </summary>
    public static Dictionary<string, string> StoreFolders()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var packages = root.OpenSubKey(@"SYSTEM\DriverDatabase\DriverPackages");
            if (packages is null) return map;
            foreach (var folder in packages.GetSubKeyNames())
            {
                using var k = packages.OpenSubKey(folder);
                if (k?.GetValue("InfName") is not string inf || !inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase)) continue;
                map[inf.ToLowerInvariant()] = folder;
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return map;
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
