using KodiakCleaner.Core.Programs;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// One job, one owner; every action is also a reaction (Ted, 2026-12-26). A second place that offers a job hands off to the owner or
/// steps aside when the owner already does it, and nothing is taken away.
/// </summary>
public class OneJobOneOwnerTests
{
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
    private static string App(params string[] parts) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", .. parts]));

    [Fact]
    public void Tools_that_are_due_step_aside_for_a_tool_on_its_own_schedule()
    {
        var s = new DueToolSettings { TrackingSinceUtc = Now.AddDays(-100) };
        Assert.Contains(DueTools.Find(s, Now), d => d.Tool.Key == "drivehealth");
        var own = new HashSet<string> { "drivehealth" };
        Assert.DoesNotContain(DueTools.Find(s, Now, ownSchedule: own), d => d.Tool.Key == "drivehealth");
        Assert.Equal(DueTools.All.Length - 1, DueTools.Find(s, Now, includeNew: true, ownSchedule: own).Count);
    }

    [Fact]
    public void Drive_wipers_check_lands_in_drive_health()
    {
        var wiper = App("ViewModels", "ToolsViewModels.cs");
        Assert.Contains("DriveHealthScanner.RecordWiperCheck", wiper);
        Assert.DoesNotContain("$\"Drive Check Disk", wiper);
        Assert.Contains("ReportsFolder => DriveHealthScanner.ReportsFolder", wiper);
        Assert.True(typeof(DriveCheckResult).GetProperty(nameof(DriveCheckResult.Scan)) is not null);
    }

    [Fact]
    public void A_program_startup_guard_keeps_off_never_pops_up_as_new()
    {
        var watch = App("NewStartupWatch.cs");
        Assert.Contains("StartupGuard.BlockFor", watch);
        Assert.Contains("NotifyNewStartup", App("KeepListWindow.xaml.cs")); // the same switch in Choose What Starts
    }

    [Fact]
    public void Resource_watch_hands_ending_a_program_to_running_programs()
    {
        Assert.Contains("ShowInRunningPrograms", App("ViewModels", "ResourceWatchViewModel.cs"));
        Assert.Contains("TaskManager.ShowProgram", App("ViewModels", "MainViewModel.cs"));
    }

    [Fact]
    public void Programs_lists_store_apps_you_added_and_built_in_apps_removes_them()
    {
        Assert.True(BuiltInApps.IsAddedByYou(new StoreApp("5319275A.WhatsAppDesktop", "5319275A.WhatsAppDesktop_2.0_x64__cv1g1gvanyjgm", "5319275A.WhatsAppDesktop_cv1g1gvanyjgm", "2.0", "24803D75-212C-471A-BC57-9EF86AB91435")));
        Assert.False(BuiltInApps.IsAddedByYou(new StoreApp("Microsoft.BingWeather", "Microsoft.BingWeather_4.0_x64__8wekyb3d8bbwe", "Microsoft.BingWeather_8wekyb3d8bbwe", "4.0", "Microsoft Corporation")));
        Assert.False(BuiltInApps.IsAddedByYou(new StoreApp("Clipchamp.Clipchamp", "Clipchamp.Clipchamp_3.0_neutral__yxz26nhyzhsrt", "Clipchamp.Clipchamp_yxz26nhyzhsrt", "3.0", "Microsoft Corporation")));
        Assert.Contains("BuiltInApps.RemoveAsync(apps)", App("ViewModels", "MainViewModel.cs"));
    }

    [Fact]
    public void The_two_log_readers_share_one_look_back_and_one_report_folder()
    {
        Assert.Contains("LogLookBack.Days", App("ViewModels", "TroubleshooterViewModel.cs"));
        var crash = App("ViewModels", "CrashWakeViewModel.cs");
        Assert.Contains("LogLookBack.Days", crash);
        Assert.Contains("ReportsTool = \"Troubleshooter\"", crash);
        Assert.Contains("FindCauseCommand", App("Views", "CrashWakeView.xaml"));
    }

    [Fact]
    public void Everything_on_a_timer_lists_every_timed_job_a_to_z()
    {
        var rows = App("ViewModels", "TimedJobs.cs");
        string[] jobs = ["Clean When Windows Starts", "Drive Health Scans", "Hidden Activity Check", "Kodiak Cleaner Update Check", "New PC Kit",
                         "Scheduled Cleanings", "Startup Guard", "Tools That Are Due", "Update History Check"];
        foreach (var j in jobs) Assert.Contains($"new(\"{j}\"", rows);
        Assert.Equal(jobs.OrderBy(j => j, StringComparer.Ordinal), jobs);
        Assert.Contains("TimedJobRows", App("Views", "SettingsView.xaml"));
    }

    [Fact]
    public void Kodiak_safe_start_is_never_called_safe_mode()
    {
        var settings = App("Views", "SettingsView.xaml");
        Assert.Contains("Text=\"Safe Start\"", settings);
        Assert.DoesNotContain("Text=\"Start in Safe Mode\"", settings);
        Assert.DoesNotContain("Restart in Safe Mode", App("ErrorReports.cs"));
        Assert.StartsWith("Safe Start, because", SafeMode.BannerText(SafeReason.AlwaysOn, 0, 0));
    }

    [Fact]
    public void Windows_image_offers_the_same_compression_choice_as_usb_writer()
    {
        var image = App("ViewModels", "WindowsImageViewModel.cs");
        Assert.Contains("Fast Compression (Recommended)", image);
        Assert.Contains("pattern, fast)", image);
    }
}
