namespace KodiakCleaner.Core.Updates;

/// <summary>The hidden cmd.exe line that installs a downloaded update and opens Kodiak Cleaner again afterwards.</summary>
public static class UpdateCommand
{
    /// <summary>How long after an install the later run waits (other programs removed the Recycle Bin entry 30-64 s after one).</summary>
    public const int LaterSeconds = 180;

    /// <summary>
    /// cmd.exe arguments: install <paramref name="msi"/> with Windows Installer's small progress window and, when
    /// <paramref name="reopenExe"/> is given, start it again after a successful install. Success is exit code 0, or 3010
    /// (installed, restart needed), which used to leave Kodiak Cleaner closed (audit, 2026-12-05). "errorlevel N" means N or
    /// more, so 3010 is "errorlevel 3010 and not errorlevel 3011"; %errorlevel% can't be used, as cmd /c expands it up front.
    /// </summary>
    /// <param name="laterRun">When given ("exe" and its arguments), run once more <see cref="LaterSeconds"/> after the install,
    /// whatever its result: the quiet Recycle Bin menu check (Ted, 2026-12-06). ping waits, as timeout needs a console.</param>
    /// <param name="quiet">No Windows Installer window at all (/qn): Install Right Away When Running as Administrator, where
    /// nobody may be watching (Ted, 2026-12-14). Otherwise the small progress window (/passive).</param>
    public static string InstallThenReopen(string msi, string? reopenExe, string reopenArg, string? laterRun = null, bool quiet = false)
    {
        var start = reopenExe is null ? "" : $"start \"\" \"{reopenExe}\" {reopenArg}";
        var reopen = reopenExe is null ? "" : $" & (if not errorlevel 1 ({start}) else if errorlevel 3010 if not errorlevel 3011 {start})";
        var later = laterRun is null ? "" : $" & ping -n {LaterSeconds + 1} 127.0.0.1 >nul & start \"\" {laterRun}";
        return $"/d /s /c \"start \"\" /wait msiexec.exe /i \"{msi}\" {(quiet ? "/qn" : "/passive")} /norestart{reopen}{later}\"";
    }

    /// <summary>
    /// A standard user's silent install (Ted, 2026-12-14: "fully silent, only show the GUI when needed or asked"). msiexec /qn can't
    /// show Windows' permission prompt itself, so a hidden Windows PowerShell started as the user asks for it (Start-Process
    /// -Verb RunAs: the prompt is the one thing that must show), runs the installer elevated with no window and waits. Then, still as
    /// the user, it opens Kodiak Cleaner again: the new version after exit code 0 or 3010, the old one with <paramref name="declinedArgs"/>
    /// when the prompt was declined or the install failed, so Kodiak Cleaner always comes back. Paths are single-quoted (doubled ').
    /// </summary>
    public static string ElevatedInstallScript(string msi, string? reopenExe, string reopenArgs, string declinedArgs,
        string? laterExe = null, string? laterArgs = null)
    {
        static string Q(string s) => "'" + s.Replace("'", "''") + "'";
        var msiexec = "(Join-Path $env:SystemRoot 'System32\\msiexec.exe')";
        var lines = new List<string>
        {
            "$code = -1",
            $"try {{ $p = Start-Process -FilePath {msiexec} -ArgumentList {Q($"/i \"{msi}\" /qn /norestart")} -Verb RunAs -Wait -PassThru; $code = $p.ExitCode }} catch {{ }}",
        };
        if (reopenExe is not null)
        {
            lines.Add($"if ($code -eq 0 -or $code -eq 3010) {{ Start-Process -FilePath {Q(reopenExe)} -ArgumentList {Q(reopenArgs)} }}");
            lines.Add($"else {{ Start-Process -FilePath {Q(reopenExe)} -ArgumentList {Q(declinedArgs)} }}");
        }
        if (laterExe is not null)
            lines.Add($"if ($code -eq 0 -or $code -eq 3010) {{ Start-Sleep -Seconds {LaterSeconds}; Start-Process -FilePath {Q(laterExe)} -ArgumentList {Q(laterArgs ?? "")} }}");
        return string.Join("\n", lines);
    }

    /// <summary>powershell.exe arguments that run <paramref name="script"/> with no profile, sent encoded so no quoting can break it. The
    /// caller starts it with CreateNoWindow, so no window shows (no -WindowStyle Hidden since 0.9.84: virus scanners count it against an app).</summary>
    public static string PowerShellArgs(string script) =>
        "-NoProfile -NonInteractive -EncodedCommand " +
        Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
}
