using System.Text.Json;
using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Updates;

namespace KodiakCleaner.Core.Tests;

/// <summary>Before updating, every version between the installed one and the new one is listed (Ted, 2026-12-03).</summary>
public sealed class UpdateChangesTests
{
    private const string Log = """
        # Changelog

        ## [Unreleased]

        ## [0.9.28 Beta] - 2026-12-03

        ### Command Line
        - Twenty-eight.

        ## [0.9.27 Beta] - 2026-12-03

        ### Cleaner
        - Twenty-seven.

        ## [0.9.25 Beta] - 2026-12-01

        ### Lists and Tables
        - Twenty-five.

        ## [0.9.24 Beta] - 2026-12-01

        ### Tools
        - Twenty-four.
        """;

    private static string Json(string changelog) => JsonSerializer.Serialize(new { channel = "beta", changelog });

    [Fact]
    public void Skipping_versions_lists_every_one_in_between_newest_first()
    {
        var all = UpdateChanges.Parse(Json(Log));
        var between = UpdateChanges.Between(all, new Version(0, 9, 24), new Version(0, 9, 28));
        Assert.Equal(new[] { "0.9.28", "0.9.27", "0.9.25" }, between.Select(r => r.Version.ToString(3)));
        Assert.Equal("3 versions (0.9.25 Beta to 0.9.28 Beta)", UpdateChanges.Summary(between));
    }

    [Fact]
    public void The_next_version_alone_is_one_version()
    {
        var between = UpdateChanges.Between(UpdateChanges.Parse(Json(Log)), new Version(0, 9, 27), new Version(0, 9, 28));
        Assert.Equal("1 version (0.9.28 Beta)", UpdateChanges.Summary(between));
        Assert.Equal("Twenty-eight.", between[0].Sections[0].Items[0]);
    }

    [Fact]
    public void A_review_build_counts_as_its_release()
    {
        // 0.9.27.1 (a review build) is 0.9.27: the update to 0.9.28 brings only 0.9.28.
        var between = UpdateChanges.Between(UpdateChanges.Parse(Json(Log)), new Version(0, 9, 27, 1), new Version(0, 9, 28));
        Assert.Single(between);
    }

    [Fact]
    public void Versions_newer_than_the_offered_one_are_left_out()
    {
        // The website may already list a newer version than its update file offers (mid-publish).
        var between = UpdateChanges.Between(UpdateChanges.Parse(Json(Log)), new Version(0, 9, 24), new Version(0, 9, 27));
        Assert.Equal(new[] { "0.9.27", "0.9.25" }, between.Select(r => r.Version.ToString(3)));
    }

    [Fact]
    public void Copy_all_gives_plain_text_of_every_version()
    {
        var between = UpdateChanges.Between(UpdateChanges.Parse(Json(Log)), new Version(0, 9, 25), new Version(0, 9, 28));
        var text = Changelog.ToText(between).Replace("\r\n", "\n");
        Assert.Equal("Version 0.9.28 Beta (2026-12-03)\n\nCommand Line\n- Twenty-eight.\n\nVersion 0.9.27 Beta (2026-12-03)\n\nCleaner\n- Twenty-seven.\n", text);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"changelog\": 5}")]
    [InlineData("{\"changelog\": \"no versions here\"}")]
    public void A_file_without_a_changelog_gives_nothing(string json) => Assert.Empty(UpdateChanges.Parse(json));

    [Fact]
    public void The_file_comes_from_the_website_beside_the_update_files() =>
        Assert.Equal("https://www.kodiakcleaner.app/updates/changelog.json", UpdateChanges.Url);

    [Fact]
    public void The_real_changelog_reads()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "CHANGELOG.md"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var all = UpdateChanges.Parse(Json(File.ReadAllText(Path.Combine(root!, "CHANGELOG.md"))));
        Assert.True(all.Count > 5);
        Assert.Equal(Changelog.Parse(File.ReadAllText(Path.Combine(root!, "CHANGELOG.md"))).Count, all.Count);
    }
}
