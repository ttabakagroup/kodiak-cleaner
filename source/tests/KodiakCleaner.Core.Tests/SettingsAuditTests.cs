using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Settings audit (Ted, 2026-12-14: "see if anything belongs in a subgroup for another setting ... make sure the styling matches"):
/// every card opens with a help line in the IntroText style, and settings that belong to another sit under it.
/// </summary>
public class SettingsAuditTests
{
    private static string View => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", "Views", "SettingsView.xaml"]));

    /// <summary>The settings pages (the Command Line help page and the rest after it are reference pages, not settings).</summary>
    private static string SettingsPages
    {
        get
        {
            var v = View;
            int from = v.IndexOf("x:Key=\"generalPage\"", StringComparison.Ordinal);
            int to = v.IndexOf("x:Key=\"commandlinePage\"", StringComparison.Ordinal);
            Assert.True(from > 0 && to > from);
            return v[from..to];
        }
    }

    [Fact]
    public void Every_card_opens_with_an_intro_line()
    {
        var titles = Regex.Matches(SettingsPages, "<TextBlock Text=\"([^\"{]+)\" Style=\"\\{StaticResource SectionTitle\\}\" />\\s*(<[^>]*>)");
        Assert.NotEmpty(titles);
        var missing = titles.Where(m => !m.Groups[2].Value.Contains("IntroText") && !m.Groups[2].Value.StartsWith("<TextBlock Style=\"{StaticResource IntroText}\""))
            .Select(m => m.Groups[1].Value).ToList();
        Assert.True(missing.Count == 0, "Cards without an IntroText line: " + string.Join(", ", missing));
    }

    [Fact]
    public void Card_help_never_uses_a_hand_made_caption()
    {
        Assert.DoesNotMatch("SectionTitle\\}\" />\\s*<TextBlock Text=\"[^\"{]+\"\\s*Style=\"\\{StaticResource Caption\\}\"", SettingsPages);
    }

    [Theory]
    [InlineData("Show Running Tasks First")]
    [InlineData("Restore Favorites")]
    [InlineData("Skip the User Account Control Prompt")]
    public void Settings_that_belong_to_another_sit_under_it(string title) =>
        Assert.Contains($"Text=\"{title}\" Style=\"{{StaticResource SubSettingTitle}}\"", View);

    /// <summary>
    /// Ted, 2026-12-16 ("grouping all similar buttons and sections"): settings that do one job sit in one card. Every administrator
    /// setting is in Administrator Rights, every backup setting on the Backups page (no separate Registry page), the command-line
    /// settings on the Command Line page and every sidebar setting in the Tools page's Sidebar card.
    /// </summary>
    [Theory]
    [InlineData("advancedPage", "Administrator Rights", "Always Start as Administrator", "Start as Administrator Without Asking")]
    [InlineData("applicationPage", "Registry Backups", "Ask Whether to Back Up Registry Fixes", "Back Up the Registry Now")]
    [InlineData("commandlinePage", "Command Line Settings", "Run Kodiak Cleaner From the Command Line", "Show Progress on the Command Line")]
    [InlineData("toolsPage", "Sidebar", "Adjustable Sidebar Width", "Favorites Order", "Group the Tools", "Tools Shown in the Sidebar")]
    public void Related_settings_sit_together(string page, string card, params string[] settings)
    {
        var v = View;
        int from = v.IndexOf($"x:Key=\"{page}\"", StringComparison.Ordinal);
        int to = v.IndexOf("\n        <DataTemplate x:Key=", from, StringComparison.Ordinal); // the next page (pages hold item templates)
        var body = to > 0 ? v[from..to] : v[from..];
        var title = $"Text=\"{card}\" Style=\"{{StaticResource SectionTitle}}\"";
        var cardAt = body.IndexOf(title, StringComparison.Ordinal);
        Assert.True(cardAt > 0, $"{card} isn't on {page}");
        var next = body.IndexOf("Style=\"{StaticResource SectionTitle}\"", cardAt + title.Length, StringComparison.Ordinal);
        var cardBody = next > 0 ? body[cardAt..next] : body[cardAt..];
        foreach (var s in settings)
        {
            Assert.Contains($"Text=\"{s}\"", cardBody);
            Assert.Single(Regex.Matches(v, $"Text=\"{Regex.Escape(s)}\" Style=\"\\{{StaticResource (Sub)?SettingTitle\\}}\""));
        }
        Assert.DoesNotContain("x:Key=\"backupsPage\"", v);
    }

    [Fact]
    public void Skip_uac_only_acts_with_always_start_as_administrator()
    {
        var app = File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", "App.xaml.cs"]));
        Assert.Contains("Settings.Current.SkipUac && Settings.Current.AlwaysAdmin", app);
        var settings = File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", "Settings.cs"]));
        Assert.Contains("if (SkipUac && !AlwaysAdmin) AlwaysAdmin = true;", settings);
    }

    /// <summary>
    /// Settings pages scroll in Settings' own page area (Ted, 2026-12-14: Undo Center didn't scroll). A page view with its own ScrollViewer
    /// gets endless height there, never scrolls, and still takes the mouse wheel, so the page doesn't move under the pointer.
    /// </summary>
    [Fact]
    public void Settings_page_views_have_no_scroll_area_of_their_own()
    {
        var views = Regex.Matches(View, "<DataTemplate x:Key=\"\\w+Page\"><views:(\\w+) DataContext=").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.Contains("UndoCenterView", views);
        var nested = views.Where(v => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", "Views", v + ".xaml"])).Contains("<ScrollViewer")).ToList();
        Assert.True(nested.Count == 0, "Settings page views with their own ScrollViewer: " + string.Join(", ", nested));
        Assert.DoesNotContain("<ScrollViewer", SettingsPages);
    }
}
