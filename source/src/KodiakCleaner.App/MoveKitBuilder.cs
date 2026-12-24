using System.IO;
using System.IO.Compression;
using System.Management;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>What goes into a kit (Advanced switches on the page, /nopasswords /nokey /nokodiak on the command line).</summary>
public sealed record MoveKitOptions(bool Passwords, bool Key, bool Kodiak);

/// <summary>What a made kit holds, for the result line, the activity log and the report (counts only, never a password or the key).</summary>
public sealed record MoveKitMade(string Path, int Wifi, bool Passwords, int Programs, bool Key, bool Settings, int BackupFiles, int RecordSections, List<string> Missing, List<string> Removed)
{
    public string Summary =>
        $"Saved {System.IO.Path.GetFileName(Path)}: the full record of this PC, {Plural(Wifi, "Wi-Fi network")}{(Passwords ? " with passwords" : "")}, " +
        $"{Plural(Programs, "program")}{(Key ? ", your Windows product key" : "")}{(Settings || BackupFiles > 0 ? $", Kodiak Cleaner's settings and {Plural(BackupFiles, "backup file")}" : "")}.";

    private static string Plural(int n, string word) => $"{n:N0} {word}{(n == 1 ? "" : "s")}";

    public IEnumerable<string> ReportLines(string how) => new[]
    {
        Summary, "Made: " + how, "Saved to: " + Path,
        $"Wi-Fi networks: {Wifi:N0} ({(Passwords ? "with" : "without")} passwords)", $"Programs: {Programs:N0}",
        $"Windows product key: {(Key ? "included" : "not included")}",
        $"Kodiak Cleaner settings: {(Settings ? "included" : "not included")}", $"Kodiak Cleaner backup files: {BackupFiles:N0}",
        Missing.Count == 0 ? "Everything could be read." : "Couldn't be read: " + string.Join(", ", Missing),
    }.Concat(Removed.Select(r => "Older kit removed: " + r));
}

/// <summary>
/// Makes a Move to a New PC kit (Ted, 2026-12-15; the full record, Kodiak Cleaner's settings and backups, and Save Kits To added
/// 2026-12-17: "a static report ... to transfer backup information so we can perform a proper restore ... set a direct backup").
/// One place for the page, /movepc make and the automatic kit, so all three make the same ZIP.
/// </summary>
public static class MoveKitBuilder
{
    /// <summary>How many parts <see cref="Make"/> reads (the product key only when asked for), for the filling progress (Ted, 2026-12-24).</summary>
    public const int Reads = 13;

    /// <summary>Builds the kit and saves it to <paramref name="target"/> (written beside it first, then moved, so a half kit never shows).</summary>
    public static MoveKitMade Make(string target, MoveKitOptions o, ReportStyle? style = null, Action<string>? step = null)
    {
        var computer = Environment.MachineName;
        var temp = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Move Kit " + Guid.NewGuid().ToString("N")[..8]);
        var missing = new List<string>();
        T Read<T>(string what, Func<T> read, T empty)
        {
            step?.Invoke(what);
            try { return read(); }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                missing.Add(what);
                ActivityLog.Write("Move to a New PC", $"{what} couldn't be read: {e.GetType().Name}: {e.Message}");
                return empty;
            }
        }
        try
        {
            Directory.CreateDirectory(temp);
            var wifiFolder = Path.Combine(temp, MoveKit.WifiFolder);
            int wifiCount = Read("Wi-Fi Networks", () => MoveKitWindows.ExportWifi(wifiFolder, o.Passwords), 0);
            var wifi = Directory.Exists(wifiFolder)
                ? Directory.EnumerateFiles(wifiFolder, "*.xml").Select(f => MoveKit.ReadProfile(File.ReadAllText(f), Path.GetFileName(f))).OfType<WifiNetwork>().ToList()
                : new List<WifiNetwork>();
            var programs = Read("Programs", MoveKitWindows.Programs, new List<KitProgram>());
            var key = o.Key ? Read("Product Key", MoveKitWindows.ProductKey, null) : null;
            var edition = MoveKitWindows.Edition();
            var now = DateTime.Now;

            List<(string Kind, int Files)> backups = [];
            bool settings = false;
            if (o.Kodiak)
            {
                step?.Invoke("Kodiak Cleaner Backups");
                try { Settings.Current.Save(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                backups = MoveKit.CopyKodiakData(temp, File.Exists(Settings.FilePath) ? Settings.FilePath : null, Settings.Data);
                settings = File.Exists(Path.Combine(temp, MoveKit.KodiakFolder, "Settings.ini"));
            }

            var input = new PcRecordInput
            {
                Computer = computer, Made = now, Windows = edition, KeyInKit = key is not null, PasswordsInKit = o.Passwords && wifi.Any(w => w.HasPassword),
                Folders = Read("Your Files", Folders, new List<RecordFolder>()),
                Programs = programs,
                Startup = Read("Startup Programs", Startup, new List<RecordStartup>()),
                Tasks = Read("Scheduled Tasks", Tasks, new List<RecordTask>()),
                Services = Read("Services", Services, new List<RecordService>()),
                Drivers = Read("Drivers", Drivers, new List<RecordDriver>()),
                Printers = Read("Printers", Printers, new List<RecordPrinter>()),
                NetworkDrives = Read("Network Drives", NetworkDrives, new List<RecordNetworkDrive>()),
                Wifi = wifi,
                Extensions = Read("Browser Extensions", Extensions, new List<RecordExtension>()),
                Fonts = Read("Fonts", Fonts, new List<RecordFont>()),
                Hardware = Read("Hardware", () => SystemDetails.Collect(), new List<SystemFact>()),
                KodiakBackups = backups, KodiakSettings = settings,
                Missing = missing,
            };
            var facts = PcRecord.Facts(input);
            var title = PcRecord.Title(computer);
            File.WriteAllText(Path.Combine(temp, PcRecord.PageFile), SystemReport.ToHtml(facts, title, now, style ?? Style()));
            File.WriteAllText(Path.Combine(temp, PcRecord.TextFile), SystemReport.ToText(facts, title, now));
            File.WriteAllText(Path.Combine(temp, MoveKit.InfoFile), MoveKit.InfoXml(computer, now, edition, key));
            File.WriteAllText(Path.Combine(temp, MoveKit.ProgramsCsv), MoveKit.ProgramsCsvText(programs));
            File.WriteAllText(Path.Combine(temp, MoveKit.ProgramsPage), MoveKit.ProgramsHtml(computer, now, programs));
            File.WriteAllText(Path.Combine(temp, MoveKit.AddWifiScript), MoveKit.AddWifiScriptText());
            File.WriteAllText(Path.Combine(temp, MoveKit.ReadMe), MoveKit.ReadMeText(o.Passwords));

            step?.Invoke("Saving the Kit");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
            var part = target + ".kodiak-part";
            if (File.Exists(part)) File.Delete(part);
            ZipFile.CreateFromDirectory(temp, part);
            File.Move(part, target, overwrite: true);
            // "with passwords" only when the kit really holds one (Ted's review 0.9.76.3 showed "0 Wi-Fi networks with passwords").
            return new MoveKitMade(target, wifiCount, o.Passwords && wifi.Any(w => w.HasPassword), programs.Count, key is not null, settings, backups.Sum(b => b.Files),
                facts.Select(f => f.Group).Distinct().Count(), missing, []);
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Save Kits To: makes the kit straight in <paramref name="folder"/> with a dated name, then removes this PC's older kits there beyond
    /// the newest <paramref name="keep"/> (only files named like this PC's kits).
    /// </summary>
    public static MoveKitMade MakeInFolder(string folder, int keep, MoveKitOptions o, ReportStyle? style = null, Action<string>? step = null)
    {
        Directory.CreateDirectory(folder);
        var made = Make(MoveKit.FreePath(folder, Environment.MachineName, DateTime.Now), o, style, step);
        foreach (var old in MoveKit.OldKits(folder, Environment.MachineName, keep))
        {
            try { File.Delete(old); made.Removed.Add(Path.GetFileName(old)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return made;
    }

    /// <summary>The page's colors: the theme in use when there's a window, else the browser's own (plain) look.</summary>
    public static ReportStyle Style()
    {
        try
        {
            if (System.Windows.Application.Current is { } app && app.Dispatcher.CheckAccess()) return ViewModels.SystemInfoViewModel.CurrentStyle();
            if (System.Windows.Application.Current is { } other) return other.Dispatcher.Invoke(ViewModels.SystemInfoViewModel.CurrentStyle);
        }
        catch (Exception e) when (e is InvalidOperationException or System.Threading.Tasks.TaskCanceledException) { }
        return new ReportStyle("", "", "", "", "", "", "", "");
    }

    // ---------------------------------------------------------------- what the record lists

    private static List<RecordFolder> Folders()
    {
        var list = new List<RecordFolder>();
        foreach (var (name, path) in new[]
        {
            ("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ("Downloads", Core.Cleaning.CleanCatalog.DownloadsFolder()),
            ("Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
            ("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            ("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
        })
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) continue;
            long bytes = 0;
            int files = 0;
            var options = new System.IO.EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            // Kodiak Cleaner's own folder (Documents\Kodiak Cleaner) is counted too: it's the person's to copy like any other.
            foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", options)) { bytes += f.Length; files++; }
            list.Add(new RecordFolder(name, path, bytes, files, MoveKit.CloudFolder(path, MoveKit.OneDriveRoots())));
        }
        return list;
    }

    private static List<RecordStartup> Startup() =>
        Core.Startup.StartupManager.List().Select(s => new RecordStartup(s.Name, s.Command, s.Location, s.Enabled)).ToList();

    private static List<RecordTask> Tasks() =>
        ScheduledTaskTools.ReadAll().Where(t => !t.IsWindowsTask)
            .Select(t => new RecordTask(t.Name, t.Folder, t.HasProgram ? t.ProgramPath : t.Command, t.RunsAtStartup ? "At " + t.StartsWith.ToLowerInvariant() : "")).ToList();

    private static List<RecordService> Services()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var list = new List<RecordService>();
        using var searcher = new ManagementObjectSearcher("SELECT Name, DisplayName, StartMode, PathName, DelayedAutoStart FROM Win32_Service");
        foreach (ManagementObject o in searcher.Get())
            using (o)
            {
                var path = o["PathName"] as string;
                if (WindowsServices.IsWindowsPath(path, windows)) continue;
                var start = WindowsServices.ParseStart(o["StartMode"] as string, o["DelayedAutoStart"] is true);
                list.Add(new RecordService(o["DisplayName"] as string ?? o["Name"] as string ?? "", WindowsServices.StartText(start), WindowsServices.ProgramOf(path)));
            }
        return list;
    }

    private static List<RecordDriver> Drivers() =>
        DriverTools.ListPackages().Select(d => new RecordDriver(d.Description.Length > 0 ? d.Description : d.PublishedName, d.Provider, d.Version, d.ClassName)).ToList();

    private static List<RecordPrinter> Printers()
    {
        var list = new List<RecordPrinter>();
        using var searcher = new ManagementObjectSearcher("SELECT Name, PortName, Default FROM Win32_Printer");
        foreach (ManagementObject o in searcher.Get())
            using (o) list.Add(new RecordPrinter(o["Name"] as string ?? "", o["PortName"] as string ?? "", o["Default"] is true));
        return list;
    }

    private static List<RecordNetworkDrive> NetworkDrives()
    {
        var list = new List<RecordNetworkDrive>();
        using var network = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Network");
        if (network is null) return list;
        foreach (var letter in network.GetSubKeyNames())
        {
            using var k = network.OpenSubKey(letter);
            if (k?.GetValue("RemotePath") is string remote) list.Add(new RecordNetworkDrive(letter.ToUpperInvariant() + ":", remote));
        }
        return list;
    }

    private static List<RecordExtension> Extensions() =>
        BrowserExtensions.FindAll(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData))
            .Select(e => new RecordExtension(e.Browser, e.Name, e.Version)).ToList();

    private static List<RecordFont> Fonts() =>
        InstalledFonts.Read().Where(f => !f.IsWindows).Select(f => new RecordFont(f.Name, Path.GetFileName(f.File))).ToList();
}
