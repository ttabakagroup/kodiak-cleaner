using System.Runtime.Versioning;
using Microsoft.Win32;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Startup;

[SupportedOSPlatform("windows")]
public static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";
    private const string RunOnceKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    private const string PolicyRunKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run";
    /// <summary>Where Store apps keep their startup tasks' state (Settings > Apps > Startup).</summary>
    internal const string StoreAppsKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    public static List<StartupItem> List()
    {
        var items = new List<StartupItem>();
        ReadRunKey(items, RegistryHive.CurrentUser, RegistryView.Registry64, StartupSource.UserRunKey);
        ReadRunKey(items, RegistryHive.LocalMachine, RegistryView.Registry64, StartupSource.MachineRunKey);
        ReadRunKey(items, RegistryHive.LocalMachine, RegistryView.Registry32, StartupSource.MachineRunKey32);
        ReadFolder(items, Environment.GetFolderPath(Environment.SpecialFolder.Startup), StartupSource.UserStartupFolder);
        ReadFolder(items, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), StartupSource.CommonStartupFolder);
        // Places Task Manager doesn't list, where programs also put themselves back (Ted, 2026-12-18): RunOnce, policy Run entries
        // and Store apps' own startup tasks. Each is read on its own so one that can't be read doesn't hide the rest.
        TryRead(() => ReadRunKey(items, RegistryHive.CurrentUser, RegistryView.Registry64, StartupSource.UserRunOnce));
        TryRead(() => ReadRunKey(items, RegistryHive.LocalMachine, RegistryView.Registry64, StartupSource.MachineRunOnce));
        TryRead(() => ReadRunKey(items, RegistryHive.CurrentUser, RegistryView.Registry64, StartupSource.UserPolicyRun));
        TryRead(() => ReadRunKey(items, RegistryHive.LocalMachine, RegistryView.Registry64, StartupSource.MachinePolicyRun));
        TryRead(() => ReadStoreApps(items));
        return items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void TryRead(Action read)
    {
        try { read(); }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
    }

    /// <summary>
    /// Turns the entry on or off with Windows' own switch (as Task Manager does). A Store app's startup task is set to "turned off by
    /// you", which the app itself can't undo. RunOnce and policy entries have no switch: InvalidOperationException.
    /// </summary>
    public static void SetEnabled(StartupItem item, bool enabled)
    {
        if (!item.CanTurnOff) throw new InvalidOperationException($"'{item.Name}' can't be turned off, only removed (Windows has no on/off switch for {item.Location} entries).");
        if (item.Source == StartupSource.StoreApp)
        {
            using var user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using var task = user.OpenSubKey($@"{StoreAppsKey}\{item.Package}\{item.TaskId}", writable: true)
                ?? throw new IOException($"'{item.Name}' isn't in Windows' list of Store app startup tasks any more.");
            task.SetValue("State", enabled ? StoreAppState.Enabled : StoreAppState.DisabledByUser, RegistryValueKind.DWord);
            item.Enabled = enabled;
            return;
        }
        var (hive, sub) = ApprovedLocation(item.Source);
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = root.CreateSubKey(sub, writable: true);
        key.SetValue(ApprovedValueName(item), StartupApprovedValue.Create(enabled), RegistryValueKind.Binary);
        item.Enabled = enabled;
    }

    /// <summary>Removes the entry. Registry entries are backed up to a .reg file first; shortcuts go to the Recycle Bin.</summary>
    public static string? Delete(StartupItem item)
    {
        if (!item.CanRemove) throw new InvalidOperationException($"'{item.Name}' belongs to a Store app: it can be turned off, not removed.");
        if (!item.CanTurnOff)
        {
            // RunOnce and policy entries: just the value, backed up first. They have no on/off flag.
            var (h, v, k) = RunLocation(item.Source);
            var saved = RegistryBackup.Save(new[] { new RegistryLocation(h, v, k, item.Name) }, "startup");
            using var r = RegistryKey.OpenBaseKey(h, v);
            using var key = r.OpenSubKey(k, writable: true);
            key?.DeleteValue(item.Name, throwOnMissingValue: false);
            return saved;
        }
        string? backup;
        // The on/off flag is backed up with the entry, so restoring brings it back in the same state.
        var (aHive, aSub) = ApprovedLocation(item.Source);
        var approved = new RegistryLocation(aHive, RegistryView.Registry64, aSub, ApprovedValueName(item));
        switch (item.Source)
        {
            case StartupSource.UserRunKey or StartupSource.MachineRunKey or StartupSource.MachineRunKey32:
            {
                var (hive, view, runKey) = RunLocation(item.Source);
                var location = new RegistryLocation(hive, view, runKey, item.Name);
                backup = RegistryBackup.Save(new[] { location, approved }, "startup");
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var key = root.OpenSubKey(runKey, writable: true);
                key?.DeleteValue(item.Name, throwOnMissingValue: false);
                break;
            }
            default:
                backup = RegistryBackup.Save(new[] { approved }, "startup");
                if (item.FilePath is not null && File.Exists(item.FilePath))
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(item.FilePath,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                break;
        }

        // Drop the matching enable/disable flag too, so nothing stale is left behind.
        try
        {
            using var aRoot = RegistryKey.OpenBaseKey(aHive, RegistryView.Registry64);
            using var aKey = aRoot.OpenSubKey(aSub, writable: true);
            aKey?.DeleteValue(ApprovedValueName(item), throwOnMissingValue: false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }

        return backup;
    }

    /// <summary>
    /// When the entry was last written, as near as Windows says: the Run key's last change (any value in it), or when the
    /// shortcut was made or changed. Null when it can't be read.
    /// </summary>
    public static DateTime? WrittenAt(StartupItem item)
    {
        try
        {
            if (item.FilePath is { } file)
            {
                if (!File.Exists(file)) return null;
                var created = File.GetCreationTime(file);
                var written = File.GetLastWriteTime(file);
                return created > written ? created : written;
            }
            if (!item.IsRegistryValue) return null;
            var (hive, view, runKey) = RunLocation(item.Source);
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var key = root.OpenSubKey(runKey);
            if (key is null) return null;
            return RegQueryInfoKeyW(key.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                       IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var time) == 0
                ? DateTime.FromFileTime(time)
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException) { return null; }
    }

    [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int RegQueryInfoKeyW(Microsoft.Win32.SafeHandles.SafeRegistryHandle key, IntPtr className, IntPtr classLength,
        IntPtr reserved, IntPtr subKeys, IntPtr maxSubKeyLength, IntPtr maxClassLength, IntPtr values, IntPtr maxValueNameLength,
        IntPtr maxValueLength, IntPtr securityDescriptorLength, out long lastWriteTime);

    /// <summary>The Startup folder for you, or for everyone on the PC (needs administrator).</summary>
    public static string StartupFolder(bool allUsers) =>
        Environment.GetFolderPath(allUsers ? Environment.SpecialFolder.CommonStartup : Environment.SpecialFolder.Startup);

    /// <summary>
    /// Adds a program to startup by putting a shortcut to it in the Startup folder. A shortcut that is picked is
    /// moved or copied there; anything else gets a new shortcut. Returns the shortcut's path.
    /// </summary>
    public static string AddShortcut(string file, string name, bool allUsers, bool moveShortcut)
    {
        if (!File.Exists(file)) throw new FileNotFoundException("That file no longer exists.", file);
        var folder = StartupFolder(allUsers);
        if (string.IsNullOrEmpty(folder)) throw new DirectoryNotFoundException("Windows didn't say where the Startup folder is.");
        Directory.CreateDirectory(folder);
        var safeName = string.Concat(name.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim('.', ' ');
        if (safeName.Length == 0) throw new ArgumentException("Give the entry a name.");
        var target = Path.Combine(folder, safeName + ".lnk");
        if (File.Exists(target)) throw new IOException($"Startup already has an entry named '{safeName}'.");

        if (Path.GetExtension(file).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            if (moveShortcut) File.Move(file, target);
            else File.Copy(file, target);
        }
        else ShellLink.Create(target, file);
        return target;
    }

    /// <summary>
    /// Puts a removed entry back where it was: the registry value with its command, or the shortcut from Kodiak Cleaner's saved copy.
    /// It comes back on or off, as it was.
    /// </summary>
    public static void Restore(StartupRecord r, string historyFolder)
    {
        StartupItem restored;
        switch (r.Source)
        {
            case StartupSource.UserRunKey or StartupSource.MachineRunKey or StartupSource.MachineRunKey32 or StartupSource.UserRunOnce
                or StartupSource.MachineRunOnce or StartupSource.UserPolicyRun or StartupSource.MachinePolicyRun:
            {
                var (hive, view, runKey) = RunLocation(r.Source);
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var key = root.CreateSubKey(runKey, writable: true);
                if (key.GetValue(r.Name) is not null) throw new IOException($"Startup already has an entry named '{r.Name}'.");
                key.SetValue(r.Name, r.Command, RegistryValueKind.String);
                restored = new StartupItem { Name = r.Name, Command = r.Command, Source = r.Source };
                break;
            }
            default:
            {
                if (r.ShortcutCopy is null) throw new FileNotFoundException("There's no saved copy of this shortcut.");
                var copy = Path.Combine(historyFolder, r.ShortcutCopy);
                if (!File.Exists(copy)) throw new FileNotFoundException("The saved copy of this shortcut is missing.", copy);
                var folder = StartupFolder(r.Source == StartupSource.CommonStartupFolder);
                Directory.CreateDirectory(folder);
                var target = Path.Combine(folder, r.FileName ?? r.Name + ".lnk");
                if (File.Exists(target)) throw new IOException($"Startup already has an entry named '{Path.GetFileName(target)}'.");
                File.Copy(copy, target);
                restored = new StartupItem { Name = r.Name, Command = target, FilePath = target, Source = r.Source };
                break;
            }
        }
        if (!r.Enabled && restored.CanTurnOff) SetEnabled(restored, false);
    }

    private static (RegistryHive, RegistryView, string) RunLocation(StartupSource s) => s switch
    {
        StartupSource.UserRunKey => (RegistryHive.CurrentUser, RegistryView.Registry64, RunKey),
        StartupSource.MachineRunKey => (RegistryHive.LocalMachine, RegistryView.Registry64, RunKey),
        StartupSource.MachineRunKey32 => (RegistryHive.LocalMachine, RegistryView.Registry32, RunKey),
        StartupSource.UserRunOnce => (RegistryHive.CurrentUser, RegistryView.Registry64, RunOnceKey),
        StartupSource.MachineRunOnce => (RegistryHive.LocalMachine, RegistryView.Registry64, RunOnceKey),
        StartupSource.UserPolicyRun => (RegistryHive.CurrentUser, RegistryView.Registry64, PolicyRunKey),
        StartupSource.MachinePolicyRun => (RegistryHive.LocalMachine, RegistryView.Registry64, PolicyRunKey),
        _ => throw new ArgumentOutOfRangeException(nameof(s)),
    };

    private static (RegistryHive, string) ApprovedLocation(StartupSource s) => s switch
    {
        StartupSource.UserRunKey => (RegistryHive.CurrentUser, ApprovedKey + @"\Run"),
        StartupSource.MachineRunKey => (RegistryHive.LocalMachine, ApprovedKey + @"\Run"),
        StartupSource.MachineRunKey32 => (RegistryHive.LocalMachine, ApprovedKey + @"\Run32"),
        StartupSource.UserStartupFolder => (RegistryHive.CurrentUser, ApprovedKey + @"\StartupFolder"),
        StartupSource.CommonStartupFolder => (RegistryHive.LocalMachine, ApprovedKey + @"\StartupFolder"),
        _ => throw new ArgumentOutOfRangeException(nameof(s)),
    };

    private static string ApprovedValueName(StartupItem item) =>
        item.FilePath is not null ? Path.GetFileName(item.FilePath) : item.Name;

    private static byte[]? ReadApproved(StartupSource source, string valueName)
    {
        var (hive, sub) = ApprovedLocation(source);
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = root.OpenSubKey(sub);
        return key?.GetValue(valueName) as byte[];
    }

    private static void ReadRunKey(List<StartupItem> items, RegistryHive hive, RegistryView view, StartupSource source)
    {
        var (_, _, runKey) = RunLocation(source);
        var hasSwitch = source is StartupSource.UserRunKey or StartupSource.MachineRunKey or StartupSource.MachineRunKey32;
        using var root = RegistryKey.OpenBaseKey(hive, view);
        using var key = root.OpenSubKey(runKey);
        if (key is null) return;
        foreach (var name in key.GetValueNames())
        {
            if (string.IsNullOrEmpty(name)) continue;
            var command = key.GetValue(name)?.ToString() ?? "";
            items.Add(new StartupItem
            {
                Name = name,
                Command = command,
                Source = source,
                Enabled = !hasSwitch || StartupApprovedValue.IsEnabled(ReadApproved(source, name)),
                FileMissing = PathChecks.IsMissing(CommandLine.CheckablePath(Environment.ExpandEnvironmentVariables(command))),
            });
        }
    }

    /// <summary>
    /// Store apps' startup tasks: every SystemAppData\&lt;package&gt;\&lt;task&gt; key with a State value. Windows writes one when an app
    /// that declares a startup task is installed or asks to start with Windows.
    /// </summary>
    private static void ReadStoreApps(List<StartupItem> items)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var apps = root.OpenSubKey(StoreAppsKey);
        if (apps is null) return;
        foreach (var package in apps.GetSubKeyNames())
        {
            try
            {
                using var p = apps.OpenSubKey(package);
                if (p is null) continue;
                foreach (var taskId in p.GetSubKeyNames())
                {
                    using var t = p.OpenSubKey(taskId);
                    if (t?.GetValue("State") is not int state) continue;
                    items.Add(new StartupItem
                    {
                        Name = StoreAppState.FriendlyName(package),
                        Command = $"Store app: {package}",
                        Source = StartupSource.StoreApp,
                        Package = package,
                        TaskId = taskId,
                        Enabled = StoreAppState.IsOn(state),
                    });
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        }
    }

    private static void ReadFolder(List<StartupItem> items, string folder, StartupSource source)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var fileName = Path.GetFileName(file);
            if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            items.Add(new StartupItem
            {
                Name = Path.GetFileNameWithoutExtension(file),
                Command = file,
                FilePath = file,
                Source = source,
                Enabled = StartupApprovedValue.IsEnabled(ReadApproved(source, fileName)),
            });
        }
    }
}
