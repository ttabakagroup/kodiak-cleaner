using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.Core.Tests;

/// <summary>The free-space wipe's progress in plain words (Ted, 2026-12-03).</summary>
public sealed class WipeMeterTests
{
    private const long GB = 1024L * 1024 * 1024;
    private DateTime _now = new(2026, 12, 3, 17, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Says_what_it_writes_how_much_of_how_much_and_which_pass()
    {
        var meter = new WipeMeter(() => _now);
        var text = meter.Describe(new WipeProgress(1, 1, 0, 80 * GB));
        Assert.Equal("Writing zeros: 0 B of 80.0 GB (pass 1 of 1)", text);
    }

    [Fact]
    public void Adds_the_speed_and_the_time_left_once_a_pass_has_run_a_few_seconds()
    {
        var meter = new WipeMeter(() => _now);
        meter.Describe(new WipeProgress(1, 1, 0, 80 * GB));
        _now += TimeSpan.FromSeconds(2);
        Assert.DoesNotContain("MB/s", meter.Describe(new WipeProgress(1, 1, 100L * 1024 * 1024, 80 * GB)));

        _now += TimeSpan.FromSeconds(8); // 10 s for 1 GB: about 102 MB/s, 79 GB to go is 13.2 min, rounded up
        var text = meter.Describe(new WipeProgress(1, 1, 1 * GB, 80 * GB));
        Assert.Equal("Writing zeros: 1.0 GB of 80.0 GB (pass 1 of 1) · 102 MB/s · about 14 min left", text);
        Assert.Equal("Writing zeros: 1.0 GB of 80.0 GB (pass 1 of 1) · 102 MB/s", meter.Describe(new WipeProgress(1, 1, 1 * GB, 80 * GB), timeLeft: false));
    }

    [Fact]
    public void The_time_left_counts_the_passes_still_to_come()
    {
        var meter = new WipeMeter(() => _now);
        meter.Describe(new WipeProgress(1, 3, 0, 10 * GB));
        _now += TimeSpan.FromSeconds(10);
        meter.Describe(new WipeProgress(1, 3, 1 * GB, 10 * GB));
        // 9 GB left in this pass + 2 more passes of 10 GB = 29 GB at 1 GB per 10 s.
        Assert.Equal(TimeSpan.FromSeconds(290), meter.Remaining);
    }

    [Fact]
    public void Each_pass_names_its_pattern_and_starts_the_speed_over()
    {
        var meter = new WipeMeter(() => _now);
        meter.Describe(new WipeProgress(1, 3, 0, 10 * GB));
        _now += TimeSpan.FromSeconds(10);
        meter.Describe(new WipeProgress(1, 3, 1 * GB, 10 * GB));
        Assert.NotNull(meter.Speed);

        Assert.StartsWith("Writing ones: ", meter.Describe(new WipeProgress(2, 3, 0, 10 * GB)));
        Assert.Null(meter.Speed);
        Assert.StartsWith("Writing random data: ", meter.Describe(new WipeProgress(3, 3, 0, 10 * GB)));
    }

    [Fact]
    public void Removing_the_filler_files_is_its_own_step()
    {
        var meter = new WipeMeter(() => _now);
        Assert.Equal("80.0 GB written. Removing the filler files and giving the space back…",
            meter.Describe(new WipeProgress(1, 1, 80 * GB, 80 * GB, WipeStage.Removing)));
        Assert.StartsWith("Pass 1 of 3 done (10.0 GB written). Removing the filler files before the next pass",
            meter.Describe(new WipeProgress(1, 3, 10 * GB, 10 * GB, WipeStage.Removing)));
    }

    [Fact]
    public void The_brief_line_fits_a_narrow_column()
    {
        Assert.Equal("Writing zeros: 12.0 GB of 80.0 GB", WipeMeter.Brief(new WipeProgress(1, 1, 12 * GB, 80 * GB)));
        Assert.Equal("Writing ones: 0 B of 10.0 GB", WipeMeter.Brief(new WipeProgress(2, 3, 0, 10 * GB)));
        Assert.Equal("Removing the filler files…", WipeMeter.Brief(new WipeProgress(1, 1, 80 * GB, 80 * GB, WipeStage.Removing)));
    }

    [Theory]
    [InlineData(1, 1, 0, 100, 0)]
    [InlineData(1, 1, 50, 100, 50)]
    [InlineData(2, 3, 50, 100, 50)]
    [InlineData(3, 3, 100, 100, 100)]
    [InlineData(1, 1, 120, 100, 100)] // the free space grew while writing
    public void Percent_runs_over_every_pass(int pass, int passes, long written, long total, double percent) =>
        Assert.Equal(percent, WipeMeter.Percent(new WipeProgress(pass, passes, written, total)), 3);

    [Theory]
    [InlineData(820 * 1024.0, "820 KB/s")]
    [InlineData(95 * 1024.0 * 1024, "95 MB/s")]
    [InlineData(1.25 * 1024 * 1024 * 1024, "1.3 GB/s")]
    public void Speeds_read_naturally(double bytesPerSecond, string text) => Assert.Equal(text, WipeMeter.FormatSpeed(bytesPerSecond));

    [Fact]
    public void A_wipe_reports_its_start_each_pass_and_the_removal_step()
    {
        var root = Path.Combine(Path.GetTempPath(), "kodiakcleaner-meter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var seen = new List<WipeProgress>();
            FreeSpaceWiper.Wipe(root, 2, () => 0, new Collect(seen), limitBytes: 4L * 1024 * 1024);
            Assert.Equal(new WipeProgress(1, 2, 0, 4L * 1024 * 1024), seen[0]);
            Assert.Contains(new WipeProgress(2, 2, 0, 4L * 1024 * 1024), seen);
            Assert.Equal(new WipeProgress(2, 2, 4L * 1024 * 1024, 4L * 1024 * 1024, WipeStage.Removing), seen[^1]);
            Assert.Equal(2, seen.Count(p => p.Stage == WipeStage.Removing));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class Collect(List<WipeProgress> seen) : IProgress<WipeProgress>
    {
        public void Report(WipeProgress value) => seen.Add(value);
    }
}
