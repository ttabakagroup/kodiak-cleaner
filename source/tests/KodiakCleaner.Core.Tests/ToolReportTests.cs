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

    /// <summary>Each tool that runs a check, repair or change saves its report and has an Open Reports button. File Shredder
    /// deliberately doesn't (a report naming shredded files would undo the shredding).</summary>
    [Theory]
    [InlineData("NetworkRepairViewModel.cs", "NetworkRepairView.xaml")]
    [InlineData("CrashWakeViewModel.cs", "CrashWakeView.xaml")]
    [InlineData("CheckupViewModel.cs", "CheckupView.xaml")]
    [InlineData("OptimizeViewModel.cs", "OptimizeView.xaml")]
    [InlineData("DriverBackupViewModel.cs", "DriverBackupView.xaml")]
    [InlineData("DriverCleanerViewModel.cs", "DriverCleanerView.xaml")]
    [InlineData("RecoveryViewModel.cs", "RecoveryView.xaml")]
    [InlineData("ProgramUpdatesViewModel.cs", "ProgramUpdatesView.xaml")]
    [InlineData("MovePcViewModel.cs", "MovePcView.xaml")]
    public void Tools_save_a_report_and_offer_open_reports(string viewModel, string view)
    {
        var vm = Repo.Read("src", "KodiakCleaner.App", "ViewModels", viewModel);
        Assert.Contains("ToolReports.Save(", vm);
        Assert.Contains("ToolReports.Open(", vm);
        Assert.Contains("OpenReportsCommand", Repo.Read("src", "KodiakCleaner.App", "Views", view));
        Assert.DoesNotContain("ToolReports.Save", Repo.Read("src", "KodiakCleaner.App", "ViewModels", "FileShredderViewModel.cs"));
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
