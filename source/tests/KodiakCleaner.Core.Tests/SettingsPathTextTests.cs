using System.Net;
using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Text that sends people to "Settings > Page > Setting" names a page and a setting that are really there (mislabel audit,
/// Ted 2026-12-20: the Scheduled Cleaning and Tools That Are Due pop-ups still pointed at General after those settings moved).
/// </summary>
public class SettingsPathTextTests
{
    private const string Word = @"[A-Z][\w'’\-]*";
    private const string Small = @"(?:a|an|of|to|the|and|for|in|on|is|as|by)";

    /// <summary>Windows' own Settings pages, which some text sends people to.</summary>
    private static readonly string[] WindowsPages = ["Apps", "System", "Personalization", "Network", "Accessibility", "Privacy"];

    [Fact]
    public void Settings_paths_in_the_app_name_real_pages_and_settings()
    {
        var vm = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "SettingsViewModel.cs");
        var sections = Regex.Matches(vm, @"Add\(""(\w+)"", ""([^""]+)""").ToDictionary(m => m.Groups[2].Value, m => m.Groups[1].Value);
        Assert.Contains("General", sections.Keys);

        var xaml = Repo.Read("src", "KodiakCleaner.App", "Views", "SettingsView.xaml");
        var parts = Regex.Split(xaml, @"x:Key=""(\w+)Page""");
        var pages = new Dictionary<string, List<string>>();
        for (var i = 1; i + 1 < parts.Length; i += 2)
            pages[parts[i]] = Regex.Matches(parts[i + 1], @"(?:Text|Content)=""([^""{]+)""").Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).ToList();

        var path = new Regex($@"Settings ?(?:>|›) ?({Word}(?: (?:{Word}|&|and|of))*)(?: ?(?:>|›) ?({Word}(?: (?:{Word}|{Small}))*))?");
        var wrong = new List<string>();
        var app = Repo.File("src", "KodiakCleaner.App");
        var core = Repo.File("src", "KodiakCleaner.Core");
        var files = Directory.EnumerateFiles(app, "*.xaml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(core, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));
        foreach (var file in files)
        {
            var n = 0;
            foreach (var raw in File.ReadLines(file))
            {
                n++;
                var line = raw.TrimStart();
                if (line.StartsWith("//") || line.StartsWith("<!--") || line.StartsWith("*")) continue;
                line = WebUtility.HtmlDecode(line);
                foreach (Match m in path.Matches(line))
                {
                    var page = Trim(Regex.Replace(m.Groups[1].Value, "['’].*$", "")); // "Updates' Scheduled Update Check" is the Updates page
                    var title = sections.Keys.OrderByDescending(t => t.Length).FirstOrDefault(t => page == t || page.StartsWith(t + " "));
                    if (title is null)
                    {
                        if (!WindowsPages.Any(w => page.StartsWith(w))) wrong.Add($"{Path.GetFileName(file)}:{n}: no Settings page called {page}");
                        continue;
                    }
                    if (!m.Groups[2].Success || page != title || !pages.TryGetValue(sections[title], out var shown)) continue;
                    var setting = Regex.Replace(Trim(m.Groups[2].Value), $"( {Small})+$", "");
                    if (!shown.Any(t => t == setting || setting.StartsWith(t + " ") || t.StartsWith(setting)))
                        wrong.Add($"{Path.GetFileName(file)}:{n}: Settings > {title} has no {setting}");
                }
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    private static string Trim(string text) => Regex.Replace(text, @"('s|'|’s|’)$", "").Trim();
}
