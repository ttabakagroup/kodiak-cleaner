using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Tools.ResourceWatch;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Hidden Activity (Ted, 2026-12-09): new services, on-and-off programs, unseen use, miners, AI tools, Kodiak Cleaner's own use.</summary>
public class HiddenActivityTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private static ProcessSample P(int pid, DateTime started, string image, int parent = 0) =>
        new(pid, started.ToFileTimeUtc(), image, 0, 0, 0, 0, parent);

    private static Snapshot S(DateTime utc, params ProcessSample[] p) =>
        new(utc, p, new Dictionary<int, double>(), new Dictionary<int, long>());

    [Fact]
    public void ShortRunsAreCountedOncePerProgramPerHour()
    {
        var t = new ShortRunTracker(p => "id-" + p.ImageName, n => "name-" + n, ownPid: 999);
        var start = Now.AddMinutes(5);
        var parent = P(10, Now.AddDays(-1), "parent.exe");
        t.Add(S(start, parent, P(20, start, "blip.exe", 10)));
        t.Add(S(start.AddSeconds(5), parent)); // blip ended after ~5 s
        t.Add(S(start.AddSeconds(10), parent, P(24, start.AddSeconds(8), "blip.exe", 10)));
        t.Add(S(start.AddSeconds(15), parent));
        // Started by Kodiak Cleaner itself: never counted.
        t.Add(S(start.AddSeconds(20), parent, P(28, start.AddSeconds(18), "wevtutil.exe", 999)));
        t.Add(S(start.AddSeconds(25), parent));
        // A long-running program that ends isn't a short run.
        var rows = t.Add(S(Now.AddHours(1).AddSeconds(1), parent));
        var row = Assert.Single(rows);
        Assert.Equal("id-blip.exe", row.Id);
        Assert.Equal(2, row.Count);
        Assert.Equal("id-parent.exe", row.ParentId);
        Assert.InRange(row.ShortestSeconds, 1, 7);
        Assert.Equal(row, RunRow.Parse(row.ToLine()));
    }

    [Fact]
    public void BlinksAreStartsNoSnapshotSaw()
    {
        var t = new ShortRunTracker(p => "id-" + p.ImageName, n => "name-" + n, ownPid: 999);
        t.Add(S(Now.AddMinutes(1)));
        t.AddBlink("quick.exe", 40, 4, Now.AddMinutes(1).AddSeconds(1));
        t.AddBlink("mine.exe", 44, 999, Now.AddMinutes(1).AddSeconds(1)); // Kodiak Cleaner's own child
        t.Add(S(Now.AddMinutes(1).AddSeconds(5)));
        t.SettleBlinks(Now.AddMinutes(1).AddSeconds(8), _ => "");
        var row = Assert.Single(t.Flush());
        Assert.Equal("name-quick.exe", row.Id);
        Assert.Equal(1, row.Blinks);
        Assert.Equal(0, row.Count);
    }

    [Fact]
    public void OnAndOffNeedsSeveralHoursOnSeveralDaysAndSaysWhy()
    {
        var apps = new Dictionary<string, WatchedApp>
        {
            ["a"] = new() { Id = "a", Name = "Odd Helper", Path = @"C:\Users\x\AppData\odd.exe", Signature = SignatureKind.Unsigned },
            ["b"] = new() { Id = "b", Name = "Updater", Path = @"C:\Program Files\U\up.exe", Signature = SignatureKind.Signed },
            ["c"] = new() { Id = "c", Name = "Once", Path = @"C:\once.exe" },
            ["w"] = new() { Id = "w", Name = "Console Window Host", Path = @"C:\Windows\System32\conhost.exe", Signature = SignatureKind.Windows },
        };
        var rows = new List<RunRow>();
        foreach (var id in new[] { "a", "b", "w" })
            for (int d = 0; d < 3; d++) rows.Add(new RunRow(Now.AddDays(-d).AddHours(-1), id, 2, 3, "", 0));
        rows.Add(new RunRow(Now.AddHours(-1), "c", 9, 1, "", 0));
        var tasks = new HashSet<string> { @"c:\program files\u\up.exe" };
        var found = OnAndOff.Find(rows, apps, (a, p) => RunReasons.Explain(a, p, apps, tasks, new HashSet<string>(), new HashSet<string>()), Now.AddDays(-30));
        Assert.Equal(new[] { "a", "b", "w" }, found.Select(f => f.Id).OrderBy(x => x).ToArray());
        Assert.Equal("a", found[0].Id); // unexplained first
        Assert.True(found[0].Unexplained);
        Assert.Equal("A scheduled task", found.Single(f => f.Id == "b").Explained);
        Assert.Equal("Part of Windows", found.Single(f => f.Id == "w").Explained);
    }

    [Fact]
    public void StartedByASignedProgramExplainsIt()
    {
        var apps = new Dictionary<string, WatchedApp>
        {
            ["p"] = new() { Id = "p", Name = "Big Browser", Signature = SignatureKind.Signed },
            ["q"] = new() { Id = "q", Name = "Unsigned Loader", Signature = SignatureKind.Unsigned },
        };
        var child = new WatchedApp { Id = "c", Path = @"C:\x\child.exe" };
        var none = new HashSet<string>();
        Assert.Equal("Started by Big Browser", RunReasons.Explain(child, new[] { "p" }, apps, none, none, none));
        Assert.Equal("", RunReasons.Explain(child, new[] { "q" }, apps, none, none, none));
    }

    [Fact]
    public void NewServicesUseTheInstallEventFirstAndNeedBothFileAndKeyOtherwise()
    {
        var services = new[]
        {
            new ServiceSeen("NewSvc", "New Service", @"C:\x\new.exe", "Automatic", "Running", 1234, "LocalSystem", Now.AddDays(-80), Now.AddDays(-80)),
            new ServiceSeen("FileSvc", "File Service", @"C:\x\file.exe", "Manual", "Stopped", 0, "", Now.AddDays(-3), Now.AddDays(-4)),
            new ServiceSeen("OldSvc", "Old Service", @"C:\x\old.exe", "Manual", "Stopped", 0, "", Now.AddDays(-2), Now.AddDays(-400)),
        };
        var installed = new Dictionary<string, DateTime> { ["NewSvc"] = Now.AddDays(-10) };
        var list = NewServices.Pick(services, installed, Now, 30, _ => (SignatureKind.Unsigned, ""));
        Assert.Equal(new[] { "FileSvc", "NewSvc" }, list.Select(s => s.Name).ToArray());
        Assert.Equal("Installed", list[1].AddedSource);
        Assert.Equal(1234, list[1].Pid);
        Assert.Equal(AppIds.For(@"C:\x\new.exe", "new.exe"), list[1].AppId);
    }

    [Fact]
    public void InstallEventsAreReadFromWevtutilXml()
    {
        var xml = "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><EventID>7045</EventID>" +
                  "<TimeCreated SystemTime='2026-12-01T10:00:00.000Z'/></System><EventData><Data Name='ServiceName'>Sneaky</Data>" +
                  "<Data Name='ImagePath'>C:\\x.exe</Data></EventData></Event>";
        var map = NewServices.ParseInstallEvents(xml);
        Assert.Equal(new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), map["sneaky"]);
        Assert.Empty(NewServices.ParseInstallEvents("<not xml"));
    }

    [Theory]
    [InlineData("xmrig.exe", "", true)]
    [InlineData("svc.exe", "svc.exe -o stratum+tcp://pool.example:3333 -u wallet", true)]
    [InlineData("svc.exe", "svc.exe --donate-level 1", true)]
    [InlineData("notepad.exe", "notepad.exe C:\\notes.txt", false)]
    public void MinersAreKnownByNameOrSettings(string image, string cmd, bool found)
    {
        var m = MinerCheck.Judge(image, @"C:\x\" + image, 5, "id", cmd, Array.Empty<int>(), 1, 0, SignatureKind.Unsigned);
        Assert.Equal(found, m is not null);
        if (m is not null) Assert.True(m.Certain);
    }

    [Fact]
    public void PoolPortPlusBusyIsOnlyLikely()
    {
        var m = MinerCheck.Judge("tool.exe", @"C:\x\tool.exe", 5, "id", "", new[] { 3333 }, 60, 0, SignatureKind.Unsigned);
        Assert.NotNull(m);
        Assert.False(m!.Certain);
        Assert.Null(MinerCheck.Judge("tool.exe", @"C:\x\tool.exe", 5, "id", "", new[] { 3333 }, 2, 0, SignatureKind.Unsigned)); // not busy
        Assert.Null(MinerCheck.Judge("tool.exe", @"C:\x\tool.exe", 5, "id", "", new[] { 443 }, 90, 0, SignatureKind.Unsigned));  // ordinary port
    }

    [Fact]
    public void AiToolsJoinRunningProgramsAndCapabilityUse()
    {
        var uses = new[]
        {
            new CapabilityUse("graphicsCaptureProgrammatic", @"C:#Users#x#AppData#Local#Rec#screenpipe.exe", Now.AddHours(-3), Now.AddHours(-2)),
            new CapabilityUse("microphone", @"C:#Tools#voice.exe", Now.AddMinutes(-1), null),
            new CapabilityUse("webcam", @"C:#Old#cam.exe", Now.AddDays(-30), Now.AddDays(-30)), // too old
        };
        var list = AiWatchers.Find(new[] { ("ChatGPT.exe", @"C:\Apps\ChatGPT.exe") }, uses, Now, recallSnapshots: true);
        Assert.Contains(list, a => a.Name == "ChatGPT" && a.Running && a.Known);
        var pipe = Assert.Single(list, a => a.Name == "Screenpipe");
        Assert.Contains("3 hours ago", pipe.Signs[0]);
        var voice = Assert.Single(list, a => a.Name == "voice");
        Assert.False(voice.Known);
        Assert.Contains("right now", voice.Signs[0]);
        Assert.DoesNotContain(list, a => a.Name == "cam");
        Assert.Contains(list, a => a.Name == "Windows Recall");
        Assert.Equal("your screen and what the microphone hears", AiWatchers.SeesText(AiSees.Screen | AiSees.Audio));
    }

    [Fact]
    public void UnseenUseIsBusyTimeNoProcessWasChargedFor()
    {
        // 4 cores, 10 s: 40 s of core time. 8 s busy, 1 s drivers, 5 s processes -> 2 s unexplained = 5%.
        Assert.Equal(5, UnseenUse.Percent(80_000_000, 10_000_000, 50_000_000, 10, 4), 3);
        Assert.Equal(0, UnseenUse.Percent(10, 0, 50, 10, 4));
    }

    [Fact]
    public void UnseenUseWarnsOnlyWhenHighForHoursAndAboveUsual()
    {
        UsageRow H(DateTime start, double pct) => new(start, AppIds.Unseen, pct, pct, 0, 0, 0, 0, 0, 0, 60);
        var rows = new List<UsageRow>();
        for (int d = 2; d < 10; d++) rows.Add(H(Now.AddDays(-d), 1));
        for (int h = 1; h <= 5; h++) rows.Add(H(Now.AddHours(-h), 12));
        var warn = UnseenUse.Summarize(rows, Now);
        Assert.True(warn.Warn);
        Assert.Equal(5, warn.HighHours);
        Assert.Equal(1, warn.UsualPercent, 3);
        var calm = UnseenUse.Summarize(rows.Where(r => r.Start < Now.AddDays(-1)).Append(H(Now.AddHours(-1), 2)), Now);
        Assert.False(calm.Warn);
        Assert.Equal(UnseenSummary.None, UnseenUse.Summarize(Array.Empty<UsageRow>(), Now));
    }

    [Fact]
    public void UnseenUseIsFoldedFromProcessorTotals()
    {
        var acc = new UsageAccumulator(p => p.ImageName, 1);
        var t0 = Now;
        acc.Add(new Snapshot(t0, new[] { new ProcessSample(5, 1, "a.exe", 0, 0, 0, 0) }, new Dictionary<int, double>(), new Dictionary<int, long>(), CpuBusy: 0, CpuDriver: 0));
        // 10 s on one core: 6 s busy, 1 s drivers, process 2 s -> 3 s (30%) unexplained.
        acc.Add(new Snapshot(t0.AddSeconds(10), new[] { new ProcessSample(5, 1, "a.exe", 20_000_000, 0, 0, 0) }, new Dictionary<int, double>(), new Dictionary<int, long>(), CpuBusy: 60_000_000, CpuDriver: 10_000_000));
        var (minutes, _) = acc.Flush();
        var unseen = Assert.Single(minutes, r => r.Id == AppIds.Unseen);
        Assert.Equal(30, unseen.CpuPeak, 1);
    }

    [Fact]
    public void OwnUseGuardSlowsDownAndComesBack()
    {
        var g = new OwnUseGuard();
        var t = Now;
        OwnUseDecision d = null!;
        for (int i = 0; i <= 156; i++) d = g.Add(t = Now.AddSeconds(5 * i), 5, 5, 100L << 20, 500, 20); // 5% for 13 minutes (3 of them start-up)
        Assert.Equal(OwnUseMode.Slowed, g.Mode);
        Assert.Equal(OwnUseGuard.SlowInterval, d.Interval);
        for (int i = 1; i <= 200; i++) d = g.Add(t = t.AddSeconds(15), 0.1, 15, 100L << 20, 500, 20); // quiet for 50 minutes
        Assert.Equal(OwnUseMode.Normal, g.Mode);
        Assert.Equal(OwnUseGuard.NormalInterval, d.Interval);
        Assert.Equal(2, g.Summary().Events.Count);
    }

    [Fact]
    public void OwnUseGuardIgnoresStartingUp()
    {
        var g = new OwnUseGuard();
        var t = Now;
        for (int i = 0; i < 36; i++) g.Add(t = Now.AddSeconds(5 * i), 40, 5, 100L << 20, 500, 20); // busy for the first 3 minutes
        for (int i = 1; i <= 150; i++) g.Add(t = t.AddSeconds(5), 0.5, 5, 100L << 20, 500, 20);
        Assert.Equal(OwnUseMode.Normal, g.Mode);
    }

    [Fact]
    public void OwnUseGuardTrimsThenReducesOnMemory()
    {
        var g = new OwnUseGuard();
        var d = g.Add(Now, 0, 5, OwnUseGuard.MemoryCeiling + 1, 100, 10);
        Assert.True(d.TrimMemory);
        d = g.Add(Now.AddMinutes(1), 0, 5, OwnUseGuard.MemoryCeiling + 1, 100, 10);
        Assert.False(d.TrimMemory);
        Assert.Equal(OwnUseMode.Normal, g.Mode); // gives the trim a few minutes
        d = g.Add(Now.AddMinutes(6), 0, 5, OwnUseGuard.MemoryCeiling + 1, 100, 10);
        Assert.Equal(OwnUseMode.Reduced, g.Mode);
        Assert.True(d.StopGpu);
        Assert.Equal(OwnUseGuard.ReducedInterval, d.Interval);
    }

    [Fact]
    public void OwnUseGuardPausesMinuteRowsOverTheWriteBudget()
    {
        var g = new OwnUseGuard();
        Assert.Null(g.NoteWritten(OwnUseGuard.DailyWriteBudget - 10, Now));
        Assert.NotNull(g.NoteWritten(100, Now));
        Assert.True(g.MinuteRowsPaused);
        Assert.Null(g.NoteWritten(100, Now.AddMinutes(1)));
        g.NoteWritten(1, Now.AddDays(1)); // a new day
        Assert.False(g.MinuteRowsPaused);
    }

    [Fact]
    public void LeakNeedsSixHoursOfSteadyGrowth()
    {
        var growing = Enumerable.Range(0, 37).Select(i => (200L << 20) + i * (4L << 20)).ToList();
        Assert.True(OwnUseGuard.IsGrowing(growing));
        var flat = Enumerable.Range(0, 37).Select(i => (200L << 20) + (i % 2) * (4L << 20)).ToList();
        Assert.False(OwnUseGuard.IsGrowing(flat));
        Assert.False(OwnUseGuard.IsGrowing(growing.Take(10).ToList()));
    }

    [Fact]
    public void RunsAreSavedAndReadBackAndWritesAreCounted()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kc-runs-" + Guid.NewGuid().ToString("N"));
        try
        {
            var h = new ResourceHistory(dir);
            long written = 0;
            h.Wrote = b => written += b;
            var row = new RunRow(Now.AddHours(-1), "abc", 3, 2, "def", 1);
            h.AppendRuns(new[] { row });
            Assert.Equal(row, Assert.Single(h.ReadRuns(Now.AddDays(-1), Now)));
            Assert.True(written > 0);
            Assert.Equal(0, h.Prune(Now, 7)); // runs are kept at least 90 days
            Assert.Equal(1, h.Prune(Now.AddDays(200), 7));
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Fact]
    public void ReportListsEverySectionAndEscapes()
    {
        var r = new HiddenActivityResult
        {
            CheckedUtc = Now, Days = 30,
            Miners = { new MinerFinding("xmrig", @"C:\x\xmrig.exe", 5, "id", true, new[] { "Its file name <b>" }) },
            Hidden = { new HiddenProcess(1234, "", true) },
            NewServices = { new NewService("S", "Svc", @"C:\s.exe", "Automatic", "Running", 9, "LocalSystem", Now, "Installed", SignatureKind.Unsigned, "", "x") },
        };
        Assert.True(r.HasWarnings);
        Assert.StartsWith("Worth a look: a crypto miner and a hidden process.", r.Headline);
        var html = HiddenActivityReport.ToHtml(r, new ReportStyle("", "", "", "", "", "", "", ""));
        Assert.Contains("Its file name &lt;b&gt;", html);
        foreach (var heading in new[] { "Crypto Miners", "Hidden Processes", "Use No Program Accounts For", "Programs That Run On and Off",
                     "Services Added in the Last 30 Days", "AI Tools and Programs That Watch", "Kodiak Cleaner&#39;s Own Use" })
            Assert.Contains(heading, html);
        Assert.DoesNotContain("<script", html);
        Assert.Contains("Hidden Activity Report", HiddenActivityReport.ToText(r));
        Assert.Equal("2026-12-09 Hidden Activity.html", HiddenActivityReport.FileName(new DateTime(2026, 12, 9, 8, 0, 0)));
    }

    [Fact]
    public void NothingFoundSaysSo() =>
        Assert.StartsWith("Nothing hidden found.", new HiddenActivityResult { CheckedUtc = Now, Days = 30 }.Headline);

    [Fact]
    public void PackedMinerListsUnpackToTheSameWords()
    {
        // The lists are packed so KodiakCleaner.exe holds no plain miner names or pool addresses (antivirus false alarms).
        Assert.Equal(37, MinerCheck.KnownNames.Count);
        Assert.Contains("xmrig", MinerCheck.KnownNames);
        Assert.Contains("phoenixminer", MinerCheck.KnownNames);
        Assert.Equal(32, MinerCheck.CommandSigns.Length);
        Assert.Equal("stratum+tcp://", MinerCheck.CommandSigns[0]);
        Assert.Contains("--coin ", MinerCheck.CommandSigns);
        Assert.Equal("flexpool.io", MinerCheck.CommandSigns[^1]);
        Assert.All(MinerCheck.CommandSigns, w => Assert.Equal(w.ToLowerInvariant(), w));
    }
}
