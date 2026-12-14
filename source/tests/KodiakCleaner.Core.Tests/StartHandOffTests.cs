using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Opening Kodiak Cleaner while it sat in the system tray took several seconds (Ted, 2026-12-13): with Skip UAC on, the new copy
/// started a third one through Task Scheduler before handing over. A plain start now hands over first thing.
/// </summary>
public class StartHandOffTests
{
    private static string App(params string[] path) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", .. path]));

    [Theory]
    [InlineData(new string[0], true)]
    [InlineData(new[] { "--tray" }, true)]
    [InlineData(new[] { "/minimized" }, true)]
    [InlineData(new[] { "--startup" }, true)]
    [InlineData(new[] { "--page=startup" }, true)]
    [InlineData(new[] { "--activate" }, true)]
    [InlineData(new[] { "--page=" }, false)]
    [InlineData(new[] { "/clean" }, false)]
    [InlineData(new[] { "/schedule:abc" }, false)]
    [InlineData(new[] { "--restarted" }, false)]
    [InlineData(new[] { "--updated" }, false)]
    [InlineData(new[] { "--elevated", "--page=startup" }, false)]
    [InlineData(new[] { @"C:\Files\image.iso" }, false)]
    [InlineData(new[] { "--uninstall-user" }, false)]
    public void Only_starts_that_open_the_window_are_handed_over_early(string[] args, bool plain) =>
        Assert.Equal(plain, StartHandOff.IsPlainStart(args));

    [Fact]
    public void Hand_off_matches_what_the_app_did()
    {
        Assert.Equal("--activate|False", Text(StartHandOff.Decide([])));
        Assert.Equal("--page=startup|False", Text(StartHandOff.Decide(["--page=startup"])));
        Assert.Equal("--page=startup|False", Text(StartHandOff.Decide(["--tray", "--page=startup"])));
        Assert.True(StartHandOff.Decide(["--startup"]).Leave);
        Assert.True(StartHandOff.Decide(["--tray"]).Leave);
        Assert.True(StartHandOff.Decide(["--silent"]).Leave);
    }

    private static string Text((string[] Send, bool Leave) d) => string.Join(" ", d.Send) + "|" + d.Leave;

    [Fact]
    public void Launch_time_travels_with_the_hand_off_and_comes_off_again()
    {
        var sent = StartHandOff.WithLaunched(["--activate"], -12345);
        var back = StartHandOff.TakeLaunched(sent, out var launched);
        Assert.Equal(new[] { "--activate" }, back);
        Assert.Equal(-12345, launched);
        Assert.Equal(new[] { "--page=x" }, StartHandOff.TakeLaunched(["--page=x"], out var none));
        Assert.Null(none);
    }

    [Fact]
    public void Hand_off_comes_before_settings_wpf_and_skip_uac()
    {
        var main = App("Program.cs");
        Assert.True(main.IndexOf("EarlyHandOff.TryHandOff", StringComparison.Ordinal) < main.IndexOf("new App()", StringComparison.Ordinal));
        var start = App("App.xaml.cs");
        Assert.Contains("!SingleInstance.IsRunning && Integration.TryLaunchViaTask(args)", start);
        Assert.Contains("StartHandOff.TakeLaunched", start);
        Assert.Contains("StartHandOff.StartupArg", App("Integration.cs"));
    }
}
