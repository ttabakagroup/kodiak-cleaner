using System.Diagnostics;
using System.Text;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// Runs a Windows PowerShell script with no window and returns what it printed (0.9.43: Built-In Apps, Services, Fonts). The script
/// goes base64-encoded, so nothing in a name can break out of it, and output is UTF-8 so names in any language survive.
/// </summary>
public static class PowerShellRunner
{
    public sealed class Failed(string message) : Exception(message);

    public static async Task<string> RunAsync(string script, CancellationToken ct = default)
    {
        var ps = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var psi = new ProcessStartInfo(ps)
        {
            CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand" }) psi.ArgumentList.Add(a);
        psi.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(
            "[Console]::OutputEncoding = [Text.Encoding]::UTF8; $ProgressPreference = 'SilentlyContinue'; $ErrorActionPreference = 'Stop'; " + script)));
        Process? started;
        try { started = Process.Start(psi); }
        catch (System.ComponentModel.Win32Exception) { throw new Failed("Windows PowerShell couldn't be started."); }
        using var p = started ?? throw new Failed("Windows PowerShell couldn't be started.");
        var stdout = p.StandardOutput.ReadToEndAsync(ct);
        var stderr = p.StandardError.ReadToEndAsync(ct);
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException) { try { p.Kill(); } catch (InvalidOperationException) { } throw; }
        var err = (await stderr).Trim();
        if (p.ExitCode != 0 || err.Length > 0 && !err.StartsWith("#< CLIXML", StringComparison.Ordinal))
        {
            var first = err.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !l.StartsWith("At line", StringComparison.Ordinal)
                                                                                     && !l.StartsWith("+", StringComparison.Ordinal)) ?? $"PowerShell stopped with code {p.ExitCode}.";
            throw new Failed(first);
        }
        return await stdout;
    }
}
