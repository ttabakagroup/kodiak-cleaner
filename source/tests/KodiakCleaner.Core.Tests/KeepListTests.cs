using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Keep List (Ted, 2026-12-06): keep what you want, turn off the rest (never delete), record when and why, review later.</summary>
public class KeepListTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0);

    private static KeepCandidate C(string name, bool on = true, bool windows = false, KeepKind kind = KeepKind.Startup) =>
        new(kind, name, name, @"C:\Program Files\" + name + ".exe", on, windows);

    [Fact]
    public void KeepAllOnKeepsEverythingOnButNotWindows()
    {
        var list = new KeepList();
        Assert.False(list.IsSetUp);
        var added = list.KeepAllOn(new[] { C("A"), C("B", on: false), C("Win", windows: true) }, Now);
        Assert.Equal(1, added);
        Assert.True(list.IsSetUp);
        Assert.True(list.IsKept(C("A")));
        Assert.False(list.IsKept(C("B")));
        Assert.True(list.IsKept(C("Win", windows: true))); // Windows' own always stay
    }

    [Fact]
    public void TurnOffSkipsKeptWindowsAndOffItemsAndIsAToZ()
    {
        var list = new KeepList();
        list.Keep(C("Kept"), true, Now);
        var off = list.ToTurnOff(new[] { C("Zed"), C("Kept"), C("Win", windows: true), C("Already", on: false), C("alpha", kind: KeepKind.Service) });
        Assert.Equal(new[] { "alpha", "Zed" }, off.Select(c => c.Name));
    }

    [Fact]
    public void KindsKeepTheirOwnIds()
    {
        var list = new KeepList();
        list.Keep(C("Same", kind: KeepKind.Task), true, Now);
        Assert.False(list.IsKept(C("Same", kind: KeepKind.Service)));
    }

    [Fact]
    public void RecordsWhenAndWhyAndReviewsAfterTheDays()
    {
        var list = new KeepList { ReviewDays = 7 };
        list.NoteTurnedOff(C("A"), KeepList.WhyNotKept, Now);
        Assert.Empty(list.ToReview(Now.AddDays(6)));
        var due = Assert.Single(list.ToReview(Now.AddDays(7)));
        Assert.Equal(KeepList.WhyNotKept, due.Why);
        Assert.Contains("Not allowed to start", KeepList.Describe(due));
        list.MarkReviewed(new[] { due }, Now.AddDays(7));
        Assert.Empty(list.ToReview(Now.AddDays(30)));
    }

    [Fact]
    public void NeverAskWhenReviewIsOff()
    {
        var list = new KeepList { ReviewDays = 0 };
        list.NoteTurnedOff(C("A"), KeepList.WhyNotKept, Now);
        Assert.Empty(list.ToReview(Now.AddDays(90)));
        Assert.False(list.MayAsk(Now.AddDays(90)));
    }

    [Fact]
    public void SomethingTurnedBackOnIsAskedAboutAtOnce()
    {
        var list = new KeepList();
        list.NoteTurnedOff(C("A"), KeepList.WhyNotKept, Now);
        var back = list.Observe(new[] { C("A", on: true), C("B") }, Now.AddHours(1));
        var r = Assert.Single(back);
        Assert.True(r.CameBack);
        Assert.Single(list.ToReview(Now.AddHours(1)));
        Assert.Empty(list.Observe(new[] { C("A", on: true) }, Now.AddHours(2))); // noted once
    }

    [Fact]
    public void TurningBackOnHereClosesTheRecordAndKeepsIt()
    {
        var list = new KeepList();
        list.NoteTurnedOff(C("A"), KeepList.WhyNotKept, Now);
        list.NoteTurnedOn(C("A"), Now.AddDays(1), keep: true);
        Assert.True(list.IsKept(C("A")));
        Assert.Empty(list.StillOff());
        Assert.Empty(list.Observe(new[] { C("A") }, Now.AddDays(2)));
        Assert.Empty(list.ToReview(Now.AddDays(30)));
    }

    [Fact]
    public void AskMeLaterWaits()
    {
        var list = new KeepList { ReviewDays = 3 };
        list.NoteTurnedOff(C("A"), KeepList.WhyNotKept, Now);
        list.AskAfter = Now.AddDays(5);
        Assert.False(list.MayAsk(Now.AddDays(4)));
        Assert.True(list.MayAsk(Now.AddDays(5)));
    }

    [Fact]
    public void SavesAndLoads()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kc-keep-" + Guid.NewGuid().ToString("N"));
        try
        {
            var list = new KeepList { ReviewDays = 14 };
            list.KeepAllOn(new[] { C("A") }, Now);
            list.NoteTurnedOff(C("S", kind: KeepKind.Service), KeepList.WhyNotKept, Now, startBefore: "AutomaticDelayed");
            list.Save(dir);
            var back = KeepList.Load(dir);
            Assert.Equal(14, back.ReviewDays);
            Assert.True(back.IsKept(C("A")));
            Assert.Equal("AutomaticDelayed", Assert.Single(back.StillOff()).StartBefore);
            File.WriteAllText(Path.Combine(dir, KeepList.FileName), "{ broken");
            Assert.Empty(KeepList.Load(dir).Kept);
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Fact]
    public void TuneUpLeavesStartupAloneUntilTheKeepListIsSetUp()
    {
        Assert.Contains(PcCheckup.TuneUpSteps(true, false), s => s.Contains("left alone"));
        Assert.Contains(PcCheckup.TuneUpSteps(true, true), s => s.Contains("allowed to start") && s.Contains("never deleted"));
        Assert.Contains(PcCheckup.TuneUpSteps(false, true), s => s.Contains("skipped"));
        Assert.StartsWith("Create a restore point", PcCheckup.TuneUpSteps(true, true)[0]);
    }

    [Fact]
    public void ViewHintSaysRecommendedAndLastUsed()
    {
        Assert.Equal("Recommended: Simple", KodiakCleaner.Core.Util.ToolViews.Hint("wiper", new Dictionary<string, bool>()));
        Assert.Equal("Recommended: Simple · Last used: Advanced",
            KodiakCleaner.Core.Util.ToolViews.Hint("wiper", new Dictionary<string, bool> { ["wiper"] = false }));
    }

    [Fact]
    public void AllowedPublishersLetEverythingTheySignedStart()
    {
        var list = new KeepList();
        var zoom = C("Zoom") with { Publisher = "Zoom Video Communications, Inc." };
        var other = C("Other") with { Publisher = "Someone Else" };
        var unsigned = C("Unsigned");
        Assert.False(list.IsKept(zoom));
        Assert.True(list.AllowPublisher("  zoom video communications, inc. ", true, Now));
        Assert.False(list.AllowPublisher("Zoom Video Communications, Inc.", true, Now)); // already allowed: no change, no duplicate
        Assert.Single(list.Publishers);
        Assert.True(list.IsKept(zoom));
        Assert.False(list.IsKeptItself(zoom));
        Assert.False(list.IsKept(other));
        Assert.False(list.IsKept(unsigned));
        Assert.False(list.IsAllowedPublisher(""));
        Assert.Equal(new[] { other }, list.ToTurnOff(new[] { zoom, other, unsigned with { On = false } }));
        Assert.True(list.AllowPublisher("Zoom Video Communications, Inc.", false, Now));
        Assert.False(list.IsKept(zoom));
    }

    [Fact]
    public void KodiakAppsAreAlwaysAllowed()
    {
        Assert.True(KeepList.IsKodiakProgram(@"C:\Program Files\Kodiak Snap\KodiakSnap.exe", "Ted Tabaka", "Kodiak Snap"));
        Assert.True(KeepList.IsKodiakProgram(@"C:\Users\Ted\AppData\Local\Programs\Kodiak\KodiakPocket.exe", null, "Kodiak Pocket"));
        Assert.False(KeepList.IsKodiakProgram(@"C:\Temp\KodiakSnap.exe", "Someone Else", "Totally Snap")); // only the name says Kodiak
        Assert.False(KeepList.IsKodiakProgram(@"C:\Program Files\Snap\Snap.exe", "Ted Tabaka", "Kodiak Snap"));  // the file isn't a Kodiak one
        Assert.False(KeepList.IsKodiakProgram("", "Ted Tabaka", "Kodiak Snap"));

        var list = new KeepList();
        var snap = C("Kodiak Snap") with { IsKodiak = true };
        Assert.True(list.IsKept(snap));
        Assert.Empty(list.ToTurnOff(new[] { snap }));
        Assert.Equal(0, list.KeepAllOn(new[] { snap }, Now)); // nothing to add: it's allowed already
    }
}
