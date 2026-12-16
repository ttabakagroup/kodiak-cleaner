using System.Text.RegularExpressions;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Group the Tools and Find a Tool (0.9.42, clarity review).</summary>
public class ToolGroupsTests
{
    private static List<string> SidebarKeys() =>
        Regex.Matches(Repo.Read("src", "KodiakCleaner.App", "ViewModels", "MainViewModel.cs"), @"Pinnable\.Add\(new NavPage\(.*key: ""([a-z]+)""\)")
            .Select(m => m.Groups[1].Value).ToList();

    [Fact]
    public void EverySidebarToolHasAHeadingAndWords()
    {
        var keys = SidebarKeys();
        Assert.True(keys.Count >= 20, $"found only {keys.Count} sidebar keys");
        foreach (var key in keys)
        {
            Assert.True(ToolGroups.ByKey.ContainsKey(key), $"{key} has no heading in ToolGroups.ByKey");
            Assert.True(ToolGroups.Keywords.ContainsKey(key), $"{key} has no words in ToolGroups.Keywords");
        }
        Assert.Empty(ToolGroups.ByKey.Keys.Except(keys)); // no stale keys
        Assert.Empty(ToolGroups.Keywords.Keys.Except(keys));
    }

    [Fact]
    public void HeadingsAreAToZAndAllUsed()
    {
        Assert.Equal(ToolGroups.Order.OrderBy(g => g, StringComparer.OrdinalIgnoreCase), ToolGroups.Order);
        Assert.Equal(ToolGroups.Order.OrderBy(g => g), ToolGroups.ByKey.Values.Distinct().OrderBy(g => g));
        Assert.Equal(ToolGroups.Order.Length, ToolGroups.Rank("nonsense"));
    }

    /// <summary>Audit 2026-12-15: Cleaner and File Shredder (and Check My PC and Integrity Check) shared an icon.</summary>
    [Fact]
    public void EverySidebarToolHasItsOwnIcon()
    {
        var glyphs = Regex.Matches(Repo.Read("src", "KodiakCleaner.App", "ViewModels", "MainViewModel.cs"), @"Pinnable\.Add\(new NavPage\(""([^""]+)"", ""([^""]+)""")
            .Select(m => (Title: m.Groups[1].Value, Glyph: m.Groups[2].Value)).ToList();
        Assert.True(glyphs.Count >= 20);
        foreach (var same in glyphs.GroupBy(g => g.Glyph).Where(g => g.Count() > 1))
            Assert.Fail($"{string.Join(" and ", same.Select(g => g.Title))} share an icon");
    }

    /// <summary>Linux and Mac show the same headings (audit 2026-12-15).</summary>
    [Fact]
    public void LinuxAndMacUseTheSameHeadings()
    {
        var linux = Path.Combine(Repo.Root, "..", "..", "kodiak-linux", "kodiak_cleaner", "core", "tool_groups.py");
        var mac = Path.Combine(Repo.Root, "..", "macos", "Sources", "KodiakCore", "ToolGroups.swift");
        foreach (var file in new[] { linux, mac }.Where(File.Exists))
        {
            var text = File.ReadAllText(file);
            foreach (var heading in ToolGroups.Order.Where(h => h is not (ToolGroups.Discs or ToolGroups.Backup or ToolGroups.Cleaning)))
                Assert.True(text.Contains('"' + heading + '"'), $"{Path.GetFileName(file)} lacks the heading {heading}");
        }
    }

    [Theory]
    [InlineData("duplicates", "Duplicate Finder", "dup", true)]
    [InlineData("duplicates", "Duplicate Finder", "PHOTOS", true)]
    [InlineData("boottimer", "Boot Timer", "slow start", true)]
    [InlineData("wiper", "Drive Wiper", "sell", true)]
    [InlineData("disk", "Disk Analyzer", "files and", true)]
    [InlineData("disk", "Disk Analyzer", "zzz", false)]
    [InlineData("hash", "Hash Checker", "", true)]
    [InlineData("hash", "Hash Checker", "check wipe", false)]
    public void FindATool(string key, string title, string query, bool matches) =>
        Assert.Equal(matches, ToolGroups.Matches(key, title, query));

    [Fact]
    public void SidebarHasFindAToolAndHeadings()
    {
        var xaml = Repo.Read("src", "KodiakCleaner.App", "MainWindow.xaml");
        Assert.Contains("x:Name=\"FindTool\"", xaml);
        Assert.Contains("GroupHeader", xaml);
        Assert.Contains("Key.K", Repo.Read("src", "KodiakCleaner.App", "MainWindow.xaml.cs"));
    }
}

/// <summary>Ted 2026-12-06: a small X in every search box. Every search box in the app is the shared SearchBox, which has it.</summary>
public class SearchClearTests
{
    [Fact]
    public void SearchBoxHasAClearX()
    {
        var xaml = Repo.Read("src", "KodiakCleaner.App", "Views", "SearchBox.xaml");
        Assert.Contains("Clear_Click", xaml);
        Assert.Contains("Clear the Search", xaml);
    }

    [Fact]
    public void NoHandMadeSearchBoxes()
    {
        var app = Repo.File("src", "KodiakCleaner.App");
        foreach (var file in Directory.GetFiles(app, "*.xaml", SearchOption.AllDirectories))
        {
            if (file.EndsWith("SearchBox.xaml")) continue;
            foreach (var line in File.ReadAllLines(file))
                if (line.Contains("<TextBox") && line.Contains("Tag=\"Search", StringComparison.OrdinalIgnoreCase))
                    Assert.Fail($"{Path.GetFileName(file)} has its own search TextBox; use views:SearchBox so it gets the clear X: {line.Trim()}");
        }
    }
}
