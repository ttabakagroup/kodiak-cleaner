using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Open To and Show Running Tasks First (Ted, 2026-12-09).</summary>
public class OpenToPageTests
{
    private static readonly string[] Keys = { "cleaner", "registry", "taskmanager" };

    [Theory]
    [InlineData(null, "cleaner")]
    [InlineData("", "cleaner")]
    [InlineData("Registry", "registry")]
    [InlineData(" last ", "last")]
    [InlineData("gone", "cleaner")]
    public void Normalize_falls_back_to_the_cleaner(string? saved, string expected) =>
        Assert.Equal(expected, OpenToPage.Normalize(saved, Keys));

    [Fact]
    public void A_chosen_page_opens_and_running_tasks_show_only_while_something_runs()
    {
        Assert.Equal(new OpenToChoice("registry", false), OpenToPage.Decide("registry", "taskmanager", 0, true));
        Assert.Equal(new OpenToChoice("registry", true), OpenToPage.Decide("registry", "taskmanager", 2, true));
        Assert.Equal(new OpenToChoice("registry", false), OpenToPage.Decide("registry", "taskmanager", 2, false));
    }

    [Fact]
    public void Last_page_used_keeps_the_page_or_stays_put_when_none_is_known()
    {
        Assert.Equal(new OpenToChoice("taskmanager", false), OpenToPage.Decide(OpenToPage.LastPage, "TaskManager", 0, true));
        Assert.Equal(new OpenToChoice(null, true), OpenToPage.Decide(OpenToPage.LastPage, "", 1, true));
    }

    [Fact]
    public void Heading_and_intro_follow_the_counts()
    {
        Assert.Equal("1 Task Is Running", OpenToPage.Heading(1, 0));
        Assert.Equal("3 Tasks Are Running", OpenToPage.Heading(3, 1));
        Assert.Equal("Some Work Isn't Finished", OpenToPage.Heading(0, 2));
        Assert.Equal("Everything Has Finished", OpenToPage.Heading(0, 0));
        Assert.Contains("the Cleaner", OpenToPage.Intro(2, 0, "the Cleaner"));
        Assert.Contains("Nothing is running now", OpenToPage.Intro(0, 0, "the Cleaner"));
    }
}
