namespace KodiakCleaner.App;

/// <summary>
/// Starts Kodiak Cleaner. The uninstall cleanup that needs no window (Task Scheduler as administrator, or a quiet
/// uninstall) runs here before WPF starts, so it also works where no desktop is available to draw on.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (UninstallCleanup.TryRunWithoutWindow(args)) return;
        if (RecycleBinMenuCheck.TryRun(args)) return;
        // Already open (often in the system tray): hand over before settings, WPF or Skip UAC's second copy (Ted, 2026-12-13).
        if (EarlyHandOff.TryHandOff(args)) return;
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
