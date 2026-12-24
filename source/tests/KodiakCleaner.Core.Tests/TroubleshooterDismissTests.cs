using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Dismissing Troubleshooter items (Ted, 2026-12-24) and the Scan Now ring's percentage.</summary>
public class TroubleshooterDismissTests
{
    private static readonly DateTime T0 = new(2026, 12, 20, 10, 0, 0);

    private static TroubleSign Crash(DateTime when, string program) =>
        new(when, SignKind.ProgramCrash, TroubleArea.Programs, "Program Crashed", program + " crashed", "Application Error", program);

    private static TroubleFinding Programs(string program) =>
        new(TroubleArea.Programs, 12, program + " crashed or froze 3 times.", [], [], "programs", "Programs") { Key = "Programs:" + program };

    [Fact]
    public void The_ring_counts_up_to_95_while_reading()
    {
        Assert.Equal(0, Troubleshooter.ScanPercent(0, 10));
        Assert.Equal(48, Troubleshooter.ScanPercent(5, 10));
        Assert.Equal(95, Troubleshooter.ScanPercent(10, 10));
        Assert.Equal(95, Troubleshooter.ScanPercent(12, 10));
        Assert.Equal(0, Troubleshooter.ScanPercent(3, 0));
    }

    [Fact]
    public void Dismissals_survive_saving_with_any_name()
    {
        var list = new List<TroubleDismissal>
        {
            new(true, "Hard Shutdown|Sleep", "Hard Shutdown; again | twice", true, T0),
            new(false, "Programs:Game.exe", "Programs: Game.exe crashed 100% of the time", false, T0.AddHours(1)),
        };
        var back = Troubleshooter.ParseDismissed(Troubleshooter.Format(list));
        Assert.Equal(list, back);
        Assert.Empty(Troubleshooter.ParseDismissed("x|y;f|a|b|2|5;e|a|b|1|notanumber"));
    }

    [Fact]
    public void Hide_for_now_brings_a_cause_back_when_it_happens_again()
    {
        var f = Programs("Game.exe");
        var hidden = new List<TroubleDismissal> { Troubleshooter.HideFinding(f, always: false, T0) };
        Assert.True(Troubleshooter.IsDismissed(f, [Crash(T0.AddDays(-1), "Game.exe")], hidden));
        Assert.True(Troubleshooter.IsDismissed(f, [Crash(T0.AddDays(1), "Other.exe")], hidden));   // another program doesn't count
        Assert.False(Troubleshooter.IsDismissed(f, [Crash(T0.AddDays(1), "Game.exe")], hidden));
        var always = new List<TroubleDismissal> { Troubleshooter.HideFinding(f, always: true, T0) };
        Assert.True(Troubleshooter.IsDismissed(f, [Crash(T0.AddDays(1), "Game.exe")], always));
    }

    [Fact]
    public void Hide_for_now_on_an_event_shows_a_newer_one_of_its_kind()
    {
        TroubleEvent Ev(DateTime when) => new(when, EventLevel.Serious, TroubleArea.Sleep, "Hard Shutdown", "", [], [], []);
        var hidden = new List<TroubleDismissal> { Troubleshooter.HideEvent(Ev(T0), always: false) };
        Assert.True(Troubleshooter.IsDismissed(Ev(T0), hidden));
        Assert.True(Troubleshooter.IsDismissed(Ev(T0.AddDays(-2)), hidden));
        Assert.False(Troubleshooter.IsDismissed(Ev(T0.AddDays(1)), hidden));
        var never = Troubleshooter.Add(hidden, Troubleshooter.HideEvent(Ev(T0), always: true));
        Assert.Single(never);
        Assert.True(Troubleshooter.IsDismissed(Ev(T0.AddDays(30)), never));
    }

    [Fact]
    public void A_dismissed_cause_leaves_the_headline()
    {
        var f = Programs("Game.exe");
        var r = new TroubleResult(T0.AddDays(-7), "Most likely: Programs. Game.exe crashed or froze 3 times.", [f],
            new SleepAnswer(SleepVerdict.Sleeps, "", [], false), [Crash(T0.AddDays(-1), "Game.exe")]);
        var shown = Troubleshooter.WithoutDismissed(r, [Troubleshooter.HideFinding(f, true, T0)], T0);
        Assert.Empty(shown.Findings);
        Assert.StartsWith("Nothing stands out.", shown.Headline);
        Assert.Same(r, Troubleshooter.WithoutDismissed(r, [], T0));
    }
}
