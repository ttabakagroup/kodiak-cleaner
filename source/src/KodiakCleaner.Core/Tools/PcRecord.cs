using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools;

/// <summary>One of the person's own folders (Desktop, Documents...): where it is and how much is in it.</summary>
public sealed record RecordFolder(string Name, string Path, long Bytes, int Files, string? Cloud = null);

/// <summary>A program that starts with Windows.</summary>
public sealed record RecordStartup(string Name, string Command, string Where, bool Enabled);

/// <summary>A scheduled task that isn't Windows' own.</summary>
public sealed record RecordTask(string Name, string Folder, string Runs, string When);

/// <summary>A service that isn't Windows' own.</summary>
public sealed record RecordService(string Name, string Start, string Program);

/// <summary>A driver that came from another maker than Microsoft.</summary>
public sealed record RecordDriver(string Name, string Maker, string Version, string Kind);

/// <summary>A printer, and whether it's the one Windows prints to unless told otherwise.</summary>
public sealed record RecordPrinter(string Name, string Port, bool IsDefault);

/// <summary>A drive letter that points at a shared folder on another computer.</summary>
public sealed record RecordNetworkDrive(string Letter, string Path);

/// <summary>A browser extension.</summary>
public sealed record RecordExtension(string Browser, string Name, string Version);

/// <summary>A font that someone added (not one Windows came with).</summary>
public sealed record RecordFont(string Name, string File);

/// <summary>Everything the record lists. Any list that couldn't be read is simply empty, and <see cref="Missing"/> says which.</summary>
public sealed class PcRecordInput
{
    public string Computer { get; init; } = "";
    public DateTime Made { get; init; }
    public string Windows { get; init; } = "";
    public bool KeyInKit { get; init; }
    public bool PasswordsInKit { get; init; }
    public IReadOnlyList<RecordFolder> Folders { get; init; } = [];
    public IReadOnlyList<KitProgram> Programs { get; init; } = [];
    public IReadOnlyList<RecordStartup> Startup { get; init; } = [];
    public IReadOnlyList<RecordTask> Tasks { get; init; } = [];
    public IReadOnlyList<RecordService> Services { get; init; } = [];
    public IReadOnlyList<RecordDriver> Drivers { get; init; } = [];
    public IReadOnlyList<RecordPrinter> Printers { get; init; } = [];
    public IReadOnlyList<RecordNetworkDrive> NetworkDrives { get; init; } = [];
    public IReadOnlyList<WifiNetwork> Wifi { get; init; } = [];
    public IReadOnlyList<RecordExtension> Extensions { get; init; } = [];
    public IReadOnlyList<RecordFont> Fonts { get; init; } = [];
    /// <summary>System Information's facts (processor, memory, drives...), shown under Hardware.</summary>
    public IReadOnlyList<SystemFact> Hardware { get; init; } = [];
    /// <summary>Kodiak Cleaner's own backups carried in the kit: kind and file count.</summary>
    public IReadOnlyList<(string Kind, int Files)> KodiakBackups { get; init; } = [];
    public bool KodiakSettings { get; init; }
    /// <summary>Lists that couldn't be read ("Scheduled Tasks"), named in Start Here so an empty section isn't mistaken for "none".</summary>
    public IReadOnlyList<string> Missing { get; init; } = [];
}

/// <summary>
/// Everything on This PC (Ted, 2026-12-17: "a static report ... when moving to a new PC, we need a record of everything"): one page
/// in every Move to a New PC kit that lists what the old PC had, so nothing is forgotten on the new one: your folders and how big they
/// are, programs, what started with Windows, scheduled tasks and services from other makers, drivers, printers, network drives, Wi-Fi
/// networks, browser extensions, fonts you added, the hardware, and which Kodiak Cleaner backups the kit carries. It's built from the
/// same facts System Information exports, so it opens in any browser with no scripts and nothing online. Never holds a password or the
/// product key itself (those stay in the kit's own files, when asked for).
/// </summary>
public static class PcRecord
{
    public const string PageFile = "Everything on This PC.html";
    public const string TextFile = "Everything on This PC.txt";

    public const string StartHere = "Start Here", YourFiles = "Your Files", ProgramsGroup = "Programs", StartupGroup = "Startup Programs",
        TasksGroup = "Scheduled Tasks", ServicesGroup = "Services", DriversGroup = "Drivers", PrintersGroup = "Printers",
        NetworkDrivesGroup = "Network Drives", WifiGroup = "Wi-Fi Networks", ExtensionsGroup = "Browser Extensions", FontsGroup = "Fonts You Added",
        HardwareGroup = "Hardware", KodiakGroup = "Kodiak Cleaner";

    /// <summary>The page's sections in order: what to do first, then what you'll miss most, then the details.</summary>
    public static readonly string[] Groups =
        [StartHere, YourFiles, ProgramsGroup, StartupGroup, TasksGroup, ServicesGroup, DriversGroup, PrintersGroup, NetworkDrivesGroup,
         WifiGroup, ExtensionsGroup, FontsGroup, HardwareGroup, KodiakGroup];

    public static string Title(string computer) => $"Everything on {computer}";

    public static List<SystemFact> Facts(PcRecordInput r)
    {
        var f = new List<SystemFact>();
        void Add(string group, string name, string value, string item = "") => f.Add(new SystemFact(group, name, value, item));
        static string Count(int n, string one, string many) => $"{n:N0} {(n == 1 ? one : many)}";

        // Start Here: a checklist, so the record says what to do and not only what there was.
        Add(StartHere, "Computer", r.Computer);
        Add(StartHere, "Windows", r.Windows);
        Add(StartHere, "Made", r.Made.ToString("dddd, d MMMM yyyy, HH:mm"));
        long fileBytes = r.Folders.Sum(x => x.Bytes);
        Add(StartHere, "1. Copy Your Files", r.Folders.Count == 0 ? "Your folders couldn't be read."
            : $"{ByteSize.Format(fileBytes)} in {Count(r.Folders.Count, "folder", "folders")} (see Your Files). The kit doesn't hold your files: copy them with an external drive or let OneDrive bring them.");
        Add(StartHere, "2. Reinstall Your Programs", $"{Count(r.Programs.Count, "program", "programs")} (see Programs). Install the ones you still use from their makers' websites.");
        Add(StartHere, "3. Wi-Fi", r.Wifi.Count == 0 ? "No saved Wi-Fi networks."
            : $"{Count(r.Wifi.Count, "network", "networks")}{(r.PasswordsInKit ? " with their passwords" : " (passwords left out)")}. Open the kit in Kodiak Cleaner on the new PC to add them.");
        Add(StartHere, "4. Windows Licence", r.KeyInKit ? "Your product key is in the kit; Kodiak Cleaner shows it when you open the kit." : r.Missing.Contains("Product Key") ? "The product key couldn't be read. Most new PCs activate by themselves; check Settings > System > Activation there."
            : "The product key was left out of this kit.");
        Add(StartHere, "5. Printers and Network Drives", $"{Count(r.Printers.Count, "printer", "printers")} and {Count(r.NetworkDrives.Count, "network drive", "network drives")} to set up again.");
        if (r.KodiakSettings || r.KodiakBackups.Count > 0)
            Add(StartHere, "6. Kodiak Cleaner", "Your Kodiak Cleaner settings and backups are in the kit. Open the kit on the new PC and choose Restore Everything.");
        if (r.Missing.Count > 0) Add(StartHere, "Couldn't Be Read", string.Join(", ", r.Missing) + ". Those sections are empty for that reason, not because there were none.");

        foreach (var d in r.Folders)
            Add(YourFiles, d.Name, $"{ByteSize.Format(d.Bytes)}, {Count(d.Files, "file", "files")}{(d.Cloud is null ? "" : $", backed up to {d.Cloud}")} ({d.Path})");
        if (r.Folders.Count == 0) Add(YourFiles, "None", "Your folders couldn't be read.");

        foreach (var p in r.Programs.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
            Add(ProgramsGroup, p.Name, Join(p.Publisher, p.Version.Length > 0 ? "version " + p.Version : ""));
        if (r.Programs.Count == 0) Add(ProgramsGroup, "None", "No programs were found.");

        foreach (var s in r.Startup.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
            Add(StartupGroup, s.Name, Join(s.Enabled ? "On" : "Off", s.Where, s.Command));
        if (r.Startup.Count == 0) Add(StartupGroup, "None", "Nothing else starts with Windows.");

        foreach (var t in r.Tasks.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
            Add(TasksGroup, t.Name, Join(t.When, t.Runs, t.Folder));
        if (r.Tasks.Count == 0) Add(TasksGroup, "None", "No scheduled tasks from other makers.");

        foreach (var s in r.Services.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
            Add(ServicesGroup, s.Name, Join(s.Start, s.Program));
        if (r.Services.Count == 0) Add(ServicesGroup, "None", "No services from other makers.");

        foreach (var d in r.Drivers.OrderBy(d => d.Kind, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            Add(DriversGroup, d.Name, Join(d.Maker, d.Version.Length > 0 ? "version " + d.Version : "", d.Kind));
        if (r.Drivers.Count == 0) Add(DriversGroup, "None", "No drivers from other makers.");

        foreach (var p in r.Printers.OrderByDescending(p => p.IsDefault).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
            Add(PrintersGroup, p.Name, Join(p.IsDefault ? "Default printer" : "", p.Port));
        if (r.Printers.Count == 0) Add(PrintersGroup, "None", "No printers.");

        foreach (var d in r.NetworkDrives.OrderBy(d => d.Letter, StringComparer.OrdinalIgnoreCase))
            Add(NetworkDrivesGroup, d.Letter, d.Path);
        if (r.NetworkDrives.Count == 0) Add(NetworkDrivesGroup, "None", "No network drives.");

        // Names and security only: a password never goes on this page, even when the kit carries it.
        foreach (var w in r.Wifi.OrderBy(w => w.Name, StringComparer.OrdinalIgnoreCase))
            Add(WifiGroup, w.Name, Join(w.Security, w.HasPassword ? "password in the kit" : "password not in the kit"));
        if (r.Wifi.Count == 0) Add(WifiGroup, "None", "No saved Wi-Fi networks.");

        foreach (var e in r.Extensions.OrderBy(e => e.Browser, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
            Add(ExtensionsGroup, e.Name, Join(e.Version.Length > 0 ? "version " + e.Version : ""), e.Browser);
        if (r.Extensions.Count == 0) Add(ExtensionsGroup, "None", "No browser extensions found.");

        foreach (var x in r.Fonts.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            Add(FontsGroup, x.Name, x.File);
        if (r.Fonts.Count == 0) Add(FontsGroup, "None", "No fonts added.");

        foreach (var h in r.Hardware)
            Add(HardwareGroup, h.Name, h.Value, h.Item.Length > 0 ? $"{h.Group}: {h.Item}" : h.Group);
        if (r.Hardware.Count == 0) Add(HardwareGroup, "None", "The hardware couldn't be read.");

        Add(KodiakGroup, "Settings", r.KodiakSettings ? "In the kit" : "Not in the kit");
        foreach (var (kind, files) in r.KodiakBackups) Add(KodiakGroup, kind, Count(files, "file", "files"));
        return f;
    }

    private static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
}
