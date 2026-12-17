using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml.Linq;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools;

/// <summary>One saved Wi-Fi network: its name, security and whether the export holds its password.</summary>
public sealed record WifiNetwork(string Name, string Security, bool HasPassword, string FileName)
{
    public string PasswordText => HasPassword ? "Saved" : "Not Saved";
}

/// <summary>A program listed in a kit (name, maker, version).</summary>
public sealed record KitProgram(string Name, string Publisher, string Version);

/// <summary>What a Move to a New PC kit holds, read back on the new PC.</summary>
public sealed record MoveKitContents(string ComputerName, DateTime Made, string? ProductKey, string WindowsEdition,
    IReadOnlyList<WifiNetwork> Wifi, IReadOnlyList<KitProgram> Programs)
{
    /// <summary>The kit carries Kodiak Cleaner's settings (KodiakCleaner.ini).</summary>
    public bool HasSettings { get; init; }
    /// <summary>How many backup files the kit carries, by kind (Registry, Scheduled Tasks...).</summary>
    public IReadOnlyList<(string Kind, int Files)> Backups { get; init; } = [];
    /// <summary>The kit has the Everything on This PC page.</summary>
    public bool HasRecord { get; init; }
    public int BackupFiles => Backups.Sum(b => b.Files);
    /// <summary>Anything Restore Everything can put back: Wi-Fi networks, settings or backups.</summary>
    public bool CanRestore => Wifi.Count > 0 || HasSettings || BackupFiles > 0;
}

/// <summary>How often a kit is made by itself (Ted, 2026-12-17: "we should be able to set a direct backup"). Days between kits.</summary>
public enum MoveKitEvery { Off = 0, Week = 7, TwoWeeks = 14, Month = 30 }

/// <summary>
/// Move to a New PC (Ted, 2026-12-15): one ZIP with what people lose when they change computers: saved Wi-Fi networks (passwords only when
/// asked, they're plain text), the Windows product key and the list of installed programs (to reinstall from). On the new PC, opening
/// the kit adds the Wi-Fi networks with Windows' own netsh and shows the programs and key. Nothing goes online and nothing is installed.
/// </summary>
public static class MoveKit
{
    public const string WifiFolder = "Wi-Fi";
    public const string ProgramsCsv = "Programs.csv";
    public const string ProgramsPage = "Programs.html";
    public const string InfoFile = "Kit.xml";
    public const string AddWifiScript = "Add Wi-Fi Networks.cmd";
    public const string ReadMe = "Read Me.txt";
    /// <summary>Kodiak Cleaner's own settings and backups inside a kit (Ted, 2026-12-17).</summary>
    public const string KodiakFolder = "Kodiak Cleaner";
    public const string SettingsEntry = KodiakFolder + "/Settings.ini";
    public const string BackupsEntry = KodiakFolder + "/Backups/";
    /// <summary>How many kits of one PC Save Kits To keeps, unless changed.</summary>
    public const int DefaultKeep = 3;

    /// <summary>
    /// The backups a kit carries to the new PC, A to Z: the ones that still mean something there. Left behind: Big Cleanings (files
    /// already cleaned, kept 7 days), Drivers (made for the old PC's hardware), Event Logs (the old PC's), Mass Rename (its undo
    /// points at the old PC's files) and Settings (the kit carries the settings in use instead).
    /// </summary>
    public static readonly string[] CarriedBackups =
        [DataFolders.HostsFileName, DataFolders.ProgramsHistoryName, DataFolders.RegistryName, DataFolders.ScheduledTasksName, DataFolders.StartupHistoryName];

    public static readonly IReadOnlyList<(MoveKitEvery Every, string Label)> EveryOptions =
    [
        (MoveKitEvery.Off, "Off"), (MoveKitEvery.Week, "Every Week"), (MoveKitEvery.TwoWeeks, "Every 2 Weeks"), (MoveKitEvery.Month, "Every Month"),
    ];

    /// <summary>The start of every kit file of this PC ("Move to a New PC - XENOWOLF - "), for keeping only the newest few.</summary>
    public static string FilePrefix(string computer) => $"Move to a New PC - {SafeName(computer)} - ";

    /// <summary>A name in <paramref name="folder"/> that isn't taken: the dated name, else with the time, else numbered.</summary>
    public static string FreePath(string folder, string computer, DateTime when)
    {
        var first = Path.Combine(folder, DefaultFileName(computer, when));
        if (!File.Exists(first)) return first;
        var timed = Path.Combine(folder, $"{FilePrefix(computer)}{when:yyyy-MM-dd HHmm}.zip");
        if (!File.Exists(timed)) return timed;
        for (int i = 2; ; i++)
        {
            var numbered = Path.Combine(folder, $"{FilePrefix(computer)}{when:yyyy-MM-dd HHmm} ({i}).zip");
            if (!File.Exists(numbered)) return numbered;
        }
    }

    /// <summary>
    /// The kits of <paramref name="computer"/> in <paramref name="folder"/> beyond the newest <paramref name="keep"/> (oldest first), for
    /// Save Kits To. Only files named like this PC's kits are ever chosen; anything else in the folder is never touched.
    /// </summary>
    public static List<string> OldKits(string folder, string computer, int keep)
    {
        if (!Directory.Exists(folder)) return [];
        var prefix = FilePrefix(computer);
        var kits = Directory.EnumerateFiles(folder, "*.zip")
            .Where(f => Path.GetFileName(f).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(File.GetLastWriteTimeUtc).ToList();
        return kits.Skip(Math.Max(1, keep)).Reverse().ToList();
    }

    /// <summary>
    /// Copies Kodiak Cleaner's settings file and the carried backups into the kit's folder before it's zipped. Returns the file count
    /// per backup kind (kinds with no files are left out).
    /// </summary>
    public static List<(string Kind, int Files)> CopyKodiakData(string kitFolder, string? settingsFile, DataFolders data)
    {
        var root = Path.Combine(kitFolder, KodiakFolder);
        Directory.CreateDirectory(root);
        if (settingsFile is not null && File.Exists(settingsFile)) File.Copy(settingsFile, Path.Combine(root, "Settings.ini"), overwrite: true);
        var counts = new List<(string, int)>();
        foreach (var kind in CarriedBackups)
        {
            var from = Path.Combine(data.Backups, kind);
            if (!Directory.Exists(from)) continue;
            int n = 0;
            foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                var to = Path.Combine(root, "Backups", kind, Path.GetRelativePath(from, file));
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    File.Copy(file, to, overwrite: true);
                    n++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // in use: the rest still go
            }
            if (n > 0) counts.Add((kind, n));
        }
        return counts;
    }

    /// <summary>The kind ("Registry") and path inside it of a kit entry under Kodiak Cleaner/Backups/, or null for anything else.</summary>
    public static (string Kind, string Inner)? BackupEntry(string entryName)
    {
        var name = entryName.Replace('\\', '/');
        if (!name.StartsWith(BackupsEntry, StringComparison.OrdinalIgnoreCase) || name.EndsWith('/')) return null;
        var rest = name[BackupsEntry.Length..];
        var slash = rest.IndexOf('/');
        if (slash <= 0) return null;
        var kind = CarriedBackups.FirstOrDefault(k => k.Equals(rest[..slash], StringComparison.OrdinalIgnoreCase));
        var inner = rest[(slash + 1)..];
        if (kind is null || inner.Length == 0 || inner.Split('/').Any(p => p is "" or "." or "..")) return null;
        return (kind, inner);
    }

    /// <summary>
    /// Puts the kit's backups into this PC's Backups folders. A file already there is kept (never overwritten), and an entry that
    /// would land outside its folder is skipped. Returns how many files were copied and how many were already there.
    /// </summary>
    public static (int Copied, int Kept) RestoreBackups(string zipPath, DataFolders data)
    {
        int copied = 0, kept = 0;
        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries)
        {
            if (BackupEntry(entry.FullName) is not { } b) continue;
            var folder = Path.Combine(data.Backups, b.Kind);
            var target = Path.GetFullPath(Path.Combine(folder, b.Inner.Replace('/', Path.DirectorySeparatorChar)));
            if (!PathSafety.IsInside(target, folder)) continue;
            if (File.Exists(target)) { kept++; continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target);
            copied++;
        }
        return (copied, kept);
    }

    /// <summary>
    /// Settings from the old PC, ready for the new one: every "...TaskFor=" (the exe each Windows task was made for) is emptied, so
    /// Kodiak Cleaner makes the tasks that were on (update check, Drive Health scans, the automatic kit...) again on this PC at its next
    /// start instead of trusting tasks that only exist on the old one.
    /// </summary>
    public static string ForNewPc(string iniText) =>
        System.Text.RegularExpressions.Regex.Replace(iniText, @"(?m)^(\s*[A-Za-z]*TaskFor\s*=).*?(\r?)$", "$1$2");

    /// <summary>
    /// Saves the kit's settings as a Back Up Settings copy ("&lt;stamp&gt;_Settings.ini" in Backups\Settings), so Restore Settings can use
    /// it like any other. Null when the kit has no settings, or they aren't a Kodiak Cleaner settings file.
    /// </summary>
    public static string? ExtractSettings(string zipPath, string settingsBackups, DateTime when)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        if (zip.GetEntry(SettingsEntry) is not { } entry) return null;
        string text;
        using (var r = new StreamReader(entry.Open())) text = r.ReadToEnd();
        if (!text.Contains("[General]", StringComparison.OrdinalIgnoreCase)) return null;
        text = ForNewPc(text);
        Directory.CreateDirectory(settingsBackups);
        var target = Path.Combine(settingsBackups, $"{when:yyyy-MM-dd_HHmmss}_From the Kit_Settings.ini");
        File.WriteAllText(target, text);
        return target;
    }

    public static string DefaultFileName(string computer, DateTime when) =>
        $"Move to a New PC - {SafeName(computer)} - {when:yyyy-MM-dd}.zip";

    private static string SafeName(string s)
    {
        var bad = Path.GetInvalidFileNameChars().Concat(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();
        var clean = new string(s.Where(c => !bad.Contains(c) && !char.IsControl(c)).ToArray()).Trim();
        return clean.Length == 0 ? "PC" : clean;
    }

    /// <summary>
    /// The cloud service a folder is backed up to ("OneDrive", "Dropbox", "Google Drive", "iCloud Drive"), or null (audit 2026-12-15):
    /// a kit with Wi-Fi passwords or the product key saved there would be uploaded. <paramref name="oneDriveRoots"/> are the OneDrive,
    /// OneDriveConsumer and OneDriveCommercial folders Windows names; the others are recognised by their usual folder names.
    /// </summary>
    public static string? CloudFolder(string path, IEnumerable<string?> oneDriveRoots)
    {
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        foreach (var root in oneDriveRoots.Where(r => !string.IsNullOrWhiteSpace(r)))
            if (Util.PathSafety.IsInside(full, root!) || string.Equals(Path.TrimEndingDirectorySeparator(full), Path.TrimEndingDirectorySeparator(root!), StringComparison.OrdinalIgnoreCase))
                return "OneDrive";
        var parts = full.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var part in parts)
        {
            if (part.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase)) return "OneDrive";
            if (part.Equals("Dropbox", StringComparison.OrdinalIgnoreCase)) return "Dropbox";
            if (part.Equals("Google Drive", StringComparison.OrdinalIgnoreCase) || part.Equals("My Drive", StringComparison.OrdinalIgnoreCase)) return "Google Drive";
            if (part.Equals("iCloudDrive", StringComparison.OrdinalIgnoreCase) || part.Equals("iCloud Drive", StringComparison.OrdinalIgnoreCase)) return "iCloud Drive";
        }
        return null;
    }

    /// <summary>The OneDrive folders Windows names in the environment.</summary>
    public static IEnumerable<string?> OneDriveRoots() =>
        new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }.Select(Environment.GetEnvironmentVariable);

    /// <summary>
    /// Turns a DigitalProductId (registry, Windows 8 and later layout) into the 25-letter product key. Returns null when the data is too short.
    /// Digital licences without a typed key decode to the generic key of the edition, which is still the right one to show.
    /// </summary>
    public static string? DecodeProductKey(byte[]? digitalProductId)
    {
        if (digitalProductId is null || digitalProductId.Length < 67) return null;
        const string digits = "BCDFGHJKMPQRTVWXY2346789";
        const int start = 52;
        var key = new byte[15];
        Array.Copy(digitalProductId, start, key, 0, 15);
        bool win8 = ((key[14] / 6) & 1) != 0;
        key[14] = (byte)((key[14] & 0xF7) | ((win8 ? 1 : 0) & 2) * 4);
        var chars = new char[25];
        int last = 0;
        for (int i = 24; i >= 0; i--)
        {
            int current = 0;
            for (int j = 14; j >= 0; j--)
            {
                current = current * 256 ^ key[j];
                key[j] = (byte)(current / 24);
                current %= 24;
            }
            chars[i] = digits[current];
            last = current;
        }
        var text = new string(chars);
        if (win8)
        {
            // The N goes where the last remainder points (Windows 8 keys always hold one N).
            var rest = text[1..];
            text = rest[..last] + "N" + rest[last..];
        }
        if (text.All(c => c == 'B')) return null;
        return string.Join("-", Enumerable.Range(0, 5).Select(i => text.Substring(i * 5, 5)));
    }

    /// <summary>True for a key in the 5x5 form (letters and digits).</summary>
    public static bool LooksLikeKey(string? key) =>
        key is not null && key.Length == 29 && key.Split('-').Length == 5 && key.Split('-').All(p => p.Length == 5 && p.All(char.IsAsciiLetterOrDigit));

    /// <summary>Reads one exported Wi-Fi profile (netsh wlan export profile): name, security and whether the password is in it.</summary>
    public static WifiNetwork? ReadProfile(string xml, string fileName)
    {
        try
        {
            var doc = XDocument.Parse(xml);
            XNamespace ns = doc.Root?.Name.Namespace ?? XNamespace.None;
            var name = doc.Root?.Element(ns + "name")?.Value ?? doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "name")?.Value;
            if (string.IsNullOrEmpty(name)) return null;
            var auth = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "authentication")?.Value ?? "";
            var key = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "keyMaterial");
            var isPlain = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "protected")?.Value?.Equals("false", StringComparison.OrdinalIgnoreCase) == true;
            return new WifiNetwork(name, SecurityName(auth), key is not null && isPlain, fileName);
        }
        catch (System.Xml.XmlException) { return null; }
    }

    public static string SecurityName(string auth) => auth.ToUpperInvariant() switch
    {
        "OPEN" => "Open",
        "WPA2PSK" => "WPA2",
        "WPA3SAE" => "WPA3",
        "WPA2" or "WPA3ENT" or "WPA3ENT192" or "WPA" => "Work or School",
        "WPAPSK" => "WPA",
        "" => "",
        var other => other,
    };

    /// <summary>The kit's description (computer, date, edition, key), saved as Kit.xml in the ZIP.</summary>
    public static string InfoXml(string computer, DateTime made, string edition, string? key) =>
        new XDocument(new XElement("MoveToNewPc",
            new XElement("Computer", computer),
            new XElement("Made", made.ToString("o")),
            new XElement("Windows", edition),
            key is null ? null : new XElement("ProductKey", key))).ToString();

    public static string ProgramsCsvText(IEnumerable<KitProgram> programs)
    {
        var sb = new StringBuilder("Name,Publisher,Version\r\n");
        foreach (var p in programs) sb.Append($"{CsvCell.Of(p.Name)},{CsvCell.Of(p.Publisher)},{CsvCell.Of(p.Version)}\r\n");
        return sb.ToString();
    }

    /// <summary>A plain, self-contained page listing the programs, each with a web search link to find its download (opened only on click).</summary>
    public static string ProgramsHtml(string computer, DateTime made, IEnumerable<KitProgram> programs)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Programs on ").Append(WebUtility.HtmlEncode(computer))
          .Append("</title><style>body{font-family:Segoe UI,sans-serif;margin:2em;max-width:60em}table{border-collapse:collapse;width:100%}" +
                  "td,th{text-align:left;padding:.4em .6em;border-bottom:1px solid #ccc}</style></head><body>");
        sb.Append("<h1>Programs on ").Append(WebUtility.HtmlEncode(computer)).Append("</h1><p>Listed by Kodiak Cleaner on ")
          .Append(made.ToString("D")).Append(". Install the ones you still use on your new PC from their makers' own websites.</p>");
        sb.Append("<table><tr><th>Program</th><th>Maker</th><th>Version</th></tr>");
        foreach (var p in programs)
            sb.Append("<tr><td>").Append(WebUtility.HtmlEncode(p.Name)).Append("</td><td>").Append(WebUtility.HtmlEncode(p.Publisher))
              .Append("</td><td>").Append(WebUtility.HtmlEncode(p.Version)).Append("</td></tr>");
        sb.Append("</table></body></html>");
        return sb.ToString();
    }

    /// <summary>The script beside the profiles that adds every network on a PC without Kodiak Cleaner.</summary>
    public static string AddWifiScriptText() => string.Join("\r\n",
        "@echo off",
        "rem Kodiak Cleaner Move to a New PC: adds the saved Wi-Fi networks in this folder.",
        "cd /d \"%~dp0Wi-Fi\"",
        "for %%f in (*.xml) do \"%SystemRoot%\\System32\\netsh.exe\" wlan add profile filename=\"%%f\" user=current",
        "pause",
        "");

    public static string ReadMeText(bool withPasswords) => string.Join("\r\n",
        "Move to a New PC (made by Kodiak Cleaner)",
        "",
        "Open this ZIP in Kodiak Cleaner on your new PC (Move to a New PC > Open a Kit) and choose Restore Everything: it adds the Wi-Fi",
        "networks and puts back Kodiak Cleaner's settings and backups. \"Everything on This PC.html\" is the full record of the old PC (your",
        "folders, programs, startup programs, printers, drivers and more), so nothing is forgotten. Without Kodiak Cleaner: unzip it, run",
        "\"Add Wi-Fi Networks.cmd\" and open \"Everything on This PC.html\".",
        "",
        withPasswords
            ? "This kit holds your Wi-Fi passwords and Windows product key as plain text. Keep it private and delete it once you've moved."
            : "Wi-Fi passwords were left out; you'll type each one once on the new PC. The kit holds your Windows product key: keep it private.",
        "");

    /// <summary>Reads a kit ZIP back; null when it isn't one.</summary>
    public static MoveKitContents? Read(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var info = zip.GetEntry(InfoFile);
        if (info is null) return null;
        XDocument doc;
        using (var s = info.Open()) doc = XDocument.Load(s);
        var root = doc.Root!;
        var made = DateTime.TryParse(root.Element("Made")?.Value, null, System.Globalization.DateTimeStyles.RoundtripKind, out var m) ? m : DateTime.MinValue;
        var wifi = new List<WifiNetwork>();
        foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith(WifiFolder + "/", StringComparison.OrdinalIgnoreCase) && e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            using var r = new StreamReader(e.Open());
            if (ReadProfile(r.ReadToEnd(), e.Name) is { } w) wifi.Add(w);
        }
        var programs = new List<KitProgram>();
        if (zip.GetEntry(ProgramsCsv) is { } csv)
        {
            using var r = new StreamReader(csv.Open());
            foreach (var line in r.ReadToEnd().Split('\n').Skip(1).Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0))
            {
                var cells = CsvSplit(line);
                if (cells.Count >= 3) programs.Add(new KitProgram(cells[0], cells[1], cells[2]));
            }
        }
        var backups = zip.Entries.Select(e => BackupEntry(e.FullName)).OfType<(string Kind, string Inner)>()
            .GroupBy(b => b.Kind).Select(g => (g.Key, g.Count())).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
        return new MoveKitContents(root.Element("Computer")?.Value ?? "", made, root.Element("ProductKey")?.Value,
            root.Element("Windows")?.Value ?? "", wifi.OrderBy(w => w.Name, StringComparer.OrdinalIgnoreCase).ToList(), programs)
        {
            HasSettings = zip.GetEntry(SettingsEntry) is not null,
            Backups = backups,
            HasRecord = zip.GetEntry(PcRecord.PageFile) is not null,
        };
    }

    /// <summary>Splits one CSV line written by <see cref="ProgramsCsvText"/> (quotes, doubled quotes, the formula guard's leading ').</summary>
    public static List<string> CsvSplit(string line)
    {
        var cells = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else sb.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(Unguard(sb.ToString())); sb.Clear(); }
            else sb.Append(c);
        }
        cells.Add(Unguard(sb.ToString()));
        return cells;
    }

    private static string Unguard(string s) => s.Length > 1 && s[0] == '\'' && "=+-@\t\r".Contains(s[1]) ? s[1..] : s;
}

/// <summary>The Windows side of Move to a New PC: reads the key, edition, Wi-Fi profiles and programs, and adds profiles back.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class MoveKitWindows
{
    private const string CurrentVersion = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    private static string Netsh => Path.Combine(Environment.SystemDirectory, "netsh.exe");

    /// <summary>The key built into the PC's firmware (OEM PCs), else the one decoded from the registry; null when neither is there.</summary>
    public static string? ProductKey()
    {
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher("SELECT OA3xOriginalProductKey FROM SoftwareLicensingService");
            foreach (System.Management.ManagementObject o in searcher.Get())
                using (o)
                    if (o["OA3xOriginalProductKey"] is string k && MoveKit.LooksLikeKey(k)) return k;
        }
        catch (Exception e) when (e is System.Management.ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException or PlatformNotSupportedException) { }
        try
        {
            using var hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
            using var key = hklm.OpenSubKey(CurrentVersion);
            return MoveKit.DecodeProductKey(key?.GetValue("DigitalProductId") as byte[]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    /// <summary>"Windows 11 Pro 24H2".</summary>
    public static string Edition()
    {
        try
        {
            using var hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
            using var key = hklm.OpenSubKey(CurrentVersion);
            var name = key?.GetValue("ProductName") as string ?? "Windows";
            // Windows 11 still says "Windows 10" in ProductName; the build number tells them apart.
            if (int.TryParse(key?.GetValue("CurrentBuildNumber") as string, out var build) && build >= 22000) name = name.Replace("Windows 10", "Windows 11");
            return $"{name} {key?.GetValue("DisplayVersion") as string}".Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return "Windows"; }
    }

    /// <summary>Exports every saved Wi-Fi profile into <paramref name="folder"/>; passwords only with <paramref name="withPasswords"/> (needs administrator).</summary>
    public static int ExportWifi(string folder, bool withPasswords)
    {
        Directory.CreateDirectory(folder);
        Run(Netsh, ["wlan", "export", "profile", "folder=" + folder, .. withPasswords ? new[] { "key=clear" } : []], out _);
        try { return Directory.EnumerateFiles(folder, "*.xml").Count(); }
        catch (IOException) { return 0; }
    }

    /// <summary>Adds one profile for the signed-in person; true when netsh says it was added.</summary>
    public static bool AddWifi(string profileFile, out string output) =>
        Run(Netsh, ["wlan", "add", "profile", "filename=" + profileFile, "user=current"], out output) == 0;

    public static List<KitProgram> Programs() =>
        Programs_().Select(p => new KitProgram(p.Name, p.Publisher, p.Version)).ToList();

    private static List<Programs.InstalledProgram> Programs_() => KodiakCleaner.Core.Programs.ProgramInventory.List();

    private static int Run(string exe, string[] args, out string output)
    {
        output = "";
        var info = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        try
        {
            using var p = System.Diagnostics.Process.Start(info);
            if (p is null) return -1;
            var o = p.StandardOutput.ReadToEndAsync();
            var e = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(60_000)) { try { p.Kill(); } catch (InvalidOperationException) { } return -1; }
            output = o.Result + e.Result;
            return p.ExitCode;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return -1; }
    }
}
