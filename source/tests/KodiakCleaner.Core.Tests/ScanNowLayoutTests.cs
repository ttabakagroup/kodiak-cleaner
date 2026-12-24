using System.Text.RegularExpressions;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// The scan tools are laid out as the Troubleshooter (design audit, Ted 2026-12-24 "Do all of it"): the big glass Scan Now,
/// centered, from the shared ScanNowButton, and the results hidden until a scan has run.
/// </summary>
public class ScanNowLayoutTests
{
    public static readonly TheoryData<string> Pages = new()
    {
        "TroubleshooterView.xaml", "CheckupView.xaml", "CrashWakeView.xaml", "DriveHealthView.xaml", "RegistryView.xaml",
        "LargeFilesView.xaml", "EmptyFoldersView.xaml", "DuplicatesView.xaml",
    };

    private static string Page(string name) => File.ReadAllText(Repo.File("src", "KodiakCleaner.App", "Views", name));

    [Theory, MemberData(nameof(Pages))]
    public void Scan_tools_use_the_shared_big_button(string name)
    {
        var xaml = Page(name);
        Assert.Matches("<\\w+:ScanNowButton\\b", xaml);
        // One copy of the glass style: in ScanNowButton.xaml, never pasted into a page again.
        Assert.DoesNotContain("x:Key=\"BigRoundButton\"", xaml);
    }

    [Theory, MemberData(nameof(Pages))]
    public void Results_wait_for_a_scan(string name)
    {
        if (name is "TroubleshooterView.xaml" or "DriveHealthView.xaml") return; // own result cards; Drive Health keeps its drive list
        Assert.Matches("Visibility=\"\\{Binding Has(Checked|Scanned|Searched)", Page(name));
    }

    [Fact]
    public void Scan_now_glides_and_counts()
    {
        var button = File.ReadAllText(Repo.File("src", "KodiakCleaner.App", "Views", "ScanNowButton.xaml.cs"));
        Assert.Contains("Percent", button);
        Assert.Contains("BackgroundTasks", button);
    }

    [Fact]
    public void No_page_left_with_a_sliding_only_bar()
    {
        // Filling percentages (Ted, 2026-12-24): every task bar follows its page's task, so it fills when the task can count.
        var bad = Directory.GetFiles(Repo.File("src", "KodiakCleaner.App", "Views"), "*View.xaml")
            .Where(f => Regex.IsMatch(File.ReadAllText(f), "<ProgressBar\\b[^>]*IsIndeterminate=\"True\""))
            .Select(Path.GetFileName).ToList();
        Assert.True(bad.Count == 0, "Use views:TaskProgressBar in: " + string.Join(", ", bad));
    }
}
