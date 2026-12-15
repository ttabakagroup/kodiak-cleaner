using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>The main window's size (Ted, 2026-11-28): comfortable for every tool, maximized on small screens, remembered.</summary>
public class WindowSizeTests
{
    [Theory]
    [InlineData(1920, 1032, 1.0)] // 1920x1080 at 100%, taskbar at the bottom
    [InlineData(2560, 1392, 1.25)] // 1440p at 100% with Text Size 125%
    [InlineData(2048, 1112, 1.0)] // 2560x1440 at 125%
    public void Opens_at_the_comfortable_size_where_it_fits(double w, double h, double scale)
    {
        var (width, height, maximized) = WindowSize.Default(w, h, scale);
        Assert.False(maximized);
        Assert.Equal(WindowSize.ComfortableWidth, width);
        Assert.Equal(WindowSize.ComfortableHeight, height);
    }

    [Theory]
    [InlineData(1366, 728)] // 1366x768 laptop
    [InlineData(1536, 824)] // 1920x1080 at 125%
    [InlineData(1280, 672)] // 1920x1080 at 150%
    [InlineData(1440, 852)] // 1440x900 at 100%
    [InlineData(1707, 912)] // 2560x1440 at 150%
    [InlineData(1600, 852)] // 1600x900 at 100%
    public void Opens_maximized_on_screens_too_small_for_it(double w, double h)
    {
        var (width, height, maximized) = WindowSize.Default(w, h);
        Assert.True(maximized);
        // Restored, it still fits on that screen with room around it.
        Assert.True(width <= w * WindowSize.MaxScreenShare && height <= h * WindowSize.MaxScreenShare);
    }

    [Fact]
    public void A_bigger_text_size_can_tip_it_into_maximized()
    {
        Assert.False(WindowSize.Default(1920, 1032, 1.0).Maximized);
        var (width, height, maximized) = WindowSize.Default(1920, 1032, 1.3);
        Assert.True(maximized);
        Assert.True(width <= 1920 && height <= 1032);
    }

    [Fact]
    public void An_unknown_screen_gets_the_comfortable_size() =>
        Assert.Equal((WindowSize.ComfortableWidth, WindowSize.ComfortableHeight, false), WindowSize.Default(0, double.NaN));

    [Fact]
    public void The_comfortable_size_is_never_below_the_minimum()
    {
        Assert.True(WindowSize.ComfortableWidth >= WindowSize.MinWidth);
        Assert.True(WindowSize.ComfortableHeight >= WindowSize.MinHeight);
    }

    [Theory]
    [InlineData("100,50,1440,900", 100, 50, 1440, 900, false)]
    [InlineData("-1800,20,1600,960,max", -1800, 20, 1600, 960, true)]
    [InlineData(" 10 , 20 , 1000 , 700 , MAX ", 10, 20, 1000, 700, true)]
    public void Saved_places_round_trip(string text, int l, int t, int w, int h, bool max)
    {
        var p = WindowSize.Placement.Parse(text);
        Assert.Equal(new WindowSize.Placement(l, t, w, h, max), p);
        Assert.Equal(p, WindowSize.Placement.Parse(p!.Value.ToString()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1,2,3")]
    [InlineData("a,b,c,d")]
    [InlineData("0,0,1440,900,min")]
    [InlineData("0,0,50,900")]
    [InlineData("0,0,1440,-5")]
    [InlineData("0,0,1440,900,max,extra")]
    public void Broken_saved_places_are_ignored(string? text) => Assert.Null(WindowSize.Placement.Parse(text));

    [Fact]
    public void A_window_that_fits_keeps_its_exact_place()
    {
        var p = new WindowSize.Placement(200, 100, 1440, 900, false);
        Assert.Equal(p, p.KeptOn(0, 0, 1920, 1032));
    }

    [Fact]
    public void A_window_off_the_edge_is_moved_back_on()
    {
        var p = new WindowSize.Placement(1500, 600, 1440, 900, false).KeptOn(0, 0, 1920, 1032);
        Assert.Equal(new WindowSize.Placement(480, 132, 1440, 900, false), p);
        var left = new WindowSize.Placement(-3000, -50, 1440, 900, false).KeptOn(0, 0, 1920, 1032);
        Assert.Equal((0, 0), (left.Left, left.Top));
    }

    [Fact]
    public void A_window_from_a_bigger_screen_shrinks_to_the_smaller_one()
    {
        var p = new WindowSize.Placement(100, 100, 2400, 1300, true).KeptOn(0, 0, 1366, 728);
        Assert.Equal(new WindowSize.Placement(0, 0, 1366, 728, true), p);
    }

    [Fact]
    public void A_window_snapped_to_the_edges_comes_back_exactly_there()
    {
        // Snapped to the right and bottom edges: what shows touches them and the 7 px invisible border reaches past (Ted, 2026-12-15).
        var p = new WindowSize.Placement(1920 - 1440 + 7, 1032 - 900 + 7, 1440, 900, false);
        Assert.Equal(p, p.KeptOn(0, 0, 1920, 1032, hangSide: 7, hangBottom: 7));
        // Snapped left, and as wide as the screen: the border hangs past both sides.
        var wide = new WindowSize.Placement(-7, 0, 1934, 800, false);
        Assert.Equal(wide, wide.KeptOn(0, 0, 1920, 1032, 7, 7));
        // Without the hang (the old rule) it was pulled 7 px in from the edge.
        Assert.Equal(1920 - 1440, p.KeptOn(0, 0, 1920, 1032).Left);
        // Never past the hang: further off is still pulled back.
        Assert.Equal(-7, new WindowSize.Placement(-200, 0, 1440, 900, false).KeptOn(0, 0, 1920, 1032, 7, 7).Left);
    }

    [Fact]
    public void A_second_screen_on_the_left_keeps_negative_places()
    {
        var p = new WindowSize.Placement(-1800, 50, 1440, 900, false);
        Assert.Equal(p, p.KeptOn(-1920, 0, 1920, 1040));
    }

    [Theory]
    [InlineData(960, 1920, 960)] // fits: the designed minimum
    [InlineData(960, 1024, 960)] // a 1024 px wide laptop: still 960, so it can be made a little smaller
    [InlineData(640, 560, 280)] // too short for 640: a quarter of the screen (half each way)
    [InlineData(1200, 1024, 512)] // a big Text Size on a small screen
    [InlineData(960, 0, 960)] // unknown screen
    public void The_smallest_size_never_exceeds_the_screen(int designed, int area, int expected)
    {
        var smallest = WindowSize.SmallestOn(designed, area);
        Assert.Equal(expected, smallest);
        if (area > 0) Assert.True(smallest <= area);
    }

    [Fact]
    public void A_title_bar_on_screen_stays_put() =>
        Assert.Equal((0, 0), WindowSize.KeepGrabbable(800, 15, (0, 0, 1920, 1040), 8));

    [Fact]
    public void A_title_bar_dragged_above_the_screen_comes_back_down() =>
        Assert.Equal((0, 23), WindowSize.KeepGrabbable(800, -15, (0, 0, 1920, 1040), 8));

    [Fact]
    public void A_title_bar_dragged_under_the_taskbar_or_off_the_side_comes_back()
    {
        Assert.Equal((0, -169), WindowSize.KeepGrabbable(800, 1200, (0, 0, 1920, 1040), 8));
        Assert.Equal((2408, 0), WindowSize.KeepGrabbable(-2400, 300, (0, 0, 1920, 1040), 8));
    }

    [Fact]
    public void A_second_screen_counts_too() =>
        Assert.Equal((0, 0), WindowSize.KeepGrabbable(-1000, 20, (-1920, 0, 1920, 1040), 8));
}
