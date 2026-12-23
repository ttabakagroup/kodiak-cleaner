using KodiakCleaner.Core.Util;
using Xunit;
using Box = KodiakCleaner.Core.Util.WindowSnap.Box;

namespace KodiakCleaner.Core.Tests;

/// <summary>Snap to Screen Edges (Ted, 2026-12-11).</summary>
public class WindowSnapTests
{
    // A 1920x1080 screen whose taskbar takes the bottom 48 pixels.
    private static readonly Box Work = new(0, 0, 1920, 1032);
    private const int Distance = 12, Hold = 160;

    private static Box Window(int left, int top, int width = 1600, int height = 960) => new(left, top, left + width, top + height);

    [Fact]
    public void Far_from_the_edges_nothing_moves()
    {
        var (dx, dy, fx, fy) = WindowSnap.Move(Window(100, 40), Work, Distance, Hold);
        Assert.Equal((0, 0, false, false), (dx, dy, fx, fy));
    }

    [Theory]
    [InlineData(12, -12)]   // just inside: snaps out to the edge
    [InlineData(5, -5)]
    [InlineData(13, 0)]     // one pixel too far: free
    [InlineData(-40, 40)]   // pushed past a little: held at the edge
    [InlineData(-160, 160)] // right at the hold distance: still held
    public void The_left_edge_snaps_and_holds(int left, int expected)
    {
        var (dx, _, freeX, _) = WindowSnap.Move(Window(left, 40), Work, Distance, Hold);
        Assert.Equal(expected, dx);
        Assert.False(freeX);
    }

    [Fact]
    public void Pushed_well_past_the_edge_it_lets_go()
    {
        var (dx, _, freeX, _) = WindowSnap.Move(Window(-161, 40), Work, Distance, Hold);
        Assert.Equal(0, dx);
        Assert.True(freeX);
    }

    [Fact]
    public void The_right_and_bottom_edges_snap_to_the_work_area_so_the_taskbar_stays_clear()
    {
        // Right edge at 1930 (10 past), bottom at 1040 (8 over the taskbar).
        var (dx, dy, _, _) = WindowSnap.Move(Window(330, 80), Work, Distance, Hold);
        Assert.Equal(-10, dx);
        Assert.Equal(-8, dy);
    }

    [Fact]
    public void Locked_never_lets_go()
    {
        var hold = WindowSnap.Scaled(WindowSnap.HoldPixels(SnapHold.Locked), 1.5);
        var (dx, _, freeX, _) = WindowSnap.Move(Window(-1500, 40), Work, Distance, hold);
        Assert.Equal(1500, dx);
        Assert.False(freeX);
    }

    [Fact]
    public void A_window_as_wide_as_the_screen_keeps_its_left_edge()
    {
        var (dx, _, _, _) = WindowSnap.Move(Window(-4, 40, 1920), Work, Distance, Hold);
        Assert.Equal(4, dx);
    }

    [Fact]
    public void After_letting_go_it_snaps_onto_the_next_screen_without_holding()
    {
        var next = new Box(1920, 0, 3840, 1080);
        Assert.Equal((-8, 0), WindowSnap.SnapOnto(Window(1928, 300), next, Distance, true, false));
        // Partly still on the first screen: no hold pulls it across.
        Assert.Equal((0, 0), WindowSnap.SnapOnto(Window(1800, 300), next, Distance, true, false));
    }

    [Fact]
    public void Resizing_snaps_only_the_edge_being_dragged()
    {
        // Dragging the right edge (WMSZ_RIGHT = 2) to 1912: it snaps to 1920; the left edge, 6 from the screen's, stays.
        var r = WindowSnap.Resize(new Box(6, 40, 1912, 900), 2, Work, Distance, Hold);
        Assert.Equal(new Box(6, 40, 1920, 900), r);
        // Bottom-right corner (8) over the taskbar: held to the work area.
        r = WindowSnap.Resize(new Box(100, 40, 1700, 1100), 8, Work, Distance, Hold);
        Assert.Equal(new Box(100, 40, 1700, 1032), r);
    }

    [Fact]
    public void Distances_scale_with_the_screen_and_saved_values_are_checked()
    {
        Assert.Equal(18, WindowSnap.Scaled(12, 1.5));
        Assert.Equal(WindowSnap.Locked, WindowSnap.Scaled(WindowSnap.Locked, 2));
        Assert.Equal(WindowSnap.DefaultDistance, WindowSnap.NormalizeDistance(500));
        Assert.Equal(24, WindowSnap.NormalizeDistance(24));
        Assert.Equal(SnapHold.Firm, WindowSnap.ParseHold("nonsense"));
        Assert.Equal(SnapHold.Locked, WindowSnap.ParseHold("locked"));
        Assert.True(WindowSnap.DefaultDistance <= 12, "Ted: it shouldn't take too many pixels before it locks");
    }
    // Back from maximized or the tray (Ted, 2026-12-23): a snapped place comes back, on whichever screen the window returns to.
    private static readonly Box Wide = new(1920, 0, 4480, 1392); // a 2560x1440 screen to the right, taskbar 48 px

    [Fact]
    public void Back_on_the_same_screen_nothing_moves()
    {
        var last = Window(137, 52, 1200, 800);
        Assert.Equal(last, WindowSnap.BackTo(last, Work, Work, false, false, false, false));
    }

    [Fact]
    public void Snapped_to_the_left_half_comes_back_to_the_left_half()
    {
        var half = new Box(0, 0, 960, 1032);
        Assert.Equal(half, WindowSnap.BackTo(half, Work, Work, true, true, false, true));
    }

    [Fact]
    public void Snapped_to_the_right_half_on_another_screen_keeps_its_width_and_fills_the_height()
    {
        var half = new Box(960, 0, 1920, 1032);
        Assert.Equal(new Box(4480 - 960, 0, 4480, 1392), WindowSnap.BackTo(half, Work, Wide, false, true, true, true));
    }

    [Fact]
    public void A_corner_quarter_stays_in_its_corner_when_the_taskbar_grows()
    {
        var quarter = new Box(960, 516, 1920, 1032);
        var taller = new Box(0, 0, 1920, 1000);
        Assert.Equal(new Box(960, 1000 - 516, 1920, 1000), WindowSnap.BackTo(quarter, Work, taller, false, false, true, true));
    }

    [Fact]
    public void A_free_window_keeps_its_distance_on_another_screen_and_stays_inside_it()
    {
        var last = Window(100, 40, 1200, 800);
        Assert.Equal(new Box(2020, 40, 3220, 840), WindowSnap.BackTo(last, Work, Wide, false, false, false, false));
        var big = Window(400, 100, 1600, 960);
        var small = new Box(1920, 0, 3200, 720);
        Assert.Equal(new Box(1920, 0, 3200, 720), WindowSnap.BackTo(big, Work, small, false, false, false, false));
    }

    [Fact]
    public void Filling_the_screen_top_to_bottom_fills_the_new_one()
    {
        var tall = new Box(300, 0, 1100, 1032);
        Assert.Equal(new Box(2220, 0, 3020, 1392), WindowSnap.BackTo(tall, Work, Wide, false, true, false, true));
    }
}
