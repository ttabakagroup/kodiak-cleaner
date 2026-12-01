using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Ted (2026-12-01): clicking a row ticks it, Shift-click ticks a range, Ctrl-click only highlights, and every list's right-click menu
/// has Select All, Select None, Invert Selection, Tick/Untick Highlighted and Copy (Views/RowActions.cs, switched on by ListSelect).
/// These tests keep the safety exclusions and the fast bulk ticking in place for new tools.
/// </summary>
public class RowActionsTests
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    /// <summary>Tables where ticking every row at once is one slip from wiping, removing or deleting everything.</summary>
    private static readonly string[] NoSelectAllTables = { "WiperView.xaml", "DriverCleanerView.xaml", "DuplicatesView.xaml" };

    private static string App(params string[] parts) => Repo.Read(new[] { "src", "KodiakCleaner.App" }.Concat(parts).ToArray());

    [Fact]
    public void ListSelect_switches_row_actions_on_for_every_table_and_list()
    {
        var listSelect = App("Views", "ListSelect.cs");
        Assert.Contains("RowActions.Attach(table)", listSelect);
        Assert.Contains("RowActions.Attach(list, CardOf(list))", listSelect);
        Assert.Contains("RowActions.RowClicked(grid, row)", listSelect);
        Assert.Contains("RowActions.SpaceOnHighlighted(grid)", listSelect);
    }

    [Theory]
    [MemberData(nameof(Dangerous))]
    public void Risky_tables_never_tick_every_row_at_once(string file)
    {
        var grids = XDocument.Load(Repo.File("src", "KodiakCleaner.App", "Views", file)).Descendants(Ns + "DataGrid").ToList();
        Assert.NotEmpty(grids);
        Assert.All(grids, g => Assert.Contains(g.Attributes(), a => a.Name.LocalName == "RowActions.SelectAll" && a.Value == "False"));
    }

    public static IEnumerable<object[]> Dangerous() => NoSelectAllTables.Select(f => new object[] { f });

    [Fact]
    public void Pages_with_a_running_tick_total_take_bulk_ticks_from_the_menu()
    {
        // A page keeping a running total (CheckTally or Duplicate Finder's own) must tick many rows in one change: Invert Selection
        // on tens of thousands of rows would otherwise update the totals once per row (the 2026-10-24 tick rule).
        var problems = new List<string>();
        foreach (var f in Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App", "ViewModels"), "*.cs").Where(f => Path.GetFileName(f) != "CheckTally.cs"))
        {
            var text = File.ReadAllText(f);
            foreach (Match m in Regex.Matches(text, @"public sealed class (\w+)[^{]*\{"))
            {
                var end = Regex.Match(text[(m.Index + m.Length)..], @"\npublic (sealed |static |abstract )?(class|record|interface|enum)") is { Success: true } next
                    ? m.Index + m.Length + next.Index : text.Length;
                var body = text[m.Index..end];
                var keepsTotal = body.Contains("CheckTally<") || body.Contains("internal void Ticked(");
                if (keepsTotal && !m.Value.Contains("ITickRows"))
                    problems.Add($"{Path.GetFileName(f)}: {m.Groups[1].Value} keeps a running tick total but doesn't implement ITickRows.");
            }
        }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Cleaner_never_ticks_caution_items_in_bulk()
    {
        var cleaner = App("ViewModels", "CleanerViewModel.cs");
        var set = cleaner[cleaner.IndexOf("public bool SetTicks(", StringComparison.Ordinal)..];
        set = set[..set.IndexOf("\n    }", StringComparison.Ordinal)];
        Assert.Contains("HasWarning", set);
        Assert.Contains("_bulk = true", set);
    }

    [Fact]
    public void Menus_say_Open_File_Location()
    {
        // One name for the same action everywhere (Ted, 2026-12-01), the name File Explorer uses.
        var problems = Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .SelectMany(f => XDocument.Load(f).Descendants(Ns + "MenuItem")
                .Where(m => (string?)m.Attribute("Header") == "Show in Folder").Select(_ => Path.GetFileName(f)))
            .ToList();
        Assert.True(problems.Count == 0, "Use \"Open File Location\" instead of \"Show in Folder\": " + string.Join(", ", problems));
    }

    [Fact]
    public void Menu_entries_are_title_case_and_copy_goes_through_the_clipboard_helper()
    {
        var code = App("Views", "RowActions.cs");
        foreach (var header in new[] { "Select All", "Select None", "Invert Selection", "Tick Highlighted", "Untick Highlighted", "Copy Path", "Open File Location" })
            Assert.Contains($"\"{header}", code);
        Assert.Contains("ClipboardHelper.TryCopy", code);
        Assert.DoesNotContain("Clipboard.SetText", code);
    }
}
