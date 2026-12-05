using System.IO;
using System.Windows;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Tools.TaskManager;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App;

/// <summary>
/// The Task Manager's Windows changes and the work it does while its page is closed (Ted, 2026-11-27):
/// <list type="bullet">
/// <item>Open with Ctrl+Shift+Esc (<see cref="TaskManagerKey"/>): installed copy and administrator only, backed up to a .reg
/// file first, removed by --uninstall-system and Remove Windows Changes.</item>
/// <item>Remembered priorities and cores (<see cref="ProcessRules"/>) and the CPU and memory readout by the clock
/// (<see cref="TaskManagerTray"/>): both listen to Resource Watch's sampler, only while one of them is on and only while
/// Kodiak Cleaner runs.</item>
/// </list>
/// </summary>
public static class TaskManagerTools
{
    // ---- Ctrl+Shift+Esc ---------------------------------------------------------------------------------------------

    /// <summary>Only the installed copy: Windows would start a moved or deleted portable copy in Task Manager's place and get
    /// nothing, and the Store copy can't write HKEY_LOCAL_MACHINE.</summary>
    public static bool CanReplaceTaskManager => Integration.IsInstalled;

    private static RegistryKey Root => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

    public static string? CurrentDebugger()
    {
        try
        {
            using var root = Root;
            using var key = root.OpenSubKey(TaskManagerKey.SubKey);
            return key?.GetValue(TaskManagerKey.ValueName) as string;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return null; }
    }

    public static bool ReplacesTaskManager => TaskManagerKey.PointsAt(CurrentDebugger(), Integration.ExePath);

    /// <summary>Turns Ctrl+Shift+Esc over to Kodiak Cleaner, or gives it back to Windows. Throws when Windows refuses.</summary>
    public static void SetReplaceTaskManager(bool on)
    {
        var location = new RegistryLocation(RegistryHive.LocalMachine, RegistryView.Registry64, TaskManagerKey.SubKey, TaskManagerKey.ValueName);
        var before = CurrentDebugger();
        if (before is not null) RegistryBackup.Save(new[] { location }, "Task_Manager");
        using var root = Root;
        if (on)
        {
            // Another program's value is kept beside it in this administrator-only key (never in the ini, which every account may
            // edit) and put back when this is turned off.
            using var key = root.CreateSubKey(TaskManagerKey.SubKey, writable: true);
            if (before is not null && !TaskManagerKey.IsOurs(before)) key.SetValue(TaskManagerKey.PreviousValueName, before);
            key.SetValue(TaskManagerKey.ValueName, TaskManagerKey.ValueFor(Integration.ExePath));
            ActivityLog.Write("Task Manager", "Ctrl+Shift+Esc now opens Kodiak Cleaner's Task Manager");
        }
        else
        {
            using var key = root.OpenSubKey(TaskManagerKey.SubKey, writable: true);
            if (key is not null) GiveBack(key);
            ActivityLog.Write("Task Manager", "Ctrl+Shift+Esc opens Windows Task Manager again");
        }
    }

    /// <summary>Takes Kodiak Cleaner's Debugger value out of <paramref name="key"/>, putting back another program's value
    /// kept beside it; another program's value in place is never touched.</summary>
    private static void GiveBack(RegistryKey key)
    {
        if (TaskManagerKey.IsOurs(key.GetValue(TaskManagerKey.ValueName) as string))
        {
            if (TaskManagerKey.Restore(key.GetValue(TaskManagerKey.PreviousValueName) as string) is { } previous)
                key.SetValue(TaskManagerKey.ValueName, previous);
            else key.DeleteValue(TaskManagerKey.ValueName, throwOnMissingValue: false);
        }
        key.DeleteValue(TaskManagerKey.PreviousValueName, throwOnMissingValue: false);
    }

    /// <summary>Uninstall and Remove Windows Changes: deletes a Kodiak Cleaner Debugger value (any channel's), never another
    /// program's. Needs administrator rights; quietly does nothing without them.</summary>
    public static void RemoveReplacement()
    {
        using var root = Root;
        using var key = root.OpenSubKey(TaskManagerKey.SubKey, writable: true);
        if (key is null || !TaskManagerKey.IsOurs(key.GetValue(TaskManagerKey.ValueName) as string)) return;
        GiveBack(key); // another program's value goes back, as when the switch is turned off
        // The key itself is Windows' own (other values can live there); only delete it when we left it empty.
        if (key.ValueCount == 0 && key.SubKeyCount == 0)
        {
            key.Dispose();
            root.DeleteSubKey(TaskManagerKey.SubKey, throwOnMissingSubKey: false);
        }
    }

    /// <summary>A moved or updated installed copy points the value at its new place (SyncAll).</summary>
    public static void Sync()
    {
        if (!Elevation.IsAdministrator || !CanReplaceTaskManager) return;
        var value = CurrentDebugger();
        if (TaskManagerKey.IsOurs(value) && !TaskManagerKey.PointsAt(value, Integration.ExePath))
        {
            using var root = Root;
            using var key = root.OpenSubKey(TaskManagerKey.SubKey, writable: true);
            key?.SetValue(TaskManagerKey.ValueName, TaskManagerKey.ValueFor(Integration.ExePath));
        }
    }

    // ---- Background listening (rules and the tray readout) --------------------------------------------------------------

    private static IDisposable? _subscription;
    private static readonly HashSet<(int, long)> _seen = new();
    private static bool _firstSample = true;
    private static TaskManagerTray? _tray;

    /// <summary>The sampler Task Manager reads from: Resource Watch's, so only one timer ever runs.</summary>
    public static ResourceWatcher Watcher => ResourceWatchService.Watcher;

    /// <summary>Starts or stops listening after the rules or the readout switch change, and at start.</summary>
    public static void UpdateListening()
    {
        bool need = Settings.Current.TaskManagerRules.Count > 0 || Settings.Current.TaskManagerTrayReadout;
        if (need && _subscription is null)
        {
            _firstSample = true;
            _subscription = Watcher.Subscribe(OnSample);
        }
        else if (!need && _subscription is not null)
        {
            _subscription.Dispose();
            _subscription = null;
            _seen.Clear();
        }
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (Settings.Current.TaskManagerTrayReadout) (_tray ??= new TaskManagerTray()).Show();
            else { _tray?.Dispose(); _tray = null; }
        });
    }

    public static void Stop()
    {
        _subscription?.Dispose();
        _subscription = null;
        _tray?.Dispose();
        _tray = null;
    }

    private static readonly int OwnSession = System.Diagnostics.Process.GetCurrentProcess().SessionId;

    private static void OnSample(LiveSnapshot snapshot)
    {
        var rules = Settings.Current.TaskManagerRules;
        // Rules are applied once to each process that starts after Kodiak Cleaner did (the first sample only records), so a
        // choice made by hand in this session isn't undone every five seconds. Only to programs in this sign-in session and never
        // to Windows' own critical ones: the rules come from KodiakCleaner.ini, which every account may edit, so an administrator
        // copy must not let them slow services such as antivirus (audit, 2026-12-05).
        foreach (var p in snapshot.Processes)
        {
            if (!_seen.Add(p.Key) || _firstSample) continue;
            if (p.SessionId != OwnSession || ProcessControl.WindowsCritical.Contains(p.ImageName)) continue;
            if (ProcessRules.For(rules, p.Path) is not { } rule) continue;
            if (rule.Priority is { } priority) Log(ProcessControl.SetPriority(p.Pid, p.CreateTime, p.ImageName, priority), "priority");
            if (rule.Affinity is { } mask) Log(ProcessControl.SetAffinity(p.Pid, p.CreateTime, p.ImageName, mask), "processor cores");
        }
        _firstSample = false;
        _seen.IntersectWith(snapshot.Processes.Select(p => p.Key));
        _tray?.Update(snapshot);
    }

    private static void Log(ControlResult r, string what) =>
        ActivityLog.Write("Task Manager", r.Done ? $"Set the remembered {what} for {r.Name}" : $"Couldn't set the remembered {what} for {r.Name}: {r.Problem}");
}

/// <summary>What the Task Manager reads from Resource Watch besides the live samples: its program list (publisher and
/// signature, checked once per program), its flags and its history. Kept in one place so the two tools stay in step.</summary>
public static class TaskManagerFeed
{
    /// <summary>"Signed by …", "Part of Windows", "Not signed" or "" when Resource Watch hasn't checked the program yet.</summary>
    public static string SignatureOf(string appId)
    {
        if (appId.Length == 0 || !TaskManagerTools.Watcher.Programs.TryGetValue(appId, out var app)) return "";
        return app.Signature switch
        {
            SignatureKind.Windows => "Part of Windows (signed by Microsoft)",
            SignatureKind.Signed => app.Publisher.Length > 0 ? $"Signed by {app.Publisher}" : "Signed",
            SignatureKind.Unsigned => "Not signed: Windows can't confirm who made it",
            _ => "",
        };
    }

    /// <summary>The programs Resource Watch flagged for heavy use in the last 7 days (trusted ones never are).</summary>
    public static HashSet<string> FlaggedIds()
    {
        var events = ResourceWatchService.RecentEvents();
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in TaskManagerTools.Watcher.Programs.Values)
            if (ResourceWatchService.Judge(app, events).Flagged) set.Add(app.Id);
        return set;
    }

    /// <summary>The program's processor use per minute over the last <paramref name="hours"/> hours from Resource Watch's history
    /// (only kept while Resource Watch records), oldest first; empty when there is none.</summary>
    public static List<(DateTime Utc, double Cpu, long Memory)> RecentMinutes(string appId, int hours)
    {
        if (appId.Length == 0) return new();
        var now = DateTime.UtcNow;
        try
        {
            return TaskManagerTools.Watcher.History.ReadMinutes(now.AddHours(-hours), now.AddMinutes(1))
                .Where(r => r.Id == appId).OrderBy(r => r.Start).Select(r => (r.Start, r.Cpu, r.Memory)).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { return new(); }
    }
}
