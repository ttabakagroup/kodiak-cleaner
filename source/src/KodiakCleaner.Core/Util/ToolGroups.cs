namespace KodiakCleaner.Core.Util;

/// <summary>
/// The sidebar's tool headings and the words Find a Tool matches (clarity review, Ted 2026-12-06). With Group the Tools on
/// (Settings > Tools > Sidebar, the default), the Tools list shows these five headings A to Z, each tool under its own; inside a
/// heading the tools keep the Tools order (A to Z until dragged). Every page key that can sit in the sidebar has a heading;
/// Cleaner and Registry (default Favorites) get a Cleaning heading of their own when unpinned; Startup and Programs join a heading.
/// </summary>
public static class ToolGroups
{
    /// <summary>
    /// Shorter sidebar (audit 2026-12-24, from reviews of other cleaners: too many tools at once): the tools most people use now
    /// and then sit under More Tools, folded at first. Find a Tool still searches every tool. The same keys on Linux and Mac.
    /// </summary>
    public static readonly IReadOnlySet<string> MoreTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "archives", "boottimer", "burner", "crashwake", "driverbackup", "emptyfolders", "extensions", "fonts", "hash", "integrity",
        "largefiles", "movepc", "network", "optimize", "recovery", "rename", "resources", "rightclick", "sectors", "services",
        "tasks", "updatehistory", "usbwriter", "virtualdrives", "windowsimage", "windowsupdate",
    };

    public static bool InMore(string key) => MoreTools.Contains(key);

    public const string Backup = "Backup and Moving";
    public const string Discs = "Discs and Images";
    public const string Drives = "Drives";
    public const string Files = "Files and Space";
    public const string Privacy = "Privacy and Security";
    public const string Programs = "Programs and Apps";
    public const string Repair = "Repair and History";
    public const string Speed = "Speed and Startup";
    public const string Cleaning = "Cleaning";

    /// <summary>Headings A to Z, as the sidebar shows them.</summary>
    public static readonly string[] Order = { Backup, Cleaning, Discs, Drives, Files, Privacy, Programs, Repair, Speed };

    /// <summary>
    /// Page key to heading. Audit 2026-12-15 (Ted: "proceed with all"): Privacy Switches left Cleaning, and programs, backups and
    /// privacy tools got headings of their own instead of sitting under Repair and History. Linux and Mac use the same headings.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> ByKey = new Dictionary<string, string>
    {
        ["driverbackup"] = Backup, ["movepc"] = Backup, ["restore"] = Backup,
        ["checkup"] = Cleaning, ["cleaner"] = Cleaning, ["registry"] = Cleaning,
        ["archives"] = Discs, ["burner"] = Discs, ["usbwriter"] = Discs, ["virtualdrives"] = Discs, ["windowsimage"] = Discs,
        ["optimize"] = Drives, ["drivehealth"] = Drives, ["wiper"] = Drives, ["integrity"] = Drives, ["sectors"] = Drives,
        ["disk"] = Files, ["duplicates"] = Files, ["recovery"] = Files, ["emptyfolders"] = Files, ["hash"] = Files, ["largefiles"] = Files, ["rename"] = Files,
        ["privacyswitches"] = Privacy, ["shredder"] = Privacy,
        ["apps"] = Programs, ["extensions"] = Programs, ["fonts"] = Programs, ["programs"] = Programs, ["rightclick"] = Programs,
        ["crashwake"] = Repair, ["drivers"] = Repair, ["network"] = Repair, ["troubleshoot"] = Repair, ["updatehistory"] = Repair, ["windowsupdate"] = Repair,
        ["boottimer"] = Speed, ["services"] = Speed, ["startup"] = Speed, ["resources"] = Speed, ["tasks"] = Speed, ["taskmanager"] = Speed,
    };

    /// <summary>Extra words Find a Tool matches besides the page's own name (what people call the job).</summary>
    public static readonly IReadOnlyDictionary<string, string> Keywords = new Dictionary<string, string>
    {
        ["checkup"] = "check health scan problems slow overview status home everything",
        ["cleaner"] = "junk temp temporary cache browser cookies history space clean",
        ["registry"] = "registry fix errors broken entries",
        ["startup"] = "startup start boot slow login sign-in autorun",
        ["programs"] = "programs apps uninstall remove software installed",
        ["archives"] = "zip 7z rar tar iso extract compress archive unzip open image",
        ["boottimer"] = "boot slow start startup time how long",
        ["extensions"] = "browser extensions add-ons addons plugins chrome edge firefox",
        ["optimize"] = "defrag defragment trim ssd speed optimize",
        ["burner"] = "burn cd dvd blu-ray disc audio",
        ["disk"] = "space full drive usage what takes treemap size",
        ["drivehealth"] = "drive health smart failing failure dying replace hard disk ssd nvme temperature wear bad sectors self test surface",
        ["wiper"] = "wipe erase shred secure delete sell give away free space",
        ["drivers"] = "driver graphics gpu nvidia amd intel realtek sound display",
        ["duplicates"] = "duplicate copies same identical similar photos pictures",
        ["emptyfolders"] = "empty folders",
        ["fonts"] = "fonts typefaces installed remove preview text letters",
        ["crashwake"] = "crash blue screen bsod restart reboot shutdown sleep wake woke up won't sleep stays awake power event log",
        ["troubleshoot"] = "troubleshoot diagnose diagnostics why problem cause event log logs sleep won't sleep power network drops disconnects wi-fi wifi driver blue screen crash restart freeze hardware",
        ["driverbackup"] = "driver backup save restore export reinstall fresh install",
        ["shredder"] = "shred shredder secure delete erase permanently file can't be recovered",
        ["movepc"] = "move new pc computer transfer migrate wi-fi wifi passwords product key programs list",
        ["network"] = "network internet wi-fi wifi connection dns reset winsock ip repair no internet offline",
        ["recovery"] = "recover undelete restore deleted files recycle bin emptied lost",
        ["hash"] = "hash checksum sha md5 verify download",
        ["integrity"] = "sfc dism chkdsk repair check health errors memory test",
        ["largefiles"] = "large big biggest files space",
        ["rename"] = "rename bulk batch files names",
        ["resources"] = "cpu processor memory ram disk gpu usage history watch",
        ["rightclick"] = "right-click context menu shell extensions entries cluttered show more options explorer slow",
        ["services"] = "services background service start stop disable manual automatic slow",
        ["tasks"] = "scheduled tasks task scheduler",
        ["sectors"] = "sector hex raw disk bytes",
        ["restore"] = "restore point system restore undo snapshot",
        ["taskmanager"] = "task manager processes end kill running network locked files",
        ["privacyswitches"] = "privacy tracking telemetry diagnostic ads advertising location recall activity history suggestions tips bing hosts file block website domain redirect dns",
        ["apps"] = "apps built-in store bloat bloatware remove preinstalled xbox weather news update updates upgrade new version outdated winget programs",
        ["updatehistory"] = "updates windows update installed history versions",
        ["windowsupdate"] = "windows update repair fix stuck failed error download install softwaredistribution catroot2 reset services 0x80070002 dism",
        ["usbwriter"] = "usb bootable flash stick iso linux windows install clone",
        ["virtualdrives"] = "mount iso vhd vhdx virtual drive",
        ["windowsimage"] = "wim esd swm dism windows image editions",
    };

    /// <summary>The heading for a page key ("" when it has none).</summary>
    public static string For(string key) => ByKey.TryGetValue(key, out var g) ? g : "";

    /// <summary>The heading's place in <see cref="Order"/> (unknown headings last).</summary>
    public static int Rank(string group)
    {
        int i = Array.IndexOf(Order, group);
        return i < 0 ? Order.Length : i;
    }

    /// <summary>
    /// True when every word typed starts a word of the page's name or its <see cref="Keywords"/> (case ignored), so "dup" finds
    /// Duplicate Finder and "slow start" finds Boot Timer and Startup. An empty query matches everything.
    /// </summary>
    public static bool Matches(string key, string title, string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var words = Split(title + " " + (Keywords.TryGetValue(key, out var k) ? k : "") + " " + For(key));
        return Split(query).All(q => words.Any(w => w.StartsWith(q, StringComparison.OrdinalIgnoreCase)));
    }

    private static string[] Split(string text) =>
        text.Split(new[] { ' ', '-', ',', '.', '/' }, StringSplitOptions.RemoveEmptyEntries);
}
