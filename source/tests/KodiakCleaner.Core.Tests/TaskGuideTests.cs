using System.Text.RegularExpressions;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Time Guide (Ted, 2026-12-09): every tool explains what it's doing, how long it usually takes and this PC's own times.</summary>
public class TaskGuideTests
{
    private static string App => Path.Combine(Repo.Root, "src", "KodiakCleaner.App");

    /// <summary>Every literal task title in the app (BackgroundTasks.Start and the page RunAsync/Run wrappers) has its own explanation.</summary>
    [Fact]
    public void Every_task_title_has_an_explanation()
    {
        var titles = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(App, "*.cs", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file) == "BackgroundTasks.cs") continue; // its comments show the call with "..."
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"BackgroundTasks\.Start\([^,]+,\s*\$?""([^""{]+)"))
                titles.Add(m.Groups[1].Value);
            foreach (Match m in Regex.Matches(text, @"BackgroundTasks\.Start\([^;]*?\?\s*""([^""]+)""\s*:\s*\$?""([^""{]+)"""))
            {
                titles.Add(m.Groups[1].Value);
                titles.Add(m.Groups[2].Value);
            }
            foreach (Match m in Regex.Matches(text, @"\bRun(?:Async)?\(\s*\$?""([^""{]+)"""))
                titles.Add(m.Groups[1].Value);
        }
        Assert.True(titles.Count > 60, $"only {titles.Count} titles found");
        var missing = titles.Where(t => TaskGuide.RuleFor(t) is null).OrderBy(t => t).ToList();
        Assert.True(missing.Count == 0, "Task titles without a Time Guide explanation (add a TaskGuide rule): " + string.Join(" | ", missing));
    }

    [Fact]
    public void Rules_are_complete_and_keys_unique()
    {
        Assert.Equal(TaskGuide.Rules.Count, TaskGuide.Rules.Select(r => r.Key).Distinct().Count());
        foreach (var r in TaskGuide.Rules)
        {
            Assert.False(string.IsNullOrWhiteSpace(r.Explain), r.Prefix);
            Assert.False(string.IsNullOrWhiteSpace(r.Estimate), r.Prefix);
            Assert.EndsWith(".", r.Explain);
            Assert.DoesNotContain("donat", r.Explain, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Equal("cleaner.analyze", TaskGuide.For("Analyzing Files").Key);
        Assert.Equal("burner.burnaudio", TaskGuide.For("Burn Audio CD").Key); // longest prefix wins
        Assert.Equal("burner.burn", TaskGuide.For("Burn ubuntu.iso").Key);
        Assert.Contains(TaskGuide.ForPage("cleaner"), r => r.Key == "cleaner.clean");
        Assert.Contains(TaskGuide.ForPage("duplicates"), r => r.Key == "files.scan");
    }

    [Theory]
    [InlineData(5, "Usually a few seconds")]
    [InlineData(45, "Usually under a minute")]
    public void Ranges_read_plainly(int seconds, string expected) =>
        Assert.Equal(expected, StepTime.Range(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Longer_ranges_round_sensibly()
    {
        Assert.Equal("Usually about 2 to 8 min", StepTime.Range(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(8)));
        Assert.Equal("Usually about 30 min to 1 h 30 min", StepTime.Range(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(92)));
        Assert.Equal("6 h", StepTime.Short(TimeSpan.FromMinutes(367)));
        Assert.Equal("476 GB", StepTime.Size(476_000_000_000));
        Assert.Equal("1.8 TB", StepTime.Size(1_800_000_000_000));
    }

    private static IntegritySteps.ChkdskReader Chkdsk(bool repair = false, bool bad = false) =>
        new(new IntegritySteps.ChkdskDrive("C", "NTFS", 500_000_000_000, 210_000_000_000, MediaKind.NvmeSsd, repair, bad));

    /// <summary>The 99% Ted saw: chkdsk's Total stops at 99% while it checks the USN journal, with no overall percentage.</summary>
    [Fact]
    public void Chkdsk_change_journal_is_its_own_step_without_the_frozen_total()
    {
        var r = Chkdsk();
        Assert.Equal(4, r.Steps);
        Assert.StartsWith("Step 1 of 4", r.Read("Stage 1: Examining basic file system structure ...")!.Step!.Now);
        Assert.Null(r.Read("Progress: 1234 of 5678 done; Stage: 21%; Total: 9%; ETA:   0:01:10 .."));
        Assert.True(r.TotalCounts);
        Assert.StartsWith("Step 2 of 4: Checking folders and file names on C:", r.Read("Stage 2: Examining file name linkage ...")!.Step!.Now);
        Assert.StartsWith("Step 3 of 4: Checking permissions", r.Read("Stage 3: Examining security descriptors ...")!.Step!.Now);
        var usn = r.Read("CHKDSK is verifying Usn Journal...")!;
        Assert.Equal(false, usn.OverallPercent);
        Assert.StartsWith("Step 4 of 4: Checking the change journal on C:", usn.Step!.Now);
        Assert.Contains("99%", usn.Step.Explain);
        Assert.False(r.TotalCounts);
        Assert.Equal(40, r.Read("Progress: 4 of 10 done; Stage: 40%; Total: 99%; ETA:   0:00:20 .")!.StepPercent);
        Assert.Equal("Finishing up on C:", r.Read("Windows has scanned the file system and found no problems.")!.Step!.Now);
        Assert.Equal("C: NVMe SSD 500 GB", usn.Step.Scope);
    }

    [Fact]
    public void Chkdsk_estimates_follow_the_drive()
    {
        var ssd = Chkdsk().Read("Stage 1: Examining basic file system structure ...")!.Step!;
        Assert.Contains("for this drive (500 GB NVMe SSD, 210 GB used)", ssd.Estimate);
        var hdd = new IntegritySteps.ChkdskReader(new("D", "NTFS", 4_000_000_000_000, 3_000_000_000_000, MediaKind.HardDrive, true, true));
        Assert.Equal(6, hdd.Steps);
        var stage4 = hdd.Read("Stage 4: Looking for bad clusters in user file data ...")!.Step!;
        Assert.StartsWith("Step 4 of 6: Reading every file's data for bad sectors on D:", stage4.Now);
        Assert.Contains(" h", stage4.Estimate); // 3 TB read at hard drive speed takes hours
        Assert.StartsWith("integrity.chkdsk.r.", stage4.Key);
    }

    [Fact]
    public void Sfc_and_dism_steps_are_named()
    {
        var sfc = new IntegritySteps.SfcReader(repair: false, MediaKind.Ssd);
        Assert.StartsWith("Step 1 of 3", sfc.Read("Beginning system scan.  This process will take some time.")!.Step!.Now);
        var verify = sfc.Read("Beginning verification phase of system scan.")!;
        Assert.Equal(true, verify.OverallPercent);
        Assert.Null(sfc.Read("Verification 45% complete."));
        Assert.StartsWith("Step 3 of 3", sfc.Read("Verification 100% complete.")!.Step!.Now);

        var dism = new IntegritySteps.DismReader(repair: true, MediaKind.NvmeSsd);
        Assert.StartsWith("Step 1 of 4", dism.Read("[==                         4.5%                           ]")!.Step!.Now);
        Assert.Null(dism.Read("[====                       10.0%                          ]"));
        Assert.Contains("62%", dism.Read("[===========================62.3%===                       ]")!.Step!.Explain);
        Assert.StartsWith("Step 4 of 4", dism.Read("[===========================84.9%=============             ]")!.Step!.Now);
    }

    [Fact]
    public void Check_uses_the_faster_online_scan() =>
        Assert.Equal(new[] { "C:", "/scan", "/perf" }, IntegrityCheck.ChkdskArgs("C", "NTFS", repair: false, badSectors: false, windowsDrive: true));

    [Fact]
    public void Step_times_average_and_compare()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kc-steptimes-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(dir, "Step Times.csv");
        try
        {
            var t = new StepTimes(file);
            Assert.Null(t.For("x"));
            Assert.Contains("first time", StepTimes.Compare(TimeSpan.FromSeconds(90), null));
            var when = new DateTime(2026, 12, 9, 22, 0, 0, DateTimeKind.Utc);
            t.Add("integrity.chkdsk.scan.usn", "C: NVMe SSD 500 GB", TimeSpan.FromSeconds(100), when);
            t.Add("integrity.chkdsk.scan.usn", "C: NVMe SSD 500 GB", TimeSpan.FromSeconds(200), when.AddDays(1));
            t.Add("integrity.chkdsk.scan.usn", "D: Hard Drive 4 TB", TimeSpan.FromSeconds(900), when.AddDays(1));
            t.Add("tiny", "", TimeSpan.FromSeconds(0.1), when); // too short to keep
            var c = t.For("integrity.chkdsk.scan.usn", "C: NVMe SSD 500 GB")!;
            Assert.Equal(150, c.Average.TotalSeconds);
            Assert.Equal(200, c.Last.TotalSeconds);
            Assert.Equal(2, c.Runs);
            Assert.Equal(3, t.For("integrity.chkdsk.scan.usn")!.Runs);
            Assert.Null(t.For("tiny"));
            Assert.Equal("On this PC: 2:30 on average (2 runs), 3:20 last time", StepTimes.Text(c));
            Assert.Equal("Took 2:00, 30 s faster than your average (2:30)", StepTimes.Compare(TimeSpan.FromSeconds(120), c));
            Assert.Equal("Took 2:31, about your usual (2:30)", StepTimes.Compare(TimeSpan.FromSeconds(151), c));

            // Read back from the file: same answers.
            var again = new StepTimes(file);
            Assert.Equal(150, again.For("integrity.chkdsk.scan.usn", "C: NVMe SSD 500 GB")!.Average.TotalSeconds);
            Assert.StartsWith(StepTimes.Header, File.ReadAllText(file));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}

/// <summary>
/// Audit 2026-12-15: Shred Files said "1 s to 5 min" on Windows, "2 s to 30 min" on Linux and "2 s to 5 min" on Mac. A job with the same
/// page and button name gives the same estimate on all three (Mac lives in this repository; Linux has the same test of its own).
/// Deep Scan and Full Tune-Up do different work on each system, so they may differ.
/// </summary>
public class TaskGuideParityTests
{
    private static readonly Dictionary<string, int> Unit = new() { ["S"] = 1, ["s"] = 1, ["M"] = 60, ["m"] = 60, ["H"] = 3600, ["h"] = 3600 };

    [Fact]
    public void Mac_estimates_match_Windows()
    {
        var mac = Path.Combine(Repo.Root, "..", "macos", "Sources", "KodiakCore", "TaskGuide.swift");
        if (!File.Exists(mac)) return;
        var win = System.Text.RegularExpressions.Regex.Matches(Repo.Read("src", "KodiakCleaner.Core", "Util", "TaskGuide.cs"),
                @"new\(""[^""]*"",\s*""[^""]+"",\s*""([^""]+)"",\s*""([^""]+)"",\s*""(?:[^""\\]|\\.)*"",\s*R\((\d+),\s*([SMH]),\s*(\d+),\s*([SMH])\)")
            .GroupBy(m => (m.Groups[1].Value, m.Groups[2].Value)).ToDictionary(g => g.Key,
                g => (int.Parse(g.First().Groups[3].Value) * Unit[g.First().Groups[4].Value], int.Parse(g.First().Groups[5].Value) * Unit[g.First().Groups[6].Value]));
        Assert.True(win.Count > 50, $"only {win.Count} Windows rules read");
        int compared = 0;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(mac),
                     @"page: ""([^""]+)"", name: ""([^""]+)"",[\s\S]*?estimate: r\((\d+) \* ([smh]), (\d+) \* ([smh])\)\)"))
        {
            var key = (m.Groups[1].Value, m.Groups[2].Value);
            if (!win.TryGetValue(key, out var w) || key.Item2 is "Deep Scan" or "Full Tune-Up") continue;
            compared++;
            Assert.True(w == (int.Parse(m.Groups[3].Value) * Unit[m.Groups[4].Value], int.Parse(m.Groups[5].Value) * Unit[m.Groups[6].Value]),
                $"{key}: Mac's estimate differs from Windows'");
        }
        Assert.True(compared >= 8, $"only {compared} shared jobs compared");
    }

    [Fact]
    public void A_step_under_a_second_says_so_instead_of_0_00()
    {
        // Windows Update Repair read "Took 0:00, about your usual (0:00)" (speed and design audit, 2026-12-22).
        var quick = new StepTimes.Summary(TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(0.2), 4);
        Assert.Equal("Took under a second, about your usual (under a second)", StepTimes.Compare(TimeSpan.FromSeconds(0.4), quick));
        Assert.Equal("On this PC: under a second on average (4 runs), under a second last time", StepTimes.Text(quick));
        Assert.Equal("0:01", StepTimes.Said(TimeSpan.FromSeconds(1)));
    }
}
