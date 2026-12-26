using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Stop It Coming Back (Ted, 2026-12-18: "detect multiple entries that started up in the past" and "two ways to disable something
/// that keeps popping up ... such as Microsoft OneDrive"). Groups every startup entry and startup task, now and in Startup History,
/// by the program it starts. A blocked program is stopped two ways: Keep It Turned Off (Windows' own switch on every entry, its
/// startup tasks off, a Store app's task "turned off by you"), and Startup Guard, a task that starts Kodiak Cleaner without a window
/// at every sign-in (and again three minutes later) to turn it off again wherever it put itself back. Blocks live in
/// Backups\Startup History\blocked.json; every change is backed up, logged and in a report.
/// </summary>
public static class StartupGuard
{
    public const string Arg = StartupBlocks.GuardArg;

    public static string Folder => Settings.Data.StartupHistory;

    private static StartupBlocks? _blocks;
    public static StartupBlocks Current => _blocks ??= StartupBlocks.Load(Folder);

    /// <summary>Something was blocked, let go or stopped again (the Startup page refreshes).</summary>
    public static event Action? Changed;

    public static void Save()
    {
        try { Current.Save(Folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ActivityLog.Write("Startup Guard", "Couldn't save the blocked list: " + e.Message); }
    }

    /// <summary>Reads again from disk (the sign-in run, or another copy changed it).</summary>
    public static void Reload() => _blocks = StartupBlocks.Load(Folder);

    private static string TaskNameFor(string id) => $@"{id}\Startup Guard";

    // ---- Reading ----

    /// <summary>
    /// Everything that starts with Windows now: startup entries (Run, Startup folders, RunOnce, policies, Store apps) and scheduled
    /// tasks that run at sign-in or startup, each with the program it runs. Records them in Startup History as the Startup page does.
    /// Both are read away from the calling thread (reading every scheduled task made windows stutter, Ted 2026-12-18) and recorded on it.
    /// </summary>
    public static async Task<List<(StartupItem Item, string Program, object? Handle)>> ReadCurrentAsync(List<StartupItem>? entries = null)
    {
        var read = entries is null ? Task.Run(StartupManager.List) : Task.FromResult(entries);
        var tasks = Task.Run(() =>
        {
            try { return ScheduledTaskTools.ReadAll(); }
            catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e)) { return null; }
        });
        await Task.WhenAll(read, tasks);
        return Combine(read.Result, tasks.Result);
    }

    /// <summary>The same, all on this thread.</summary>
    public static List<(StartupItem Item, string Program, object? Handle)> ReadCurrent(List<StartupItem>? entries = null)
    {
        entries ??= StartupManager.List();
        List<ScheduledTaskItem>? tasks = null;
        try { tasks = ScheduledTaskTools.ReadAll(); }
        catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e)) { }
        return Combine(entries, tasks);
    }

    /// <summary>Records what was read in Startup History and lists it; <paramref name="tasks"/> is null when they couldn't be read.</summary>
    private static List<(StartupItem Item, string Program, object? Handle)> Combine(List<StartupItem> entries, List<ScheduledTaskItem>? tasks)
    {
        StartupHistoryStore.Record(entries);
        var list = entries.Select(e => (e, ProgramOf(e), (object?)e)).ToList();
        if (tasks is null) return list;
        StartupHistoryStore.RecordTasks(tasks);
        foreach (var t in tasks.Where(StartupHistoryStore.IsStartupTask))
            list.Add((StartupHistoryStore.ItemOf(t), t.ProgramPath, t));
        return list;
    }

    /// <summary>
    /// Choose What Starts (Ted, 2026-12-19): groups the window's startup entries and startup tasks by program, with Startup History,
    /// without reading them a second time.
    /// </summary>
    public static List<StartupProgram> GroupOf(IEnumerable<KeepCandidate> items)
    {
        var list = items.ToList();
        var entries = list.Select(c => c.Handle).OfType<StartupItem>().ToList();
        var tasks = list.Select(c => c.Handle).OfType<ScheduledTaskItem>().ToList();
        return StartupGroups.Group(Combine(entries, tasks), StartupHistoryStore.Current.Records);
    }

    /// <summary>The Startup History key of a Choose What Starts row (null for a service), which is also its place's key in a group.</summary>
    public static string? PlaceKeyOf(KeepCandidate c) => c.Handle switch
    {
        StartupItem s => StartupRecord.KeyOf(s),
        ScheduledTaskItem t => StartupRecord.KeyOf(StartupHistoryStore.ItemOf(t)),
        _ => null,
    };

    /// <summary>Every program that starts with Windows now or did before, grouped, A to Z.</summary>
    public static async Task<List<StartupProgram>> ReadProgramsAsync()
    {
        var current = await ReadCurrentAsync();
        return StartupGroups.Group(current, StartupHistoryStore.Current.Records);
    }

    /// <summary>
    /// The block that covers a startup entry, or null. Tell Me About New Startup Programs asks this first, so a program Startup Guard
    /// already keeps off is stopped again quietly instead of popping up as new (one job, one owner: Ted, 2026-12-26).
    /// </summary>
    public static BlockedProgram? BlockFor(StartupItem item) =>
        Current.Programs.Count == 0 ? null : Current.Match(StartupRecord.KeyOf(item), ProgramOf(item));

    private static string ProgramOf(StartupItem item)
    {
        if (item.Source == StartupSource.StoreApp) return "";
        try
        {
            var program = FileIcons.ProgramOf(item.Command);
            if (program.Length == 0) program = StartupBlocks.ProgramFromCommand(item.Command);
            return program.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShellLink.TargetOf(program) : program;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.COMException) { return ""; }
    }

    // ---- Stopping ----

    /// <summary>What happened to one entry: done, or why not.</summary>
    public sealed record Outcome(GuardStep Step, string? Problem)
    {
        public bool Done => Problem is null;
        public string Text => $"{Step.Program.Name}: {(Step.Action == GuardAction.Remove ? "removed" : "turned off")} {Step.Place.Location} '{Step.Place.Name}'" +
                              (Problem is null ? "" : $", not done: {Problem}");
    }

    /// <summary>
    /// Blocks the programs and stops every entry they have now (Stop It Coming Back). <paramref name="way"/> says whether Startup Guard
    /// keeps watching; the task is made or removed to match.
    /// </summary>
    public static List<Outcome> Block(IReadOnlyList<StartupProgram> programs, BlockWay way, bool remove, bool closeIfRunning)
    {
        var now = DateTime.Now;
        foreach (var p in programs)
        {
            Current.Block(p, way, remove, closeIfRunning, now);
            ActivityLog.Write("Startup Guard", $"Blocked '{p.Name}' ({Current.Find(p.GroupKey)!.WayText}{(remove ? ", entries removed" : "")}{(closeIfRunning ? ", closed if it starts" : "")})");
        }
        Save();
        var outcomes = Run(Current.Plan(programs.SelectMany(p => p.Now), guardOnly: false));
        if (closeIfRunning) foreach (var p in programs) Close(Current.Find(p.GroupKey)!);
        SyncTaskNow();
        Report("Startup Guard", outcomes, programs.Select(p => p.Name));
        Changed?.Invoke();
        return outcomes;
    }

    /// <summary>
    /// Lets the programs start with Windows again: the block goes and the entries Kodiak Cleaner turned off are turned back on.
    /// Removed entries can be put back from Startup History. Returns the problems.
    /// </summary>
    public static List<string> Unblock(IReadOnlyList<StartupProgram> programs)
    {
        var problems = new List<string>();
        foreach (var p in programs)
        {
            Current.Unblock(p.GroupKey);
            foreach (var place in p.Now.Where(x => !x.On))
            {
                try
                {
                    switch (place.Handle)
                    {
                        case StartupItem s when s.CanTurnOff: StartupManager.SetEnabled(s, true); break;
                        case ScheduledTaskItem t: if (!t.TrySetEnabled(true)) problems.Add($"{place.Name}: Windows refused (usually administrator rights)."); break;
                    }
                }
                catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException or InvalidOperationException)
                {
                    problems.Add($"{place.Name}: {(e is IOException or InvalidOperationException ? e.Message : "needs administrator rights.")}");
                }
            }
            ActivityLog.Write("Startup Guard", $"Let '{p.Name}' start with Windows again");
        }
        Save();
        SyncTaskNow();
        ToolReports.Save("Startup", "Let It Start Again", programs.Select(p => $"Let {p.Name} start with Windows again.").Concat(problems).ToList());
        Changed?.Invoke();
        return problems;
    }

    /// <summary>Carries out the steps: turns entries off or removes them (backed up), noting each in Startup History and the log.</summary>
    private static List<Outcome> Run(IEnumerable<GuardStep> steps)
    {
        var outcomes = new List<Outcome>();
        foreach (var step in steps)
        {
            string? problem = null;
            try
            {
                switch (step.Place.Handle)
                {
                    case StartupItem s when step.Action == GuardAction.Remove:
                        var backup = StartupManager.Delete(s);
                        StartupHistoryStore.Removed(s, backup);
                        break;
                    case StartupItem s:
                        StartupManager.SetEnabled(s, false);
                        break;
                    case ScheduledTaskItem t when step.Action == GuardAction.Remove:
                        problem = ScheduledTaskTools.Delete(t);
                        break;
                    case ScheduledTaskItem t:
                        if (!t.TrySetEnabled(false)) problem = "Windows refused the change (usually administrator rights).";
                        break;
                    default:
                        continue;
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or SecurityException)
            {
                problem = "needs administrator rights.";
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or OperationCanceledException)
            {
                problem = e.Message;
            }
            var outcome = new Outcome(step, problem);
            ActivityLog.Write("Startup Guard", outcome.Text);
            outcomes.Add(outcome);
        }
        return outcomes;
    }

    /// <summary>Closes the blocked program if it is running (Close It If It Starts Anyway). Never a Windows program.</summary>
    private static int Close(BlockedProgram b)
    {
        if (!b.CloseIfRunning || b.Exe.Length == 0) return 0;
        var closed = 0;
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(b.Exe)))
        {
            try
            {
                var path = p.MainModule?.FileName ?? "";
                if (path.Length == 0 || path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) continue;
                if (p.SessionId != Process.GetCurrentProcess().SessionId) continue;
                if (!p.CloseMainWindow() || !p.WaitForExit(3000)) p.Kill();
                closed++;
                ActivityLog.Write("Startup Guard", $"Closed {b.Exe} (it started anyway)");
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
            finally { p.Dispose(); }
        }
        return closed;
    }

    /// <summary>
    /// The guard's own look: blocked programs that put themselves back are stopped again. <paramref name="signIn"/> is the sign-in
    /// run (only programs Startup Guard watches); the Startup page's look covers all blocked ones. Returns the tray notice, or null.
    /// </summary>
    public static async Task<string?> EnforceAsync(bool signIn, List<StartupItem>? entries = null) =>
        Current.Programs.Count == 0 ? null : EnforceOn(signIn, await ReadCurrentAsync(entries));

    /// <summary>The same, all on this thread.</summary>
    public static string? Enforce(bool signIn, List<StartupItem>? entries = null) =>
        Current.Programs.Count == 0 ? null : EnforceOn(signIn, ReadCurrent(entries));

    private static string? EnforceOn(bool signIn, List<(StartupItem Item, string Program, object? Handle)> current)
    {
        var places = StartupGroups.Group(current, Array.Empty<StartupRecord>()).SelectMany(g => g.Now);
        var outcomes = Run(Current.Plan(places, guardOnly: signIn));
        var now = DateTime.Now;
        // Once per program per look, however many places it had put itself back in.
        foreach (var g in outcomes.Where(o => o.Done).GroupBy(o => o.Step.Program))
            StartupBlocks.NoteStopped(g.Key, string.Join(", ", g.Select(o => $"{o.Step.Place.Location} '{o.Step.Place.Name}'")), now);
        var closed = signIn ? Current.Programs.Where(b => b.Guarded).Sum(Close) : 0;
        if (signIn)
        {
            Current.GuardLastRan = now;
            Current.GuardLastResult = outcomes.Count == 0 && closed == 0 ? "Nothing had come back."
                : $"Stopped {outcomes.Count(o => o.Done)} entr{(outcomes.Count(o => o.Done) == 1 ? "y" : "ies")}" +
                  (outcomes.Any(o => !o.Done) ? $", {outcomes.Count(o => !o.Done)} couldn't be changed" : "") +
                  (closed > 0 ? $", closed {closed} program{(closed == 1 ? "" : "s")}" : "") + ".";
        }
        Save();
        if (outcomes.Count > 0) Report(signIn ? "Startup Guard" : "Stopped Again", outcomes, Array.Empty<string>());
        if (outcomes.Any(o => o.Done)) Changed?.Invoke();
        var done = outcomes.Where(o => o.Done).Select(o => o.Step).ToList();
        return Current.Tell ? StartupBlocks.Notice(done) : null;
    }

    private static void Report(string title, List<Outcome> outcomes, IEnumerable<string> blocked)
    {
        var lines = blocked.Select(n => $"Blocked {n}.").ToList();
        lines.AddRange(outcomes.Count == 0 ? new[] { "No startup entries needed changing." } : outcomes.Select(o => o.Text));
        ToolReports.Save("Startup", title, lines);
    }

    // ---- The sign-in task ----

    /// <summary>True when the Startup Guard task is there for this copy.</summary>
    public static bool TaskExists() => Integration.RunSchtasks($"/Query /TN \"{TaskNameFor(AppInfo.Id)}\"", ignoreErrors: true) == 0;

    /// <summary>Makes the task when a block needs it, removes it when none does. Problems go to the log.</summary>
    public static void SyncTaskNow()
    {
        try
        {
            if (Current.NeedsGuard) RegisterTask();
            else if (Settings.Current.StartupGuardTaskFor is not null)
            {
                RemoveTask();
                Settings.Current.Save();
                ActivityLog.Write("Startup Guard", "Sign-in task removed (nothing left for it to watch)");
            }
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            ActivityLog.Write("Startup Guard", "The sign-in task couldn't be set up: " + e.Message);
        }
    }

    /// <summary>At start (Integration.SyncAll): a copy that moved or was updated points the task at itself again.</summary>
    public static void SyncTask()
    {
        if (!Current.NeedsGuard) return;
        var s = Settings.Current;
        if (string.Equals(s.StartupGuardTaskFor, Integration.LaunchPath, StringComparison.OrdinalIgnoreCase)) return;
        RegisterTask();
    }

    public static void RemoveTask()
    {
        foreach (var id in AppInfo.OtherChannels.Select(AppInfo.IdFor).Prepend(AppInfo.Id))
            Integration.RunSchtasks($"/Delete /TN \"{TaskNameFor(id)}\" /F", ignoreErrors: true);
        Settings.Current.StartupGuardTaskFor = null;
    }

    private static void RegisterTask()
    {
        var xml = TaskXml(Integration.LaunchPath, Arg, WindowsIdentity.GetCurrent().Name, Elevation.IsAdministrator,
            $"Starts {AppInfo.Name} without a window when you sign in to turn off programs you stopped from starting with Windows, if they put " +
            $"themselves back. Change it in {AppInfo.Name} > Startup > Choose What Starts.");
        var file = Path.Combine(Path.GetTempPath(), $"kodiakcleaner-guard-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            Integration.RunSchtasks($"/Create /TN \"{TaskNameFor(AppInfo.Id)}\" /XML \"{file}\" /F", ignoreErrors: false);
            Settings.Current.StartupGuardTaskFor = Integration.LaunchPath;
            Settings.Current.Save();
            ActivityLog.Write("Startup Guard", "Sign-in task set up");
        }
        finally
        {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    /// <summary>
    /// At this user's sign-in, and again three minutes later (programs often put themselves back as they start). An administrator's
    /// copy makes it run with full rights, so entries for everyone on the PC can be turned off too.
    /// </summary>
    public static string TaskXml(string exe, string arguments, string user, bool highest, string description) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>{SecurityElement.Escape(description)}</Description></RegistrationInfo>
          <Triggers>
            <LogonTrigger><Enabled>true</Enabled><UserId>{SecurityElement.Escape(user)}</UserId></LogonTrigger>
            <LogonTrigger><Enabled>true</Enabled><UserId>{SecurityElement.Escape(user)}</UserId><Delay>PT3M</Delay></LogonTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author"><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>{(highest ? "HighestAvailable" : "LeastPrivilege")}</RunLevel></Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <AllowStartOnDemand>true</AllowStartOnDemand>
            <ExecutionTimeLimit>PT10M</ExecutionTimeLimit>
            <Priority>7</Priority>
          </Settings>
          <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{SecurityElement.Escape(arguments)}</Arguments></Exec></Actions>
        </Task>
        """;

    /// <summary>Started by the task with no Kodiak Cleaner open; returns the tray notice (something was stopped), or null to just close.</summary>
    public static string? RunFromTask()
    {
        if (SingleInstance.IsRunning && SingleInstance.Send(new[] { Arg }) != SingleInstance.HandOff.Declined) return null;
        Reload();
        return Enforce(signIn: true);
    }

    /// <summary>The task ran while Kodiak Cleaner was open: this copy does the look.</summary>
    public static async Task RunInOpenCopyAsync(Action<string> notify)
    {
        Reload();
        var notice = await EnforceAsync(signIn: true);
        if (notice is not null) notify(notice);
    }
}
