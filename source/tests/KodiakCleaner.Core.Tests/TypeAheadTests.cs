using System.Text.RegularExpressions;
using System.Xml.Linq;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Type to find (Ted, 2026-11-28), as in File Explorer: with a table or list focused, typing jumps to the first entry whose name starts
/// with it. <see cref="TypeAheadSearch"/> decides where to go; Views/TypeAhead.cs (switched on by the shared styles) moves there.
/// </summary>
public class TypeAheadTests
{
    private static readonly string[] Programs =
        { "7-Zip", "Audacity", "Discord", "Google Chrome", "Google Drive", "Notepad++", "Paint.NET", "Programs Helper", "Steam", "Spotify", "VLC" };

    private static readonly DateTime T0 = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

    private static int Type(TypeAheadSearch search, string keys, int current, DateTime start, int gapMs = 100)
    {
        var now = start;
        foreach (var c in keys)
        {
            current = Next(search, c, current, now) is var found and >= 0 ? found : current;
            now = now.AddMilliseconds(gapMs);
        }
        return current;
    }

    private static int Next(TypeAheadSearch search, char c, int current, DateTime now) =>
        search.Next(c, Programs.Length, i => Programs[i], current, now);

    [Fact]
    public void A_letter_jumps_to_the_first_name_starting_with_it()
    {
        Assert.Equal(3, Type(new TypeAheadSearch(), "g", -1, T0));
        Assert.Equal(1, Type(new TypeAheadSearch(), "A", -1, T0));        // letter case doesn't matter
        Assert.Equal(0, Type(new TypeAheadSearch(), "7", 5, T0));         // wraps round to the top
    }

    [Fact]
    public void Letters_typed_quickly_make_a_word()
    {
        Assert.Equal(7, Type(new TypeAheadSearch(), "pro", -1, T0));
        Assert.Equal(4, Type(new TypeAheadSearch(), "google d", -1, T0)); // a Space inside a name counts
        Assert.Equal(9, Type(new TypeAheadSearch(), "sp", -1, T0));
    }

    [Fact]
    public void A_longer_word_keeps_the_current_entry_when_it_still_matches()
    {
        var search = new TypeAheadSearch();
        var at = Type(search, "p", -1, T0);
        Assert.Equal(6, at);                                              // Paint.NET
        Assert.Equal(6, Next(search, 'a', at, T0.AddMilliseconds(200))); // "pa" stays on Paint.NET
    }

    [Fact]
    public void The_same_letter_again_steps_through_the_matches()
    {
        var search = new TypeAheadSearch();
        var at = Type(search, "s", -1, T0);
        Assert.Equal(8, at);                                              // Steam
        at = Next(search, 's', at, T0.AddMilliseconds(300));
        Assert.Equal(9, at);                                              // Spotify
        at = Next(search, 's', at, T0.AddMilliseconds(600));
        Assert.Equal(8, at);                                              // back round to Steam
    }

    [Fact]
    public void After_a_pause_the_next_letter_starts_a_new_word()
    {
        var search = new TypeAheadSearch();
        var at = Type(search, "go", -1, T0);
        Assert.Equal(3, at);
        Assert.True(search.IsTyping(T0.AddMilliseconds(500)));
        Assert.False(search.IsTyping(T0.AddSeconds(3)));
        at = Next(search, 'v', at, T0.AddSeconds(3));                     // "v", not "gov"
        Assert.Equal(10, at);
        Assert.Equal("v", search.Typed);
        // A new word with the same first letter moves on from the current entry, as File Explorer does.
        at = Next(search, 'g', 3, T0.AddSeconds(6));
        Assert.Equal(4, at);
    }

    [Fact]
    public void No_match_leaves_the_highlight_where_it_is()
    {
        var search = new TypeAheadSearch();
        Assert.Equal(-1, Next(search, 'x', 2, T0));
        Assert.Equal(-1, search.Next('a', 0, _ => null, -1, T0));         // an empty list
        Assert.Equal(-1, new TypeAheadSearch().Next('a', 2, _ => null, -1, T0)); // rows without names
    }

    [Fact]
    public void Space_only_counts_in_the_middle_of_a_word_and_control_keys_never()
    {
        var search = new TypeAheadSearch();
        Assert.False(search.Takes(' ', T0));                              // on its own Space still ticks the highlighted rows
        Assert.False(search.Takes('\u0003', T0));                         // Ctrl+C never reaches the search
        Assert.True(search.Takes('g', T0));
        Next(search, 'g', -1, T0);
        Assert.True(search.Takes(' ', T0.AddMilliseconds(300)));
        Assert.False(search.Takes(' ', T0.AddSeconds(2)));
    }

    [Theory]
    [InlineData("  Spaced Name", "spa", true)]
    [InlineData("Écran", "éc", true)]
    [InlineData("Notepad++", "pad", false)]                               // starts with, never contains
    [InlineData(null, "a", false)]
    public void Names_match_from_the_start_ignoring_case(string? name, string typed, bool expected) =>
        Assert.Equal(expected, TypeAheadSearch.Matches(name, typed));

    // ---------------------------------------------------------------- wiring

    private static readonly XNamespace Ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    private static IEnumerable<(string File, XElement Element)> Elements(string localName) =>
        Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .SelectMany(f => XDocument.Load(f).Descendants(Ns + localName).Select(e => (Path.GetFileName(f), e)));

    [Fact]
    public void Shared_styles_switch_type_to_find_on_for_every_table_and_list()
    {
        var xaml = XDocument.Load(Repo.File("src", "KodiakCleaner.App", "Themes", "Controls.xaml"));
        string? Setter(string type) => xaml.Root!.Elements(Ns + "Style")
            .Where(s => (string?)s.Attribute("TargetType") == type && s.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml")) is null)
            .SelectMany(s => s.Elements(Ns + "Setter"))
            .FirstOrDefault(s => (string?)s.Attribute("Property") == "views:TypeAhead.IsEnabled")?.Attribute("Value")?.Value;
        Assert.Equal("True", Setter("DataGrid"));
        Assert.Equal("True", Setter("ItemsControl"));

        var problems = Elements("DataGrid").Concat(Elements("ItemsControl"))
            .Where(x => x.Element.Attributes().Any(a => a.Name.LocalName == "TypeAhead.IsEnabled" && a.Value != "True"))
            .Select(x => $"{x.File}: a table or list turns type-to-find off.").ToList();
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Every_table_has_a_name_to_type()
    {
        // The search reads the first column with a text header (its SortMemberPath, which a bound column takes from its Binding), or
        // views:TypeAhead.Path, else the row's Name. A first column with none of these would leave the table matching nothing.
        var problems = new List<string>();
        foreach (var (file, grid) in Elements("DataGrid"))
        {
            if (grid.Attributes().Any(a => a.Name.LocalName == "TypeAhead.Path")) continue;
            var first = grid.Element(Ns + "DataGrid.Columns")?.Elements()
                .FirstOrDefault(c => c.Attribute("Header") is { Value.Length: > 0 } h && !h.Value.StartsWith("{"));
            if (first is null) continue;   // no named column: the row's Name is used
            var path = (string?)first.Attribute("SortMemberPath")
                       ?? Regex.Match((string?)first.Attribute("Binding") ?? "", @"^\{Binding\s+(?:Path=)?([\w.]+)").Groups[1].Value;
            if (path.Length > 0) continue;
            if (first.Descendants().Any(e => ((string?)e.Attribute("Text"))?.StartsWith("{Binding Name") == true)) continue;
            problems.Add($"{file}: the table's first column \"{first.Attribute("Header")!.Value}\" has no SortMemberPath, so typing can't " +
                         "find its rows. Add SortMemberPath, or views:TypeAhead.Path on the table.");
        }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void The_main_sidebar_is_searched_as_one_list()
    {
        var lists = XDocument.Load(Repo.File("src", "KodiakCleaner.App", "MainWindow.xaml")).Descendants(Ns + "ItemsControl")
            .Where(l => (string?)l.Attribute("ItemTemplate") == "{StaticResource NavItem}").ToList();
        Assert.Equal(4, lists.Count);   // Favorites, Tools, More Tools, and Settings/About
        Assert.All(lists, l => Assert.Equal("Sidebar", l.Attributes().Single(a => a.Name.LocalName == "TypeAhead.Group").Value));
    }

    [Fact]
    public void A_space_in_a_word_never_ticks_the_highlighted_rows()
    {
        var code = File.ReadAllText(Repo.File("src", "KodiakCleaner.App", "Views", "ListSelect.cs"));
        Assert.Contains("TypeAhead.IsTyping(grid)", code);
    }
}
