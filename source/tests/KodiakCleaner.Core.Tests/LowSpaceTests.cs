using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Low Space Alert (0.9.43): one warning per drive until it has room again.</summary>
public class LowSpaceTests
{
    private const long GB = 1L << 30;

    [Fact]
    public void WarnsOnceUntilTheDriveHasRoomAgain()
    {
        var warned = new HashSet<string>();
        var low = new DriveSpace(@"C:\", 4 * GB, 476 * GB);
        Assert.Single(LowSpace.ToWarn(new[] { low }, 10, warned));
        Assert.Empty(LowSpace.ToWarn(new[] { low }, 10, warned)); // no nagging
        Assert.Empty(LowSpace.ToWarn(new[] { low with { FreeBytes = 30 * GB } }, 10, warned)); // room again
        Assert.Single(LowSpace.ToWarn(new[] { low }, 10, warned)); // full again: one more warning
    }

    [Fact]
    public void SmallDrivesWarnAtAFifthAndTinyOnesNever()
    {
        var warned = new HashSet<string>();
        Assert.Empty(LowSpace.ToWarn(new[] { new DriveSpace(@"E:\", 8 * GB, 32 * GB) }, 10, warned)); // a quarter free: fine
        Assert.Single(LowSpace.ToWarn(new[] { new DriveSpace(@"E:\", 5 * GB, 32 * GB) }, 10, warned));
        Assert.Empty(LowSpace.ToWarn(new[] { new DriveSpace(@"F:\", 1, GB / 2) }, 10, warned));
    }

    [Fact]
    public void UnknownLimitsFallBackToTheDefault()
    {
        Assert.Equal(LowSpace.DefaultGb, LowSpace.Normalize(7));
        Assert.Equal(20, LowSpace.Normalize(20));
        Assert.StartsWith("C: is almost full: ", LowSpace.Message(new DriveSpace(@"C:\", 4 * GB, 476 * GB)));
    }
}
