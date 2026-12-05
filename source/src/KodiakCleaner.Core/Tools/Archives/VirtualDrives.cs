using System.Diagnostics;
using System.Text;

namespace KodiakCleaner.Core.Tools.Archives;

/// <summary>A disc or disk image Windows has mounted as a drive.</summary>
public sealed record MountedImage(string ImagePath, string Letters, long Size, string Kind)
{
    public string Name => ImagePath[(ImagePath.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
    public string FirstLetter => Letters.Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
}

/// <summary>
/// Virtual drives through Windows' own Storage module (Mount-DiskImage, Dismount-DiskImage, Get-DiskImage), the same thing
/// Explorer's Mount uses. No driver is installed and nothing stays behind: Windows forgets the drive at the next restart.
/// ISO files mount for anyone; VHD and VHDX need administrator rights.
/// </summary>
public static class VirtualDrives
{
    public static bool NeedsAdministrator(string imagePath) =>
        !Path.GetExtension(imagePath).Equals(".iso", StringComparison.OrdinalIgnoreCase);

    /// <summary>Mounts an image and returns the drive letters Windows gave it (may be empty for a disk with no volumes yet).</summary>
    public static async Task<string> MountAsync(string imagePath, bool readOnly, CancellationToken ct)
    {
        var full = Path.GetFullPath(imagePath);
        var access = readOnly ? " -Access ReadOnly" : "";
        var script = $"$i = Mount-DiskImage -ImagePath {Quote(full)} -PassThru{access} -ErrorAction Stop; " +
                     "Start-Sleep -Milliseconds 500; " +
                     "($i | Get-Disk -ErrorAction SilentlyContinue | Get-Partition -ErrorAction SilentlyContinue | ? DriveLetter | % { $_.DriveLetter }) + " +
                     "($i | Get-Volume -ErrorAction SilentlyContinue | ? DriveLetter | % { $_.DriveLetter }) | Select-Object -Unique";
        var output = await RunAsync(script, ct);
        return string.Join(", ", output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => l.Length == 1 && char.IsLetter(l[0])).Select(l => l + ":"));
    }

    public static Task UnmountAsync(string imagePath, CancellationToken ct) =>
        RunAsync($"Dismount-DiskImage -ImagePath {Quote(Path.GetFullPath(imagePath))} -ErrorAction Stop | Out-Null", ct);

    /// <summary>Every image mounted right now, whoever mounted it (Explorer too), A to Z by drive letter.</summary>
    public static async Task<List<MountedImage>> ListAsync(CancellationToken ct)
    {
        // A volume whose disk is an image answers Get-DiskImage; other volumes throw and are skipped. VHDs without letters are found
        // through their disk.
        const string script =
            "$seen = @{}; " +
            "Get-Volume | ? DriveLetter | % { $v = $_; try { $img = Get-DiskImage -Volume $v -ErrorAction Stop } catch { $img = $null }; " +
            "  if ($img -and $img.ImagePath) { if (-not $seen[$img.ImagePath]) { $seen[$img.ImagePath] = @() }; $seen[$img.ImagePath] += \"$($v.DriveLetter):\" ; $sizes[$img.ImagePath] = $img.Size; $types[$img.ImagePath] = $img.StorageType } }; " +
            "Get-Disk | ? { $_.BusType -eq 'File Backed Virtual' -and $_.Location } | % { if (-not $seen[$_.Location]) { $seen[$_.Location] = @(); $sizes[$_.Location] = $_.Size; $types[$_.Location] = 3 } }; " +
            "$seen.Keys | % { \"$_`t$($seen[$_] -join ',')`t$($sizes[$_])`t$($types[$_])\" }";
        var output = await RunAsync("$sizes = @{}; $types = @{}; " + script, ct);
        return Parse(output);
    }

    /// <summary>Reads ListAsync's lines: path, letters, size, storage type (1 ISO, 2 VHD, 3 VHDX, 4 VHD Set).</summary>
    public static List<MountedImage> Parse(string output)
    {
        var list = new List<MountedImage>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.TrimEnd('\r').Split('\t');
            if (parts.Length < 4 || parts[0].Length == 0) continue;
            long.TryParse(parts[2], out var size);
            var kind = parts[3].Trim() switch
            {
                "1" => "ISO Disc Image",
                "2" => "VHD Virtual Disk",
                "3" => Path.GetExtension(parts[0]).Equals(".vhd", StringComparison.OrdinalIgnoreCase) ? "VHD Virtual Disk" : "VHDX Virtual Disk",
                "4" => "VHD Set",
                _ => "Disk Image",
            };
            list.Add(new MountedImage(parts[0].Trim(), parts[1].Trim(), size, kind));
        }
        return list.OrderBy(m => m.FirstLetter.Length == 0 ? "\uffff" : m.FirstLetter, StringComparer.Ordinal).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// A PowerShell single-quoted string (nothing inside is expanded). PowerShell also ends a single-quoted string at the curly
    /// quotes ‘ ’ ‚ ‛, so every one of them is doubled too, or a file name holding one could add commands (audit, 2026-12-05).
    /// </summary>
    public static string Quote(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length + 2).Append('\'');
        foreach (var c in s)
        {
            if (c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B') sb.Append(c);
            sb.Append(c);
        }
        return sb.Append('\'').ToString();
    }

    private static async Task<string> RunAsync(string script, CancellationToken ct)
    {
        var ps = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var psi = new ProcessStartInfo(ps)
        {
            CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand" }) psi.ArgumentList.Add(a);
        // Output as UTF-8 so names in any language survive; the script goes base64 so nothing in a path can break out of it.
        psi.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes("[Console]::OutputEncoding = [Text.Encoding]::UTF8; $ProgressPreference = 'SilentlyContinue'; " + script)));
        Process? started;
        try { started = Process.Start(psi); }
        catch (System.ComponentModel.Win32Exception ex) { throw new ArchiveException("Windows PowerShell couldn't be started, so virtual drives can't be read or changed here.", ex); }
        using var p = started ?? throw new ArchiveException("Windows PowerShell couldn't be started.");
        var stdout = p.StandardOutput.ReadToEndAsync(ct);
        var stderr = p.StandardError.ReadToEndAsync(ct);
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException) { try { p.Kill(); } catch (InvalidOperationException) { } throw; }
        var err = (await stderr).Trim();
        if (p.ExitCode != 0 || err.Length > 0 && !err.StartsWith("#< CLIXML", StringComparison.Ordinal))
        {
            var first = err.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !l.StartsWith("At line", StringComparison.Ordinal)) ?? "";
            if (first.Length > 0) throw new ArchiveException(Explain(first));
        }
        return await stdout;
    }

    /// <summary>Plain words for the errors people actually hit.</summary>
    public static string Explain(string error)
    {
        if (error.Contains("Access is denied", StringComparison.OrdinalIgnoreCase) || error.Contains("0x80070005", StringComparison.OrdinalIgnoreCase))
            return "Windows needs administrator rights to mount this kind of image.";
        if (error.Contains("already mounted", StringComparison.OrdinalIgnoreCase) || error.Contains("in use", StringComparison.OrdinalIgnoreCase))
            return "This image is already mounted, or another program is using it.";
        if (error.Contains("not supported", StringComparison.OrdinalIgnoreCase) || error.Contains("corrupt", StringComparison.OrdinalIgnoreCase))
            return "Windows can't mount this image. It may be damaged, or not a format Windows mounts (ISO, VHD and VHDX are).";
        if (error.Contains("sparse", StringComparison.OrdinalIgnoreCase) || error.Contains("compressed", StringComparison.OrdinalIgnoreCase))
            return "Windows won't mount an image that is compressed or sparse on disk. Turn off compression on the file, then try again.";
        return "Windows couldn't do that: " + error;
    }
}
