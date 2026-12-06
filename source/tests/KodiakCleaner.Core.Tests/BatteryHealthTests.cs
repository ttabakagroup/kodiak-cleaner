using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Battery Health (0.9.43) on System Information.</summary>
public class BatteryHealthTests
{
    [Theory]
    [InlineData(50000L, 43500L, 87, "Good")]
    [InlineData(50000L, 35000L, 70, "Worn")]
    [InlineData(50000L, 20000L, 40, "Replace Soon")]
    [InlineData(50000L, 52000L, 100, "Good")] // a new battery can report a little over its design
    public void PercentAndVerdict(long designed, long full, int percent, string verdict)
    {
        Assert.Equal(percent, BatteryHealth.Percent(designed, full));
        Assert.Equal(verdict, BatteryHealth.Verdict(percent));
    }

    [Fact]
    public void UnknownCapacityGivesNoHealth()
    {
        Assert.Null(BatteryHealth.Percent(null, 40000));
        Assert.Null(BatteryHealth.Percent(0, 40000));
        Assert.Equal("48.2 Wh", BatteryHealth.Wh(48200));
        Assert.Equal("87% of its original capacity (Good)", BatteryHealth.Describe(87));
    }
}
