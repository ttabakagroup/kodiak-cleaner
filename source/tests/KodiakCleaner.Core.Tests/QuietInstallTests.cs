using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Install Right Away When Running as Administrator (Ted, 2026-12-14): off by default, administrator only, never mid-work.</summary>
public class QuietInstallTests
{
    [Theory]
    [InlineData(true, true, true, true, InstallKind.Installed, true)]
    [InlineData(true, true, true, true, InstallKind.Portable, true)]
    [InlineData(true, true, true, false, InstallKind.Installed, false)] // a standard user: Windows would ask, so it waits for close
    [InlineData(true, true, false, true, InstallKind.Installed, false)] // the switch is off
    [InlineData(true, false, true, true, InstallKind.Installed, false)] // Download and Install Updates Automatically is off
    [InlineData(false, true, true, true, InstallKind.Installed, false)] // Check for Updates Automatically is off
    [InlineData(true, true, true, true, InstallKind.Store, false)]      // the Store updates its own copy
    public void Only_with_every_switch_on_and_as_administrator(bool check, bool install, bool rightAway, bool admin, InstallKind kind, bool expected) =>
        Assert.Equal(expected, QuietInstall.Allowed(check, install, rightAway, admin, kind));

    [Fact]
    public void Never_while_something_runs() =>
        Assert.False(QuietInstall.InstallNow(true, toolsRunning: true, OpenMode.Tray, TimeSpan.FromHours(1)));

    [Fact]
    public void Right_away_when_the_window_is_away()
    {
        Assert.True(QuietInstall.InstallNow(true, false, OpenMode.Tray, TimeSpan.Zero));
        Assert.True(QuietInstall.InstallNow(true, false, OpenMode.Minimized, TimeSpan.Zero));
    }

    [Fact]
    public void An_open_window_waits_until_the_pc_has_been_left_alone()
    {
        Assert.False(QuietInstall.InstallNow(true, false, OpenMode.Window, TimeSpan.FromMinutes(QuietInstall.IdleMinutes - 1)));
        Assert.True(QuietInstall.InstallNow(true, false, OpenMode.Window, TimeSpan.FromMinutes(QuietInstall.IdleMinutes)));
    }

    [Fact]
    public void Not_allowed_never_installs() =>
        Assert.False(QuietInstall.InstallNow(false, false, OpenMode.Tray, TimeSpan.FromHours(1)));

    [Fact]
    public void Reopens_the_way_it_was()
    {
        Assert.Equal("--tray", QuietInstall.ReopenSwitch(OpenMode.Tray));
        Assert.Equal("--minimized", QuietInstall.ReopenSwitch(OpenMode.Minimized));
        Assert.Equal("--window", QuietInstall.ReopenSwitch(OpenMode.Window));
        foreach (var mode in Enum.GetValues<OpenMode>()) Assert.Equal(mode, OpenSwitches.Parse(QuietInstall.ReopenSwitch(mode)));
    }

    [Fact]
    public void Reopen_switches_pass_the_no_prompt_task()
    {
        foreach (var mode in Enum.GetValues<OpenMode>())
            Assert.True(ElevatedStartArgs.IsSafe(QuietInstall.ReopenSwitch(mode)));
    }

    [Fact]
    public void Quiet_install_shows_no_installer_window()
    {
        var line = UpdateCommand.InstallThenReopen(@"C:\Temp\x.msi", @"C:\K.exe", "--updated --tray", quiet: true);
        Assert.Contains("/qn /norestart", line);
        Assert.DoesNotContain("/passive", line);
        Assert.Contains("start \"\" \"C:\\K.exe\" --updated --tray", line);
    }

    [Fact]
    public void Off_by_default()
    {
        var app = Repo.Read("src", "KodiakCleaner.App", "Settings.cs");
        Assert.Contains("public bool InstallWhenAdmin { get; set; }\n", app.Replace("\r\n", "\n"));
        Assert.Contains("ini.GetBool(\"Updates\", \"InstallWhenAdmin\", InstallWhenAdmin)", app);
    }
}
