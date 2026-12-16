using System.Globalization;
using System.Text;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools;

/// <summary>A driver backup folder found under Backups\Drivers.</summary>
public sealed record DriverBackupFolder(string Path, string Name, DateTime When, int Drivers)
{
    public string WhenText => When.ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);
}

/// <summary>
/// Driver Backup (Ted, 2026-12-15): copies every third-party driver (the oemNN.inf packages in the driver store, the ones Windows didn't
/// come with) out with Windows' own pnputil /export-driver, so they can go back after a fresh install of Windows or a bad update. Each
/// backup is a dated folder with the packages, Driver List.csv and Restore Drivers.cmd (pnputil /add-driver *.inf /subdirs /install).
/// </summary>
public static class DriverBackup
{
    public const string ListFile = "Driver List.csv";
    public const string RestoreFile = "Restore Drivers.cmd";
    public const string Prefix = "Driver Backup ";

    /// <summary>"Driver Backup 2026-12-15 0412": sorts by date in Explorer, never clashes with Driver Cleaner's own backups.</summary>
    public static string FolderName(DateTime when) => Prefix + when.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture);

    /// <summary>A package's own folder inside a backup: "oem12 - NVIDIA Display" (letters Windows won't take in names left out).</summary>
    public static string PackageFolder(DriverPackage p)
    {
        var name = $"{Path.GetFileNameWithoutExtension(p.PublishedName)} - {p.Provider} {p.ClassName}".Trim();
        var bad = Path.GetInvalidFileNameChars().Concat(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();
        var clean = new string(name.Where(c => !bad.Contains(c) && !char.IsControl(c)).ToArray()).Trim().TrimEnd('.');
        return clean.Length > 80 ? clean[..80].TrimEnd() : clean;
    }

    /// <summary>The list saved beside the packages (formula-guarded CSV).</summary>
    public static string ListCsv(IEnumerable<DriverPackage> packages)
    {
        var sb = new StringBuilder("Published Name,Provider,Class,Version,Date,Device,Folder\r\n");
        foreach (var p in packages.OrderBy(p => p.Provider, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Description, StringComparer.OrdinalIgnoreCase))
            sb.Append(string.Join(",", new[] { p.PublishedName, p.Provider, p.ClassName, p.Version, p.Date, p.Description, PackageFolder(p) }.Select(v => CsvCell.Of(v)))).Append("\r\n");
        return sb.ToString();
    }

    /// <summary>
    /// The script that puts every driver in the folder back: asks Windows for administrator rights, then pnputil adds and installs each .inf.
    /// Windows keeps a newer driver it already has, so running it never downgrades.
    /// </summary>
    public static string RestoreScript() => string.Join("\r\n",
        "@echo off",
        "rem Kodiak Cleaner Driver Backup: puts every driver in this folder back into Windows.",
        "net session >nul 2>&1",
        "if errorlevel 1 (",
        // The path goes through a variable, not quotes, so a folder like "Ted's USB" works (audit 2026-12-15).
        "  set \"KC_SELF=%~f0\"",
        "  powershell -NoProfile -Command \"Start-Process -FilePath $env:KC_SELF -Verb RunAs\"",
        "  exit /b",
        ")",
        "cd /d \"%~dp0\"",
        "echo Adding the drivers in %~dp0 ...",
        "\"%SystemRoot%\\System32\\pnputil.exe\" /add-driver \"%~dp0*.inf\" /subdirs /install",
        "echo.",
        "echo Done. Restart the PC if Windows asks.",
        "pause",
        "");

    /// <summary>Backups in a folder, newest first: every subfolder holding a Driver List.csv or .inf files.</summary>
    public static List<DriverBackupFolder> FindBackups(string root)
    {
        var list = new List<DriverBackupFolder>();
        if (!Directory.Exists(root)) return list;
        foreach (var dir in SafeDirs(root))
        {
            var csv = Path.Combine(dir, ListFile);
            int count;
            if (File.Exists(csv))
            {
                try { count = Math.Max(0, File.ReadAllLines(csv).Length - 1); }
                catch (IOException) { count = 0; }
            }
            else
            {
                try { count = Directory.EnumerateFiles(dir, "*.inf", SearchOption.AllDirectories).Count(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { count = 0; }
                if (count == 0) continue;
            }
            DateTime when;
            try { when = Directory.GetCreationTime(dir); } catch (IOException) { when = DateTime.MinValue; }
            list.Add(new DriverBackupFolder(dir, Path.GetFileName(dir), when, count));
        }
        return list.OrderByDescending(b => b.When).ToList();
    }

    private static IEnumerable<string> SafeDirs(string root)
    {
        try { return Directory.GetDirectories(root); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>pnputil /add-driver's own summary ("Added driver packages: 12"), else the last non-empty line.</summary>
    public static string AddSummary(string output)
    {
        var lines = output.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var added = lines.LastOrDefault(l => l.StartsWith("Added driver packages", StringComparison.OrdinalIgnoreCase) ||
                                             l.StartsWith("Total driver packages", StringComparison.OrdinalIgnoreCase));
        return added ?? lines.LastOrDefault() ?? "";
    }
}
