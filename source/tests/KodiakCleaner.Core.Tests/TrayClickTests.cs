using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>Left-clicking the tray icon shows or hides the window, like a taskbar button (Ted, 2026-12-19).</summary>
public class TrayClickTests
{
    [Fact]
    public void Open_and_in_front_hides()
        => Assert.Equal(TrayClickAction.Hide, TrayClick.Decide(visible: true, minimized: false, wasInFront: true, msSinceLastClick: -1, doubleClickMs: 500));

    [Theory]
    [InlineData(false, false, false)] // hidden in the tray
    [InlineData(true, true, false)]   // minimized on the taskbar
    [InlineData(true, false, false)]  // open but behind another window
    public void Away_or_behind_shows(bool visible, bool minimized, bool inFront)
        => Assert.Equal(TrayClickAction.Show, TrayClick.Decide(visible, minimized, inFront, 5000, 500));

    [Fact]
    public void Second_click_of_a_double_click_is_ignored()
    {
        Assert.Equal(TrayClickAction.Ignore, TrayClick.Decide(true, false, true, 120, 500));
        Assert.Equal(TrayClickAction.Hide, TrayClick.Decide(true, false, true, 500, 500));
    }

    [Fact]
    public void Losing_the_foreground_to_the_press_still_counts_as_in_front()
    {
        Assert.True(TrayClick.WasInFront(activeNow: true, deactivatedTick: null, pressTick: 0));
        Assert.True(TrayClick.WasInFront(false, 10_000, 10_040));   // deactivated just before the press
        Assert.True(TrayClick.WasInFront(false, 10_040, 10_000));   // or just after it
        Assert.False(TrayClick.WasInFront(false, 1_000, 10_000));   // long before: another window was in front
        Assert.False(TrayClick.WasInFront(false, null, 10_000));
        Assert.True(TrayClick.WasInFront(false, int.MaxValue - 10, unchecked(int.MaxValue + 20))); // tick count wrapped
    }

    [Fact]
    public void Tray_icon_uses_the_toggle()
    {
        var code = File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", "TrayIcon.cs"]));
        Assert.Contains("_icon.Click += () => LeftClicked(icon)", code);
        Assert.DoesNotContain("_icon.DoubleClick += () => Reopen", code);
    }

    [Fact]
    public void Clicking_the_tray_icon_setting_minimizes_unless_set_to_close()
    {
        Assert.Equal(TrayClickHides.Minimize, TrayClickOption.Parse(null));
        Assert.Equal(TrayClickHides.Minimize, TrayClickOption.Parse("nonsense"));
        Assert.Equal(TrayClickHides.Close, TrayClickOption.Parse("close"));
        Assert.Equal(["Minimizes the Window", "Closes the Window"], TrayClickOption.All.Select(o => o.Label));
        var code = File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", "TrayIcon.cs"]));
        Assert.Contains("TrayClickHides == TrayClickHides.Close) HideInTray()", code);
        var settings = File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", "Settings.cs"]));
        Assert.Contains("ini.Set(\"General\", \"TrayClick\"", settings);
    }
}
