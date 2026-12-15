using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Audit 2026-12-05 item 6 (built 2026-12-15): any program running as the same person can reach the open copy's hand-off pipe, so an
/// administrator copy never runs a cleaning, scan or update check for a start without administrator rights; that start runs it itself.
/// </summary>
public class HandOffPolicyTests
{
    private static string App(params string[] path) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", .. path]));

    [Theory]
    [InlineData("/autoclean", true)]
    [InlineData("/AUTOCLEAN", true)]
    [InlineData("/schedule:abc", true)]
    [InlineData("/updatehistory", true)]
    [InlineData("/kcupdate", true)]
    [InlineData("/drivehealthscan:quick", true)]
    [InlineData("--page=cleaner", false)]
    [InlineData("--activate", false)]
    [InlineData("/autocleanX", false)]
    [InlineData(@"C:\Files\image.iso", false)]
    public void Work_arguments_are_known(string arg, bool work) => Assert.Equal(work, HandOffPolicy.IsWork(arg));

    [Fact]
    public void An_administrator_copy_declines_work_from_a_start_without_the_rights()
    {
        string[] work = ["/schedule:abc"];
        Assert.False(HandOffPolicy.Accept(work, openCopyIsAdmin: true, senderIsAdmin: false));
        Assert.True(HandOffPolicy.Accept(work, openCopyIsAdmin: true, senderIsAdmin: true));
        Assert.True(HandOffPolicy.Accept(work, openCopyIsAdmin: false, senderIsAdmin: false));
        Assert.True(HandOffPolicy.Accept(["--page=startup", "--activate"], openCopyIsAdmin: true, senderIsAdmin: false));
    }

    [Fact]
    public void A_declined_hand_off_still_sends_the_page_and_keeps_the_work()
    {
        var (send, here) = HandOffPolicy.Split(["--page=cleaner", "/autoclean"]);
        Assert.Equal(["--page=cleaner"], send);
        Assert.Equal(["/autoclean"], here);
    }

    [Fact]
    public void The_work_arguments_match_the_apps_own()
    {
        foreach (var (file, constant) in new[] { ("Integration.cs", "AutoCleanArg = \"/autoclean\""), ("ScheduledCleaning.cs", "Arg = \"/schedule:\""),
                     ("UpdateHistoryService.cs", "Arg = \"/updatehistory\""), ("ScheduledUpdateCheck.cs", "Arg = \"/kcupdate\"") })
            Assert.Contains(constant, App(file));
    }

    [Fact]
    public void The_open_copy_asks_who_sent_it_and_every_task_start_runs_declined_work_itself()
    {
        var pipe = App("SingleInstance.cs");
        Assert.Contains("HandOffPolicy.Accept(", pipe);
        Assert.Contains("SenderIsElevated", pipe);
        foreach (var file in new[] { "DriveHealthScanner.cs", "ScheduledUpdateCheck.cs", "UpdateHistoryService.cs" })
            Assert.Contains("HandOff.Declined", App(file));
        Assert.Contains("RunDeclinedHere", App("App.xaml.cs"));
    }
}
