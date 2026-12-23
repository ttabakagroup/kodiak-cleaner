using KodiakCleaner.App.ViewModels;

namespace KodiakCleaner.App;

/// <summary>
/// What each page can't do, or does slower, without administrator rights. Running as a standard user, the open page's entry
/// shows at the top of the page with a Restart as Administrator button (MainWindow, Ted 2026-10-23); pages without one show
/// nothing. Every page that checks <see cref="Elevation.IsAdministrator"/> or says it needs administrator rights must have an
/// entry here (AdminNoticeTests), and its actions offer the restart with <see cref="Elevation.OfferRestart"/>.
/// </summary>
public sealed record AdminNeed(string[] Needs, string[] Faster)
{
    public bool HasNeeds => Needs.Length > 0;
    public bool HasFaster => Faster.Length > 0;
    /// <summary>The banner's bullet lists, one line each.</summary>
    public string NeedsList => Bullets(Needs);
    public string FasterList => Bullets(Faster);

    private static string Bullets(string[] lines) => string.Join("\n", lines.Select(l => "•  " + l));

    private static AdminNeed Need(params string[] needs) => new(needs, []);

    /// <summary>Pages A to Z by their view model.</summary>
    private static readonly Dictionary<Type, AdminNeed> Pages = new()
    {
        [typeof(BootTimerViewModel)] = Need("Windows' own boot measurement and the slowdowns it noticed."),
        [typeof(CheckupViewModel)] = Need("The restore point check: Windows only lists restore points to administrators."),
        [typeof(CleanerViewModel)] = Need("Windows temporary files, memory dumps, the Windows Update and Delivery Optimization caches, Advanced Cleaning's Windows tasks, and most of Clean Everything."),
        [typeof(CrashWakeViewModel)] = Need("What keeps the PC awake right now, and turning a device's wake-up on or off."),
        [typeof(DiskAnalyzerViewModel)] = new(
            ["Folders that belong to other users or to Windows, which are left out of the map."],
            ["Whole NTFS drives are read straight from the drive's file table in seconds, instead of folder by folder."]),
        [typeof(DriveHealthViewModel)] = new(
            ["The drive's own self-tests, the Surface Test, Deep Scan, and scheduling a deep scan."],
            ["Wear, temperature, error counts, each drive's self-monitoring values and its own error and self-test logs (where bad blocks are named), which Windows shares only with administrators."]),
        [typeof(DriverBackupViewModel)] = Need("Backing up and restoring drivers (Windows' own driver store tool)."),
        [typeof(DriverCleanerViewModel)] = Need("Removing drivers, restarting in Safe Mode, BitLocker, and letting Windows Update install drivers."),
        [typeof(DuplicatesViewModel)] = new([],
            ["Whole NTFS drives are listed straight from the drive's file table, instead of folder by folder."]),
        [typeof(ExtensionsViewModel)] = Need("Turning off or removing Chrome, Edge and Brave extensions, which uses the browsers' policies."),
        [typeof(FontsViewModel)] = Need("Removing fonts installed for every account (your own fonts can be removed without)."),
        [typeof(HostsFileViewModel)] = Need("Saving any change to the hosts file (reading it works without)."),
        [typeof(IntegrityCheckViewModel)] = Need(
            "Drive File System, Windows Component Store and Windows System Files.",
            "Drive Health's temperature, wear and error counts."),
        [typeof(MovePcViewModel)] = Need("Saving Wi-Fi passwords in the kit (the networks themselves save without)."),
        [typeof(NetworkRepairViewModel)] = Need("Getting a new address and resetting Windows' network settings (clearing the DNS cache works without)."),
        [typeof(OptimizeViewModel)] = Need("Defragmenting, trimming and analyzing drives (Windows' own optimizer)."),
        [typeof(PrivacySwitchesViewModel)] = Need("Switches that are Windows policies for every account: diagnostic data, activity history and Recall snapshots.", "Saving changes to the hosts file (Hosts File tab)."),
        [typeof(ProgramsViewModel)] = Need("Renaming, deleting the entry of, and removing leftovers of programs installed for all users."),
        [typeof(RecoveryViewModel)] = Need("Reading a drive's file table to find deleted files."),
        [typeof(RegistryViewModel)] = Need("Fixing entries saved for all users (HKEY_LOCAL_MACHINE)."),
        [typeof(ResourceWatchViewModel)] = Need("Ending programs that were started as administrator (watching works the same without it)."),
        [typeof(RestoreViewModel)] = Need("Listing, creating and deleting restore points, and Point-in-Time Restore."),
        [typeof(RightClickMenuViewModel)] = Need("Turning off commands a program added for every account."),
        [typeof(ScheduledTasksViewModel)] = Need("Turning on, turning off, deleting and restoring Windows' tasks and tasks that run for all users."),
        [typeof(SectorViewerViewModel)] = Need("Reading a whole disk (image files open without it)."),
        [typeof(ServicesViewModel)] = Need("Starting, stopping and changing the start type of services."),
        [typeof(StartupViewModel)] = Need("Changing or removing startup entries for all users."),
        [typeof(SystemInfoViewModel)] = Need("A few details Windows shows only to administrators, such as the TPM and temperatures."),
        [typeof(TaskManagerViewModel)] = Need(
            "Ending, pausing or changing the priority of other accounts' and Windows' processes, and their command lines.",
            "How much each program sends and receives over the network.",
            "Opening the Task Manager with Ctrl+Shift+Esc."),
        [typeof(TroubleshooterViewModel)] = Need("What keeps the PC awake right now, for the sleep answer."),
        [typeof(UsbDrivesViewModel)] = Need(
            "Writing USB drives: flashing, bootable USB, Multi-Boot, Windows To Go and Factory Defaults.",
            "Saving a whole drive as an image, VHD or VHDX, and cloning a drive."),
        [typeof(VirtualDrivesViewModel)] = Need("Mounting VHD and VHDX files as drives (ISO files mount without it)."),
        [typeof(WindowsImageViewModel)] = Need("Changing Windows images (Windows' own DISM)."),
        [typeof(WindowsUpdateRepairViewModel)] = Need("Stopping Windows' update services and resetting their download cache and signature store (reading their status works without)."),
        [typeof(WiperViewModel)] = Need("Wiping an entire drive, and Check the Drive Afterwards (reading every sector, and its error counts)."),
    };

    /// <summary>The page's entry, or null when it works the same either way.</summary>
    public static AdminNeed? For(object? page) => page is not null && Pages.TryGetValue(page.GetType(), out var need) ? need : null;
}
