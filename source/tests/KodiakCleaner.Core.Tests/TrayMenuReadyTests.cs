namespace KodiakCleaner.Core.Tests;

/// <summary>
/// The first tray menu after a start took 3.4 s, all of it "laying out", while the log only said the window was busy (Ted, 2026-12-13).
/// The menu is now built unseen soon after start, and a busy line names the job that held the thread.
/// </summary>
public class TrayMenuReadyTests
{
    private static string App(string file) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", file]));

    [Fact]
    public void Tray_menu_is_got_ready_after_start()
    {
        var tray = App("TrayIcon.cs");
        Assert.Contains("PrepareMenuLater(menu);", tray);
        Assert.Contains("TrayMenu.Prepare(menu)", tray);
        Assert.Contains("DispatcherPriority.ApplicationIdle", tray);
        var menu = App("TrayMenu.cs");
        Assert.Contains("public static void Prepare(ContextMenu menu)", menu);
        Assert.DoesNotContain("IsOpen = true", menu); // getting ready never opens it
    }

    [Fact]
    public void Busy_lines_name_the_job()
    {
        var busy = App("BusyWatch.cs");
        Assert.Contains("Hooks.OperationStarted", busy);
        Assert.Contains("Doing(before)", busy);
        Assert.Contains("IAsyncStateMachine", busy);
    }
}
