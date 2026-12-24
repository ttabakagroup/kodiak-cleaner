using System.Text.RegularExpressions;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// One word list for all three apps (audit 2026-12-24): the same action has the same label on Windows, Linux and Mac. Each
/// entry is a label people shouldn't see and the one used instead. Linux has the same list in tests/test_word_list.py.
/// </summary>
public class WordListTests
{
    public static readonly (string Avoid, string Use)[] Words =
    [
        ("Select None", "Untick All"),
        ("Uncheck All", "Untick All"),
        ("Show in Folder", "Open File Location"),
        ("Delete Entry", "Remove from List"),
        ("DoD 3 Passes", "3 Passes"),
        ("DoD 7 Passes", "7 Passes"),
        ("Click Here", "a label that says what happens"),
        ("Okay", "OK"),
    ];

    private static IEnumerable<(string File, string Text)> Labels()
    {
        foreach (var f in Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App", "Views"), "*.xaml"))
            foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(f), "(?:Content|Text|Header|ToolTip)=\"([^\"]+)\""))
                yield return (Path.GetFileName(f), m.Groups[1].Value);
        var mac = Path.Combine(Repo.Root, "..", "macos", "Sources", "KodiakCleaner");
        if (!Directory.Exists(mac)) yield break;
        foreach (var f in Directory.EnumerateFiles(mac, "*.swift"))
            foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(f), "(?:Button|Text|Label|Toggle)\\(\"([^\"]+)\""))
                yield return ("macos/" + Path.GetFileName(f), m.Groups[1].Value);
    }

    [Fact]
    public void Windows_and_Mac_labels_follow_the_word_list()
    {
        var wrong = Labels()
            .SelectMany(l => Words.Where(w => l.Text.Contains(w.Avoid, StringComparison.OrdinalIgnoreCase))
                .Select(w => $"{l.File}: \"{l.Text}\" (use \"{w.Use}\")"))
            .ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
