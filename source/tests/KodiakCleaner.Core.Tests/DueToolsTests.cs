using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>Tools That Are Due (Ted, 2026-12-06): which tools are due, the pop-up's timing, and the settings file.</summary>
public class DueToolsTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    private static DueToolSettings Tracking(double daysAgo) => new() { TrackingSinceUtc = Now.AddDays(-daysAgo) };

    [Fact]
    public void TheMessageIsTedsWords() =>
        Assert.Equal("Hey, these tools haven't run. To generate a report or complete successfully, they need to be run now.", DueTools.Message);

    [Fact]
    public void RunThemAutomaticallyIsOffAndTheReminderOnByDefault()
    {
        var s = DueToolSettings.Read(IniFile.Parse(""));
        Assert.False(s.AutoRun);
        Assert.True(s.Remind);
        Assert.Equal(30, s.DaysFor(DueTools.ByKey("drivehealth")!)); // Ted's example: Drive Health every 30 days
    }

    [Fact]
    public void AToolIsDueOnceItsTimeHasPassed()
    {
        var s = Tracking(100);
        foreach (var t in DueTools.All) s.Record(t.Key, Now.AddDays(-1));
        s.Record("drivehealth", Now.AddDays(-31));
        var due = DueTools.Find(s, Now);
        Assert.Equal("drivehealth", Assert.Single(due).Tool.Key);
        Assert.Equal("Last run 31 days ago", due[0].LastRunText(Now));

        s.Record("drivehealth", Now.AddDays(-29));
        Assert.Empty(DueTools.Find(s, Now));
    }

    [Fact]
    public void ANewInstallIsNotGreetedByThePopUp()
    {
        Assert.Empty(DueTools.Find(Tracking(0.5), Now)); // tools that never ran wait a day
        Assert.Equal(DueTools.All.Length, DueTools.Find(Tracking(0.5), Now, includeNew: true).Count); // Check Now shows them
        Assert.Equal(DueTools.All.Length, DueTools.Find(Tracking(2), Now).Count);
        Assert.All(DueTools.Find(Tracking(2), Now), d => Assert.Equal("Not run yet", d.LastRunText(Now)));
    }

    [Fact]
    public void DontWatchLeavesAToolOut()
    {
        var s = Tracking(100);
        s.Days["registry"] = 0;
        Assert.DoesNotContain(DueTools.Find(s, Now), d => d.Tool.Key == "registry");
    }

    [Fact]
    public void ThePopUpAsksOnceADayAndNeverWhenTheyRunByThemselves()
    {
        var s = Tracking(100);
        Assert.True(DueTools.MayAsk(s, Now));
        s.QuietUntilUtc = Now + DueTools.QuietAfterAsking;
        Assert.False(DueTools.MayAsk(s, Now.AddHours(1)));
        Assert.True(DueTools.MayAsk(s, Now.AddDays(1)));
        s.AutoRun = true;
        Assert.False(DueTools.MayAsk(s, Now.AddDays(2)));
        s.AutoRun = false;
        s.Remind = false;
        Assert.False(DueTools.MayAsk(s, Now.AddDays(2)));
    }

    [Fact]
    public void SettingsAndRunTimesSurviveTheSettingsFile()
    {
        var s = Tracking(3);
        s.AutoRun = true;
        s.Days["checkup"] = 7;
        s.Days["integrity"] = 0;
        s.Record("drivehealth", Now.AddDays(-2));
        var ini = new IniFile();
        s.Write(ini);
        var back = DueToolSettings.Read(IniFile.Parse(ini.Serialize()));
        Assert.True(back.AutoRun);
        Assert.Equal(7, back.DaysFor(DueTools.ByKey("checkup")!));
        Assert.Equal(0, back.DaysFor(DueTools.ByKey("integrity")!));
        Assert.Equal(Now.AddDays(-2), back.LastRuns["drivehealth"]);
        Assert.Equal(Now.AddDays(-3), back.TrackingSinceUtc);

        var reset = back.KeepRecords(); // Reset to Default keeps the record, not the choices
        Assert.False(reset.AutoRun);
        Assert.Equal(Now.AddDays(-2), reset.LastRuns["drivehealth"]);
    }

    [Fact]
    public void OddPeriodsInTheFileFallBackToTheDefault()
    {
        var s = DueToolSettings.Read(IniFile.Parse("[Due Tools]\ndrivehealthDays=45\n"));
        Assert.Equal(30, s.DaysFor(DueTools.ByKey("drivehealth")!));
    }

    [Fact]
    public void ToolsAreAToZAndEveryKeyIsAPage()
    {
        Assert.Equal(DueTools.All.Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal), DueTools.All.Select(t => t.Name));
        var main = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "MainViewModel.cs");
        var watch = Repo.Read("src", "KodiakCleaner.App", "DueToolsWatch.cs");
        foreach (var t in DueTools.All)
        {
            Assert.Contains($"[\"{t.Key}\"] =", main);
            Assert.Contains($"\"{t.Key}\" =>", watch); // the watcher knows how to run it
        }
    }

    [Fact]
    public void WordsForTheNotice()
    {
        Assert.Equal("Drive Health", DueTools.Join(new[] { "Drive Health" }));
        Assert.Equal("Check My PC, Drive Health and Registry", DueTools.Join(new[] { "Check My PC", "Drive Health", "Registry" }));
        Assert.StartsWith("Ran Drive Health because it was due.", DueTools.RanNotice(new[] { "Drive Health" }));
        Assert.Equal("Don't Watch", DueTools.PeriodLabel(0));
        Assert.Equal("Every 30 Days", DueTools.PeriodLabel(30));
    }

}
