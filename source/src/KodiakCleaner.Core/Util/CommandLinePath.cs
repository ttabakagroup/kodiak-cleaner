namespace KodiakCleaner.Core.Util;

/// <summary>
/// Run Kodiak Cleaner From the Command Line (Ted, 0.9.23, Settings > Command Line > Command Line Settings): adds Kodiak Cleaner's
/// own folder to the signed-in person's PATH (HKCU\Environment, backed up first), so <c>kodiak</c> (kodiak.cmd beside the exe)
/// and <c>KodiakCleaner</c> work in Command Prompt, Windows Terminal and PowerShell. Turning it off, uninstalling and Remove
/// Windows Changes take the entry out again. Only Kodiak Cleaner's own entries are ever touched.
/// </summary>
public static class CommandLinePath
{
    /// <summary>The short command: kodiak.cmd, which runs KodiakCleaner.exe beside it.</summary>
    public const string CommandName = "kodiak";
    public const string ShimFileName = CommandName + ".cmd";

    /// <summary>
    /// kodiak.cmd (installer/kodiak.cmd, shipped in the MSI; a portable copy writes it itself when the setting is on; a test keeps them the same). With a switch it waits
    /// for Kodiak Cleaner, so the output stays above the next prompt and %ERRORLEVEL% is its exit code; with none it just opens the window.
    /// </summary>
    public const string Shim =
        "@echo off\r\n" +
        "rem Kodiak Cleaner's command: kodiak /help lists the switches. Settings > Command Line > Run Kodiak Cleaner From the Command Line.\r\n" +
        "if \"%~1\"==\"\" (\r\n" +
        "  start \"\" \"%~dp0KodiakCleaner.exe\"\r\n" +
        "  exit /b 0\r\n" +
        ")\r\n" +
        "\"%~dp0KodiakCleaner.exe\" %*\r\n" +
        "exit /b %ERRORLEVEL%\r\n";

    private static string Norm(string entry) => entry.Trim().Trim('"').TrimEnd('\\', '/');

    /// <summary>
    /// The PATH value with <paramref name="folder"/> added (on) or taken out (off). <paramref name="previous"/> is the folder Kodiak
    /// Cleaner added before (a moved portable copy), taken out too. Everything else, order and empty entries included, is kept.
    /// </summary>
    public static (string Value, bool Changed) Update(string path, string folder, string? previous, bool on)
    {
        var ours = new[] { folder, previous }.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => Norm(f!)).ToList();
        var parts = path.Split(';').ToList();
        var kept = parts.Where(p => !ours.Any(o => string.Equals(Norm(p), o, StringComparison.OrdinalIgnoreCase))).ToList();
        while (kept.Count > 0 && kept[^1].Trim().Length == 0) kept.RemoveAt(kept.Count - 1);
        if (on) kept.Add(Norm(folder));
        var value = string.Join(";", kept);
        var before = string.Join(";", parts).TrimEnd(';');
        return (value, !string.Equals(value, before, StringComparison.Ordinal));
    }

    /// <summary>True when <paramref name="path"/> already has <paramref name="folder"/>.</summary>
    public static bool Has(string path, string folder) =>
        path.Split(';').Any(p => string.Equals(Norm(p), Norm(folder), StringComparison.OrdinalIgnoreCase));
}
