using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Clicking and double-clicking the tray icon (Ted, 2026-12-19): by default a click shows or minimizes the window like a taskbar
/// button and a double-click counts as one click; Settings > General > System Tray picks what each does.
/// </summary>
public class TrayClickTests
{
    [Fact]
    public void Open_and_in_front_minimizes_or_closes()
    {
        Assert.Equal(TrayClickAction.Minimize, TrayClick.Resolve(TrayClickDoes.Minimize, visible: true, minimized: false, wasInFront: true));
        Assert.Equal(TrayClickAction.Close, TrayClick.Resolve(TrayClickDoes.Close, true, false, true));
    }

    [Theory]
    [InlineData(false, false, false)] // hidden in the tray
    [InlineData(true, true, false)]   // minimized on the taskbar
    [InlineData(true, false, false)]  // open but behind another window
    public void Away_or_behind_shows(bool visible, bool minimized, bool inFront)
    {
        Assert.Equal(TrayClickAction.Show, TrayClick.Resolve(TrayClickDoes.Minimize, visible, minimized, inFront));
        Assert.Equal(TrayClickAction.Show, TrayClick.Resolve(TrayClickDoes.Close, visible, minimized, inFront));
    }

    [Fact]
    public void Other_choices()
    {
        Assert.Equal(TrayClickAction.Show, TrayClick.Resolve(TrayClickDoes.Open, true, false, true)); // never hides
        Assert.Equal(TrayClickAction.RunCleaner, TrayClick.Resolve(TrayClickDoes.RunCleaner, false, false, false));
        Assert.Equal(TrayClickAction.Nothing, TrayClick.Resolve(TrayClickDoes.Nothing, true, false, true));
    }

    [Fact]
    public void A_click_waits_only_when_the_double_click_has_its_own_job()
    {
        Assert.False(TrayClick.WaitsForDoubleClick(TrayClickDoes.Minimize, TrayClickDoes.SameAsClick));
        Assert.False(TrayClick.WaitsForDoubleClick(TrayClickDoes.Close, TrayClickDoes.Close));
        Assert.True(TrayClick.WaitsForDoubleClick(TrayClickDoes.Minimize, TrayClickDoes.RunCleaner));
        Assert.True(TrayClick.IsSecondClick(120, 500));
        Assert.False(TrayClick.IsSecondClick(500, 500));
        Assert.False(TrayClick.IsSecondClick(-1, 500));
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
    public void Settings_choices_and_defaults()
    {
        Assert.Equal(["Minimizes the Window", "Closes the Window", "Only Opens the Window", "Runs the Cleaner", "Does Nothing"],
            TrayClickOption.Click.Select(o => o.Label));
        Assert.Equal("Same as One Click", TrayClickOption.DoubleClick[0].Label);
        // A closed drop-down shows ToString, so it must be the label (Ted 2026-12-19 saw the record text).
        Assert.All(TrayClickOption.DoubleClick, o => Assert.Equal(o.Label, o.ToString()));
        Assert.Equal(TrayClickOption.Click.Count + 1, TrayClickOption.DoubleClick.Count);
        Assert.Equal(TrayClickDoes.Minimize, TrayClickOption.ParseClick(null));
        Assert.Equal(TrayClickDoes.Minimize, TrayClickOption.ParseClick("SameAsClick")); // not a single-click choice
        Assert.Equal(TrayClickDoes.Close, TrayClickOption.ParseClick("close"));          // 0.9.77.12's value still reads
        Assert.Equal(TrayClickDoes.SameAsClick, TrayClickOption.ParseDoubleClick("nonsense"));
        Assert.Equal(TrayClickDoes.RunCleaner, TrayClickOption.ParseDoubleClick("RunCleaner"));
    }

    [Fact]
    public void Tray_icon_uses_the_settings()
    {
        string App(string f) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", f]));
        var code = App("TrayIcon.cs");
        Assert.Contains("_icon.Click += () => LeftClicked(icon)", code);
        Assert.DoesNotContain("_icon.DoubleClick += () => Reopen", code);
        Assert.Contains("TrayClick.WaitsForDoubleClick(s.TrayClick, s.TrayDoubleClick)", code);
        Assert.Contains("ini.Set(\"General\", \"TrayDoubleClick\"", App("Settings.cs"));
    }
}
