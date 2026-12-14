using KodiakCleaner.Core.Appearance;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Kodiak Cleaner flashed white while it loaded (Ted, 2026-12-14): Windows showed the new window before WPF drew anything. Now a
/// loading screen in the accent color says "Loading" straight away and the window stays cloaked until its first frame is drawn.
/// </summary>
public class LoadingScreenTests
{
    private static string App(params string[] path) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", .. path]));

    [Fact]
    public void Dots_come_and_go_only_with_motion()
    {
        Assert.Equal(new[] { "", ".", "..", "...", "" }, Enumerable.Range(0, 5).Select(i => LoadingScreen.Dots(i, true)));
        Assert.Equal("...", LoadingScreen.Dots(2, false));
    }

    [Fact]
    public void The_words_always_read_on_the_accent()
    {
        // Every swatch over both a light and a dark scheme's colors (Honey and Glacier's page background and text).
        var grounds = new[] { ("#F5EFE6", "#3D2B1F"), ("#1E1815", "#EDE6DC"), ("#F1F3F3", "#4C5A63"), ("#1E2528", "#EAEEEE") };
        foreach (var (_, hex) in AccentShades.Swatches.Append(("Glacier", "#6C93A6")).Append(("Honey", "#D9A441")))
            foreach (var (a, b) in grounds)
                Assert.True(AccentShades.Contrast(hex, LoadingScreen.TextOn(hex, a, b)) >= 4.5, $"{hex} on {a}/{b}");
        // A pair that already reads well is kept exactly: Honey's gold gets Honey's own dark brown.
        Assert.Equal("#3D2B1F", LoadingScreen.TextOn("#D9A441", "#F5EFE6", "#3D2B1F"));
    }

    [Fact]
    public void The_loading_screen_is_up_before_the_window_is_built()
    {
        var start = App("App.xaml.cs");
        int splash = start.IndexOf("LoadingSplash.Show(", StringComparison.Ordinal);
        Assert.True(splash > start.IndexOf("ThemeManager.Apply();", StringComparison.Ordinal), "it takes the scheme's accent");
        Assert.True(splash < start.IndexOf("new MainWindow", StringComparison.Ordinal), "it must show before the window is built");
        Assert.Contains("openMode == OpenMode.Window", start); // never for tray, minimized or windowless starts
    }

    [Fact]
    public void The_window_stays_cloaked_until_its_first_frame_and_then_the_loading_screen_goes()
    {
        var window = App("MainWindow.xaml.cs");
        Assert.Contains("HideUntilDrawn();", window);
        Assert.Contains("ContentRendered += (_, _) => FirstFrameDrawn();", window);
        Assert.Contains("LoadingSplash.Done();", window);
        Assert.Contains("failsafe", window); // never left hidden
        Assert.Contains("WindowState == WindowState.Minimized) return;", window); // a minimized start keeps its taskbar button
        // The loading screen draws on its own thread, so it keeps moving while the window's thread builds the window.
        var splash = App("LoadingSplash.cs");
        Assert.Contains("new Thread(", splash);
        Assert.Contains("LoadingScreen.LongestMs", splash);
    }
}
