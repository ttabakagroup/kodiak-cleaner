using System.Text.RegularExpressions;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Audit 2026-12-22 (Ted: "go ahead with all the suggestions"): pages are made when used, the window comes up in stages,
/// slow pages draw first, and the page sweep stays a testing tool.</summary>
public class StartSpeedTests
{
    private static string Main() => Repo.Read("src", "KodiakCleaner.App", "ViewModels", "MainViewModel.cs").Replace("\r\n", "\n");

    [Fact]
    public void Only_the_cleaner_and_settings_are_made_at_start()
    {
        var main = Main();
        var start = main.IndexOf("public MainViewModel()", StringComparison.Ordinal);
        var ctor = main[start..main.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        var made = Regex.Matches(ctor, @"new (\w+ViewModel)\(").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(new[] { "CleanerViewModel", "SettingsViewModel" }, made);
        // Every other page is made by its property, recorded so KeyOf never has to make one.
        foreach (Match p in Regex.Matches(main, @"public (\w+ViewModel) (\w+) =>"))
            Assert.Matches($@"_\w+ \?\?= (Made\(""\w+"", new {p.Groups[1].Value}\(|Make{p.Groups[2].Value}\(\))", main[p.Index..main.IndexOf('\n', p.Index)]);
        // Comparing a page entry with a page property makes the page; entries are found by key instead.
        Assert.DoesNotContain("p.Content ==", main);
        foreach (Match p in Regex.Matches(main, @"Pinnable\.Add\(new NavPage\(""[^""]+"", ""[^""]+"", (\S+)"))
            Assert.StartsWith("()", p.Groups[1].Value);
    }

    [Fact]
    public void Tools_list_fills_after_the_first_frame_and_slow_pages_draw_first()
    {
        var main = Main();
        Assert.Contains("_toolsWait ? new List<NavPage>() : tools", main);
        Assert.Contains("DispatcherPriority.ApplicationIdle, ShowTools", main);
        Assert.Contains("LoadAfterDrawn: true", main);
        foreach (var page in new[] { "ResourceWatchViewModel", "FontsViewModel", "DriveHealthViewModel" })
            Assert.Contains("public bool LoadAfterDrawn => true;", Repo.Read("src", "KodiakCleaner.App", "ViewModels", page + ".cs"));
    }

    [Fact]
    public void Page_sweep_is_only_for_testing()
    {
        var sweep = Repo.Read("src", "KodiakCleaner.App", "PageSweep.cs");
        Assert.Contains("Environment.GetEnvironmentVariable(Variable)", sweep);
        Assert.DoesNotContain("HttpClient", sweep);
        // Nothing in the app turns it on; only the test script sets the variable.
        foreach (var file in Directory.EnumerateFiles(Repo.File("src"), "*.cs", SearchOption.AllDirectories))
            Assert.DoesNotContain("KODIAK_PAGE_SWEEP\"", Path.GetFileName(file) == "PageSweep.cs" ? "" : File.ReadAllText(file));
        Assert.Contains("KODIAK_PAGE_SWEEP=", Repo.Read("tools", "page-sweep.sh"));
    }
}
