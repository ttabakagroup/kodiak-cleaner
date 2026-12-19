using KodiakCleaner.Core.Startup;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Keeps Coming Back and Stop It Coming Back (Ted, 2026-12-18).</summary>
public sealed class StartupBlocksTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kodiakcleaner-blocks-" + Guid.NewGuid().ToString("N"));
    public StartupBlocksTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private const string OneDrive = @"C:\Users\Ted\AppData\Local\Microsoft\OneDrive\OneDrive.exe";

    private static StartupItem Run(string name, string command, bool on = true, StartupSource source = StartupSource.UserRunKey) =>
        new() { Name = name, Command = command, Source = source, Enabled = on };

    private static StartupItem Task(string path, string command, bool on = true) =>
        new() { Name = path.TrimStart('\\'), Command = command, Source = StartupSource.ScheduledTask, TaskPath = path, Enabled = on };

    private static (StartupItem, string, object?) Now(StartupItem i, string program) => (i, program, null);

    [Theory]
    [InlineData("Microsoft.WindowsTerminal_8wekyb3d8bbwe", "Windows Terminal")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0", "Spotify Music")]
    [InlineData("AD2F1837.HPAudioCenter_v10z8vjag6ke6", "HP Audio Center")]
    [InlineData("Solo", "Solo")]
    public void Store_app_names_are_readable(string package, string name) => Assert.Equal(name, StoreAppState.FriendlyName(package));

    [Fact]
    public void Store_app_switch_states()
    {
        Assert.True(StoreAppState.IsOn(StoreAppState.Enabled));
        Assert.True(StoreAppState.IsOn(StoreAppState.EnabledByPolicy));
        Assert.False(StoreAppState.IsOn(StoreAppState.DisabledByUser));
        Assert.False(StoreAppState.IsOn(StoreAppState.Disabled));
    }

    [Fact]
    public void New_sources_say_whether_they_have_a_switch()
    {
        Assert.False(Run("x", "x.exe", source: StartupSource.UserRunOnce).CanTurnOff);
        Assert.False(Run("x", "x.exe", source: StartupSource.MachinePolicyRun).CanTurnOff);
        Assert.True(Run("x", "x.exe", source: StartupSource.MachinePolicyRun).IsMachineWide);
        Assert.True(Run("x", "x.exe").CanTurnOff);
        var store = new StartupItem { Name = "Terminal", Command = "Store app", Source = StartupSource.StoreApp, Package = "Microsoft.WindowsTerminal_8wekyb3d8bbwe", TaskId = "Start" };
        Assert.True(store.CanTurnOff);
        Assert.False(store.CanRemove);
        Assert.EndsWith("Microsoft.WindowsTerminal_8wekyb3d8bbwe\\Start", StartupRecord.KeyOf(store), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Shared_hosts_never_match_by_file_name()
    {
        Assert.Equal("", StartupBlocks.MatchName(@"C:\Windows\System32\rundll32.exe"));
        Assert.Equal("", StartupBlocks.MatchName(""));
        Assert.Equal("OneDrive.exe", StartupBlocks.MatchName(OneDrive));
    }

    [Fact]
    public void One_program_starting_two_ways_and_once_before_is_one_group()
    {
        var history = new StartupHistory();
        var old = Run("OneDriveSetup", $"\"{OneDrive}\" /setup");
        history.Observe(new[] { old }, new DateTime(2026, 10, 1), _ => null);
        history.Observe(Array.Empty<StartupItem>(), new DateTime(2026, 10, 2), _ => null);
        var run = Run("OneDrive", $"\"{OneDrive}\" /background");
        var task = Task(@"\OneDrive Startup Task-S-1-5-21", $"\"{OneDrive}\" /startup");
        var other = Run("Chat", @"C:\Chat\chat.exe");

        var groups = StartupGroups.Group(new[] { Now(run, OneDrive), Now(task, OneDrive), Now(other, @"C:\Chat\chat.exe") }, history.Records, _ => OneDrive);

        Assert.Equal(new[] { "Chat", "OneDrive" }, groups.Select(g => g.Name));
        var od = groups[1];
        Assert.Equal(2, od.Now.Count());
        Assert.Single(od.Past);
        Assert.True(od.KeepsComingBack);
        Assert.Contains("Run Entry + Scheduled Task", od.PlacesText);
        Assert.Contains("1 more in the past", od.PlacesText);
        Assert.False(groups[0].KeepsComingBack);
    }

    [Fact]
    public void Startup_guard_is_offered_only_for_programs_that_came_back()
    {
        StartupProgram P(params StartupPlace[] places)
        {
            var p = new StartupProgram { GroupKey = "exe:zoom.exe", Name = "Zoom" };
            p.Places.AddRange(places);
            return p;
        }
        var on = new StartupPlace("RUN|ZOOM", "Zoom", "Run", "zoom.exe", true, true, null, 0);
        Assert.False(P(on).CameBackBefore);                                                // only on
        Assert.False(P(on with { On = false }).CameBackBefore);                            // turned off, hasn't come back
        Assert.True(P(on with { TimesReturned = 2 }).CameBackBefore);                      // came back twice
        Assert.True(P(on, on with { Key = "RUN|OLD", Present = false }).CameBackBefore);    // back under a new entry
        Assert.Equal("It looks like Zoom was turned off or removed before and came back twice. Would you like to turn on Startup Guard to keep it from starting with Windows again?",
            StartupProgram.GuardQuestion(new[] { P(on with { TimesReturned = 2 }) }, "Windows"));
    }

    [Fact]
    public void Came_back_counts_add_up()
    {
        var history = new StartupHistory();
        var run = Run("OneDrive", OneDrive);
        history.Observe(new[] { run }, new DateTime(2026, 10, 1), _ => null);
        history.MarkRemoved(run, null, new DateTime(2026, 10, 1, 1, 0, 0));
        history.Observe(new[] { run }, new DateTime(2026, 10, 2), _ => null);
        var g = StartupGroups.Group(new[] { Now(run, OneDrive) }, history.Records).Single();
        Assert.Equal(1, g.TimesReturned);
        Assert.Equal("Once", g.CameBackText);
        Assert.True(g.KeepsComingBack);
    }

    [Fact]
    public void A_block_catches_the_program_wherever_it_comes_back()
    {
        var run = Run("OneDrive", OneDrive);
        var g = StartupGroups.Group(new[] { Now(run, OneDrive) }, Array.Empty<StartupRecord>()).Single();
        var blocks = new StartupBlocks();
        blocks.Block(g, BlockWay.Both, remove: false, closeIfRunning: false, DateTime.Now);

        // Later it puts itself back under a new name and as a task, and one entry is already off.
        var again = Run("OneDrive Updated", $"\"{OneDrive}\" /background");
        var task = Task(@"\OneDrive Startup Task", OneDrive);
        var off = Run("OneDrive Old", OneDrive, on: false);
        var places = StartupGroups.Group(new[] { Now(again, OneDrive), Now(task, OneDrive), Now(off, OneDrive), Now(Run("Chat", "chat.exe"), @"C:\chat.exe") },
            Array.Empty<StartupRecord>()).SelectMany(x => x.Now);
        var plan = blocks.Plan(places, guardOnly: true);

        Assert.Equal(2, plan.Count);
        Assert.All(plan, s => Assert.Equal(GuardAction.TurnOff, s.Action));
        Assert.DoesNotContain(plan, s => s.Place.Name == "Chat" || s.Place.Name == "OneDrive Old");
    }

    [Fact]
    public void Entries_with_no_switch_are_removed_and_remove_mode_removes_even_off_ones()
    {
        var once = Run("OneDrive Again", OneDrive, source: StartupSource.UserRunOnce);
        var off = Run("OneDrive", OneDrive, on: false);
        var groups = StartupGroups.Group(new[] { Now(once, OneDrive), Now(off, OneDrive) }, Array.Empty<StartupRecord>());
        var blocks = new StartupBlocks();
        blocks.Block(groups.Single(), BlockWay.Both, remove: false, closeIfRunning: false, DateTime.Now);
        var plan = blocks.Plan(groups.SelectMany(x => x.Now), guardOnly: false);
        Assert.Equal(GuardAction.Remove, Assert.Single(plan).Action);

        blocks.Block(groups.Single(), BlockWay.Both, remove: true, closeIfRunning: false, DateTime.Now);
        Assert.Equal(2, blocks.Plan(groups.SelectMany(x => x.Now), guardOnly: false).Count(s => s.Action == GuardAction.Remove));
    }

    [Fact]
    public void Keep_it_turned_off_alone_is_not_watched_at_sign_in()
    {
        var run = Run("OneDrive", OneDrive);
        var g = StartupGroups.Group(new[] { Now(run, OneDrive) }, Array.Empty<StartupRecord>()).Single();
        var blocks = new StartupBlocks();
        blocks.Block(g, BlockWay.TurnOff, false, false, DateTime.Now);
        Assert.False(blocks.NeedsGuard);
        Assert.Empty(blocks.Plan(g.Now, guardOnly: true));
        Assert.Single(blocks.Plan(g.Now, guardOnly: false));
        blocks.Block(g, BlockWay.Guard, false, false, DateTime.Now);
        Assert.True(blocks.NeedsGuard);
        Assert.Single(blocks.Programs);
    }

    [Fact]
    public void Shared_host_entries_match_only_by_their_own_entry()
    {
        var script = Run("Helper", @"C:\Windows\System32\wscript.exe C:\x\helper.vbs");
        var other = Run("Other", @"C:\Windows\System32\wscript.exe C:\y\other.vbs");
        var groups = StartupGroups.Group(new[] { Now(script, @"C:\Windows\System32\wscript.exe"), Now(other, @"C:\Windows\System32\wscript.exe") }, Array.Empty<StartupRecord>());
        Assert.Equal(2, groups.Count);
        var blocks = new StartupBlocks();
        blocks.Block(groups.First(g => g.Name == "Helper"), BlockWay.Both, false, false, DateTime.Now);
        var plan = blocks.Plan(groups.SelectMany(g => g.Now), guardOnly: false);
        Assert.Equal("Helper", Assert.Single(plan).Place.Name);
    }

    [Fact]
    public void Blocks_are_saved_and_read_back_and_unblocked()
    {
        var g = StartupGroups.Group(new[] { Now(Run("OneDrive", OneDrive), OneDrive) }, Array.Empty<StartupRecord>()).Single();
        var blocks = new StartupBlocks { Tell = false, NextWay = BlockWay.Guard };
        var b = blocks.Block(g, BlockWay.Guard, true, true, new DateTime(2026, 12, 18));
        StartupBlocks.NoteStopped(b, "Run Entry 'OneDrive'", new DateTime(2026, 12, 19, 8, 5, 0));
        blocks.Save(_root);

        var back = StartupBlocks.Load(_root);
        var b2 = Assert.Single(back.Programs);
        Assert.Equal("OneDrive.exe", b2.Exe);
        Assert.Equal(BlockWay.Guard, b2.Way);
        Assert.True(b2.Remove && b2.CloseIfRunning);
        Assert.Equal(1, b2.TimesStopped);
        Assert.False(back.Tell);
        Assert.Equal(BlockWay.Guard, back.NextWay);
        Assert.Contains("Stopped again once", b2.StoppedText);
        Assert.True(back.Unblock(g.GroupKey));
        Assert.Empty(back.Programs);

        File.WriteAllText(Path.Combine(_root, StartupBlocks.FileName), "{ broken");
        Assert.Empty(StartupBlocks.Load(_root).Programs);
    }

    [Fact]
    public void The_notice_names_what_came_back()
    {
        Assert.Null(StartupBlocks.Notice(Array.Empty<GuardStep>()));
        var g = StartupGroups.Group(new[] { Now(Run("OneDrive", OneDrive), OneDrive) }, Array.Empty<StartupRecord>()).Single();
        var blocks = new StartupBlocks();
        blocks.Block(g, BlockWay.Both, false, false, DateTime.Now);
        var text = StartupBlocks.Notice(blocks.Plan(g.Now, guardOnly: true));
        Assert.Equal("Startup Guard stopped OneDrive from starting with Windows again. It had put itself back.", text);
    }
}
