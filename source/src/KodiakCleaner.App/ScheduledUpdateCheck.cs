using System.IO;
using System.Net.Http;
using System.Security;
using System.Security.Principal;
using System.Text;
using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Scheduled Update Check (Ted, 2026-12-01; off by default): a Windows task starts Kodiak Cleaner with <see cref="Arg"/> on a
/// schedule (every day to every 30 days, at the hour chosen). It opens no window: it checks the website for a new version of
/// Kodiak Cleaner itself and closes again. Update History's checks of other programs and Windows are /updatehistory's job
/// (Ted, 2026-12-05: "/kcupdate", so the app's own update isn't confused with them; /updatecheck was dropped, no alias). A new version is downloaded and installed then when Install Updates Found
/// by the Scheduled Check is on (Windows asks for permission, as for any install); otherwise Kodiak Cleaner stays in the
/// system tray and says a new version is ready. When Kodiak Cleaner is already open, that copy does the check.
/// </summary>
public static class ScheduledUpdateCheck
{
    public const string Arg = "/kcupdate";

    private static string TaskName => TaskNameFor(AppInfo.Id);
    private static string TaskNameFor(string id) => $@"{id}\Update Check";

    /// <summary>Whether this copy can check the website at all (the Microsoft Store copy is updated by the Store).</summary>
    public static bool Available => InstallKinds.ChecksForUpdates(Integration.Kind) && !Integration.IsStore;

    /// <summary>Turns the task on (made or replaced with the current schedule) or off. Throws InvalidOperationException with Windows' message.</summary>
    public static void Set(bool on)
    {
        var s = Settings.Current;
        if (on) RegisterTask();
        else
        {
            RemoveTask();
            s.ScheduledUpdateTaskFor = null;
            s.ScheduledUpdateStart = null;
        }
        s.ScheduledUpdateCheck = on;
        s.Save();
        ActivityLog.Write("Updates", on
            ? $"Scheduled update check turned on ({UpdateTaskSchedule.Options.First(o => o.Every == s.ScheduledUpdateEvery).Label.ToLowerInvariant()} at {s.ScheduledUpdateHour}:00)"
            : "Scheduled update check turned off");
    }

    /// <summary>The schedule changed: the task is made again with it (when it's on).</summary>
    public static void Reschedule()
    {
        var s = Settings.Current;
        if (s.ScheduledUpdateCheck) RegisterTask();
        s.Save();
    }

    /// <summary>Deletes the task (this channel's and an earlier channel's); for turning it off and for uninstalling.</summary>
    public static void RemoveTask()
    {
        foreach (var id in AppInfo.OtherChannels.Select(AppInfo.IdFor).Prepend(AppInfo.Id))
            Integration.RunSchtasks($"/Delete /TN \"{TaskNameFor(id)}\" /F", ignoreErrors: true);
    }

    /// <summary>At startup: a copy that moved (portable) or was updated to a new folder points the task at itself again.</summary>
    public static void SyncTask()
    {
        var s = Settings.Current;
        if (!s.ScheduledUpdateCheck || string.Equals(s.ScheduledUpdateTaskFor, Integration.LaunchPath, StringComparison.OrdinalIgnoreCase)) return;
        RegisterTask();
        s.Save();
    }

    private static void RegisterTask()
    {
        var s = Settings.Current;
        var start = UpdateTaskSchedule.FirstRun(DateTime.Now, s.ScheduledUpdateHour);
        var xml = TaskXml(Integration.LaunchPath, Arg, WindowsIdentity.GetCurrent().Name, start, s.ScheduledUpdateEvery);
        var file = Path.Combine(Path.GetTempPath(), $"kodiakcleaner-kcupdate-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            Integration.RunSchtasks($"/Create /TN \"{TaskName}\" /XML \"{file}\" /F", ignoreErrors: false);
            s.ScheduledUpdateTaskFor = Integration.LaunchPath;
            s.ScheduledUpdateStart = start;
            foreach (var c in AppInfo.OtherChannels) Integration.RunSchtasks($"/Delete /TN \"{TaskNameFor(AppInfo.IdFor(c))}\" /F", ignoreErrors: true);
        }
        finally
        {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    /// <summary>
    /// As this user, without administrator rights, only with a network connection; when the PC was off at that time it runs as
    /// soon as it can. A download can take a while on a slow connection, so it may run for 30 minutes.
    /// </summary>
    public static string TaskXml(string exe, string arguments, string user, DateTime start, UpdateTaskEvery every) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>{SecurityElement.Escape($"Starts {AppInfo.Name} without a window to check its website for a new version. Turn it off in {AppInfo.Name} under Settings > Updates.")}</Description></RegistrationInfo>
          <Triggers>
            <CalendarTrigger><StartBoundary>{start:yyyy-MM-ddTHH:mm:ss}</StartBoundary><Enabled>true</Enabled><ScheduleByDay><DaysInterval>{(int)every}</DaysInterval></ScheduleByDay></CalendarTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author"><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <StartWhenAvailable>true</StartWhenAvailable>
            <RunOnlyIfNetworkAvailable>true</RunOnlyIfNetworkAvailable>
            <AllowStartOnDemand>true</AllowStartOnDemand>
            <ExecutionTimeLimit>PT30M</ExecutionTimeLimit>
            <Priority>7</Priority>
          </Settings>
          <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{SecurityElement.Escape(arguments)}</Arguments></Exec></Actions>
        </Task>
        """;

    /// <summary>
    /// Started by the task with no Kodiak Cleaner open (an open copy gets <see cref="Arg"/> instead and runs
    /// <see cref="RunInOpenCopyAsync"/>). Returns the notice to show from the system tray when a new version is waiting, or null
    /// when Kodiak Cleaner should simply close (nothing new, the check failed, or the update was downloaded to install on exit).
    /// </summary>
    public static string? RunFromTask()
    {
        if (SingleInstance.IsRunning && SingleInstance.Send(new[] { Arg }) != SingleInstance.HandOff.Declined) return null;
        var s = Settings.Current;
        if (!Available) return null;

        // Off the UI thread: the website check and the download are async and this start has no window yet.
        var result = Task.Run(() => UpdateService.CheckAsync()).GetAwaiter().GetResult();
        ActivityLog.Write("Updates", "Scheduled check: " + result.Message);
        if (!result.Available || result.Info is not { } info) return null;
        // Nobody at the PC: Windows' permission prompt would pop up with no one to answer it and the install would quietly
        // fail, so the update waits in the system tray instead (audit, 2026-12-05).
        bool away = s.ScheduledUpdateInstall && IdleTime() >= AwayAfter;
        if (away) ActivityLog.Write("Updates", "Scheduled check: nobody has used the PC for a while, so the update waits in the system tray.");
        if (!s.ScheduledUpdateInstall || away)
            return UpdateService.CanInstall(info)
                ? $"{result.Message} Click here to install it from Settings > Updates."
                : $"{result.Message} Download it from the Kodiak Cleaner website.";
        if (!UpdateService.CanInstall(info))
            return UpdateService.NeedsSupporter
                ? UpdatePerk.FreeAvailable(result.Message, AppInfo.Name)
                : $"{result.Message} This portable copy can't update itself in its folder, so download it from the Kodiak Cleaner website.";
        try
        {
            Task.Run(() => UpdateService.DownloadAsync(info)).GetAwaiter().GetResult();
            // Installed as this copy closes, right after; nothing opens afterwards, as nothing was open before.
            UpdateService.ReopenAfterInstall = false;
            return null;
        }
        catch (Exception e) when (e is InvalidOperationException or HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException)
        {
            ActivityLog.Write("Updates", "Scheduled download failed: " + e.Message);
            return $"{AppInfo.Name} {info.Version.ToString(3)} is available, but it could not be downloaded: {e.Message}";
        }
    }

    /// <summary>No keyboard or mouse use for this long means nobody is there to answer Windows' permission prompt.</summary>
    public static readonly TimeSpan AwayAfter = TimeSpan.FromMinutes(3);

    /// <summary>How long since the keyboard or mouse was last used in this session (zero when Windows can't say).</summary>
    private static TimeSpan IdleTime()
    {
        var info = new LastInputInfo { Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
        return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time));
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size; public uint Time; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    /// <summary>The task ran while Kodiak Cleaner was open: this copy checks, and downloads the update when that's on.</summary>
    public static async Task RunInOpenCopyAsync(Action<string> notify)
    {
        var s = Settings.Current;
        if (!Available || UpdateService.PendingVersion is not null) return;
        var result = await UpdateService.CheckAsync();
        ActivityLog.Write("Updates", "Scheduled check: " + result.Message);
        if (!result.Available || result.Info is not { } info) return;
        // The open window's update banner shows it too, with its buttons (Ted, 2026-12-10); the notice from the system tray is
        // for when the window is hidden there.
        if (!s.ScheduledUpdateInstall || !UpdateService.CanInstall(info))
        {
            UpdateFlow.Current.Found(info, result.Message, asked: false);
            notify(UpdateService.CanInstall(info)
                ? $"{result.Message} Install it from Settings > Updates or About > Check for Updates."
                : $"{result.Message} Download it from the Kodiak Cleaner website.");
            return;
        }
        if (await UpdateFlow.Current.DownloadAsync(info, asked: false))
            notify($"{AppInfo.Name} {UpdateService.PendingVersion} has been downloaded and will install when you close {AppInfo.ShortName}, which then opens again.");
        else
            notify(UpdateFlow.Current.Text);
    }
}
