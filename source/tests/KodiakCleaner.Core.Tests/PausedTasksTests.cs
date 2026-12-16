using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>Pause and Resume Later and the close question (Ted, 2026-12-16).</summary>
public class PausedTasksTests
{
    private static PausedTask Task(string page, DateTime saved, string title = "Computing Hashes") =>
        new() { Page = page, Title = title, PicksUp = true, SavedUtc = saved, Items = ["C:\\a.iso"], Data = new() { ["list"] = "abc" }, Progress = "1 of 2 files done" };

    [Fact]
    public void Saves_and_loads_and_an_empty_list_removes_the_file()
    {
        var root = Path.Combine(Path.GetTempPath(), "kc-paused-" + Guid.NewGuid().ToString("N"));
        try
        {
            var now = new DateTime(2026, 12, 16, 3, 0, 0, DateTimeKind.Utc);
            Assert.True(PausedTasks.Save(root, [Task("hash", now)]));
            var back = Assert.Single(PausedTasks.Load(root));
            Assert.Equal("hash", back.Page);
            Assert.Equal("abc", back.Get("list"));
            Assert.Equal(["C:\\a.iso"], back.Items);
            Assert.True(back.PicksUp);
            Assert.True(PausedTasks.Save(root, Array.Empty<PausedTask>()));
            Assert.False(File.Exists(PausedTasks.PathIn(root)));
            Assert.Empty(PausedTasks.Load(root));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void A_damaged_file_loads_as_nothing()
    {
        var root = Path.Combine(Path.GetTempPath(), "kc-paused-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(PausedTasks.PathIn(root), "{ not json");
            Assert.Empty(PausedTasks.Load(root));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void A_page_paused_again_replaces_its_older_task()
    {
        var old = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var all = PausedTasks.Merge([Task("hash", old), Task("disk", old, "Scanning for Files")], [Task("HASH", old.AddDays(1))]);
        Assert.Equal(2, all.Count);
        Assert.Equal(old.AddDays(1), all.Single(t => t.Page.Equals("hash", StringComparison.OrdinalIgnoreCase)).SavedUtc);
    }

    [Fact]
    public void Old_tasks_are_forgotten_unless_kept_until_resumed()
    {
        var now = new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc);
        var tasks = new[] { Task("hash", now.AddDays(-2)), Task("disk", now.AddDays(-10)) };
        Assert.Single(PausedTasks.Fresh(tasks, now, 7));
        Assert.Empty(PausedTasks.Fresh(tasks, now, 1));
        Assert.Equal(2, PausedTasks.Fresh(tasks, now, 0).Count);
        Assert.Equal(["1 Day", "7 Days", "30 Days", "Until Resumed"], PausedTasks.KeepDayChoices.Select(PausedTasks.KeepLabel));
    }

    [Fact]
    public void Line_says_how_it_resumes()
    {
        Assert.Equal("Computing Hashes (1 of 2 files done), picks up where it left off", Task("hash", DateTime.UtcNow).Line);
        Assert.Equal("Scanning for Files, starts again with the same choices",
            new PausedTask { Page = "disk", Title = "Scanning for Files" }.Line);
    }

    [Fact]
    public void Question_offers_pause_only_when_a_task_can_be_paused_and_keep_running_is_the_default()
    {
        var q = ClosePrompt.For([new("Computing Hashes", true)], [], "Kodiak Cleaner");
        Assert.Equal([ClosePrompt.Pause, ClosePrompt.Cancel, ClosePrompt.Keep], q.Buttons);
        Assert.Equal(2, q.DefaultButton);
        Assert.Equal(2, q.CancelButton);
        Assert.Equal(0, q.PauseButton);
        Assert.Equal(1, q.CancelTaskButton);
        Assert.Equal("A Task Is Still Running", q.Heading);

        var cleaning = ClosePrompt.For([new("Cleaning Files", false)], [], "Kodiak Cleaner");
        Assert.Equal([ClosePrompt.Cancel, ClosePrompt.Keep], cleaning.Buttons);
        Assert.Equal(-1, cleaning.PauseButton);
        Assert.DoesNotContain("can't be paused", cleaning.Message); // nothing to compare with

        var mixed = ClosePrompt.For([new("Computing Hashes", true), new("Cleaning Files", false)], [], "Kodiak Cleaner");
        Assert.Equal([ClosePrompt.Pause, ClosePrompt.CancelMany, ClosePrompt.Keep], mixed.Buttons);
        Assert.Contains("Cleaning Files (can't be paused, it's changing things)", mixed.Message);
        Assert.Contains("Computing Hashes (can be paused)", mixed.Message);
        Assert.Equal("Tasks Are Still Running", mixed.Heading);
    }

    [Fact]
    public void Unsaved_work_alone_asks_close_anyway_or_keep_open()
    {
        var q = ClosePrompt.For([], ["Changes to photos.zip aren't saved"], "Kodiak Cleaner");
        Assert.Equal(["Close Anyway", "Keep Open"], q.Buttons);
        Assert.Equal(1, q.DefaultButton);
        Assert.Equal(0, q.CancelTaskButton);
        Assert.Equal("Some Work Isn't Finished", q.Heading);
    }

    [Fact]
    public void Restart_names_the_restart()
    {
        var q = ClosePrompt.For([new("Scanning for Files", true)], [], "Kodiak Cleaner", "Restart");
        Assert.Equal([ClosePrompt.Pause, "Cancel Task and Restart", ClosePrompt.Keep], q.Buttons);
        Assert.Contains("before Kodiak Cleaner restarts", q.Message);
    }
}
