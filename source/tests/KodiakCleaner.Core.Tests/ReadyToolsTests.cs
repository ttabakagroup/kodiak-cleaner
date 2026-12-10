using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>Ready Tools and Optimized Mode (Ted, 2026-12-10): which tools are got ready, when they're let go, the settings.</summary>
public class ReadyToolsTests
{
    private static readonly string[] Shown = { "apps", "checkup", "cleaner", "disk", "drivehealth", "programs", "registry", "resources", "services", "startup" };

    [Fact]
    public void Likely_tools_are_open_to_then_most_used_then_favorites()
    {
        var uses = new Dictionary<string, double> { ["services"] = 5, ["disk"] = 9, ["hidden"] = 50 };
        var likely = ReadyTools.Predict("cleaner", null, uses, new[] { "registry", "startup", "programs", "cleaner" }, Shown);
        Assert.Equal(new[] { "cleaner", "disk", "services", "registry", "startup", "programs" }, likely);
    }

    [Fact]
    public void Last_page_used_counts_as_the_open_to_page()
    {
        var likely = ReadyTools.Predict(OpenToPage.LastPage, "Startup", new Dictionary<string, double>(), new[] { "cleaner" }, Shown, count: 2);
        Assert.Equal(new[] { "startup", "cleaner" }, likely);
    }

    [Fact]
    public void Optimized_mode_plans_every_tool_likely_first_and_off_plans_nothing()
    {
        var likely = new[] { "startup", "cleaner" };
        var all = ReadyTools.Plan(optimized: true, readyAhead: false, likely, Shown);
        Assert.Equal(Shown.Length, all.Count);
        Assert.Equal(likely, all.Take(2));
        Assert.Equal(likely, ReadyTools.Plan(false, true, likely, Shown));
        Assert.Empty(ReadyTools.Plan(false, false, likely, Shown));
    }

    [Fact]
    public void Full_checks_and_watchers_only_read_ahead_when_asked()
    {
        Assert.True(ReadyTools.ReadsLists("startup", optimized: false));
        Assert.False(ReadyTools.ReadsLists("checkup", optimized: false));
        Assert.True(ReadyTools.ReadsLists("checkup", optimized: true));
        Assert.False(ReadyTools.ReadsLists("drivehealth", optimized: false));
        Assert.False(ReadyTools.ReadsLists("resources", optimized: true));
    }

    [Fact]
    public void Uses_count_recent_visits_more_and_round_trip()
    {
        var uses = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < 10; i++) ReadyTools.Count(uses, "disk");
        for (int i = 0; i < 10; i++) ReadyTools.Count(uses, "Startup");
        Assert.True(uses["startup"] > uses["disk"]); // same number of visits, the later ones win
        var back = ReadyTools.ParseUses(ReadyTools.FormatUses(uses));
        Assert.Equal(uses.Keys.OrderBy(k => k), back.Keys.OrderBy(k => k));
        Assert.Equal(Math.Round(uses["disk"], 2), back["disk"]);
        Assert.Empty(ReadyTools.ParseUses("junk,:3,x:abc,y:-1,z:NaN"));
    }

    [Fact]
    public void Old_visits_fade_away()
    {
        var uses = new Dictionary<string, double> { ["disk"] = 1 };
        for (int i = 0; i < 200; i++) ReadyTools.Count(uses, "cleaner");
        Assert.False(uses.ContainsKey("disk"));
    }

    [Fact]
    public void Tools_are_let_go_only_when_unused_unlikely_closed_and_idle()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var old = now.AddMinutes(-31);
        Assert.True(ReadyTools.ShouldFree(old, now, 30, optimized: false, isLikely: false, isOpen: false, isBusy: false));
        Assert.False(ReadyTools.ShouldFree(now.AddMinutes(-29), now, 30, false, false, false, false));
        Assert.False(ReadyTools.ShouldFree(old, now, 30, optimized: true, false, false, false));
        Assert.False(ReadyTools.ShouldFree(old, now, 30, false, isLikely: true, false, false));
        Assert.False(ReadyTools.ShouldFree(old, now, 30, false, false, isOpen: true, false));
        Assert.False(ReadyTools.ShouldFree(old, now, 30, false, false, false, isBusy: true));
        Assert.False(ReadyTools.ShouldFree(old.AddDays(-9), now, 0, false, false, false, false)); // Never
    }

    [Fact]
    public void Optimized_mode_reads_again_on_its_schedule_only()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(ReadyTools.RefreshDue(now.AddMinutes(-15), now, 15, optimized: true, isOpen: false, isBusy: false));
        Assert.False(ReadyTools.RefreshDue(now.AddMinutes(-14), now, 15, true, false, false));
        Assert.False(ReadyTools.RefreshDue(now.AddHours(-9), now, 0, true, false, false)); // Only at Start
        Assert.False(ReadyTools.RefreshDue(now.AddHours(-9), now, 15, optimized: false, false, false));
        Assert.False(ReadyTools.RefreshDue(now.AddHours(-9), now, 15, true, isOpen: true, false));
    }

    [Fact]
    public void Saved_choices_fall_back_to_the_defaults()
    {
        Assert.Equal(60, ReadyTools.Normalize(60, ReadyTools.FreeAfterChoices, ReadyTools.DefaultFreeAfter));
        Assert.Equal(30, ReadyTools.Normalize(7, ReadyTools.FreeAfterChoices, ReadyTools.DefaultFreeAfter));
        Assert.Equal(0, ReadyTools.Normalize(-5, ReadyTools.RefreshChoices, ReadyTools.DefaultRefresh));
    }

    [Fact]
    public void Summary_names_the_ready_tools()
    {
        Assert.Equal("2 tools are ready: Cleaner and Startup.", ReadyTools.Summary(new[] { "Cleaner", "Startup" }, false, true));
        Assert.Equal("1 tool is ready: Cleaner.", ReadyTools.Summary(new[] { "Cleaner" }, false, true));
        Assert.Contains("and 2 more", ReadyTools.Summary(new[] { "A", "B", "C", "D", "E", "F", "G" }, true, true));
        Assert.StartsWith("No tools are kept ready", ReadyTools.Summary(Array.Empty<string>(), false, false));
    }

    /// <summary>Every page Ready Tools may let go reads its list again when it's next opened (a page that only built its view keeps its data).</summary>
    [Fact]
    public void Pages_that_let_go_of_their_lists_read_them_on_the_next_visit()
    {
        foreach (var file in new[] { "StartupViewModel.cs", "ProgramsViewModel.cs", "ServicesViewModel.cs", "FontsViewModel.cs" })
        {
            var code = Repo.Read("src", "KodiakCleaner.App", "ViewModels", file);
            Assert.Contains("IUnloadWhenIdle", code);
            var unload = code[code.IndexOf("public void Unload()", StringComparison.Ordinal)..];
            unload = unload[..unload.IndexOf("\n    }", StringComparison.Ordinal)];
            Assert.Contains("_loaded = false;", unload);
        }
    }

    /// <summary>Warm-up reads never show a corner card, a close warning or a Time Guide record.</summary>
    [Fact]
    public void Ready_tools_read_quietly()
    {
        var service = Repo.Read("src", "KodiakCleaner.App", "ReadyToolsService.cs");
        Assert.Contains("BackgroundTasks.Quietly(page, load.EnsureLoaded)", service);
        Assert.Contains("BackgroundTasks.Quietly(page, r.EnsureLoaded)", service);
        var tasks = Repo.Read("src", "KodiakCleaner.App", "BackgroundTasks.cs");
        Assert.Contains("if (ReferenceEquals(owner, _quietOwner))", tasks);
    }
}
