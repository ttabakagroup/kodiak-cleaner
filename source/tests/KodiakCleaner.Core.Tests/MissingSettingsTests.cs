using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>The settings added by the missing-settings audit (Ted, 2026-12-19).</summary>
public sealed class MissingSettingsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kodiak-missing-" + Guid.NewGuid().ToString("N"));

    public MissingSettingsTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private string Touch(string relative, DateTime? written = null)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        if (written is { } w) File.SetLastWriteTime(path, w);
        return path;
    }

    [Fact]
    public void Own_folders_round_trip_and_keep_one_entry_per_folder_and_pattern()
    {
        var a = new OwnFolder(Path.Combine(_root, "Cache", "Old"), "*.log");
        var b = new OwnFolder(Path.Combine(_root, "Temp", "Junk"));
        var text = OwnFolders.Format([a, b, a]);
        var back = OwnFolders.Parse(text);
        Assert.Equal(2, back.Count);
        Assert.Equal("*.log", back[0].Pattern);
        Assert.Equal("*", back[1].Pattern);
        Assert.Equal(OwnFolders.Id(a), OwnFolders.Id(back[0]));
        Assert.NotEqual(OwnFolders.Id(a), OwnFolders.Id(a with { Pattern = "*.tmp" }));
        Assert.StartsWith(OwnFolders.IdPrefix, OwnFolders.Id(a));
        Assert.Equal(new[] { "x", "y" }, OwnFolders.ParsePaths("x|y|X"));
    }

    [Fact]
    public void Own_folders_refuse_shallow_and_relative_folders_and_the_backups_folder()
    {
        Assert.NotNull(OwnFolders.Refusal("relative/folder"));
        Assert.NotNull(OwnFolders.Refusal(Path.GetPathRoot(_root)!));
        Assert.NotNull(OwnFolders.Refusal(Path.Combine(Path.GetPathRoot(_root)!, "OneLevel")));
        var data = Path.Combine(_root, "Kodiak Cleaner");
        Assert.NotNull(OwnFolders.Refusal(Path.Combine(data, "Backups"), dataFolder: data));
        Assert.NotNull(OwnFolders.Refusal(_root, dataFolder: data)); // around the backups folder
        Assert.Null(OwnFolders.Refusal(Path.Combine(_root, "Game", "Cache"), dataFolder: data));
    }

    [Fact]
    public void An_own_folder_becomes_a_ticked_cleaner_item_that_finds_its_files()
    {
        var folder = Path.Combine(_root, "Mine", "Cache");
        Touch(Path.Combine("Mine", "Cache", "a.log"));
        Touch(Path.Combine("Mine", "Cache", "sub", "b.txt"));
        var saved = OwnFolders.AlsoClean;
        try
        {
            OwnFolders.AlsoClean = [new OwnFolder(folder, "*.log")];
            var item = Assert.Single(OwnFolders.Targets());
            Assert.Equal(OwnFolders.Group, item.Group);
            Assert.True(item.EnabledByDefault);
            Assert.Equal("Cache (*.log)", item.Name);
            var found = FileCleaner.Analyze(item.Rules);
            Assert.Equal("a.log", Path.GetFileName(Assert.Single(found.Files).Path));
        }
        finally { OwnFolders.AlsoClean = saved; }
    }

    [Fact]
    public void Never_clean_folders_are_left_out_of_every_item()
    {
        Touch(Path.Combine("Cache", "keep", "a.tmp"));
        Touch(Path.Combine("Cache", "go", "b.tmp"));
        var keep = Path.Combine(_root, "Cache", "keep");
        var saved = OwnFolders.NeverClean;
        try
        {
            OwnFolders.NeverClean = [keep];
            var found = FileCleaner.Analyze([new CleanRule(Path.Combine(_root, "Cache"))]);
            Assert.Equal("b.tmp", Path.GetFileName(Assert.Single(found.Files).Path));
            Assert.DoesNotContain(found.CandidateDirectories, d => d.Equals(keep, StringComparison.OrdinalIgnoreCase));
            Assert.True(OwnFolders.IsProtected(Path.Combine(keep, "deeper", "x"), [keep]));
            Assert.False(OwnFolders.IsProtected(keep + "-other", [keep]));
        }
        finally { OwnFolders.NeverClean = saved; }
    }

    [Fact]
    public void Keep_recent_files_and_keep_backups_only_take_their_choices()
    {
        Assert.Equal(1, RecentFiles.Normalize(3));
        Assert.Equal(7, RecentFiles.Normalize(7));
        Assert.Equal("1 Week", RecentFiles.Label(7));
        Assert.Equal(BackupRetention.Forever, BackupRetention.Normalize(12));
        Assert.Equal(90, BackupRetention.Normalize(90));
        Assert.Equal("Forever", BackupRetention.Label(0));
        Assert.Equal(500, LargeFileLimits.Normalize(42));
        Assert.Equal(5000, LargeFileLimits.Normalize(5000));
    }

    [Fact]
    public void Keep_backups_deletes_old_backups_but_always_keeps_the_newest_in_each_folder()
    {
        var now = new DateTime(2026, 12, 19, 12, 0, 0);
        var oldA = Touch(Path.Combine("Backups", "Registry", "a.reg"), now.AddDays(-200));
        var oldB = Touch(Path.Combine("Backups", "Registry", "b.reg"), now.AddDays(-100));
        var fresh = Touch(Path.Combine("Backups", "Registry", "c.reg"), now.AddDays(-2));
        var onlyOld = Touch(Path.Combine("Backups", "Startup History", "only.json"), now.AddDays(-400));
        var backups = Path.Combine(_root, "Backups");

        Assert.Equal(0, BackupRetention.Prune(backups, now, BackupRetention.Forever));
        Assert.Equal(2, BackupRetention.Prune(backups, now, 90));
        Assert.False(File.Exists(oldA));
        Assert.False(File.Exists(oldB));
        Assert.True(File.Exists(fresh));
        Assert.True(File.Exists(onlyOld)); // the newest (only) backup in its folder stays
    }

    [Fact]
    public void List_sorts_round_trip_and_ignore_bad_entries()
    {
        var map = ListSorts.Parse("Programs=Name:A;Services=Status:D;bad;Other=Size:X");
        Assert.Equal(2, map.Count);
        Assert.Equal(new ListSorts.Sort("Status", true), ListSorts.Read(map["services"]));
        Assert.Equal("Programs=Name:A;Services=Status:D", ListSorts.Format(map));
        Assert.Equal("Size:D", ListSorts.Write("Size", true));
        Assert.Null(ListSorts.Read("Name"));
    }

    [Fact]
    public void Update_speed_uses_every_sample_every_third_or_none()
    {
        Assert.Equal(1, UpdateSpeeds.OneIn(UpdateSpeed.Normal));
        Assert.Equal(3, UpdateSpeeds.OneIn(UpdateSpeed.Slow));
        Assert.Equal(0, UpdateSpeeds.OneIn(UpdateSpeed.Paused));
        Assert.Equal(UpdateSpeed.Normal, UpdateSpeeds.Parse("nonsense"));
        Assert.Equal(UpdateSpeed.Paused, UpdateSpeeds.Parse("paused"));
    }

    [Fact]
    public void Moving_the_data_folder_moves_every_file_and_never_overwrites()
    {
        var from = Path.Combine(_root, "Old", "Kodiak Cleaner");
        var to = Path.Combine(_root, "New", "Kodiak Cleaner");
        Touch(Path.Combine("Old", "Kodiak Cleaner", "Backups", "Registry", "a.reg"));
        Touch(Path.Combine("Old", "Kodiak Cleaner", "Logs", "log.log"));
        Touch(Path.Combine("New", "Kodiak Cleaner", "Logs", "log.log")); // already there: kept, old one stays

        Assert.NotNull(DataFolders.MoveRefusal(from, from));
        Assert.NotNull(DataFolders.MoveRefusal(from, Path.Combine(from, "Inside")));
        Assert.NotNull(DataFolders.MoveRefusal(from, Path.Combine(_root, "Old")));
        Assert.Null(DataFolders.MoveRefusal(from, to));

        var (moved, stayed) = DataFolders.MoveAll(from, to);
        Assert.Equal(1, moved);
        Assert.Equal(1, stayed);
        Assert.True(File.Exists(Path.Combine(to, "Backups", "Registry", "a.reg")));
        Assert.False(Directory.Exists(Path.Combine(from, "Backups")));
        Assert.True(File.Exists(Path.Combine(from, "Logs", "log.log")));
    }
}
