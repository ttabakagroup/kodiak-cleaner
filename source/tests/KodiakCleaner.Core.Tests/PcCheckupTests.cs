using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Check My PC (0.9.43): the rules behind each line.</summary>
public class PcCheckupTests
{
    private const long GB = 1L << 30;
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0);

    [Fact]
    public void FreeSpaceLevels()
    {
        Assert.Equal(CheckLevel.Warning, PcCheckup.FreeSpace(@"C:\", 5 * GB, 476 * GB).Level);
        Assert.Equal("disk", PcCheckup.FreeSpace(@"C:\", 5 * GB, 476 * GB).ActionPage);
        Assert.Equal(CheckLevel.Notice, PcCheckup.FreeSpace(@"C:\", 20 * GB, 476 * GB).Level);
        Assert.Equal(CheckLevel.Good, PcCheckup.FreeSpace(@"C:\", 120 * GB, 476 * GB).Level);
        Assert.StartsWith("C: has plenty of room", PcCheckup.FreeSpace(@"C:\", 120 * GB, 476 * GB).Detail);
    }

    [Fact]
    public void CleaningStartupRestoreAndRestart()
    {
        Assert.Equal(CheckLevel.Notice, PcCheckup.LastCleaning(null, Now).Level);
        Assert.Equal("Last cleaned yesterday.", PcCheckup.LastCleaning(Now.AddDays(-1), Now).Detail);
        Assert.Equal(CheckLevel.Notice, PcCheckup.LastCleaning(Now.AddDays(-45), Now).Level);
        Assert.Equal(CheckLevel.Good, PcCheckup.Startup(5).Level);
        Assert.Equal(CheckLevel.Notice, PcCheckup.Startup(10).Level);
        Assert.Equal(CheckLevel.Warning, PcCheckup.Startup(20).Level);
        Assert.Equal(CheckLevel.Warning, PcCheckup.RestorePoint(null, Now).Level);
        Assert.Equal(CheckLevel.Good, PcCheckup.RestorePoint(Now.AddDays(-3), Now).Level);
        Assert.Equal(CheckLevel.Warning, PcCheckup.Uptime(TimeSpan.FromHours(2), restartPending: true).Level);
        Assert.Equal(CheckLevel.Notice, PcCheckup.Uptime(TimeSpan.FromDays(9), false).Level);
        Assert.Equal(CheckLevel.Warning, PcCheckup.Battery(50).Level);
    }

    [Fact]
    public void WorstFirstAndSummary()
    {
        var results = new[] { PcCheckup.Startup(3), PcCheckup.RestorePoint(null, Now), PcCheckup.Startup(10) };
        var ordered = PcCheckup.Order(results);
        Assert.Equal(new[] { CheckLevel.Warning, CheckLevel.Notice, CheckLevel.Good }, ordered.Select(r => r.Level));
        Assert.Equal("1 thing needs attention and 1 suggestion.", PcCheckup.Summary(results));
        Assert.Equal("Everything looks good.", PcCheckup.Summary(new[] { PcCheckup.Startup(1) }));
    }
}

/// <summary>Undo Center (0.9.43).</summary>
public class UndoPlacesTests
{
    [Fact]
    public void Describe()
    {
        var now = new DateTime(2026, 12, 6, 12, 0, 0);
        Assert.Equal("Nothing saved yet.", KodiakCleaner.Core.Util.UndoPlaces.Describe(0, null, now));
        Assert.Equal("1 backup, newest today.", KodiakCleaner.Core.Util.UndoPlaces.Describe(1, now.AddHours(-1), now));
        Assert.Equal("12 renames, newest 3 days ago.", KodiakCleaner.Core.Util.UndoPlaces.Describe(12, now.AddDays(-3), now, "rename"));
    }
}
