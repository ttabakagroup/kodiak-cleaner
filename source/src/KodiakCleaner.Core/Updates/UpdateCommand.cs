namespace KodiakCleaner.Core.Updates;

/// <summary>The hidden cmd.exe line that installs a downloaded update and opens Kodiak Cleaner again afterwards.</summary>
public static class UpdateCommand
{
    /// <summary>
    /// cmd.exe arguments: install <paramref name="msi"/> with Windows Installer's small progress window and, when
    /// <paramref name="reopenExe"/> is given, start it again after a successful install. Success is exit code 0, or 3010
    /// (installed, restart needed), which used to leave Kodiak Cleaner closed (audit, 2026-12-05). "errorlevel N" means N or
    /// more, so 3010 is "errorlevel 3010 and not errorlevel 3011"; %errorlevel% can't be used, as cmd /c expands it up front.
    /// </summary>
    public static string InstallThenReopen(string msi, string? reopenExe, string reopenArg)
    {
        var start = reopenExe is null ? "" : $"start \"\" \"{reopenExe}\" {reopenArg}";
        var reopen = reopenExe is null ? "" : $" & (if not errorlevel 1 ({start}) else if errorlevel 3010 if not errorlevel 3011 {start})";
        return $"/d /s /c \"start \"\" /wait msiexec.exe /i \"{msi}\" /passive /norestart{reopen}\"";
    }
}
