using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class YourResultsTests
{
    private static CleaningRecord Clean(DateTime when, long bytes, bool scanOnly = false) =>
        new() { Started = when, Finished = when, Bytes = bytes, ScanOnly = scanOnly };

    private static BootTimerState Boots(params double[] seconds)
    {
        var s = new BootTimerState();
        foreach (var t in seconds) s.History.Add(new BootHistoryEntry(DateTime.UtcNow, t));
        return s;
    }

    [Fact]
    public void Nothing_to_compare_shows_nothing()
    {
        Assert.Empty(YourResults.Lines([], new ResultsBaseline(), null, new BootTimerState()));
        // One timed start and a first check: nothing to compare against yet.
        var baseline = new ResultsBaseline { StartupOn = 9, Since = new DateTime(2026, 12, 1), FirstStartSeconds = 40 };
        var lines = YourResults.Lines([Clean(DateTime.Now, 0), Clean(DateTime.Now, 5_000_000, scanOnly: true)], baseline, 9, Boots(40));
        Assert.Equal(["Startup"], lines.Select(l => l.Title));
    }

    [Fact]
    public void Lines_say_what_changed_since_the_first_check()
    {
        var baseline = new ResultsBaseline();
        Assert.True(YourResults.Remember(baseline, new DateTime(2026, 11, 3, 9, 30, 0), 12, Boots(48)));
        Assert.False(YourResults.Remember(baseline, new DateTime(2026, 12, 24), 8, Boots(48, 39)));
        Assert.Equal(12, baseline.StartupOn);
        Assert.Equal(48, baseline.FirstStartSeconds);

        var lines = YourResults.Lines([Clean(new DateTime(2026, 11, 3), 1L << 30), Clean(new DateTime(2026, 12, 1), 1L << 30)],
                                      baseline, 8, Boots(48, 39));
        Assert.Equal(["Space Freed", "Startup", "Start Time"], lines.Select(l => l.Title));
        Assert.Contains("in 2 cleanings since", lines[0].Detail);
        Assert.Contains("8 programs start with Windows, 4 fewer than on", lines[1].Detail);
        Assert.Contains("9.0 s faster than the first one", lines[2].Detail);
        Assert.Contains("1 program starts with Windows, 11 fewer", YourResults.Lines([], baseline, 1, new BootTimerState())[0].Detail);
        Assert.Contains("more than on", YourResults.Lines([], baseline, 14, new BootTimerState())[0].Detail);
        Assert.Contains("slower than the first one", YourResults.Lines([], baseline, null, Boots(48, 60))[0].Detail);
    }

    [Fact]
    public void The_baseline_survives_a_round_trip_and_a_damaged_file()
    {
        var file = Path.Combine(Path.GetTempPath(), "kc-results-" + Guid.NewGuid() + ".json");
        try
        {
            YourResults.Save(file, new ResultsBaseline { StartupOn = 5, Since = new DateTime(2026, 1, 2), FirstStartSeconds = 30.5 });
            var back = YourResults.Load(file);
            Assert.Equal(5, back.StartupOn);
            Assert.Equal(30.5, back.FirstStartSeconds);
            File.WriteAllText(file, "{ not json");
            Assert.Null(YourResults.Load(file).StartupOn);
        }
        finally { File.Delete(file); }
    }
}
