using System.Xml.Linq;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// The filled main button sits last on the right of its row (polish audit, Ted 2026-12-22: "main filled button last on right"),
/// so every page reads the same way: the other choices first, the one that does the job last. A row is the Buttons placed directly
/// in one horizontal StackPanel, WrapPanel or DockPanel; in a DockPanel the right-docked ones run right to left in file order.
/// The 2026-12-22 speed and design audit found Check My PC, Disk Analyzer, Integrity Check, Defrag and TRIM and Services still had
/// it in the middle.
/// </summary>
public class MainButtonPlaceTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    /// <summary>Rows where something else sits right of the main button on purpose (file and the main button's command): Contact and
    /// Feedback's four buttons keep Ted's order, Send Feedback first (0.8.24).</summary>
    private static readonly HashSet<string> Allowed = ["FeedbackPage.xaml:{Binding SendFeedbackCommand}"];

    [Fact]
    public void FilledMainButtonIsLastOnTheRight()
    {
        var appDir = Repo.File("src", "KodiakCleaner.App");
        var wrong = new List<string>();
        foreach (var file in Directory.EnumerateFiles(appDir, "*.xaml", SearchOption.AllDirectories)
                     .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                                 && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)))
        {
            var doc = XDocument.Load(file, LoadOptions.SetLineInfo);
            foreach (var row in doc.Descendants().Where(IsRow))
            {
                var order = VisualOrder(row);
                // Two buttons with the same command are one button in two looks (USB Writer's safe or danger Start): only one shows.
                var buttons = order.Where(e => e.Name == Wpf + "Button" && IsShown(e))
                    .GroupBy(e => (string?)e.Attribute("Command") ?? (string?)e.Attribute("Click") ?? Guid.NewGuid().ToString())
                    .Select(g => g.Last()).ToList();
                if (buttons.Count < 2) continue;
                var main = buttons.Where(b => (string?)b.Attribute("Style") == "{StaticResource AccentButton}").ToList();
                if (main.Count != 1 || main[0] == buttons[^1]) continue;
                if (Allowed.Contains($"{Path.GetFileName(file)}:{(string?)main[0].Attribute("Command")}")) continue;
                wrong.Add($"{Path.GetFileName(file)}:{((System.Xml.IXmlLineInfo)main[0]).LineNumber}");
            }
        }
        Assert.True(wrong.Count == 0, "Filled main button not last on the right: " + string.Join(", ", wrong));
    }

    private static bool IsShown(XElement e) => (string?)e.Attribute("Visibility") != "Collapsed";

    private static bool IsRow(XElement e) =>
        (e.Name == Wpf + "StackPanel" && (string?)e.Attribute("Orientation") == "Horizontal")
        || e.Name.LocalName.EndsWith("WrapPanel", StringComparison.Ordinal) // WrapPanel and views:GapWrapPanel
        || e.Name == Wpf + "DockPanel";

    /// <summary>The row's children left to right.</summary>
    private static List<XElement> VisualOrder(XElement row)
    {
        var kids = row.Elements().Where(k => !k.Name.LocalName.Contains('.')).ToList();
        if (row.Name != Wpf + "DockPanel") return kids;
        string Dock(XElement k) => (string?)k.Attribute("DockPanel.Dock") ?? "Left";
        // Top and Bottom children make it a column, not a row.
        if (kids.Any(k => Dock(k) is "Top" or "Bottom")) return [];
        bool fill = (string?)row.Attribute("LastChildFill") != "False";
        var filler = fill && kids.Count > 0 ? kids[^1] : null;
        var left = kids.Where(k => k != filler && Dock(k) == "Left");
        var right = kids.Where(k => k != filler && Dock(k) == "Right").Reverse();
        return [.. left, .. filler is null ? [] : new[] { filler }, .. right];
    }
}
