namespace KodiakCleaner.Core.Util;

/// <summary>
/// A command for every tool (Ted, 2026-12-06: "all features and tools should also be accessible via the command line, each tool has
/// a CLI option or argument"). Each tool's command is its --page= key: <c>KodiakCleaner.exe /KEY [what to do] [targets] [/options]</c>.
/// With nothing after the key a tool only looks (lists or reports); anything that changes the PC is a word you type (on, off, remove...),
/// and the same safety rules as the window apply (backups first, Windows' own entries refused, the Recycle Bin for files).
/// </summary>
public static partial class CommandLineHelp
{
    /// <summary>The page keys whose commands are the switches above (/clean, /registry, /uninstall, /updatehistory).</summary>
    public static readonly IReadOnlyDictionary<string, string> PagesRunBySwitch = new Dictionary<string, string>
    {
        ["cleaner"] = "clean",
        ["programs"] = "uninstall",
        ["registry"] = "registry",
        ["updatehistory"] = "updatehistory",
    };

    /// <summary>The tool commands, A to Z by key.</summary>
    public static readonly IReadOnlyList<CliSwitch> Tools = new CliSwitch[]
    {
        new("apps", new[]
            {
                "KodiakCleaner.exe /apps [list]",
                "KodiakCleaner.exe /apps remove \"App Name\"",
                "KodiakCleaner.exe /apps updates",
                "KodiakCleaner.exe /apps update ID|all",
            },
            new[]
            {
                "Apps and Updates. On its own (or list) it lists the Microsoft Store apps that came with Windows, with the ones worth keeping marked.",
                "remove takes a Store app off for this account (by its name or package name); the Microsoft Store can put it back.",
                "updates lists the programs that have a newer version, from Windows Package Manager (winget); update installs one (by its winget ID) or all of them. These two only work once Apps and Updates' Program Updates is turned on, because winget looks the versions up online.",
            },
            "KodiakCleaner.exe /apps updates"),
        new("archives", new[]
            {
                "KodiakCleaner.exe /archives list FILE",
                "KodiakCleaner.exe /archives extract FILE [/to:FOLDER] [/overwrite] [/password:TEXT]",
                "KodiakCleaner.exe /archives create NEW-FILE FILE-OR-FOLDER [...]",
            },
            new[]
            {
                "Archives and Discs. list shows what's inside a ZIP, 7Z, RAR, TAR, CAB, ISO, VHD(X) or Windows image; extract copies everything out (into a folder named after the file, beside it, unless /to: says where; files already there are kept unless /overwrite).",
                "create makes a ZIP, TAR, TAR.GZ or ISO (from the new file's extension) from the files and folders listed.",
            },
            "KodiakCleaner.exe /archives extract \"C:\\Downloads\\photos.zip\" /to:\"C:\\Photos\""),
        new("boottimer", new[] { "KodiakCleaner.exe /boottimer" },
            new[] { "Boot Timer: how long the last timed start took and what slowed it down, slowest first. Time a start from the Boot Timer page (it needs a restart)." },
            "KodiakCleaner.exe /boottimer"),
        new("builtinapps", new[] { "KodiakCleaner.exe /builtinapps [list]", "KodiakCleaner.exe /builtinapps remove \"App Name\"" },
            new[] { "Built-In Apps: the same as /apps list and /apps remove." },
            "KodiakCleaner.exe /builtinapps"),
        new("burner", new[]
            {
                "KodiakCleaner.exe /burner [list]",
                "KodiakCleaner.exe /burner burn IMAGE.iso [/drive:E:] [/erase]",
                "KodiakCleaner.exe /burner erase [/drive:E:] [/full]",
                "KodiakCleaner.exe /burner eject [/drive:E:]",
            },
            new[]
            {
                "Disc Burner. On its own it lists the disc drives and the disc in each.",
                "burn writes a disc image to the disc (/erase clears a rewritable disc first); erase clears a rewritable disc (/full for every sector). /drive: picks the drive when there's more than one.",
            },
            "KodiakCleaner.exe /burner burn \"C:\\Images\\backup.iso\" /drive:E:"),
        new("checkup", new[] { "KodiakCleaner.exe /checkup" },
            new[] { "Check My PC: free space, the last cleaning, startup programs, restore points, the Recycle Bin, restarts and the battery, each Good, Notice or Warning. Nothing is changed. Exit code 1 when something needs a look." },
            "KodiakCleaner.exe /checkup"),
        new("crashwake", new[] { "KodiakCleaner.exe /crashwake [/days:N] [/all]" },
            new[] { "Crash and Wake History: crashes, unexpected restarts, sleep and wake from Windows' event logs in the last 30 days (or /days:), each with what to try. /all adds the routine entries." },
            "KodiakCleaner.exe /crashwake /days:7"),
        new("disk", new[] { "KodiakCleaner.exe /disk [FOLDER-OR-DRIVE] [/top:N]" },
            new[] { "Disk Analyzer: the biggest folders and files under a folder or drive (the Windows drive when none is named), and how much each kind of file takes. /top: sets how many of each to list (20 unless you say)." },
            "KodiakCleaner.exe /disk D:\\ /top:30"),
        new("driverbackup", new[] { "KodiakCleaner.exe /driverbackup [list]", "KodiakCleaner.exe /driverbackup backup [/to:FOLDER]", "KodiakCleaner.exe /driverbackup oldversions" },
            new[] { "Driver Backup: every driver that didn't come with Windows. backup copies them all with Windows' own pnputil into Backups\\Drivers (or /to:), with a list and Restore Drivers.cmd; needs administrator rights. oldversions lists the older copies of drivers no device uses (Remove Old Versions in the window backs them up and removes them)." },
            "KodiakCleaner.exe /driverbackup backup /to:E:\\Drivers"),
        new("drivers", new[] { "KodiakCleaner.exe /drivers [/vendor:nvidia|amd|intel|realtek]" },
            new[] { "Driver Cleaner: the graphics and Realtek audio driver packages Windows keeps, marking the ones in use. Removing drivers stays in the window, because it's best done in Safe Mode with a restart." },
            "KodiakCleaner.exe /drivers /vendor:nvidia"),
        new("duplicates", new[] { "KodiakCleaner.exe /duplicates FOLDER [FOLDER...] [/min:SIZE] [/samename] [/hidden] [/recycle]" },
            new[]
            {
                "Duplicate Finder: files with exactly the same contents, in sets, biggest first, with the copy it would keep (the oldest, or the one with the plainest name). /min: skips small files (1KB, 10MB...); /samename counts only files with the same name too.",
                "/recycle sends every other copy to the Recycle Bin and keeps one of each set. Windows, program folders and AppData are never searched.",
            },
            "KodiakCleaner.exe /duplicates \"C:\\Users\\Alex\\Pictures\" /min:100KB"),
        new("emptyfolders", new[] { "KodiakCleaner.exe /emptyfolders FOLDER [FOLDER...] [/recycle]" },
            new[] { "Empty Folders: folders with nothing in them. /recycle sends them to the Recycle Bin. Windows, program folders and AppData are never searched, and Desktop, Documents and the other Windows folders are never removed." },
            "KodiakCleaner.exe /emptyfolders D:\\Projects /recycle"),
        new("extensions", new[] { "KodiakCleaner.exe /extensions [/browser:name]" },
            new[] { "Browser Extensions: every extension in the Chromium and Firefox browsers on this PC, with its browser, profile, version and whether it's on or blocked. /browser: shows one browser. Remove extensions from the browser's own Extensions page." },
            "KodiakCleaner.exe /extensions /browser:edge"),
        new("fonts", new[] { "KodiakCleaner.exe /fonts [list] [/windows]", "KodiakCleaner.exe /fonts remove \"Font Name\"" },
            new[] { "Fonts: the fonts you added (/windows lists Windows' own too). remove takes an added font off (its registry entry is backed up, the file goes to the Recycle Bin); Windows' own fonts are never removed." },
            "KodiakCleaner.exe /fonts"),
        new("hash", new[] { "KodiakCleaner.exe /hash FILE [FILE...] [/algorithm:md5|sha1|sha256|sha384|sha512|all] [/verify:HASH-OR-LIST-FILE] [/save]" },
            new[]
            {
                "Hash Checker: the SHA-256 of each file (or the one /algorithm: names, or all five).",
                "/verify: checks the files against a hash you paste or a checksum file (SHA256SUMS, .sha256...); exit code 1 when one doesn't match. /save writes a .sha256 (or matching) file beside each.",
            },
            "KodiakCleaner.exe /hash ubuntu.iso /verify:SHA256SUMS"),
        new("hosts", new[]
            {
                "KodiakCleaner.exe /hosts [list]",
                "KodiakCleaner.exe /hosts block SITE",
                "KodiakCleaner.exe /hosts add ADDRESS SITE",
                "KodiakCleaner.exe /hosts on|off|remove SITE",
            },
            new[]
            {
                "Hosts File Editor (in Privacy Switches). On its own it lists the entries. block points a site at 0.0.0.0 so nothing on this PC reaches it; add points it at an address you choose; on, off and remove change the entries for that site.",
                "The old file is saved to Backups\\Hosts File first and Windows' name cache is flushed. Changing it needs administrator rights.",
            },
            "KodiakCleaner.exe /hosts block ads.example.com"),
        new("integrity", new[]
            {
                "KodiakCleaner.exe /integrity sfc [/repair]",
                "KodiakCleaner.exe /integrity dism [/repair]",
                "KodiakCleaner.exe /integrity chkdsk [DRIVE:] [/repair] [/badsectors]",
            },
            new[]
            {
                "Integrity Check with Windows' own tools: sfc checks Windows' files, dism checks the store they're repaired from, chkdsk checks a drive's file system (the Windows drive unless you name one).",
                "Each only checks unless /repair is added; a repair of a drive in use waits for the next restart. The output is saved to Reports\\Integrity Check. Needs administrator rights. Exit code 1 when problems are found.",
            },
            "KodiakCleaner.exe /integrity sfc /repair"),
        new("largefiles", new[] { "KodiakCleaner.exe /largefiles [FOLDER-OR-DRIVE] [/min:SIZE] [/top:N]" },
            new[] { "Large Files: the biggest files under a folder or drive (your user folder when none is named), 100 MB and up unless /min: says otherwise, biggest first (/top:, 100 unless you say). Windows, program folders and hidden files are skipped." },
            "KodiakCleaner.exe /largefiles D:\\ /min:1GB"),
        new("movepc", new[] { "KodiakCleaner.exe /movepc make [ZIP or FOLDER] [/nopasswords] [/nokey] [/nokodiak] [/keep:N]" },
            new[] { "Move to a New PC: saves one ZIP with Everything on This PC (the full record: folders, programs, startup programs, tasks, services, drivers, printers and more), your Wi-Fi networks (passwords need administrator rights; /nopasswords leaves them out), the Windows product key (/nokey leaves it out) and Kodiak Cleaner's settings and backups (/nokodiak leaves them out). Give a folder (or nothing, for Save Kits To) to save a dated kit there and keep the newest /keep:N. Open it on the new PC with --page=movepc and choose Restore Everything." },
            "KodiakCleaner.exe /movepc make \"D:\\Move Kit.zip\""),
        new("network", new[] { "KodiakCleaner.exe /network [list]", "KodiakCleaner.exe /network test", "KodiakCleaner.exe /network repair [/steps:dns,renew,winsock,tcpip,proxy,adapters,full]" },
            new[] { "Network Repair: each adapter's status, address, router and DNS. test checks the connection step by step (adapter, address, router, DNS, website names, the internet, proxy). repair runs Windows' own fixes (clear the DNS cache, new address, Winsock and TCP/IP reset; /steps: picks), backing up the settings first." },
            "KodiakCleaner.exe /network repair"),
        new("optimize", new[] { "KodiakCleaner.exe /optimize [list]", "KodiakCleaner.exe /optimize analyze DRIVE:", "KodiakCleaner.exe /optimize run DRIVE:|all" },
            new[] { "Defrag and TRIM with Windows' own optimizer: list shows each drive and what it gets (defragment for hard drives, TRIM for SSDs); analyze says how fragmented a hard drive is; run optimizes a drive or every one. Needs administrator rights." },
            "KodiakCleaner.exe /optimize run all"),
        new("privacyswitches", new[] { "KodiakCleaner.exe /privacyswitches [list]", "KodiakCleaner.exe /privacyswitches on|off ID|all" },
            new[] { "Privacy Switches: each switch with its ID and whether it's on. on picks the private choice, off puts Windows' default back; each change is backed up to a .reg file first. Switches marked Everyone need administrator rights." },
            "KodiakCleaner.exe /privacyswitches on stop-tailored-experiences"),
        new("programupdates", new[] { "KodiakCleaner.exe /programupdates [list]", "KodiakCleaner.exe /programupdates update ID|all" },
            new[] { "Program Updates: the same as /apps updates and /apps update." },
            "KodiakCleaner.exe /programupdates update all"),
        new("recovery", new[] { "KodiakCleaner.exe /recovery DRIVE [/all]" },
            new[] { "Deleted File Recovery: deleted files still listed on an NTFS, FAT32 or exFAT drive, with their chance of coming back (/all adds overwritten ones); needs administrator rights. Recovering is done in the window, onto another drive." },
            "KodiakCleaner.exe /recovery D:"),
        new("rename", new[]
            {
                "KodiakCleaner.exe /rename FOLDER [/pattern:TEXT] [/find:TEXT] [/replace:TEXT] [/regex] [/matchcase] [/case:lower|upper|title|sentence] [/start:N] [/digits:N] [/order:name|modified|created|size] [/filter:jpg,png] [/subfolders] [/apply]",
                "KodiakCleaner.exe /rename undo",
            },
            new[]
            {
                "Mass Rename: shows what the files in a folder would be called; nothing changes until /apply. The pattern takes the same tokens as the window ({name}, {num}, {modified}, {taken}, {ext}...); /find: and /replace: change text in the names (/regex for a regular expression); /filter: takes only some kinds of file; /subfolders takes the files in folders inside it too.",
                "undo puts the last renaming back.",
            },
            "KodiakCleaner.exe /rename \"C:\\Photos\\Trip\" /pattern:\"Trip {num}\" /digits:3 /apply"),
        new("resources", new[] { "KodiakCleaner.exe /resources [/seconds:N] [/top:N] [/sort:cpu|memory|disk]" },
            new[] { "Resource Watch: watches for a few seconds (5 unless /seconds: says) and lists the programs using the most processor (or memory or disk, with /sort:), top 15 unless /top: says. Its history and limits are on the page." },
            "KodiakCleaner.exe /resources /seconds:30"),
        new("restore", new[] { "KodiakCleaner.exe /restore [list]", "KodiakCleaner.exe /restore create [\"Description\"]" },
            new[] { "System Restore: list shows the restore points; create makes a new one now (Windows makes at most one a day unless Kodiak Cleaner asks). Needs administrator rights." },
            "KodiakCleaner.exe /restore create \"Before the driver update\""),
        new("rightclick", new[] { "KodiakCleaner.exe /rightclick [list] [/windows]", "KodiakCleaner.exe /rightclick on|off \"Entry Name\"" },
            new[] { "Right-Click Menu Cleanup: the commands and add-ons programs put on the right-click menus (/windows adds Windows' own). off hides one, on brings it back; each change is backed up to a .reg file first. Explorer shows the change once it restarts." },
            "KodiakCleaner.exe /rightclick off \"Add to VLC playlist\""),
        new("sectors", new[] { "KodiakCleaner.exe /sectors DISK-NUMBER|FILE [/sector:N] [/count:N]" },
            new[] { "Sector Viewer: the bytes of one sector (or /count: sectors) of a disk or image file, in hex, with what it is (MBR, GPT, boot sector...). It only reads. A disk needs administrator rights." },
            "KodiakCleaner.exe /sectors 1 /sector:0"),
        new("services", new[]
            {
                "KodiakCleaner.exe /services [list] [/windows]",
                "KodiakCleaner.exe /services start|stop|restart NAME",
                "KodiakCleaner.exe /services set NAME automatic|delayed|manual|disabled",
            },
            new[] { "Services: the services programs added (/windows adds Windows' own), with their start type and whether they run. start, stop, restart and set change one (by its name or display name); set backs up the old start type to a .reg file first. The services Windows can't do without are never changed. Needs administrator rights." },
            "KodiakCleaner.exe /services set \"Google Update Service\" manual"),
        new("shredder", new[] { "KodiakCleaner.exe /shredder PATH [PATH...]" },
            new[] { "File Shredder: how many files and how much each path would shred, or why it can't be. Shredding can't be undone, so it's done in the window (--shred=PATH adds a path)." },
            "KodiakCleaner.exe /shredder \"C:\\Users\\Alex\\Old Taxes\""),
        new("startup", new[] { "KodiakCleaner.exe /startup [list]", "KodiakCleaner.exe /startup on|off|remove \"Entry Name\"" },
            new[] { "Startup: what starts with Windows, on or off. off stops one from starting (it stays listed), on starts it again, remove deletes it after backing it up (Startup's History can put it back). Entries for every account need administrator rights." },
            "KodiakCleaner.exe /startup off \"Spotify\""),
        new("sysinfo", new[] { "KodiakCleaner.exe /sysinfo [summary|all] [/save[:html|text|csv]] [/open]" },
            new[] { "System Information: the Summary of your PC's hardware and Windows; all adds the Advanced details (serial numbers, network, memory slots...). /save writes the full report to the Reports folder (HTML unless you say), and /open opens it." },
            "KodiakCleaner.exe /sysinfo /save /open"),
        new("taskmanager", new[] { "KodiakCleaner.exe /taskmanager [list] [/top:N]", "KodiakCleaner.exe /taskmanager end NAME|PID" },
            new[] { "Task Manager: the running programs with their memory, biggest first (all of them unless /top: says). end closes a program by its process ID or name (every copy of it); Windows' own critical processes are never ended." },
            "KodiakCleaner.exe /taskmanager end notepad.exe"),
        new("tasks", new[]
            {
                "KodiakCleaner.exe /tasks [list] [/windows]",
                "KodiakCleaner.exe /tasks on|off|backup|delete \"\\Folder\\Task\"",
                "KodiakCleaner.exe /tasks restore \"\\Folder\\Task\"",
            },
            new[] { "Scheduled Tasks: the tasks programs added (/windows adds Windows' own) with what they run and when. on and off turn one on or off, backup saves it to Backups\\Scheduled Tasks, delete backs it up and then deletes it, restore puts the newest backup of it back. Tasks are named by their full path or, when only one has it, their name." },
            "KodiakCleaner.exe /tasks off \"\\GoogleUpdateTaskMachineUA\""),
        new("troubleshoot", new[] { "KodiakCleaner.exe /troubleshoot [/days:N] [/power|/network|/crashes] [/all]" },
            new[] { "Troubleshooter: reads Windows' logs from the last 7 days (or /days:) and says whether the trouble is sleep and power, the network, a driver or the hardware, with the entries behind it and what to try, and whether the PC really goes to sleep. /power (power and sleep trouble: sudden power loss, the power button held, a flat battery, not sleeping; /sleep works too), /network or /crashes puts that problem first; /all lists the routine entries too. Nothing is changed. Exit code 1 when a likely cause was found." },
            "KodiakCleaner.exe /troubleshoot /network"),
        new("usbwriter", new[] { "KodiakCleaner.exe /usbwriter [/all]" },
            new[] { "USB Writer: the USB drives it can write to, with their size (/all adds the other drives it may write to, as Show Non-USB Drives does). Writing an image wipes the whole drive, so it stays in the window with its checks." },
            "KodiakCleaner.exe /usbwriter"),
        new("virtualdrives", new[] { "KodiakCleaner.exe /virtualdrives [list]", "KodiakCleaner.exe /virtualdrives mount IMAGE [/readonly]", "KodiakCleaner.exe /virtualdrives unmount IMAGE|DRIVE:" },
            new[] { "Virtual Drives: the ISO, VHD and VHDX files open as drives. mount opens one as a drive (ISO files are always read-only) and prints its letter; unmount closes it again. VHD and VHDX files need administrator rights." },
            "KodiakCleaner.exe /virtualdrives mount \"C:\\Images\\tools.iso\""),
        new("windowsimage", new[] { "KodiakCleaner.exe /windowsimage IMAGE" },
            new[] { "Windows Image: the editions in an install.wim, install.esd or Windows ISO, with their index and size." },
            "KodiakCleaner.exe /windowsimage \"D:\\sources\\install.esd\""),
        new("windowsupdate", new[] { "KodiakCleaner.exe /windowsupdate [status]", "KodiakCleaner.exe /windowsupdate repair [/steps:stop,cache,catroot,uso,start,dism]", "KodiakCleaner.exe /windowsupdate removeold" },
            new[] { "Windows Update Repair: status shows the update services, the download cache size and whether Windows waits for a restart. repair stops the services, clears the download cache, signature store and update schedule (copies kept as *.kodiak-old) and starts the services again (/steps: picks; dism adds Windows' image repair). removeold deletes the copies earlier repairs left. repair and removeold need administrator rights." },
            "KodiakCleaner.exe /windowsupdate repair"),
        new("wiper", new[] { "KodiakCleaner.exe /wiper [list]", "KodiakCleaner.exe /wiper freespace DRIVE: [/passes:1|3|7]" },
            new[]
            {
                "Drive Wiper. On its own it lists the drives and whether each can be wiped. freespace overwrites the drive's free space so deleted files can't be brought back (1 pass of zeros unless /passes: asks for the DoD 3 or 7 pass patterns); your files stay.",
                "Wiping an entire drive erases everything on it, so it stays in the window with its three checks.",
            },
            "KodiakCleaner.exe /wiper freespace D: /passes:3"),
    };

    /// <summary>What every tool command shares.</summary>
    public const string ToolNote =
        "Every tool has a command named after its page key (the same word --page= takes). With nothing after the key it only looks: it lists or reports and changes nothing. " +
        "Changes are words you type after the key (on, off, remove, delete...), and follow the same rules as the window: backups first, Windows' own entries refused, files to the Recycle Bin. " +
        "Add /json to a list for JSON instead of columns. Tool commands start with one / or -, never --.";
}
