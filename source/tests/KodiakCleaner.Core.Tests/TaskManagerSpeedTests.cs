using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>Task Manager's Update Speed: the same four choices on Windows, Linux and Mac, faster than the old 5 seconds (Ted 2026-12-20).</summary>
public class TaskManagerSpeedTests
{
    [Fact]
    public void Choices_match_Linux_and_Mac()
    {
        Assert.Equal(["Every Second", "Every 2 Seconds", "Every 6 Seconds", "Paused"], Enum.GetValues<UpdateSpeed>().Select(UpdateSpeeds.Label));
        Assert.Equal(UpdateSpeed.Normal, UpdateSpeeds.Default);
        Assert.Equal(1, UpdateSpeeds.BaseSeconds(UpdateSpeed.Fast) * UpdateSpeeds.OneIn(UpdateSpeed.Fast));
        Assert.Equal(2, UpdateSpeeds.BaseSeconds(UpdateSpeed.Normal) * UpdateSpeeds.OneIn(UpdateSpeed.Normal));
        Assert.Equal(6, UpdateSpeeds.BaseSeconds(UpdateSpeed.Slow) * UpdateSpeeds.OneIn(UpdateSpeed.Slow));
        Assert.Equal(UpdateSpeed.Fast, UpdateSpeeds.Parse("fast"));
    }

    [Fact]
    public void An_open_page_speeds_the_sampler_up_but_the_guard_wins()
    {
        var five = ResourceWatcher.Interval;
        Assert.Equal(five, ResourceWatcher.Effective(five, []));
        Assert.Equal(five, ResourceWatcher.Effective(five, [null]));
        Assert.Equal(TimeSpan.FromSeconds(2), ResourceWatcher.Effective(five, [null, TimeSpan.FromSeconds(2)]));
        Assert.Equal(TimeSpan.FromSeconds(1), ResourceWatcher.Effective(five, [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1)]));
        Assert.Equal(TimeSpan.FromSeconds(1), ResourceWatcher.Effective(five, [TimeSpan.FromMilliseconds(100)]));
        Assert.Equal(five, ResourceWatcher.Effective(five, [TimeSpan.FromSeconds(30)])); // never slower than the recording needs
        // Kodiak Cleaner itself is busy: the own-use guard's slower pace stays, whatever the page asks for.
        Assert.Equal(OwnUseGuard.SlowInterval, ResourceWatcher.Effective(OwnUseGuard.SlowInterval, [TimeSpan.FromSeconds(1)]));
    }
}
