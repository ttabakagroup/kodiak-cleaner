using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Ted, 2026-11-27: nothing overlaps in a small window: a floor on the window size, and pages that scroll near it.</summary>
public class SmallWindowTests
{
    [Fact]
    public void Main_window_has_the_agreed_minimum_size()
    {
        var xaml = Repo.Read("src", "KodiakCleaner.App", "MainWindow.xaml");
        Assert.Contains("MinWidth=\"960\" MinHeight=\"640\"", xaml);
    }

    [Fact]
    public void Pages_scroll_instead_of_squeezing()
    {
        var host = Repo.Read("src", "KodiakCleaner.App", "Views", "PageHost.cs");
        Assert.Contains("new ScrollViewer", host);
        Assert.Contains("MinHeight", host);
        var archives = Repo.Read("src", "KodiakCleaner.App", "Views", "ArchivesView.xaml");
        Assert.Matches("MinHeight=\"\\d+\">", archives); // the page's floor
        Assert.Contains("x:Name=\"Panes\" MinHeight=\"240\"", archives);
    }
}
