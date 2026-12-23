using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>One click for every tool, with Advanced for the rest (one-click audit, Ted 2026-12-06).</summary>
public class OneClickTests
{
    private static readonly Dictionary<string, bool> None = new();

    [Fact]
    public void ToolsStartInSimpleUntilLeftInAdvanced()
    {
        Assert.True(ToolViews.StartsSimple("duplicates", OpenToolsIn.LastUsed, None));
        var last = ToolViews.Parse("duplicates=Advanced, wiper=Simple");
        Assert.False(ToolViews.StartsSimple("duplicates", OpenToolsIn.LastUsed, last));
        Assert.True(ToolViews.StartsSimple("wiper", OpenToolsIn.LastUsed, last));
        Assert.True(ToolViews.StartsSimple("duplicates", OpenToolsIn.Simple, last));
        Assert.False(ToolViews.StartsSimple("wiper", OpenToolsIn.Advanced, last));
    }

    [Theory]
    [InlineData("duplicates=Advanced,rename=Simple", "duplicates=Advanced,rename=Simple")]
    [InlineData("Rename=simple, junk, =Simple, bad key=Advanced, wiper=Maybe", "rename=Simple")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void ToolViewsRoundTrip(string? ini, string expected) =>
        Assert.Equal(expected, ToolViews.Format(ToolViews.Parse(ini)));

    [Theory]
    [InlineData("Simple", OpenToolsIn.Simple)]
    [InlineData("advanced", OpenToolsIn.LastUsed)]  // Advanced is no longer offered (Ted, 2026-12-06)
    [InlineData("LastUsed", OpenToolsIn.LastUsed)]
    [InlineData("7", OpenToolsIn.LastUsed)]
    [InlineData(null, OpenToolsIn.LastUsed)]
    public void OpenToolsInFallsBackToLastUsed(string? ini, OpenToolsIn expected) =>
        Assert.Equal(expected, ToolViews.ParseOpenIn(ini));

    [Fact]
    public void EveryToolWithASwitchHasItInItsPage()
    {
        var pages = new Dictionary<string, string[]>
        {
            ["duplicates"] = new[] { "ViewModels", "DuplicatesViewModel.cs" },
            ["wiper"] = new[] { "ViewModels", "ToolsViewModels.cs" },
            ["drivers"] = new[] { "ViewModels", "DriverCleanerViewModel.cs" },
            ["rename"] = new[] { "ViewModels", "MassRenameViewModel.cs" },
            ["usbwriter"] = new[] { "ViewModels", "UsbDrivesViewModel.cs" },
            ["drivehealth"] = new[] { "ViewModels", "DriveHealthViewModel.cs" },
            ["resources"] = new[] { "ViewModels", "ResourceWatchViewModel.Hidden.cs" },
            ["troubleshoot"] = new[] { "ViewModels", "TroubleshooterViewModel.cs" },
        };
        Assert.Equal(ToolViews.Keys.Order(), pages.Keys.Order());
        foreach (var (key, path) in pages)
        {
            var code = Repo.Read(new[] { "src", "KodiakCleaner.App" }.Concat(path).ToArray());
            Assert.Contains($"ToolView.StartsSimple(\"{key}\")", code);
            Assert.Contains($"ToolView.Remember(\"{key}\", value)", code);
        }
    }

    [Fact]
    public void FixWhatItCanOnlyMakesSafeFixesForWhatWasFound()
    {
        var results = new[]
        {
            new CheckResult("Free Space", "", CheckLevel.Warning, "Find What Takes Space", "disk"),
            new CheckResult("Last Cleaning", "", CheckLevel.Notice, "Open the Cleaner", "cleaner"),
            new CheckResult("Startup Programs", "", CheckLevel.Warning, "Open Startup", "startup"),
            new CheckResult("Restore Point", "", CheckLevel.Warning, "Open System Restore", "restore"),
            new CheckResult("Recycle Bin", "", CheckLevel.Good),
        };
        // A restore point first, so the rest can be undone; the cleaning last. Free space and startup need a person's choice.
        Assert.Equal(new[] { CheckFix.RestorePoint, CheckFix.Clean }, PcCheckup.Fixes(results));
        Assert.Empty(PcCheckup.Fixes(results.Select(r => r with { Level = CheckLevel.Good })));
        Assert.Contains("Run the Cleaner", PcCheckup.FixesText(new[] { CheckFix.Clean }));
    }

    [Fact]
    public void FixWhatItCanMatchesTheCheckTitles()
    {
        // Fixes() goes by title, so the titles the checks give must stay the ones it looks for.
        Assert.Equal("Restore Point", PcCheckup.RestorePoint(null, DateTime.Now).Title);
        Assert.Equal("Recycle Bin", PcCheckup.RecycleBin(5_000_000_000, 10).Title);
        Assert.Equal("Last Cleaning", PcCheckup.LastCleaning(null, DateTime.Now).Title);
        Assert.Equal(new[] { CheckFix.RestorePoint, CheckFix.EmptyRecycleBin, CheckFix.Clean },
            PcCheckup.Fixes(new[] { PcCheckup.LastCleaning(null, DateTime.Now), PcCheckup.RecycleBin(5_000_000_000, 10), PcCheckup.RestorePoint(null, DateTime.Now) }));
    }

    private static RenameFile F(string name, DateTime modified) =>
        new(Path.Combine(Path.GetTempPath(), "Holiday", name), 1, modified, modified);

    [Fact]
    public void MassRenameSimpleChoices()
    {
        var day = new DateTime(2026, 7, 4, 10, 0, 0);
        Assert.Equal("Holiday 001.jpg", MassRenamer.NewName(F("IMG_0001.jpg", day), RenamePresets.Rules(RenamePreset.NumberThem, "Holiday"), 0));
        Assert.Equal("Holiday 002.jpg", MassRenamer.NewName(F("IMG_0002.jpg", day), RenamePresets.Rules(RenamePreset.NumberThem, "{Holiday}"), 1));
        Assert.Equal("Holiday 001.jpg", MassRenamer.NewName(F("IMG_0001.jpg", day), RenamePresets.Rules(RenamePreset.NumberThem), 0));
        Assert.StartsWith("2026-07-04 001", MassRenamer.NewName(F("IMG_0001.jpg", day), RenamePresets.Rules(RenamePreset.ByDateTaken), 0));
        Assert.Equal("My Holiday Trip.jpg", MassRenamer.NewName(F("my_holiday.trip.jpg", day), RenamePresets.Rules(RenamePreset.TidyNames), 0));
    }
}
