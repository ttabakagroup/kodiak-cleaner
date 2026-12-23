using System.Globalization;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// What a running tool is doing right now, in plain words, and how long that usually takes (Ted, 2026-12-09: "a more detailed
/// explanation on what each process is doing, for every tool", with estimates before, during and after a run).
/// </summary>
/// <param name="Key">Stable name for the step, used to keep this PC's own times ("integrity.chkdsk.usn").</param>
/// <param name="Now">The step, short: "Step 4 of 4: Checking the change journal on C:".</param>
/// <param name="Explain">What that means and why it can take a while, one or two sentences.</param>
/// <param name="Estimate">"Usually about 2 to 8 min for this drive (476 GB NVMe SSD, 210 GB used)", or "" when no guess is honest.</param>
/// <param name="Scope">What the time depends on, so averages compare like with like ("C: NVMe SSD 476 GB"); "" for none.</param>
public sealed record TaskStep(string Key, string Now, string Explain, string Estimate = "", string Scope = "");

/// <summary>Turns time ranges and speeds into the short "usually" lines the steps show.</summary>
public static class StepTime
{
    /// <summary>"Usually a few seconds", "Usually under a minute", "Usually about 2 to 8 min", "Usually about 1 h 10 min to 3 h".</summary>
    public static string Range(TimeSpan low, TimeSpan high)
    {
        if (high < low) (low, high) = (high, low);
        if (high <= TimeSpan.FromSeconds(15)) return "Usually a few seconds";
        if (high <= TimeSpan.FromSeconds(60)) return "Usually under a minute";
        var lo = Short(low);
        var hi = Short(high);
        // "2 to 8 min", not "2 min to 8 min"
        if (lo.EndsWith(" min") && !lo.Contains(" h") && hi.EndsWith(" min") && !hi.Contains(" h")) lo = lo[..^4];
        else if (lo.EndsWith(" s") && hi.EndsWith(" s")) lo = lo[..^2];
        return lo == hi ? $"Usually about {hi}" : $"Usually about {lo} to {hi}";
    }

    /// <summary>"40 s", "3 min", "1 h 20 min", "5 h".</summary>
    public static string Short(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        if (t < TimeSpan.FromSeconds(60)) return $"{Math.Max(1, (int)Math.Round(t.TotalSeconds))} s";
        var minutes = (int)Math.Round(t.TotalMinutes);
        if (minutes < 60) return $"{minutes} min";
        int h = minutes / 60, m = minutes % 60;
        if (h >= 5) m = 0; // "6 h", not "6 h 7 min": nobody can promise that closely
        else m = (int)(Math.Round(m / 5.0) * 5) % 60;
        return m == 0 ? $"{h} h" : $"{h} h {m} min";
    }

    /// <summary>How long reading or writing <paramref name="bytes"/> takes between a slow and a fast speed (MB/s).</summary>
    public static (TimeSpan Low, TimeSpan High) ForBytes(long bytes, double slowMBps, double fastMBps)
    {
        double mb = Math.Max(0, bytes) / 1_000_000.0;
        return (TimeSpan.FromSeconds(mb / Math.Max(0.1, fastMBps)), TimeSpan.FromSeconds(mb / Math.Max(0.1, slowMBps)));
    }

    /// <summary>"476 GB", "1.8 TB" (decimal, as drive makers and Windows' drive list count).</summary>
    public static string Size(long bytes) => bytes >= 1_000_000_000_000
        ? (bytes / 1e12).ToString("0.#", CultureInfo.InvariantCulture) + " TB"
        : Math.Max(0, bytes / 1_000_000_000).ToString(CultureInfo.InvariantCulture) + " GB";
}

/// <summary>
/// The first explanation each tool shows while it runs, found from the title its page gives the task ("Scanning the Registry",
/// "Flash ubuntu.iso"). Tools with several steps replace it as they go; a test checks every task title in the app has one.
/// </summary>
public static class TaskGuide
{
    /// <summary>One kind of task: titles starting with <paramref name="Prefix"/>, on page <paramref name="Page"/> (its --page= name).</summary>
    public sealed record Rule(string Prefix, string Key, string Page, string Name, string Explain, string Estimate);

    private static readonly TimeSpan S = TimeSpan.FromSeconds(1), M = TimeSpan.FromMinutes(1);

    private static string R(double lo, TimeSpan loUnit, double hi, TimeSpan hiUnit) => StepTime.Range(lo * loUnit, hi * hiUnit);

    /// <summary>Every rule in the order the time guide lists them (by page, in the order a person uses them).</summary>
    public static readonly IReadOnlyList<Rule> Declared = new List<Rule>
    {
        // Check My PC
        new("Checking Your PC", "checkup.check", "checkup", "Check My PC",
            "Looks at free space, junk files, startup programs, Windows Update, drive health and security settings to find what needs attention. Nothing is changed.",
            R(10, S, 1, M)),
        new("Fixing What It Can", "checkup.fix", "checkup", "Fix What It Can",
            "Runs the fixes Check My PC suggested, one after another: cleaning junk, turning off startup programs you agreed to and similar quick fixes.",
            R(1, M, 5, M)),
        new("Running the Full Tune-Up", "checkup.tuneup", "checkup", "Full Tune-Up",
            "Cleans junk files, fixes registry issues, optimizes drives and checks Windows' own files, one after another. Windows' file checks take the longest.",
            R(10, M, 45, M)),

        // Cleaner
        new("Analyzing Files", "cleaner.analyze", "cleaner", "Analyze",
            "Looks in each ticked place (browsers, Windows temporary files, logs, caches) for files that are safe to remove and adds up their sizes. Nothing is deleted yet.",
            R(10, S, 2, M)),
        new("Cleaning Files", "cleaner.clean", "cleaner", "Clean",
            "Deletes the files Analyze found, place by place. Files a running program is using are skipped and listed afterwards. Big browser caches and Windows Update leftovers take the longest.",
            R(10, S, 3, M)),
        new("Fixing the Registry", "cleaner.registry", "cleaner", "Fix the Registry",
            "Saves a backup of the registry entries that will change, then removes the ones that point at programs or files that no longer exist.",
            R(3, S, 30, S)),

        // Registry
        new("Scanning the Registry", "registry.scan", "registry", "Scan for Issues",
            "Reads the registry's lists of programs, file types, shortcuts and fonts for entries that point at something that's no longer on the PC. Nothing is changed.",
            R(10, S, 1, M)),
        new("Backing Up the Registry", "registry.backup", "registry", "Back Up Now",
            "Saves a .reg copy of every key that will change, so Undo can put it back exactly.",
            R(2, S, 20, S)),
        new("Fixing Registry Issues", "registry.fix", "registry", "Fix Selected",
            "Removes the ticked entries one by one, after the backup is saved.",
            R(2, S, 30, S)),

        // Programs, apps and updates
        new("Uninstalling", "programs.uninstall", "programs", "Uninstall",
            "Runs each program's own uninstaller and waits for it to finish, then looks for leftover folders, shortcuts, startup entries and registry keys.",
            R(1, M, 5, M) + " per program"),
        new("Checking for Program Updates", "apps.check", "apps", "Check for Updates",
            "Asks Windows Package Manager (winget) which of your programs have newer versions. It reads its online list, so a slow connection makes it slower.",
            R(10, S, 1, M)),
        new("Updating", "apps.update", "apps", "Update",
            "Downloads each program's newer installer through winget and runs it quietly. The time depends on the program's size and your connection.",
            R(1, M, 5, M) + " per program"),
        new("Reading Built-In Apps", "apps.read", "apps", "Read Built-In Apps",
            "Asks Windows for the apps that came with it (Store apps) and how much space each takes.",
            R(3, S, 30, S)),
        new("Removing Apps", "apps.remove", "apps", "Remove Apps",
            "Asks Windows to remove each ticked built-in app for your account. Windows does this one app at a time.",
            R(5, S, 30, S) + " per app"),

        // Startup, services, tasks, menus
        new("Reading Services", "services.read", "services", "Read Services",
            "Asks Windows for every service, whether it's running and how it starts.",
            R(1, S, 10, S)),
        new("Starting Services", "services.start", "services", "Start",
            "Asks Windows to start each ticked service and waits until Windows says it's running (Windows allows each up to 30 seconds).",
            R(1, S, 30, S) + " per service"),
        new("Stopping Services", "services.stop", "services", "Stop",
            "Asks Windows to stop each ticked service and waits until Windows says it has stopped (Windows allows each up to 30 seconds).",
            R(1, S, 30, S) + " per service"),
        new("Restarting Services", "services.restart", "services", "Restart",
            "Stops each ticked service, waits for it, then starts it again.",
            R(2, S, 1, M) + " per service"),
        new("Changing Services", "services.change", "services", "Change Start Type",
            "Saves the new start type for each ticked service in Windows' service settings.",
            R(1, S, 5, S)),
        new("Reading the Right-Click Menu", "rightclick.read", "rightclick", "Read the Menu",
            "Reads every entry programs have added to the right-click menus of files, folders, drives and the desktop, and checks whether each one's program is still there.",
            R(2, S, 20, S)),
        new("Measuring Startup", "boottimer.measure", "boottimer", "Restart and Time",
            "Reads Windows' own startup timing records from the event log: how long the PC took to start and which programs slowed it down.",
            R(2, S, 20, S)),

        // Drives
        new("Reading Drives", "drives.read", "optimize", "Read Drives",
            "Asks Windows for each drive's type (hard drive, SSD, USB), size, file system and when it was last optimized.",
            R(1, S, 10, S)),
        new("Analyzing Drives", "optimize.analyze", "optimize", "Analyze",
            "Windows' own optimizer reads how scattered the files on each hard drive are. Nothing is moved.",
            R(10, S, 3, M) + " per hard drive"),
        new("Optimizing Drives", "optimize.run", "optimize", "Optimize",
            "Windows' own optimizer trims SSDs (tells the drive which blocks are free, seconds to a few minutes) and defragments hard drives (moves the pieces of each file together, minutes to hours on a big, full drive).",
            "Seconds for an SSD; 10 min to a few hours for a hard drive"),
        new("Testing Drive Speed", "drivehealth.speed", "drivehealth", "Run Speed Test",
            "Writes a test file of up to 1 GB into the drive's free space, reads it back, times small random reads for 3 seconds, then deletes it.",
            R(10, S, 2, M)),
        new("Scanning Drives", "drivehealth.scan", "drivehealth", "Scan Drives",
            "Reads each drive's own health report (SMART): temperature, wear, power-on hours and errors it couldn't fix. Nothing is written.",
            R(2, S, 20, S)),
        new("Deep Scan", "drivehealth.deep", "drivehealth", "Deep Scan",
            "Reads the health report, Windows' drive error history and runs the drive's own short self-test, then puts it together in one report.",
            R(2, M, 5, M)),
        new("Surface Test", "drivehealth.surface", "drivehealth", "Surface Test",
            "Reads every part of the drive, start to end, and notes areas that are slow or can't be read. Nothing is written.",
            "About 5 to 20 min per TB on an SSD, 2 to 4 h per TB on a hard drive"),
        new("Erasing", "wiper.erase", "wiper", "Wipe",
            "Overwrites the whole drive (or asks its built-in secure erase to do it), then makes a fresh partition and file system. The time depends on the drive's size, its speed and how many passes you chose.",
            "About 10 to 30 min per TB per pass on an SSD, 2 to 4 h per TB per pass on a hard drive, longer on USB sticks"),
        new("Wiping Free Space", "wiper.freespace", "wiper", "Wipe Free Space",
            "Fills the drive's free space with a big file of random data and deletes it, so files deleted earlier can't be recovered. Your files aren't touched.",
            "About as long as copying the drive's free space once"),

        // Files
        new("Scanning for Files", "files.scan", "disk", "Scan",
            "Lists every file in the chosen drives or folders and adds up their sizes. As administrator on an NTFS drive it reads the drive's own file table, which is much faster.",
            R(10, S, 5, M) + "; longer for hard drives with many files"),
        new("Comparing Files", "duplicates.compare", "duplicates", "Compare Contents",
            "Files with exactly the same size are read and compared, so only true copies are listed.",
            "About 1 min per 5 to 10 GB of same-size files on an SSD, several times longer on a hard drive"),
        new("Comparing Pictures", "duplicates.pictures", "duplicates", "Compare Pictures",
            "Makes a small fingerprint of each picture so ones that look alike are found even when resized or saved again.",
            R(10, S, 5, M)),
        new("Comparing Similar Files", "duplicates.similar", "duplicates", "Compare Similar Files",
            "Compares names, sizes and dates to find likely copies with different names.",
            R(5, S, 2, M)),
        new("Checking Hashes", "duplicates.hash", "duplicates", "Check Hashes",
            "Reads each likely copy in full and computes its SHA-256 fingerprint to prove it's an exact copy.",
            "About 1 min per 5 to 10 GB on an SSD"),
        new("Verifying Hashes", "duplicates.verify", "duplicates", "Verify Hashes",
            "Reads each listed file in full and computes its SHA-256 fingerprint to prove the copies are exact.",
            "About 1 min per 5 to 10 GB on an SSD"),
        new("Moving Duplicates", "duplicates.move", "duplicates", "Move Duplicates",
            "Moves each ticked copy to the folder you chose and keeps a list so Restore can put it back.",
            R(2, S, 1, M)),
        new("Moving Files to the Recycle Bin", "files.recycle", "largefiles", "Remove Selected",
            "Moves each ticked file to the Recycle Bin, where you can still restore it.",
            R(1, S, 30, S)),
        new("Moving Folders to the Recycle Bin", "emptyfolders.recycle", "emptyfolders", "Remove Selected",
            "Moves each ticked empty folder to the Recycle Bin.",
            R(1, S, 10, S)),
        new("Searching for Empty Folders", "emptyfolders.search", "emptyfolders", "Search",
            "Walks through every folder in the chosen places and lists the ones with nothing in them (or only other empty folders).",
            R(5, S, 2, M)),
        new("Searching for Large Files", "largefiles.search", "largefiles", "Search",
            "Lists every file in the chosen places and keeps the biggest ones.",
            R(10, S, 3, M)),
        new("Computing Hashes", "hash.compute", "hash", "Compute",
            "Reads each file in full and computes the chosen fingerprints (MD5, SHA-1, SHA-256 and so on).",
            "About 1 s per 0.5 to 2 GB on an SSD, slower on hard drives and USB sticks"),
        new("Calculate Hash", "hash.archive", "archives", "Calculate Hash",
            "Reads the file in full and computes its fingerprint.",
            "About 1 s per 0.5 to 2 GB on an SSD"),
        new("Reading Files", "rename.read", "rename", "Load Files",
            "Lists the files in the chosen folder and reads the details the rename pattern needs (dates, picture details, music tags).",
            R(1, S, 30, S)),
        new("Renaming Files", "rename.run", "rename", "Rename",
            "Renames each file and writes an undo list first, so Undo can put every name back.",
            R(1, S, 30, S)),
        new("Undoing the Last Rename", "rename.undo", "rename", "Undo Last Rename",
            "Puts back each file's name from the undo list.",
            R(1, S, 30, S)),
        new("Reading Fonts", "fonts.read", "fonts", "Read Fonts",
            "Reads every installed font file's name, style and size.",
            R(2, S, 20, S)),
        new("Shredding Files", "shredder.run", "shredder", "Shred Files",
            "Writes over each file, renames it to random letters, empties it and deletes it, so it can't be brought back.",
            R(1, S, 5, M)),
        new("Finding Deleted Files", "recovery.scan", "recovery", "Find Deleted Files",
            "Reads the drive's file table for entries marked deleted and checks whether their space has been used again. Nothing on the drive is changed.",
            R(5, S, 3, M)),
        new("Recovering Files", "recovery.copy", "recovery", "Recover Files",
            "Copies each ticked file's contents from the drive into a new file in the folder you chose on another drive.",
            R(1, S, 5, M)),

        // Repair
        new("Reading Windows' Logs", "troubleshoot.read", "troubleshoot", "Find the Cause",
            "Reads Windows' System, Application, network and Wi-Fi logs and the sleep settings, then works out whether the trouble is sleep and power, the network, a driver or the hardware. Nothing is changed.",
            R(2, S, 30, S)),
        new("Reading Crash and Wake History", "crashwake.read", "crashwake", "Check What Happened",
            "Reads Windows' event logs for crashes, unexpected restarts, sleep and wake, and asks Windows what can wake the PC or keep it awake. Nothing is changed.",
            R(2, S, 30, S)),
        new("Reading Installed Drivers", "driverbackup.read", "driverbackup", "Read Drivers",
            "Reads the drivers device makers added to Windows' driver store.",
            R(1, S, 10, S)),
        new("Backing Up Drivers", "driverbackup.export", "driverbackup", "Back Up Every Driver",
            "Windows copies each driver's files out of its driver store into the backup folder, with a list and a restore script.",
            R(20, S, 5, M)),
        new("Restoring Drivers", "driverbackup.restore", "driverbackup", "Restore Drivers",
            "Windows adds every driver in the backup and installs the ones that fit a device.",
            R(10, S, 5, M)),
        new("Removing Old Driver Versions", "driverbackup.removeold", "driverbackup", "Remove Old Versions",
            "Windows copies each older, unused driver version out of its driver store into a backup, then deletes it.",
            R(5, S, 3, M)),
        new("Making the Move Kit", "movepc.make", "movepc", "Make a Move Kit",
            "Reads everything on this PC for the full record (folders, programs, startup programs, drivers, printers, hardware), then saves it with the Wi-Fi networks, the product key and Kodiak Cleaner's settings and backups into one ZIP file.",
            R(1, M, 3, M)),
        new("Restoring from the Kit", "movepc.restore", "movepc", "Restore Everything",
            "Puts the kit's Kodiak Cleaner backups into this PC's Backups folders (keeping any already here) and gets its settings ready to restore.",
            R(2, S, 30, S)),
        new("Adding Wi-Fi Networks", "movepc.wifi", "movepc", "Add the Wi-Fi Networks",
            "Windows adds each saved network from the kit, so the PC joins it when it's in range.",
            R(1, S, 20, S)),
        new("Reading Network Adapters", "network.read", "network", "Read Network Adapters",
            "Reads each network adapter's status, address, router and DNS servers. Nothing goes online.",
            R(1, S, 5, S)),
        new("Testing the Network", "network.test", "network", "Test the Network",
            "Checks the adapter, address, router, DNS server, website names and the internet, pinging each for up to 2 seconds.",
            R(2, S, 15, S)),
        new("Repairing the Network", "network.repair", "network", "Repair the Network",
            "Runs Windows' own fixes one after another: clears the DNS cache, gets a new address and resets Winsock and TCP/IP.",
            R(10, S, 1, M)),
        new("Reading Windows Update", "windowsupdate.read", "windowsupdate", "Read Windows Update",
            "Asks Windows whether its update services are running, measures the download cache and checks for a waiting restart. Nothing is changed.",
            R(1, S, 15, S)),
        new("Repairing Windows Update", "windowsupdate.repair", "windowsupdate", "Repair Windows Update",
            "Makes a restore point, stops the update services, clears the download cache, signature store and update schedule, and starts the services again.",
            R(30, S, 3, M)),
        new("Removing Old Update Copies", "windowsupdate.removeold", "windowsupdate", "Remove Old Copies",
            "Deletes the download cache and signature store folders an earlier repair renamed.",
            R(2, S, 2, M)),

        // System
        new("Reading Restore Points", "restore.read", "restore", "Read Restore Points",
            "Asks Windows' System Restore for the saved restore points and how much space they use.",
            R(1, S, 10, S)),
        new("Creating a Restore Point", "restore.create", "restore", "Create a Restore Point",
            "Windows saves a copy of its system files, drivers and registry so you can go back to this moment.",
            R(30, S, 3, M)),
        new("Deleting", "restore.delete", "restore", "Delete",
            "Asks Windows to delete each ticked restore point.",
            R(1, S, 20, S)),
        new("Reading Snapshots", "restore.snapshots", "restore", "Read Snapshots",
            "Lists the saved file snapshots and what each holds.",
            R(1, S, 10, S)),
        new("Taking a Snapshot", "restore.snapshot", "restore", "Take a Snapshot",
            "Asks Windows to take a shadow copy of the drive, a point-in-time copy of every file that only stores what changes afterwards.",
            R(10, S, 2, M)),
        new("Reading System Information", "systeminfo.read", "sysinfo", "System Information",
            "Reads the PC's processor, memory, drives, graphics, Windows version and other details from Windows.",
            R(2, S, 15, S)),
        new("Reading System Details", "systeminfo.details", "sysinfo", "System Details",
            "Reads the longer list of hardware and Windows details.",
            R(2, S, 20, S)),
        new("Reading Resource History", "resources.read", "resources", "Read History",
            "Reads the saved minute-by-minute records of processor, memory, disk and network use.",
            R(1, S, 10, S)),
        new("Checking Hidden Activity", "resources.hidden", "resources", "Check Hidden Activity",
            "Lists running services and background programs, with what started each and whether it's signed by its maker.",
            R(2, S, 20, S)),
        new("Finding Locking Programs", "taskmanager.locks", "taskmanager", "Find Locking Programs",
            "Asks Windows' Restart Manager which programs have the file or folder open.",
            R(1, S, 10, S)),
        new("Asking Programs to Close", "taskmanager.close", "taskmanager", "Ask to Close",
            "Asks each program to close itself, like clicking its X, and waits a little for it to save and quit.",
            R(1, S, 20, S)),

        // Drivers
        new("Reading Drivers", "drivers.read", "drivers", "Read Drivers",
            "Lists the graphics, audio and other drivers Windows has installed, including old copies kept in its driver store.",
            R(2, S, 30, S)),
        new("Preparing Safe Mode", "drivers.safemode", "drivers", "Prepare Safe Mode",
            "Tells Windows to start in Safe Mode next time and to open Kodiak Cleaner there.",
            R(1, S, 10, S)),
        new("Suspending BitLocker", "drivers.bitlocker.suspend", "drivers", "Suspend BitLocker",
            "Asks BitLocker to pause for one restart so Safe Mode doesn't ask for the recovery key.",
            R(1, S, 10, S)),
        new("Resuming BitLocker", "drivers.bitlocker.resume", "drivers", "Resume BitLocker",
            "Asks BitLocker to protect the drive again.",
            R(1, S, 10, S)),
        new("Removing Drivers", "drivers.remove", "drivers", "Remove Drivers",
            "Removes each ticked driver from Windows' driver store and its devices, then cleans up leftover files and settings.",
            R(30, S, 3, M)),

        // Integrity Check (each card replaces this with Windows' own steps)
        new("Checking Integrity", "integrity.all", "integrity", "Check Everything",
            "Runs each check on this page one after another. Windows System Files and Windows Component Store take the longest.",
            R(15, M, 45, M)),
        new("Checking Drive Error History", "integrity.history", "integrity", "Drive Error History",
            "Reads the drive and file system errors Windows logged in the last 30 days. Nothing is changed.",
            R(1, S, 15, S)),
        new("Checking Drive Health", "integrity.health", "integrity", "Drive Health",
            "Reads each drive's own health report. Nothing is changed.",
            R(1, S, 15, S)),
        new("Checking Drive File System", "integrity.chkdsk", "integrity", "Drive File System",
            "Windows' chkdsk checks each ticked drive's file system while you keep working.",
            R(2, M, 20, M) + " per drive"),
        new("Repairing Drive File System", "integrity.chkdsk.repair", "integrity", "Repair Drive File System",
            "Windows' chkdsk locks the drive and fixes what it finds. The Windows drive is repaired at the next restart instead.",
            R(5, M, 30, M) + " per drive; hours with Look for Bad Sectors"),
        new("Checking Memory Test", "integrity.memory", "integrity", "Memory Test",
            "Reads the result of Windows' last memory test from the event log.",
            R(1, S, 10, S)),
        new("Repairing Memory Test", "integrity.memory.schedule", "integrity", "Memory Test",
            "Sets up Windows' Memory Diagnostic to run at the next restart.",
            R(1, S, 10, S)),
        new("Checking Windows Component Store", "integrity.dism", "integrity", "Windows Component Store",
            "Windows' DISM checks the store of clean copies Windows repairs itself from.",
            R(5, M, 20, M)),
        new("Repairing Windows Component Store", "integrity.dism.repair", "integrity", "Repair Windows Component Store",
            "Windows' DISM repairs the store of clean copies, downloading replacements from Windows Update when needed.",
            R(10, M, 40, M)),
        new("Checking Windows System Files", "integrity.sfc", "integrity", "Windows System Files",
            "Windows' System File Checker compares every protected Windows file with Windows' own record.",
            R(5, M, 20, M)),
        new("Repairing Windows System Files", "integrity.sfc.repair", "integrity", "Repair Windows System Files",
            "Windows' System File Checker puts back a clean copy of any protected file that's damaged.",
            R(10, M, 30, M)),
        new("Repairing Windows", "integrity.repair", "integrity", "Repair",
            "Runs Windows' repair tools one after another: the component store first, then the system files.",
            R(15, M, 60, M)),

        // Archives and discs
        new("Opening", "archives.open", "archives", "Open",
            "Reads the archive's list of files. Big archives with many files take longer.",
            R(1, S, 30, S)),
        new("Extracting", "archives.extract", "archives", "Extract",
            "Unpacks each file and checks it against the archive's own checksum.",
            "About as long as copying the unpacked size, plus unpacking time"),
        new("Saving", "archives.save", "archives", "Save",
            "Writes the archive with your changes to a new file, then swaps it in.",
            "About as long as copying the archive"),
        new("Reading Virtual Drives", "virtualdrives.read", "virtualdrives", "Read Virtual Drives",
            "Lists the disc images and virtual disks Windows has mounted.",
            R(1, S, 10, S)),
        new("Mounting", "virtualdrives.mount", "virtualdrives", "Mount",
            "Asks Windows to open the image as a drive letter.",
            R(1, S, 15, S)),
        new("Unmounting", "virtualdrives.unmount", "virtualdrives", "Unmount",
            "Asks Windows to close the image and free its drive letter.",
            R(1, S, 10, S)),
        new("Reading the Editions", "windowsimage.editions", "windowsimage", "Read Editions",
            "Reads the list of Windows editions inside the image.",
            R(2, S, 30, S)),
        new("Reading", "archives.read", "archives", "Read",
            "Reads the file's contents and details.",
            R(1, S, 30, S)),
        new("Read the CD", "burner.readcd", "burner", "Read the CD",
            "Reads the CD's track list and looks up the album details.",
            R(5, S, 30, S)),
        new("Read", "windowsimage.read", "windowsimage", "Read",
            "Reads the Windows image's editions, languages and size.",
            R(2, S, 30, S)),
        new("Rip Audio CD", "burner.rip", "burner", "Rip",
            "Reads each track off the CD and saves it as a music file. CD drives read audio slowly.",
            R(4, M, 15, M) + " per CD"),
        new("Burn Audio CD", "burner.burnaudio", "burner", "Burn Audio CD",
            "Converts each song to CD audio and writes the tracks to the disc.",
            R(4, M, 15, M)),
        new("Burn", "burner.burn", "burner", "Burn",
            "Writes the files or image to the disc, then reads it back to check.",
            "About 5 to 15 min for a DVD, 3 to 8 min for a CD, 20 to 60 min for a Blu-ray"),
        new("Copy Disc to ISO", "burner.toiso", "burner", "Copy Disc to ISO",
            "Reads the whole disc into an .iso image file.",
            "About 5 to 15 min for a DVD, 2 to 6 min for a CD"),
        new("Convert to", "burner.convert", "burner", "Convert",
            "Converts each music file to the chosen format.",
            R(2, S, 15, S) + " per song"),
        new("Download Image", "usbwriter.downloadwindows", "usbwriter", "Download Windows",
            "Downloads the Windows image straight from Microsoft and checks it.",
            "Depends on your connection: about 10 to 40 min for 6 GB on a typical broadband connection"),
        new("Download", "usbwriter.download", "usbwriter", "Download",
            "Downloads the image from its maker and checks its fingerprint against the one published.",
            "Depends on your connection and the image size"),
        new("Find", "usbwriter.find", "usbwriter", "Find",
            "Looks up the newest version and its download link on the maker's site.",
            R(2, S, 20, S)),
        new("Flash", "usbwriter.flash", "usbwriter", "Write the USB Drive",
            "Writes the image to the USB drive, then reads it back to check every byte.",
            "About 5 to 30 min; USB 2 sticks are much slower than USB 3"),
        new("Make Multi-Boot USB", "usbwriter.multiboot", "usbwriter", "Make Multi-Boot USB",
            "Prepares the USB drive with a boot menu, then copies each chosen image onto it.",
            R(5, M, 30, M)),
        new("Add ISOs to the Multi-Boot Drive", "usbwriter.addiso", "usbwriter", "Add ISOs",
            "Copies each chosen image onto the drive and adds it to the boot menu.",
            "About as long as copying the images"),
        new("Add Drivers to", "usbwriter.drivers", "usbwriter", "Add Drivers",
            "Copies the chosen drivers into the Windows setup on the drive.",
            R(10, S, 2, M)),
        new("Factory Defaults", "usbwriter.reset", "usbwriter", "Factory Defaults",
            "Clears the USB drive and makes one fresh partition, as it came from the shop.",
            R(5, S, 1, M)),
        new("Clone Drive", "usbwriter.clone", "usbwriter", "Clone Drive",
            "Copies the whole drive, sector by sector, to the other drive or an image file.",
            "About as long as reading the whole drive once"),
        new("Make One WIM File", "windowsimage.joinwim", "windowsimage", "Make One WIM File",
            "Joins the split image parts back into a single install file.",
            R(2, M, 10, M)),
        new("Export", "windowsimage.export", "windowsimage", "Export",
            "Copies the chosen edition into its own image file, compressing it.",
            R(3, M, 15, M)),
        new("Remove", "windowsimage.remove", "windowsimage", "Remove",
            "Removes the edition from the image and rebuilds its index.",
            R(10, S, 2, M)),
        new("Split", "windowsimage.split", "windowsimage", "Split",
            "Splits a big install file into parts small enough for a FAT32 USB drive.",
            R(1, M, 5, M)),
    };

    /// <summary>Longest prefixes first, so "Burn Audio CD" wins over "Burn ".</summary>
    public static readonly IReadOnlyList<Rule> Rules = Declared.OrderByDescending(r => r.Prefix.Length).ToList();

    /// <summary>The rule for a task title, or null when no tool gave this title a guide (a test makes sure that doesn't happen).</summary>
    public static Rule? RuleFor(string title) =>
        Rules.FirstOrDefault(r => title.StartsWith(r.Prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>The first step a task shows: its title, what it does and how long it usually takes.</summary>
    public static TaskStep For(string title) => RuleFor(title) is { } r
        ? new TaskStep(r.Key, title, r.Explain, r.Estimate)
        : new TaskStep(KeyOf(title), title, "", "");

    /// <summary>The kinds of task a page runs, for the estimate shown before you start (in the order listed above).</summary>
    public static IEnumerable<Rule> ForPage(string page) =>
        page.Length == 0 ? [] : Rules.Where(r => r.Page == page || AlsoOn.TryGetValue(page, out var keys) && keys.Contains(r.Key))
            .OrderBy(r => Order(r)).ThenBy(r => r.Key, StringComparer.Ordinal);

    /// <summary>Kinds of task that run on more than one page (each rule names one page).</summary>
    private static readonly Dictionary<string, string[]> AlsoOn = new()
    {
        ["apps"] = ["programs.uninstall"],
        ["duplicates"] = ["files.scan", "files.recycle"],
    };

    private static int Order(Rule r)
    {
        for (int i = 0; i < Declared.Count; i++) if (ReferenceEquals(Declared[i], r)) return i;
        return int.MaxValue;
    }

    /// <summary>A stable key for a title with no rule: lower case letters and dots.</summary>
    public static string KeyOf(string title) =>
        "task." + new string(title.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '.').ToArray()).Trim('.');
}
