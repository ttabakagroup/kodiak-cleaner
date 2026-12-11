using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// The tray menu took about 10 s to open and the window a minute to come back after a while in the tray (Ted, 2026-12-11): the
/// idle trim emptied the whole working set. These keep that from coming back and check the "slow to appear" log line.
/// </summary>
public class SlowTrayTests
{
    private static string App(params string[] path) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", .. path]));

    [Fact]
    public void Idle_trim_never_empties_the_working_set()
    {
        foreach (var file in Directory.EnumerateFiles(Repo.File(["src", "KodiakCleaner.App"]), "*.cs", SearchOption.AllDirectories))
        {
            var code = string.Join('\n', File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("///") && !l.TrimStart().StartsWith("//")));
            Assert.DoesNotContain("EmptyWorkingSet", code);
            Assert.DoesNotContain("SetProcessWorkingSetSize", code);
        }
        Assert.Contains("GC.Collect", App("IdleMemory.cs")); // unused .NET memory still goes back
    }

    [Fact]
    public void Only_slow_opens_are_noted()
    {
        Assert.Null(SlowOpen.Line("The tray menu", 0));
        Assert.Null(SlowOpen.Line("The tray menu", 999));
        Assert.Equal("The tray menu took 1.0 s to appear", SlowOpen.Line("The tray menu", 1000));
        Assert.Equal("The window took 12.3 s to appear", SlowOpen.Line("The window", 12_345));
    }

    [Fact]
    public void Elapsed_survives_the_tick_count_wrapping()
    {
        Assert.Equal(250, SlowOpen.Elapsed(1000, 1250));
        Assert.Equal(20, SlowOpen.Elapsed(int.MaxValue - 9, unchecked(int.MaxValue + 11)));
        Assert.Equal(20, SlowOpen.Elapsed(-10, 10));
    }

    [Fact]
    public void Tray_menu_and_window_note_slow_opens()
    {
        var tray = App("TrayIcon.cs");
        Assert.Contains("NoteIfSlow(\"The tray menu\"", tray);
        Assert.Contains("NoteIfSlow(\"The window\"", tray);
        Assert.Contains("GetMessageTime()", App("NativeTrayIcon.cs"));
    }

    [Theory]
    [InlineData(false, 30, false, false, false, true)]   // any other tool is let go
    [InlineData(false, 30, true, false, false, false)]   // Open To's page and the most used stay
    [InlineData(false, 30, false, true, false, false)]   // the page that was open stays
    [InlineData(false, 30, false, false, true, false)]   // a tool that's working stays
    [InlineData(true, 30, false, false, false, false)]   // Optimized Mode keeps every tool
    [InlineData(false, 0, false, false, false, false)]   // Unused Tools Give Back Memory: Never
    public void In_the_tray_only_the_kept_tools_stay(bool optimized, int freeAfter, bool isKept, bool isOpen, bool isBusy, bool freed) =>
        Assert.Equal(freed, ReadyTools.FreeWhileHidden(optimized, freeAfter, isKept, isOpen, isBusy));

    [Fact]
    public void Tray_keeps_the_return_page_then_the_most_used()
    {
        var uses = new Dictionary<string, double> { ["startup"] = 9, ["programs"] = 5, ["fonts"] = 1 };
        var likely = ReadyTools.Predict("cleaner", null, uses, new[] { "registry" }, new[] { "cleaner", "startup", "programs", "fonts", "registry" });
        Assert.Equal(new[] { "cleaner", "startup", "programs" }, ReadyTools.KeepWhileHidden("cleaner", likely));
        // Open To = Last Page Used: the page it comes back to leads, never twice.
        Assert.Equal(new[] { "fonts", "cleaner", "startup" }, ReadyTools.KeepWhileHidden("Fonts", likely));
        Assert.Equal(new[] { "startup", "programs" }, ReadyTools.KeepWhileHidden(null, new[] { "startup", "programs" }));
    }

    [Fact]
    public void Idle_trim_lets_go_of_tools_first_and_waits_for_the_window()
    {
        var idle = App("IdleMemory.cs");
        Assert.True(idle.IndexOf("ReadyToolsService.LetGoWhileHidden()", StringComparison.Ordinal) < idle.IndexOf("Trim(\"hidden in the system tray\")", StringComparison.Ordinal));
        var ready = App("ReadyToolsService.cs");
        Assert.Contains("if (_vm is null || _resting) return;", ready);
        Assert.Contains("_resting = false; PlanNow();", ready);
    }

    [Fact]
    public void Slow_lines_say_where_the_time_went()
    {
        var parts = new[] { ("waiting", 30L), ("showing", 300L), ("laying out", 8400L), ("drawing", 500L) };
        Assert.Equal("The window took 9.2 s to appear (showing 0.3 s, laying out 8.4 s, drawing 0.5 s)", SlowOpen.Line("The window", 9230, parts));
        Assert.Null(SlowOpen.Line("The window", 900, parts));
    }

    [Fact]
    public void Busy_watch_and_tray_start_preparation_are_on()
    {
        Assert.Contains("BusyWatch.Start(Dispatcher)", App("App.xaml.cs"));
        Assert.Contains("window.PrepareWhileHidden()", App("App.xaml.cs"));
        Assert.Contains("DispatcherPriority.Send", App("BusyWatch.cs"));
    }
}
