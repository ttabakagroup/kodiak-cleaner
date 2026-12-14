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

    [Fact]
    public void Tray_menu_shows_in_a_window_made_once()
    {
        // Ted, 2026-12-14: 2.9 s "laying out" with nothing else busy. A ContextMenu opens in a see-through pop-up made and thrown away
        // on every open; the tray menus show in TrayMenuWindow instead, one plain window per menu, kept and only shown and hidden.
        Assert.Contains("TrayMenuWindow.Open(menu)", App("NativeTrayIcon.cs"));
        Assert.DoesNotContain("IsOpen = true", App("NativeTrayIcon.cs"));
        var w = App("TrayMenuWindow.cs");
        Assert.Contains("ConditionalWeakTable<ContextMenu, TrayMenuWindow>", w);
        Assert.Contains("AllowsTransparency = false", w);
        Assert.Contains("Deactivated += (_, _) => Hide();", w);
        Assert.Contains("MenuItem.ClickEvent", w);      // a row is its item's Click
        Assert.Contains("ContextMenu.OpenedEvent", w);  // the menu's Opened still runs (Check for Updates' label)
        Assert.DoesNotContain("Close();", w);           // never thrown away
        Assert.Contains("TrayMenuWindow.Prepare(menu)", App("TrayMenu.cs"));
        foreach (var f in new[] { "TrayIcon.cs", "TaskManagerTray.cs" }) Assert.DoesNotContain("IsOpen = false", App(f));
    }
}
