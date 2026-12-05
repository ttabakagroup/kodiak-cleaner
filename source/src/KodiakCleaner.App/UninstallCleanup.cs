using System.IO;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Run by the MSI while Kodiak Cleaner is being removed (never on an upgrade), so it leaves nothing behind (Ted, 0.8.36).
/// <list type="bullet">
/// <item><c>--uninstall-user UILevel [DELETEUSERDATA]</c>, as the person removing it: removes the per-user registrations
/// (clean at Windows startup, the Recycle Bin menu), the downloaded-update folder, and asks whether to delete the backups
/// and logs in Documents\Kodiak Cleaner. A quiet uninstall (msiexec /qn) doesn't ask: it keeps them unless
/// DELETEUSERDATA=1 is given.</item>
/// <item><c>--uninstall-system</c>, elevated: deletes Kodiak Cleaner's Task Scheduler folder (Skip UAC and every
/// scheduled cleaning).</item>
/// </list>
/// </summary>
public static class UninstallCleanup
{
    public const string UserArg = "--uninstall-user", SystemArg = "--uninstall-system";

    /// <summary>The installer's upgrade code (installer/KodiakCleaner.Installer.wixproj; a test keeps them equal).</summary>
    public const string UpgradeCode = "{B2BD887F-AF40-4BAB-BF5B-668111F792A1}";

    /// <summary>
    /// True while an update is replacing Kodiak Cleaner: the new version installs before the old one is removed, so two
    /// products with our upgrade code are registered. The MSI already skips cleanup during an upgrade, but not every
    /// Windows Installer sets UPGRADINGPRODUCTCODE (Wine doesn't), and cleanup must never run, or ask, mid-update.
    /// </summary>
    private static bool IsUpgrading()
    {
        try
        {
            int count = 0;
            var product = new System.Text.StringBuilder(39);
            while (MsiEnumRelatedProducts(UpgradeCode, 0, (uint)count, product) == 0) count++;
            return count > 1;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    [System.Runtime.InteropServices.DllImport("msi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint MsiEnumRelatedProducts(string upgradeCode, uint reserved, uint index, System.Text.StringBuilder productCode);

    public static bool IsCleanupArg(string[] args) =>
        args.Length > 0 && (args[0].Equals(UserArg, StringComparison.OrdinalIgnoreCase) || args[0].Equals(SystemArg, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Called before WPF starts: runs the cleanup that never shows a window (the elevated part, and a quiet uninstall
    /// that doesn't ask). False when there is nothing of that kind to do, so Kodiak Cleaner starts as usual.
    /// </summary>
    public static bool TryRunWithoutWindow(string[] args)
    {
        if (!IsCleanupArg(args)) return false;
        if (IsUpgrading()) return true; // an update, not a removal: leave everything as it is
        if (args[0].Equals(SystemArg, StringComparison.OrdinalIgnoreCase))
        {
            Try(DeleteScheduledTasks);
            Try(DriverTools.RemoveSafeModeStart); // the Driver Cleaner's one-time Safe Mode start, if it never ran
            Try(TaskManagerTools.RemoveReplacement); // Ctrl+Shift+Esc goes back to Windows Task Manager
            Try(Integration.RemoveMachineRecycleBinMenu); // the machine-wide Recycle Bin menu entry (Ted, 2026-12-05)
            return true;
        }
        var (uiLevel, delete) = Read(args);
        if (delete is null && uiLevel > 2) return false; // it will ask, which needs WPF: App.Start calls TryRun
        Try(() =>
        {
            Settings.Load();
            RunForUser(uiLevel, delete);
        });
        return true;
    }

    /// <summary>The cleanup that asks, from App.Start (WPF and the theme are ready). False for any other start.</summary>
    public static bool TryRun(string[] args)
    {
        if (!IsCleanupArg(args)) return false;
        if (IsUpgrading()) return true;
        var (uiLevel, delete) = Read(args);
        Try(() => RunForUser(uiLevel, delete));
        return true;
    }

    // msiexec UILevel: 2 = no UI (/qn); 3 and up show a window, so a question can be asked. DELETEUSERDATA: 1 deletes, 0 keeps.
    private static (int UiLevel, bool? Delete) Read(string[] args) =>
        (args.Length > 1 && int.TryParse(args[1], out var l) ? l : 5,
         args.Length > 2 && args[2].Length > 0 ? args[2] == "1" : null);

    private static void RunForUser(int uiLevel, bool? delete)
    {
        Try(() => Integration.SetCleanOnStartup(false));
        Try(() => Integration.SetStartWithWindows(false));
        Try(() => Integration.SetRecycleBinMenu(false, "uninstall"));
        Try(() => BootProbe.SetReopen(false)); // a Boot Timer restart that never happened
        Try(() => Integration.SetCommandLine(false)); // Kodiak Cleaner's folder comes out of PATH
        Try(UpdateHistoryService.RemoveTask); // Update History's daily task
        Try(ScheduledUpdateCheck.RemoveTask); // Settings > Updates' scheduled update check
        Try(Integration.RemoveOtherChannelEntries); // an earlier channel's entries (a Dev install updated to Beta) go too
        foreach (var id in AppInfo.OtherChannels.Select(AppInfo.IdFor).Prepend(AppInfo.Id))
            Try(() =>
            {
                var updates = Path.Combine(Path.GetTempPath(), id + "-Update");
                if (Directory.Exists(updates)) Directory.Delete(updates, recursive: true);
            });

        Settings.PrepareDataFolders(); // also moves backups out of Program Files first, so a Keep keeps them
        var data = Settings.Data;
        if (!Directory.Exists(data.Root)) return;
        if (!Directory.EnumerateFiles(data.Root, "*", SearchOption.AllDirectories).Any())
        {
            Try(data.DeleteAll); // only empty folders: nothing to ask about
            return;
        }
        bool remove = delete ?? (uiLevel > 2 && Ask(data));
        ActivityLog.Write("Uninstall", $"{AppInfo.Name} {AppInfo.VersionName} was uninstalled; backups, logs and reports " + (remove ? "deleted." : $"kept in {data.Root}."));
        if (remove) Try(data.DeleteAll);
    }

    /// <summary>
    /// Settings &gt; Application &gt; Remove Windows Changes in the Microsoft Store copy (2026-10-26): a Store uninstall never runs
    /// <see cref="UserArg"/> or <see cref="SystemArg"/>, so this does their work while Kodiak Cleaner is still installed, and
    /// turns the matching settings off so the next start doesn't put anything back. Backups, logs and reports stay; the Store
    /// copy's settings file goes with the app. Returns true when administrator schedules are left because this copy isn't
    /// elevated (a standard user can't delete them).
    /// </summary>
    public static bool RemoveWindowsChanges()
    {
        var s = Settings.Current;
        Try(() => Integration.SetCleanOnStartup(false));
        Try(() => Integration.SetStartWithWindows(false));
        Try(() => Integration.SetRecycleBinMenu(false, "Remove Windows Changes"));
        Try(() => BootProbe.SetReopen(false));
        Try(() => Integration.SetCommandLine(false));
        Try(UpdateHistoryService.RemoveTask);
        Try(Integration.RemoveOtherChannelEntries);
        s.UpdateHistoryDaily = false;
        s.UpdateHistoryTaskFor = null;
        Try(ScheduledUpdateCheck.RemoveTask);
        s.ScheduledUpdateCheck = false;
        s.ScheduledUpdateTaskFor = null;
        s.ScheduledUpdateStart = null;
        s.CleanOnStartup = false;
        s.StartWithWindows = false;
        s.RecycleBinMenu = false;
        bool left = false;
        foreach (var schedule in s.Schedules.ToList())
        {
            if (schedule.AsAdmin && !Elevation.IsAdministrator) { left = true; continue; }
            Try(() => ScheduledCleaning.Unregister(schedule));
            s.Schedules.Remove(schedule);
        }
        if (Elevation.IsAdministrator)
        {
            Try(DeleteScheduledTasks); // also the Task Scheduler folders
            Try(DriverTools.RemoveSafeModeStart);
            Try(TaskManagerTools.RemoveReplacement);
        }
        s.Save();
        ActivityLog.Write("Settings", "Removed Kodiak Cleaner's Windows changes before uninstalling" + (left ? " (administrator schedules kept)" : ""));
        return left;
    }

    private static bool Ask(DataFolders data)
    {
        ThemeManager.Apply();
        return Dialogs.Choose(MessageKind.Question, "Remove Backups, Logs and Reports Too?",
            $"{AppInfo.Name} is being removed. Its backups, activity logs and reports are in:\n\n{data.Root}\n\n" +
            "Delete them as well, so nothing is left behind?",
            "Registry backups let you undo registry fixes. Keep them if you might still need them.",
            new[] { "Delete Them", "Keep Them" }, defaultButton: 1, cancelButton: 1) == 0;
    }

    /// <summary>Deletes every task in Task Scheduler's Kodiak Cleaner folders (this channel's and any earlier channel's), then the folders.</summary>
    private static void DeleteScheduledTasks()
    {
        foreach (var id in AppInfo.OtherChannels.Select(AppInfo.IdFor).Prepend(AppInfo.Id))
            Try(() => DeleteScheduledTasks(id));
    }

    private static void DeleteScheduledTasks(string id)
    {
        var type = Type.GetTypeFromProgID("Schedule.Service");
        if (type is null) return;
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        dynamic root = service.GetFolder("\\");
        dynamic folder;
        try { folder = service.GetFolder("\\" + id); }
        catch (System.Runtime.InteropServices.COMException) { return; } // no folder: nothing was scheduled
        foreach (dynamic task in folder.GetTasks(1)) // 1 = include hidden tasks
            folder.DeleteTask(task.Name, 0);
        root.DeleteFolder(id, 0);
    }

    /// <summary>
    /// Cleanup is best effort: whatever goes wrong (a missing Task Scheduler, a locked file), it must never show an error
    /// or stop Windows from removing Kodiak Cleaner, so every exception is swallowed here.
    /// </summary>
    private static void Try(Action a)
    {
        try { a(); }
        catch (Exception) { }
    }
}
