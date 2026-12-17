using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Make a New Kit Automatically (Ted, 2026-12-17: "we should be able to set a direct backup"; off by default): a Windows task starts
/// Kodiak Cleaner with <see cref="Arg"/> every week, 2 weeks or month. It opens no window: it makes a Move to a New PC kit in the
/// Save Kits To folder, keeps the newest few there, and closes again. It runs without administrator rights, so Wi-Fi passwords are
/// left out of automatic kits (Windows only shares them with an administrator); the networks themselves are still in them. The
/// system tray speaks up only when a kit couldn't be made. An open copy makes the kit instead.
/// </summary>
public static class MoveKitSchedule
{
    public const string Arg = "/movekit";
    public const int Hour = 12;

    private static string TaskNameFor(string id) => $@"{id}\Move to a New PC Kit";

    /// <summary>Turns the task on (made again with the current choice) or off. Throws InvalidOperationException with Windows' message.</summary>
    public static void Set(MoveKitEvery every)
    {
        var s = Settings.Current;
        if (every == MoveKitEvery.Off) { RemoveTask(); s.MoveKitTaskFor = null; }
        else
        {
            if (string.IsNullOrEmpty(s.MoveKitFolder)) throw new InvalidOperationException("Choose where kits are saved first.");
            s.MoveKitEvery = every;
            RegisterTask();
        }
        s.MoveKitEvery = every;
        s.Save();
        ActivityLog.Write("Move to a New PC", every == MoveKitEvery.Off ? "Automatic kit turned off"
            : $"Automatic kit turned on ({MoveKit.EveryOptions.First(o => o.Every == every).Label.ToLowerInvariant()}, saved to {s.MoveKitFolder})");
    }

    public static void RemoveTask()
    {
        foreach (var id in AppInfo.OtherChannels.Select(AppInfo.IdFor).Prepend(AppInfo.Id))
            Integration.RunSchtasks($"/Delete /TN \"{TaskNameFor(id)}\" /F", ignoreErrors: true);
    }

    /// <summary>At startup: a copy that moved (portable) or was updated to a new folder points the task at itself again.</summary>
    public static void SyncTask()
    {
        var s = Settings.Current;
        if (s.MoveKitEvery == MoveKitEvery.Off || string.IsNullOrEmpty(s.MoveKitFolder) ||
            string.Equals(s.MoveKitTaskFor, Integration.LaunchPath, StringComparison.OrdinalIgnoreCase)) return;
        RegisterTask();
        s.Save();
    }

    private static void RegisterTask()
    {
        var s = Settings.Current;
        var start = Core.Updates.UpdateTaskSchedule.FirstRun(DateTime.Now, Hour);
        var xml = TaskXml(Integration.LaunchPath, Arg, WindowsIdentity.GetCurrent().Name, start, (int)s.MoveKitEvery);
        var file = Path.Combine(Path.GetTempPath(), $"kodiakcleaner-movekit-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            Integration.RunSchtasks($"/Create /TN \"{TaskNameFor(AppInfo.Id)}\" /XML \"{file}\" /F", ignoreErrors: false);
            s.MoveKitTaskFor = Integration.LaunchPath;
        }
        finally
        {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    /// <summary>As this user, without administrator rights; when the PC was off at that time it runs as soon as it can.</summary>
    public static string TaskXml(string exe, string arguments, string user, DateTime start, int days) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>{SecurityElement.Escape($"Starts {AppInfo.Name} without a window to save a Move to a New PC kit. Turn it off in {AppInfo.Name} on the Move to a New PC page.")}</Description></RegistrationInfo>
          <Triggers>
            <CalendarTrigger><StartBoundary>{start:yyyy-MM-ddTHH:mm:ss}</StartBoundary><Enabled>true</Enabled><ScheduleByDay><DaysInterval>{Math.Max(1, days)}</DaysInterval></ScheduleByDay></CalendarTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author"><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <StartWhenAvailable>true</StartWhenAvailable>
            <AllowStartOnDemand>true</AllowStartOnDemand>
            <ExecutionTimeLimit>PT1H</ExecutionTimeLimit>
            <Priority>7</Priority>
          </Settings>
          <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{SecurityElement.Escape(arguments)}</Arguments></Exec></Actions>
        </Task>
        """;

    /// <summary>The automatic kit's choices: passwords only when this copy is an administrator (a task never is).</summary>
    public static MoveKitOptions Options(Settings s, bool admin) => new(s.MoveKitPasswords && admin, s.MoveKitKey, s.MoveKitKodiak);

    /// <summary>Makes the kit in the Save Kits To folder; returns the notice to show (only when it failed), else null.</summary>
    public static string? MakeNow(Action<string>? step = null)
    {
        var s = Settings.Current;
        if (string.IsNullOrEmpty(s.MoveKitFolder))
            return Record(s, "No kit was made: choose where kits are saved on the Move to a New PC page.");
        try
        {
            var made = MoveKitBuilder.MakeInFolder(s.MoveKitFolder, s.MoveKitKeep, Options(s, Elevation.IsAdministrator), step: step);
            Record(s, made.Summary);
            ActivityLog.Write("Move to a New PC", $"Automatic kit: {made.Wifi} Wi-Fi networks, {made.Programs} programs, {made.BackupFiles} backup files, saved to {made.Path}");
            ToolReports.Save("Move to a New PC", "Automatic Kit", made.ReportLines("automatically"));
            s.Save();
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Record(s, $"The automatic Move to a New PC kit couldn't be saved in {s.MoveKitFolder}: {e.Message}");
        }
    }

    private static string Record(Settings s, string text)
    {
        s.MoveKitLast = $"{DateTime.Now:g}: {text}";
        s.Save();
        ActivityLog.Write("Move to a New PC", text);
        return text;
    }

    /// <summary>Started by the task with no Kodiak Cleaner open; returns the tray notice (a failure), or null to just close.</summary>
    public static string? RunFromTask()
    {
        if (SingleInstance.IsRunning && SingleInstance.Send(new[] { Arg }) != SingleInstance.HandOff.Declined) return null;
        return MakeNow();
    }

    /// <summary>The task ran while Kodiak Cleaner was open: this copy makes the kit in the background.</summary>
    public static async Task RunInOpenCopyAsync(Action<string> notify)
    {
        var notice = await Task.Run(() => MakeNow());
        if (notice is not null) notify(notice);
    }
}
