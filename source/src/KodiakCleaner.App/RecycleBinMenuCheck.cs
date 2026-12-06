using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Puts the Recycle Bin menu entry back while Kodiak Cleaner is closed (Ted, 2026-12-06). On Ted's PC something outside Kodiak
/// Cleaner keeps removing both the per-user and the machine-wide entry, mostly in the minutes after an update, when Kodiak
/// Cleaner isn't running to notice (<see cref="RecycleBinMenuWatch"/> only works while it runs). Two quiet checks run
/// <see cref="Arg"/>, which opens no window, puts the entry back only when the setting is on and the entry is missing, logs
/// it, and exits:
/// <list type="bullet">
/// <item>a Task Scheduler task at sign-in (a minute after), made while the setting is on and removed when it's turned off;</item>
/// <item>three minutes after an in-app update, from the same hidden command line that installs it (<see cref="AfterUpdateArg"/>).</item>
/// </list>
/// </summary>
public static class RecycleBinMenuCheck
{
    public const string Arg = "/kcmenu";
    public const string AfterUpdateArg = "/afterupdate";

    private static string TaskName => TaskNameFor(AppInfo.Id);
    private static string TaskNameFor(string id) => $@"{id}\Recycle Bin Menu";

    /// <summary>Called before WPF starts. True when this start was the check (it has run and Kodiak Cleaner should exit).</summary>
    public static bool TryRun(string[] args)
    {
        if (args.Length == 0 || !args[0].Equals(Arg, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            Settings.Load();
            if (Settings.LoadProblem is not null || !Settings.Current.RecycleBinMenu) return true;
            bool userMissing = !Integration.RecycleBinMenuExists();
            bool machineMissing = Integration.Kind == InstallKind.Installed && Elevation.IsAdministrator && !Integration.MachineRecycleBinMenuExists();
            if (!userMissing && !machineMissing) return true;
            var when = args.Any(a => a.Equals(AfterUpdateArg, StringComparison.OrdinalIgnoreCase)) ? "three minutes after an update" : "at sign-in";
            ActivityLog.Write("Windows", $"The Recycle Bin menu entry was removed by another program while {AppInfo.Name} was closed; found {when}.");
            Integration.SetRecycleBinMenu(true, "put back " + when);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            ActivityLog.Write("Windows", "The Recycle Bin menu entry couldn't be checked: " + e.Message);
        }
        return true;
    }

    /// <summary>Makes the sign-in task while the setting is on (once; an existing task is kept) and removes it when it's off.</summary>
    public static void SyncTask(bool on)
    {
        if (!on)
        {
            foreach (var id in AppInfo.OtherChannels.Select(AppInfo.IdFor).Prepend(AppInfo.Id))
                Integration.RunSchtasks($"/Delete /TN \"{TaskNameFor(id)}\" /F", ignoreErrors: true);
            return;
        }
        if (Integration.RunSchtasks($"/Query /TN \"{TaskName}\"", ignoreErrors: true) == 0) return;
        var user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Puts {SecurityElement.Escape(AppInfo.Name)}'s entry back on the Recycle Bin's right-click menu at sign-in if another program removed it. Turn the entry off in {SecurityElement.Escape(AppInfo.Name)} Settings to remove this task.</Description></RegistrationInfo>
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT1M</Delay></LogonTrigger></Triggers>
              <Principals>
                <Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <ExecutionTimeLimit>PT2M</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(Integration.LaunchPath)}</Command><Arguments>{Arg}</Arguments></Exec></Actions>
            </Task>
            """;
        var file = Path.Combine(Path.GetTempPath(), $"kodiakcleaner-kcmenu-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            Integration.RunSchtasks($"/Create /TN \"{TaskName}\" /XML \"{file}\" /F", ignoreErrors: true);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
