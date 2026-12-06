using KodiakCleaner.Core.Updates;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class UpdateCommandTests
{
    [Fact]
    public void Reopens_after_success_and_after_restart_needed()
    {
        var line = UpdateCommand.InstallThenReopen(@"C:\Temp\x.msi", @"C:\Program Files\Kodiak Cleaner\KodiakCleaner.exe", "--updated");
        Assert.Equal("/d /s /c \"start \"\" /wait msiexec.exe /i \"C:\\Temp\\x.msi\" /passive /norestart & (if not errorlevel 1 " +
            "(start \"\" \"C:\\Program Files\\Kodiak Cleaner\\KodiakCleaner.exe\" --updated) else if errorlevel 3010 if not errorlevel 3011 " +
            "start \"\" \"C:\\Program Files\\Kodiak Cleaner\\KodiakCleaner.exe\" --updated)\"", line);
        Assert.DoesNotContain("%errorlevel%", line);
    }

    [Fact]
    public void Scheduled_installs_only_install() =>
        Assert.Equal("/d /s /c \"start \"\" /wait msiexec.exe /i \"C:\\Temp\\x.msi\" /passive /norestart\"",
            UpdateCommand.InstallThenReopen(@"C:\Temp\x.msi", null, "--updated"));

    [Fact]
    public void Later_run_waits_three_minutes_after_the_install()
    {
        var line = UpdateCommand.InstallThenReopen(@"C:\Temp\x.msi", null, "--updated", "\"C:\\K.exe\" /kcmenu /afterupdate");
        Assert.EndsWith("/norestart & ping -n 181 127.0.0.1 >nul & start \"\" \"C:\\K.exe\" /kcmenu /afterupdate\"", line);
    }
}
