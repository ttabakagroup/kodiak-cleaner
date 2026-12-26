using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Updates;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One job Kodiak Cleaner does on a timer, as Settings › Advanced › Background Work lists it.</summary>
public sealed class TimedJobRow
{
    public TimedJobRow(string name, bool on, string when, string ownerName, Action open)
    {
        Name = name;
        On = on;
        State = on ? "On · " + when : "Off";
        OpenLabel = "Open " + ownerName;
        OpenCommand = new RelayCommand(open);
    }

    public string Name { get; }
    public bool On { get; }
    /// <summary>"On · Every day at 12:00 PM" or "Off".</summary>
    public string State { get; }
    public string OpenLabel { get; }
    public System.Windows.Input.ICommand OpenCommand { get; }
}

/// <summary>
/// Everything on a Timer (one job, one owner: Ted, 2026-12-26): every job Kodiak Cleaner runs by itself, in one list, A to Z. Each row
/// only reads the owner's own setting and opens the owner to change it, so there's still one switch per job, kept where the job lives.
/// </summary>
public static class TimedJobs
{
    public static List<TimedJobRow> Read(Action<string> openPage, Action<string> openSettings)
    {
        var s = Settings.Current;
        var due = s.DueTools;
        var moveKit = MoveKit.EveryOptions.FirstOrDefault(o => o.Every == s.MoveKitEvery).Label ?? "";
        var update = UpdateTaskSchedule.Options.FirstOrDefault(o => o.Every == s.ScheduledUpdateEvery).Label ?? "";
        var guarded = StartupGuard.Current.Programs.Count(b => b.Guarded);
        var rows = new List<TimedJobRow>
        {
            new("Clean When Windows Starts", s.CleanOnStartup, "at every sign-in", "Cleaning Settings", () => openSettings("cleaning")),
            new("Drive Health Scans", s.DriveScanQuick || s.DriveScanDeep, DriveHealthScanner.ScheduleText(), "Drive Health", () => openPage("drivehealth")),
            new("Hidden Activity Check", s.ResourceWatch && s.HiddenActivityAuto, "every 6 hours while Resource Watch records", "Resource Watch", () => openPage("resources")),
            new("Kodiak Cleaner Update Check", s.ScheduledUpdateCheck,
                $"{update.ToLowerInvariant()} at {DateTime.Today.AddHours(s.ScheduledUpdateHour):t}".Trim(), "Update Settings", () => openSettings("updates")),
            new("New PC Kit", s.MoveKitEvery != MoveKitEvery.Off, moveKit.ToLowerInvariant(), "Move to a New PC", () => openPage("movepc")),
            new("Scheduled Cleanings", s.Schedules.Count > 0,
                s.Schedules.Count == 1 ? s.Schedules[0].Describe() : $"{s.Schedules.Count} schedules", "Cleaner", () => openPage("cleaner")),
            new("Startup Guard", guarded > 0, $"at every sign-in, for {guarded} program{(guarded == 1 ? "" : "s")}", "Startup", () => openPage("startup")),
            new("Tools That Are Due", due.Remind || due.AutoRun,
                due.AutoRun ? "they run by themselves when due" : "a reminder when one is due", "Tools Settings", () => openSettings("tools")),
            new("Update History Check", s.UpdateHistoryDaily || s.UpdateHistoryWhileOpen,
                s.UpdateHistoryDaily ? "once a day at noon" : "while Kodiak Cleaner is open", "Update History", () => openPage("updatehistory")),
        };
        return rows.OrderBy(r => r.Name, StringComparer.CurrentCulture).ToList();
    }
}
