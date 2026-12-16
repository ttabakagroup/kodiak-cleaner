using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Every {StaticResource Key} a XAML file uses must be defined in that file, in a dictionary it merges (DiscTabStyles.xaml for
/// AdvancedToggle, step tiles and setting rows) or in App.xaml's dictionaries. A missing one only shows when the page opens, and
/// then Kodiak Cleaner closes (Windows Update Repair did, audit 2026-12-16).
/// </summary>
public class XamlResourceTests
{
    private static readonly Regex Key = new("x:Key=\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex Source = new("Source=\"([^\"]+\\.xaml)\"", RegexOptions.Compiled);
    private static readonly Regex Used = new(@"StaticResource (\w+)\}", RegexOptions.Compiled);

    private static HashSet<string> KeysIn(string file) =>
        Key.Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value).ToHashSet();

    [Fact]
    public void EveryStaticResourceIsDefinedWhereThePageCanReachIt()
    {
        var appDir = Repo.File("src", "KodiakCleaner.App");
        var app = Path.Combine(appDir, "App.xaml");
        var shared = KeysIn(app);
        foreach (Match m in Source.Matches(File.ReadAllText(app)))
        {
            var path = Path.Combine(appDir, m.Groups[1].Value.Split(";component/").Last().TrimStart('/'));
            if (File.Exists(path)) shared.UnionWith(KeysIn(path));
        }
        Assert.Contains("AccentButton", shared);

        var missing = new List<string>();
        foreach (var file in Directory.EnumerateFiles(appDir, "*.xaml", SearchOption.AllDirectories)
                     .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                                 && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)))
        {
            var text = File.ReadAllText(file);
            var local = KeysIn(file);
            foreach (Match m in Source.Matches(text))
            {
                var path = Path.Combine(Path.GetDirectoryName(file)!, m.Groups[1].Value);
                if (File.Exists(path)) local.UnionWith(KeysIn(path));
            }
            foreach (Match m in Used.Matches(text))
                if (!local.Contains(m.Groups[1].Value) && !shared.Contains(m.Groups[1].Value))
                    missing.Add($"{Path.GetFileName(file)}: {m.Groups[1].Value}");
        }
        Assert.True(missing.Count == 0, "Resources a page can't find: " + string.Join(", ", missing.Distinct()));
    }
}
