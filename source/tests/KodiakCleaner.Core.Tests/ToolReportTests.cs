using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Tool reports (Ted, 2026-12-15: "saving a report for network repair and any other missing tool").</summary>
public class ToolReportTests
{
    [Fact]
    public void Saves_a_dated_report_in_the_tools_folder_and_prunes_old_ones()
    {
        var root = Path.Combine(Path.GetTempPath(), "kc-reports-" + Guid.NewGuid().ToString("N"));
        try
        {
            var when = new DateTime(2026, 12, 15, 21, 5, 9);
            var folder = ToolReport.Folder(root, "Network Repair");
            Directory.CreateDirectory(folder);
            var old = Path.Combine(folder, "2026-01-01 10-00-00 Network Test.txt");
            File.WriteAllText(old, "old");
            var keep = Path.Combine(folder, "notes.txt");
            File.WriteAllText(keep, "no date");

            var path = ToolReport.Save(root, "Network Repair", "Repair the Network", when, ["Result: fixed", "  Router Answers: Passed."], 90);

            Assert.Equal(Path.Combine(folder, "2026-12-15 21-05-09 Repair the Network.txt"), path);
            var text = File.ReadAllText(path);
            Assert.StartsWith("Network Repair: Repair the Network", text);
            Assert.Contains("  Router Answers: Passed.", text);
            Assert.False(File.Exists(old));
            Assert.True(File.Exists(keep));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void Prune_all_keeps_the_chosen_days_in_every_tool_folder()
    {
        var root = Path.Combine(Path.GetTempPath(), "kc-reports-" + Guid.NewGuid().ToString("N"));
        try
        {
            var rename = Directory.CreateDirectory(Path.Combine(root, "Mass Rename")).FullName;
            File.WriteAllText(Path.Combine(rename, "2026-12-01 09-00-00 Rename Files.txt"), "old");
            File.WriteAllText(Path.Combine(rename, "2026-12-10 09-00-00 Rename Files.txt"), "new");
            File.WriteAllText(Path.Combine(rename, "notes.txt"), "no date");
            Assert.Equal(1, ToolReport.PruneAll(root, new DateTime(2026, 12, 16), 14));
            Assert.Equal(["2026-12-10 09-00-00 Rename Files.txt", "notes.txt"], Directory.GetFiles(rename).Select(Path.GetFileName).Order());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void File_names_are_safe()
    {
        var when = new DateTime(2026, 12, 15, 9, 0, 0);
        Assert.Equal("2026-12-15 09-00-00 Clean AMD NVIDIA Drivers.txt", ToolReport.FileName("Clean AMD/NVIDIA: Drivers?", when));
        Assert.Equal("2026-12-15 09-00-00 Report.txt", ToolReport.FileName("::", when));
    }

    [Fact]
    public void Network_report_lines_hold_the_verdict_and_every_check()
    {
        var wifi = new NetworkAdapterInfo("Wi-Fi", "Wi-Fi", "Connected", "192.168.1.20", "192.168.1.1", "192.168.1.1", true);
        var checks = NetworkTest.Run([wifi], _ => 4, _ => ["1.2.3.4"], "");
        var lines = NetworkTest.ReportLines("Network Test", checks);
        Assert.Equal("The network works: every check passed.", lines[1]);
        Assert.Equal(2 + checks.Count + 1, lines.Count);
        Assert.Contains(NetworkTest.AdapterLines([wifi]), l => l.Contains("router 192.168.1.1"));
    }

    /// <summary>Each tool that runs a check, repair or change saves its report and has an Open Reports button. File Shredder's
    /// report never names the files it shredded (Ted, 2026-12-16).</summary>
    [Theory]
    [InlineData("NetworkRepairViewModel.cs", "NetworkRepairView.xaml")]
    [InlineData("CrashWakeViewModel.cs", "CrashWakeView.xaml")]
    [InlineData("TroubleshooterViewModel.cs", "TroubleshooterView.xaml")]
    [InlineData("CheckupViewModel.cs", "CheckupView.xaml")]
    [InlineData("OptimizeViewModel.cs", "OptimizeView.xaml")]
    [InlineData("DriverBackupViewModel.cs", "DriverBackupView.xaml")]
    [InlineData("DriverCleanerViewModel.cs", "DriverCleanerView.xaml")]
    [InlineData("RecoveryViewModel.cs", "RecoveryView.xaml")]
    [InlineData("ProgramUpdatesViewModel.cs", "ProgramUpdatesView.xaml")]
    [InlineData("MovePcViewModel.cs", "MovePcView.xaml")]
    [InlineData("FileShredderViewModel.cs", "FileShredderView.xaml")]
    [InlineData("PrivacySwitchesViewModel.cs", "PrivacySwitchesView.xaml")]
    [InlineData("MassRenameViewModel.cs", "MassRenameView.xaml")]
    public void Tools_save_a_report_and_offer_open_reports(string viewModel, string view)
    {
        var vm = Repo.Read("src", "KodiakCleaner.App", "ViewModels", viewModel);
        Assert.Contains("ToolReports.Save(", vm);
        Assert.Contains("ToolReports.Open(", vm);
        Assert.Contains("OpenReportsCommand", Repo.Read("src", "KodiakCleaner.App", "Views", view));
    }

    /// <summary>
    /// Ted, 2026-12-16: "Save Report and Open Reports in the same area". On every page that saves or exports a report, Open Reports
    /// (Cleaning Reports on the Cleaner) is in the same row, within a few lines of the XAML, and the folder button is always called Open Reports (never Open Reports
    /// Folder or Open Folder for reports).
    /// </summary>
    [Fact]
    public void Open_reports_sits_beside_save_report()
    {
        var views = Path.Combine(Repo.Root, "src", "KodiakCleaner.App", "Views");
        foreach (var file in Directory.GetFiles(views, "*.xaml"))
        {
            var lines = File.ReadAllLines(file);
            var name = Path.GetFileName(file);
            Assert.DoesNotContain(lines, l => l.Contains("Open Reports Folder"));
            for (var i = 0; i < lines.Length; i++)
            {
                if (!lines[i].Contains("Text=\"Save Report\"") && !lines[i].Contains("Text=\"Export Report\"")) continue;
                var near = lines.Skip(Math.Max(0, i - 25)).Take(50);
                // The Cleaner's is Cleaning Reports: that page lists every cleaning and has Open Reports itself.
                Assert.True(near.Any(l => l.Contains("Text=\"Open Reports\"") || l.Contains("Text=\"Cleaning Reports\"")),
                    $"{name} line {i + 1}: Open Reports isn't beside it");
            }
        }
    }

    /// <summary>Ted, 2026-12-16: File Shredder, Privacy Switches and Mass Rename save reports too. The shredder never names what it shredded.</summary>
    [Fact]
    public void Shredder_report_names_only_what_failed()
    {
        var results = new[]
        {
            new ShredResult(@"C:\Users\a\secret.txt", true, null, 10),
            new ShredResult(@"C:\Users\a\locked.txt", false, "In use", 5),
        };
        var lines = FileShredder.ReportLines(FileShredder.LevelName(ShredLevel.OnePass), results, stopped: true);
        var text = string.Join("\n", lines);
        Assert.StartsWith("Result: Stopped. Shredded 1 file", lines[0]);
        Assert.Equal("Passes: 1 Pass of Random Data (Recommended)", lines[1]);
        Assert.DoesNotContain("secret", text);
        Assert.Contains(@"  C:\Users\a\locked.txt: In use", lines);
    }

    [Fact]
    public void Rename_report_lists_old_and_new_names()
    {
        var outcome = new RenameOutcome([new RenameMove(Path.Combine("p", "a.jpg"), Path.Combine("p", "Trip 001.jpg"))], [(Path.Combine("p", "b.jpg"), "Name taken")]);
        var lines = outcome.ReportLines("Trip {num:3}");
        Assert.Equal(["Pattern: Trip {num:3}", "Changed: 1", "Couldn't Be Changed: 1"], lines.Take(3));
        Assert.Contains("  a.jpg  ->  Trip 001.jpg", lines);
        Assert.Contains($"  {Path.Combine("p", "b.jpg")}: Name taken", lines);
        Assert.DoesNotContain(outcome.ReportLines(null), l => l.StartsWith("Pattern"));
    }

    [Fact]
    public void Privacy_report_lists_changes_then_every_switch_a_to_z()
    {
        var lines = PrivacySwitches.ReportLines([("Tailored Experiences", true)], [], [("Tailored Experiences", true), ("Advertising ID", false)]);
        Assert.Equal(["Changed:", "  Tailored Experiences: On (private)"], lines.Take(2));
        var every = lines.SkipWhile(l => !l.StartsWith("Every Switch Now")).ToList();
        Assert.Equal("Every Switch Now (1 of 2 on):", every[0]);
        Assert.Equal(["  Advertising ID: Off (Windows' default)", "  Tailored Experiences: On (private)"], every.Skip(1).Take(2));
    }

    [Fact]
    public void Move_kit_report_never_holds_the_key_or_passwords()
    {
        var vm = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "MovePcViewModel.cs");
        var start = vm.IndexOf("ToolReports.Save(\"Move to a New PC\", \"Make a Move Kit\"", StringComparison.Ordinal);
        var end = vm.IndexOf(");", start, StringComparison.Ordinal);
        var call = vm[start..end];
        Assert.DoesNotContain("ProductKey", call);
        Assert.DoesNotContain("key)", call);
    }
}
