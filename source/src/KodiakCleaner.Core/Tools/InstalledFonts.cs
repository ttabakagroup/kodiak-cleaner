using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using KodiakCleaner.Core.RegistryTools;

namespace KodiakCleaner.Core.Tools;

/// <summary>One installed font file, as Windows registers it under ...\Windows NT\CurrentVersion\Fonts.</summary>
public sealed record FontEntry(string ValueName, string Name, string File, long Bytes, bool ForEveryone, bool IsWindows)
{
    public string ForText => ForEveryone ? "Everyone" : "Just You";
    public string FromText => IsWindows ? "Windows" : "Added";
    public string SizeText => KodiakCleaner.Core.Util.ByteSize.Format(Bytes);
    /// <summary>Removing a font every account uses needs administrator rights; your own fonts don't.</summary>
    public bool NeedsAdmin => ForEveryone;
}

/// <summary>
/// Fonts (clarity review feature, 0.9.43): the fonts installed on this PC, for everyone and for this account. Windows' own fonts
/// (files owned by TrustedInstaller) are never removed. Removing a font backs up its registry value to a .reg file, takes it out of
/// the registry and the running session, and moves the file to the Recycle Bin.
/// </summary>
public static class InstalledFonts
{
    public const string FontsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts";

    /// <summary>"Arial Bold (TrueType)" -> "Arial Bold"; "Cambria &amp; Cambria Math (TrueType)" stays two names joined.</summary>
    public static string Tidy(string valueName) => Regex.Replace(valueName, @"\s*\((TrueType|OpenType|All res|VGA res|[^)]*res)\)\s*$", "", RegexOptions.IgnoreCase).Trim();

    /// <summary>The value's data is a bare file name (in the Windows Fonts folder) or a full path (a font installed for one account).</summary>
    public static string FullPath(string data, string windowsFonts) =>
        Path.IsPathRooted(data) ? Environment.ExpandEnvironmentVariables(data) : Path.Combine(windowsFonts, data);

    [SupportedOSPlatform("windows")]
    public static List<FontEntry> Read()
    {
        var windowsFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        var list = new List<FontEntry>();
        foreach (var (root, everyone) in new[] { (Registry.LocalMachine, true), (Registry.CurrentUser, false) })
        {
            try
            {
                using var key = root.OpenSubKey(FontsKey);
                if (key is null) continue;
                foreach (var v in key.GetValueNames())
                {
                    if (key.GetValue(v) is not string data || data.Length == 0) continue;
                    var path = FullPath(data, windowsFonts);
                    long bytes = 0;
                    try { bytes = new FileInfo(path).Length; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    list.Add(new FontEntry(v, Tidy(v), path, bytes, everyone, everyone && OwnedByWindows(path)));
                }
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        return list.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Fonts that came with Windows are owned by TrustedInstaller; fonts added later aren't.</summary>
    [SupportedOSPlatform("windows")]
    public static bool OwnedByWindows(string path)
    {
        try
        {
            var owner = new FileInfo(path).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier));
            return string.Equals(owner?.Value, RegistryScanner.TrustedInstallerSid, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException) { return true; } // unsure: keep it
    }

    /// <summary>Takes the font out of the registry (backed up first) and out of this session. The caller recycles the file.</summary>
    [SupportedOSPlatform("windows")]
    public static void Unregister(FontEntry f)
    {
        if (f.IsWindows) throw new InvalidOperationException($"{f.Name} came with Windows and stays.");
        var hive = f.ForEveryone ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
        RegistryBackup.Save([new RegistryLocation(hive, RegistryView.Registry64, FontsKey, f.ValueName)], "Fonts");
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = root.OpenSubKey(FontsKey, writable: true) ?? throw new IOException("The fonts list couldn't be opened.");
        key.DeleteValue(f.ValueName, throwOnMissingValue: false);
        RemoveFontResourceW(f.File);
        SendMessageTimeoutW((IntPtr)0xFFFF, 0x001D /* WM_FONTCHANGE */, IntPtr.Zero, IntPtr.Zero, 0x0002 /* SMTO_ABORTIFHUNG */, 1000, out _);
    }

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern bool RemoveFontResourceW(string file);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
}
