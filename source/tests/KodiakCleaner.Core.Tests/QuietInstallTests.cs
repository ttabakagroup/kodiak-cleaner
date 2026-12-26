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
        Assert.Equal(expected, QuietInstall.Allowed(check, install, rightAway, admin, kind, isSupporter: true));

    [Theory]
    [InlineData(InstallKind.Installed)]
    [InlineData(InstallKind.Portable)]
    public void A_free_copy_never_installs_on_its_own(InstallKind kind) =>
        Assert.False(QuietInstall.Allowed(true, true, true, true, kind, isSupporter: false));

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

/// <summary>Every in-app update installs with no installer window (Ted, 2026-12-14: "fully silent, only show the GUI when needed or asked").</summary>
public class SilentUpdateTests
{
    private static string Decode(string args) =>
        System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(args[(args.LastIndexOf(' ') + 1)..]));

    [Fact]
    public void A_standard_user_gets_only_the_permission_prompt()
    {
        var script = UpdateCommand.ElevatedInstallScript(@"C:\Temp\x.msi", @"C:\Program Files\Kodiak Cleaner\KodiakCleaner.exe",
            "--updated --tray", "--tray", @"C:\Program Files\Kodiak Cleaner\KodiakCleaner.exe", "/kcmenu /afterupdate");
        Assert.Contains("-Verb RunAs -Wait -PassThru", script);
        Assert.Contains("'/i \"C:\\Temp\\x.msi\" /qn /norestart'", script);
        Assert.DoesNotContain("/passive", script);
        // Back after a good install (0 or 3010); the old copy comes back when the prompt is declined, so it always starts up again.
        Assert.Contains("if ($code -eq 0 -or $code -eq 3010) { Start-Process -FilePath 'C:\\Program Files\\Kodiak Cleaner\\KodiakCleaner.exe' -ArgumentList '--updated --tray' }", script);
        Assert.Contains("else { Start-Process -FilePath 'C:\\Program Files\\Kodiak Cleaner\\KodiakCleaner.exe' -ArgumentList '--tray' }", script);
        Assert.Contains($"Start-Sleep -Seconds {UpdateCommand.LaterSeconds}", script);
    }

    [Fact]
    public void Quotes_in_paths_cant_break_out()
    {
        var script = UpdateCommand.ElevatedInstallScript(@"C:\Te'mp\x.msi", @"C:\O'Neil\K.exe", "--updated --tray", "--tray");
        Assert.Contains(@"'C:\O''Neil\K.exe'", script);
        Assert.Contains(@"C:\Te''mp\x.msi", script);
    }

    [Fact]
    public void PowerShell_runs_encoded_without_a_window_switch()
    {
        // No window comes from CreateNoWindow in UpdateService; -WindowStyle Hidden is left out because virus scanners count it.
        var args = UpdateCommand.PowerShellArgs("Write-Output 1");
        Assert.StartsWith("-NoProfile -NonInteractive -EncodedCommand ", args);
        Assert.DoesNotContain("Hidden", args);
        Assert.Equal("Write-Output 1", Decode(args));
    }

    [Fact]
    public void The_app_never_uses_the_installer_window()
    {
        var update = Repo.Read("src", "KodiakCleaner.App", "UpdateService.cs");
        Assert.Contains("quiet: true", update);
        Assert.Contains("UpdateCommand.ElevatedInstallScript(", update);
        Assert.DoesNotContain("/passive", update);
        Assert.Contains("ReopenSwitch ?? \"--tray\"", update); // an install on close comes back in the tray
    }
}
