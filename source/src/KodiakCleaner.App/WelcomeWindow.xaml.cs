using System.Windows;

namespace KodiakCleaner.App;

public partial class WelcomeWindow : Window
{
    private WelcomeWindow()
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height - 24;
        Title = $"Getting Started - {AppInfo.Name}";
        SloganText.Text = AppInfo.Slogan;
        FeatureList.ItemsSource = Features;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        LogoDance.Attach(Logo);
        ContentRendered += (_, _) => LogoDance.Play(Logo);
    }

    public sealed record Feature(string Name, string Detail);

    /// <summary>A to Z (Ted's rule for every list); updated in 0.8.24 with everything added since 0.8.16.</summary>
    private static readonly Feature[] Features =
    {
        new("Advanced Cleaning", ": deeper temporary files and Windows tasks, each with its caution"),
        new("Apps and Updates", ": remove the apps Windows came with, and update your programs one by one or all at once"),
        new("Archives and Discs", ": open, extract, create and convert ZIP, 7Z, RAR, ISO and more"),
        new("Boot Timer", ": restart and time startup, then see what slows it down"),
        new("Browser Extensions", ": every browser's add-ons; turn them off or remove them"),
        new("Check My PC", ": a quick look at free space, startup programs, restore points and more, with a button to fix each one"),
        new("Cleaner", ": temporary files, browser caches, logs and the Recycle Bin, with Cleaning Reports of every cleaning"),
        new("Command Line", ": clean, fix the registry and uninstall from scripts, with every switch under Settings, Command Line"),
        new("Crash and Wake History", ": why the PC crashed, restarted, woke up or won't sleep, in plain words with what to try"),
        new("Defrag and TRIM", ": defragment hard drives and trim SSDs, chosen per drive"),
        new("Deleted File Recovery", ": bring back files deleted from drives, camera cards and USB sticks, even after the Recycle Bin was emptied"),
        new("Disc Burner", ": burn disc images and music CDs, erase rewritable discs, copy a disc to an ISO"),
        new("Disk Analyzer", ": a map of what fills your drives or a folder, colored by kind of file"),
        new("Drive Health", ": each drive's health, self-monitoring values and self-tests, with a plain replace-or-keep recommendation and a history"),
        new("Drive Wiper", ": DoD wipes and built-in secure erase, matched to each drive type"),
        new("Driver Backup", ": save every driver that didn't come with Windows, and put them back after a reinstall"),
        new("Driver Cleaner", ": remove old graphics drivers completely before a fresh install"),
        new("Duplicate Finder", ": spot copies of the same file on any drive, and files that are alike"),
        new("Empty Folders", ": find and remove empty folders on whole drives or in folders"),
        new("File Shredder", ": delete files so they can't be brought back, also from File Explorer's right-click menu"),
        new("Fonts", ": see every font in its own letters and remove the ones programs added"),
        new("Hash Checker", ": MD5, SHA-1, SHA-256, SHA-384 and SHA-512 of any file, checked against a list of hashes"),
        new("Integrity Check", ": check and repair Windows files, drives and memory with Windows' own tools"),
        new("Large Files", ": find the files taking the most space"),
        new("Mass Rename", ": rename many files at once by a pattern, see every new name first, undo it after"),
        new("Move to a New PC", ": take your Wi-Fi networks, Windows product key and program list to a new PC in one ZIP"),
        new("Network Repair", ": one click runs Windows' own fixes when the internet stops working"),
        new("Privacy Switches", ": Windows' privacy choices in one list, each a switch, plus the hosts file to block sites; backed up first"),
        new("Private", ": no ads, no tracking, nothing leaves your PC"),
        new("Programs", ": uninstall several at once, clear leftovers, restore from History"),
        new("Registry", ": finds leftovers and backs up before every fix"),
        new("Resource Watch", ": see which programs use the processor, memory, disk and GPU, and when; flags and alerts for the ones that go too far"),
        new("Restore Points", ": create and manage restore points and Point-in-Time Restore snapshots"),
        new("Right-Click Menu Cleanup", ": turn off the entries programs add to the right-click menu, backed up first"),
        new("Running Programs", ": see what's running and what it uses, end or pause it, and find what's locking a file"),
        new("Scheduled Cleaning", ": clean chosen items every week or month"),
        new("Scheduled Tasks", ": see each task's program, turn tasks off or on, back up, delete and restore"),
        new("Search and Sort", ": find any item, sort by last cleaned or space freed"),
        new("Sector Viewer", ": look at the raw sectors of a drive or image file, with boot records explained"),
        new("Services", ": see what each background service does and set the ones you rarely need to Manual"),
        new("Startup", ": add, turn off or remove programs, restore from History"),
        new("System Information", ": your PC at a glance, with details and reports"),
        new("Troubleshooter", ": one click reads Windows' logs and says whether a problem is sleep and power, the network, a driver or the hardware"),
        new("Update History", ": when each program, Store app and Windows update was installed, updated or removed"),
        new("USB Writer", ": make Windows and Linux installer drives, flash images, copy or save whole drives"),
        new("Virtual Drives", ": use ISO, VHD and VHDX files as drives with Windows' own mounting"),
        new("Windows Image", ": see and change the editions, drivers and pieces of a Windows installer image"),
        new("Windows Update Repair", ": one click resets Windows Update when updates won't download or install"),
        new("Your Look", ": Honey, Classic, Glacier or Lagoon, light or dark, any accent"),
        new("Your Sidebar", ": pin favorites, put the tools in your own order and hide the ones you don't use"),
    };

    public static Window ShowFor(Window? owner)
    {
        var w = new WelcomeWindow { Owner = owner };
        w.Show();
        return w;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Terms_Click(object sender, RoutedEventArgs e)
    {
        (Owner as MainWindow)?.OpenSettings("terms");
        Close();
    }
}
