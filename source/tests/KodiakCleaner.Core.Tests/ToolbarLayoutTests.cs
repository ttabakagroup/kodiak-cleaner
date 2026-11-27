using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class ToolbarLayoutTests
{
    [Fact]
    public void Every_style_is_offered_once_with_the_default_first()
    {
        Assert.Equal(Enum.GetValues<ToolbarLayout>().Length, ToolbarLayouts.All.Count);
        Assert.Equal(ToolbarLayouts.All.Count, ToolbarLayouts.All.Select(a => a.Layout).Distinct().Count());
        Assert.Equal(ToolbarLayouts.Default, ToolbarLayouts.All[0].Layout);
        Assert.Equal(ToolbarLayout.PopOutIcons, ToolbarLayouts.Default); // Ted's pick: pop-out panels plus shrinking to icons
    }

    [Theory]
    [InlineData(null, ToolbarLayout.PopOutIcons)]
    [InlineData("", ToolbarLayout.PopOutIcons)]
    [InlineData("rail", ToolbarLayout.Rail)]
    [InlineData("More", ToolbarLayout.More)]
    [InlineData("Wrap", ToolbarLayout.PopOutIcons)]
    [InlineData("42", ToolbarLayout.PopOutIcons)]
    public void Saved_values_read_back(string? text, ToolbarLayout expected) => Assert.Equal(expected, ToolbarLayouts.Parse(text));

    [Fact]
    public void Every_style_round_trips() =>
        Assert.All(Enum.GetValues<ToolbarLayout>(), l => Assert.Equal(l, ToolbarLayouts.Parse(l.ToString())));

    [Fact]
    public void Only_the_pop_out_and_icon_styles_shrink_or_pop_out()
    {
        Assert.True(ToolbarLayouts.CanShrink(ToolbarLayout.PopOutIcons));
        Assert.True(ToolbarLayouts.CanShrink(ToolbarLayout.Icons));
        Assert.False(ToolbarLayouts.CanShrink(ToolbarLayout.PopOut));
        Assert.False(ToolbarLayouts.CanShrink(ToolbarLayout.More));
        Assert.True(ToolbarLayouts.OpensPopOut(ToolbarLayout.PopOut));
        Assert.False(ToolbarLayouts.OpensPopOut(ToolbarLayout.Rail));
    }

    [Fact]
    public void More_keeps_everything_when_it_fits() => Assert.Equal(4, ToolbarLayouts.FitCount([90, 90, 90, 90], 360, 80));

    [Fact]
    public void More_keeps_room_for_itself_when_something_doesnt_fit()
    {
        // 5 x 90 = 450 doesn't fit in 400; with More (80) only 3 fit (270 + 80 = 350; 4 would be 440).
        Assert.Equal(3, ToolbarLayouts.FitCount([90, 90, 90, 90, 90], 400, 80));
        Assert.Equal(0, ToolbarLayouts.FitCount([90, 90], 100, 80));
        Assert.Equal(0, ToolbarLayouts.FitCount([90], 10, 80));
    }

    [Fact]
    public void Archives_toolbar_declares_its_groups_once_in_a_GroupToolbar()
    {
        var xaml = Repo.Read("src", "KodiakCleaner.App", "Views", "ArchivesView.xaml");
        Assert.Contains("<local:GroupToolbar", xaml);
        Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(xaml, "<local:ToolGroup ").Count);
        // Close is its own button next to Tools (Ted, 2026-11-27), not in File.
        Assert.Matches("Key=\"tools\"[\\s\\S]*</local:ToolGroup>\\s*(<!--[^>]*-->\\s*)?<local:ToolGroup Key=\"close\"[^>]*IsCommand=\"True\"", xaml);
        var file = xaml[xaml.IndexOf("Key=\"file\"")..];
        Assert.DoesNotContain("CloseCommand", file[..file.IndexOf("</local:ToolGroup>")]);
        Assert.DoesNotContain("Style=\"{StaticResource GroupTile}\"", xaml); // the group buttons are made by GroupToolbar
    }
}
