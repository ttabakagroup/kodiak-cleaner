using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using KodiakCleaner.Core.RegistryTools;

namespace KodiakCleaner.Core.Tools;

public enum MenuEntryKind { Command, AddOn }

/// <summary>
/// One entry in Explorer's right-click menu. A Command is a "shell" verb (turned off with the documented LegacyDisable value in
/// its own key); an Add-On is a "shellex\ContextMenuHandlers" handler (turned off by listing its class ID under
/// Shell Extensions\Blocked for this account, which Explorer honours; the program itself isn't touched).
/// </summary>
public sealed record MenuEntry(string Place, MenuEntryKind Kind, string Title, string KeyName, string ClassKey,
    RegistryHive Hive, string Clsid, string File, bool IsWindows, bool IsOff)
{
    /// <summary>The verb's or handler's key under its hive, e.g. SOFTWARE\Classes\*\shell\Open with Code.</summary>
    public string SubKey => $@"{(Hive == RegistryHive.CurrentUser ? @"Software\Classes" : @"SOFTWARE\Classes")}\{ClassKey}\{(Kind == MenuEntryKind.Command ? "shell" : @"shellex\ContextMenuHandlers")}\{KeyName}";

    public string KindText => Kind == MenuEntryKind.Command ? "Command" : "Add-On";

    /// <summary>A Command in the machine-wide classes needs administrator rights to change; Add-Ons are blocked per account.</summary>
    public bool NeedsAdmin => Kind == MenuEntryKind.Command && Hive == RegistryHive.LocalMachine;

    /// <summary>The entry's own name in the registry (Ted, 2026-12-15: show it beside the name the menu shows).</summary>
    public string EntryName => KeyName;
}

/// <summary>Right-Click Menu Cleanup (clarity review feature, 0.9.43): reads and switches Explorer's right-click entries.</summary>
public static class RightClickMenu
{
    /// <summary>Where the entries show, A to Z by name, with the class keys that feed each.</summary>
    public static readonly IReadOnlyList<(string Place, string[] Keys)> Places = new (string, string[])[]
    {
        ("Desktop and Folder Background", [@"Directory\Background"]),
        ("Drives", ["Drive"]),
        ("Every File", ["*", "AllFilesystemObjects"]),
        ("Folders", ["Directory", "Folder"]),
    };

    public const string BlockedKey = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
    public const string DisableValue = "LegacyDisable";

    /// <summary>Verbs Windows itself puts on these menus, never listed unless Windows entries are shown.</summary>
    private static readonly HashSet<string> WindowsVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd", "find", "open", "opennewprocess", "opennewtab", "opennewwindow", "pintohome", "Powershell", "runas", "explore",
        "print", "printto", "edit", "properties", "UpdateEncryptionSettings", "UpdateEncryptionSettingsWork", "encrypt-bde", "encrypt-bde-elev",
        "manage-bde", "resume-bde", "resume-bde-elev", "unlock-bde", "format", "change-passphrase", "change-pin", "WSL",
    };

    /// <summary>
    /// The name the menu shows, made readable: "&amp;Open with Code" -> "Open with Code". An indirect "@shell32.dll,-8506" string is
    /// looked up with <paramref name="resolve"/> (Windows' own text for it); when that finds nothing it falls back to the key name.
    /// </summary>
    public static string Tidy(string? shown, string keyName, Func<string, string?>? resolve = null)
    {
        if (!string.IsNullOrWhiteSpace(shown) && shown.TrimStart().StartsWith('@'))
        {
            string? found = null;
            try { found = resolve?.Invoke(shown.Trim()); } catch (Exception) { found = null; }
            shown = string.IsNullOrWhiteSpace(found) || found.TrimStart().StartsWith('@') ? null : found;
        }
        var text = string.IsNullOrWhiteSpace(shown) ? keyName : shown;
        text = text.Replace("&&", "\u0001").Replace("&", "").Replace("\u0001", "&");
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    /// <summary>The program a command line starts: quoted or up to the first .exe; environment variables expanded.</summary>
    public static string ProgramOf(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return "";
        var c = command.Trim();
        string path;
        if (c.StartsWith('"')) { var end = c.IndexOf('"', 1); path = end > 0 ? c[1..end] : c.Trim('"'); }
        else
        {
            var exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            path = exe > 0 ? c[..(exe + 4)] : c.Split(' ')[0];
        }
        return Environment.ExpandEnvironmentVariables(path);
    }

    /// <summary>True for a file in the Windows folder (System32, SysWOW64, explorer.exe...), which marks Windows' own entries.</summary>
    public static bool IsWindowsFile(string file, string windowsDir)
    {
        if (string.IsNullOrWhiteSpace(file) || string.IsNullOrEmpty(windowsDir)) return false;
        var f = file.Replace('/', '\\');
        if (!f.Contains('\\')) return f.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) || f.Equals("rundll32.exe", StringComparison.OrdinalIgnoreCase);
        return f.StartsWith(windowsDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsClsid(string s) => Guid.TryParse(s, out _) && s.Trim().StartsWith('{');

    [SupportedOSPlatform("windows")]
    public static List<MenuEntry> Read(bool includeWindows)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var blocked = BlockedClsids();
        var list = new List<MenuEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (place, keys) in Places)
            foreach (var classKey in keys)
                foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                {
                    var root = hive == RegistryHive.CurrentUser ? @"Software\Classes" : @"SOFTWARE\Classes";
                    ReadVerbs(list, seen, place, classKey, hive, $@"{root}\{classKey}\shell", windows);
                    ReadHandlers(list, seen, place, classKey, hive, $@"{root}\{classKey}\shellex\ContextMenuHandlers", windows, blocked);
                }
        return list.Where(e => includeWindows || !e.IsWindows)
            .OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Place).ToList();
    }

    [SupportedOSPlatform("windows")]
    private static void ReadVerbs(List<MenuEntry> list, HashSet<string> seen, string place, string classKey, RegistryHive hive, string sub, string windows)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var shell = baseKey.OpenSubKey(sub);
            if (shell is null) return;
            foreach (var name in shell.GetSubKeyNames())
            {
                if (!seen.Add($"{place}|verb|{name}")) continue; // HKCU wins over HKLM, as in Explorer
                using var verb = shell.OpenSubKey(name);
                if (verb is null) continue;
                var shown = verb.GetValue("MUIVerb") as string ?? verb.GetValue("") as string;
                using var cmd = verb.OpenSubKey("command");
                var file = ProgramOf(cmd?.GetValue("") as string);
                var isWindows = WindowsVerbs.Contains(name) || IsWindowsFile(file, windows) || (file.Length == 0 && cmd is null && verb.GetValue("ExplorerCommandHandler") is not null && hive == RegistryHive.LocalMachine);
                var off = verb.GetValue(DisableValue) is not null || verb.GetValue("ProgrammaticAccessOnly") is not null;
                list.Add(new MenuEntry(place, MenuEntryKind.Command, Tidy(shown, name, Indirect), name, classKey, hive, "", file, isWindows, off));
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
    }

    [SupportedOSPlatform("windows")]
    private static void ReadHandlers(List<MenuEntry> list, HashSet<string> seen, string place, string classKey, RegistryHive hive, string sub,
        string windows, HashSet<string> blocked)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var handlers = baseKey.OpenSubKey(sub);
            if (handlers is null) return;
            foreach (var name in handlers.GetSubKeyNames())
            {
                using var h = handlers.OpenSubKey(name);
                var clsid = h?.GetValue("") as string;
                if (string.IsNullOrWhiteSpace(clsid) || !IsClsid(clsid)) clsid = IsClsid(name) ? name : null;
                if (clsid is null) continue;
                clsid = clsid.Trim().ToUpperInvariant();
                if (!seen.Add($"{place}|addon|{clsid}")) continue;
                var (title, file) = ClassInfo(clsid);
                list.Add(new MenuEntry(place, MenuEntryKind.AddOn, AddOnName(title, FileDescription(file), name, clsid, Indirect), name, classKey, hive, clsid, file,
                    IsWindowsFile(file, windows), blocked.Contains(clsid)));
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
    }

    /// <summary>
    /// An Add-On's real name: the name its program registered for its class, else the program file's description, else the
    /// handler key's name (unless that is only a class ID), else the class ID.
    /// </summary>
    public static string AddOnName(string? classTitle, string? fileDescription, string keyName, string clsid, Func<string, string?>? resolve = null)
    {
        foreach (var candidate in new[] { classTitle, fileDescription, IsClsid(keyName) ? null : keyName })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            var name = Tidy(candidate, "", resolve);
            if (name.Length > 0 && !IsClsid(name)) return name;
        }
        return clsid;
    }

    /// <summary>Windows' text for an indirect string such as "@shell32.dll,-8506" (what Explorer shows), or null.</summary>
    [SupportedOSPlatform("windows")]
    public static string? Indirect(string source)
    {
        var buffer = new System.Text.StringBuilder(512);
        return SHLoadIndirectString(source, buffer, buffer.Capacity, IntPtr.Zero) == 0 ? buffer.ToString() : null;
    }

    [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SHLoadIndirectString(string pszSource, System.Text.StringBuilder pszOutBuf, int cchOutBuf, IntPtr ppvReserved);

    /// <summary>The program file's own description (its version info), or null.</summary>
    private static string? FileDescription(string file)
    {
        try { return File.Exists(file) ? System.Diagnostics.FileVersionInfo.GetVersionInfo(file).FileDescription : null; }
        catch (Exception) { return null; }
    }

    [SupportedOSPlatform("windows")]
    private static (string? Title, string File) ClassInfo(string clsid)
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey($@"CLSID\{clsid}");
            using var server = key?.OpenSubKey("InprocServer32");
            return (key?.GetValue("") as string, Environment.ExpandEnvironmentVariables(server?.GetValue("") as string ?? ""));
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return (null, ""); }
    }

    [SupportedOSPlatform("windows")]
    public static HashSet<string> BlockedClsids()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            try
            {
                using var key = hive.OpenSubKey(BlockedKey);
                if (key is null) continue;
                foreach (var n in key.GetValueNames()) if (IsClsid(n)) set.Add(n.Trim());
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        return set;
    }

    /// <summary>
    /// Turns an entry off or on. Saves a .reg backup first and returns its path. A Command gets or loses LegacyDisable in its own
    /// key; an Add-On is added to or taken off this account's Blocked list. Throws when Windows refuses.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static string Set(MenuEntry e, bool on)
    {
        if (e.Kind == MenuEntryKind.Command)
        {
            var backup = RegistryBackup.SaveText(BackupText(e, (e.Hive == RegistryHive.CurrentUser ? "HKEY_CURRENT_USER" : "HKEY_LOCAL_MACHINE") + "\\" + e.SubKey,
                DisableValue, ReadValue(e.Hive, e.SubKey, DisableValue)), "Right_Click_Menu");
            using var baseKey = RegistryKey.OpenBaseKey(e.Hive, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(e.SubKey, writable: true) ?? throw new IOException("The entry is no longer there.");
            if (on) key.DeleteValue(DisableValue, throwOnMissingValue: false);
            else key.SetValue(DisableValue, "", RegistryValueKind.String);
            return backup;
        }
        else
        {
            var backup = RegistryBackup.SaveText(BackupText(e, @"HKEY_CURRENT_USER\" + BlockedKey, e.Clsid,
                ReadValue(RegistryHive.CurrentUser, BlockedKey, e.Clsid)), "Right_Click_Menu");
            using var key = Registry.CurrentUser.CreateSubKey(BlockedKey, writable: true);
            if (on) key.DeleteValue(e.Clsid, throwOnMissingValue: false);
            else key.SetValue(e.Clsid, e.Title, RegistryValueKind.String);
            return backup;
        }
    }

    /// <summary>True when an Add-On is blocked for every account (HKLM), which only an administrator can lift.</summary>
    [SupportedOSPlatform("windows")]
    public static bool BlockedForEveryone(string clsid)
    {
        try { using var key = Registry.LocalMachine.OpenSubKey(BlockedKey); return key?.GetValue(clsid) is not null; }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    [SupportedOSPlatform("windows")]
    private static object? ReadValue(RegistryHive hive, string sub, string name)
    {
        try { using var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64); using var k = b.OpenSubKey(sub); return k?.GetValue(name); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    /// <summary>The .reg text that puts one value back as it was (deleting it when it wasn't there).</summary>
    [SupportedOSPlatform("windows")]
    public static string BackupText(MenuEntry e, string fullKey, string valueName, object? now)
    {
        var w = new RegFileWriter();
        w.BeginKey(fullKey);
        if (now is null) w.WriteDelete(valueName);
        else w.WriteValue(valueName, RegistryValueKind.String, now.ToString());
        return w.ToString();
    }
}
