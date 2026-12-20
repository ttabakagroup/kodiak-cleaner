using System.IO;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// The Keep List (Ted, 2026-12-06): reads what starts with Windows from the Startup page's entries, the scheduled tasks that run at
/// sign-in or startup (not Windows' own) and the services that aren't Windows' own, and turns them off or back on. Turning off never
/// deletes: startup entries and tasks get the same switch as their pages, services go from Automatic to Manual (they no longer start
/// with Windows, but a program that needs one can still start it), with the old start type backed up to a .reg file first.
/// Every change is recorded in <see cref="KeepList"/> (when and why) and the activity log.
/// </summary>
public static class KeepListTools
{
    public static string Folder => Settings.Data.StartupHistory;

    private static KeepList? _list;
    public static KeepList Current => _list ??= KeepList.Load(Folder);

    /// <summary>Something was turned off or on, or the list changed (pages refresh their lists).</summary>
    public static event Action? Changed;

    public static void Save()
    {
        try { Current.Save(Folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ActivityLog.Write("Choose What Starts", "Couldn't save your choices: " + e.Message); }
    }

    /// <summary>
    /// Reads everything that can start with Windows. The three lists are read at the same time, away from the main thread: reading
    /// every scheduled task (each one's actions, triggers and program file) took long enough on the main thread to make the Keep List
    /// stutter as it opened (Ted, 2026-12-18).
    /// </summary>
    public static async Task<List<KeepCandidate>> ReadAsync()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var startup = Task.Run(() => StartupManager.List().Select(s => (Item: s, Program: FileIcons.ProgramOf(s.Command))).ToList());
        var tasks = Task.Run(() =>
        {
            try { return ScheduledTaskTools.ReadAll().Where(StartupHistoryStore.IsStartupTask).ToList(); }
            catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e)) { return new List<ScheduledTaskItem>(); }
        });
        var services = Task.Run(() =>
        {
            try { return ServicesViewModel.Read(); }
            // WMI can fail in many ways (a broken repository even throws TypeInitializationException); the other lists still show.
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                ActivityLog.Error("Choose What Starts", e);
                return null;
            }
        });
        await Task.WhenAll(startup, tasks, services);

        var list = new List<KeepCandidate>();
        foreach (var (s, program) in startup.Result)
            list.Add(new KeepCandidate(KeepKind.Startup, StartupRecord.KeyOf(s), s.Name, program, s.Enabled,
                IsWindowsOrOurs(program, windows)) { Handle = s });

        foreach (var t in tasks.Result)
            list.Add(new KeepCandidate(KeepKind.Task, t.TaskPath, t.Name, t.ProgramPath, t.Enabled,
                t.ProgramPath.Length > 0 && IsWindowsOrOurs(t.ProgramPath, windows)) { Handle = t });

        foreach (var s in services.Result?.Where(s => !s.IsWindows && !s.IsProtected && s.Start is not ServiceStart.Unknown) ?? [])
        {
            var on = s.Start is ServiceStart.Automatic or ServiceStart.AutomaticDelayed;
            // A Manual or Disabled service is only listed when the Keep List turned it off, so it can be turned back on.
            if (!on && Current.Latest(KeepList.IdOf(KeepKind.Service, s.Name)) is not { IsOff: true }) continue;
            list.Add(new KeepCandidate(KeepKind.Service, s.Name, s.DisplayName, s.Path, on, IsWindowsOrOurs(s.Path, windows)) { Handle = s });
        }

        // Signatures take a moment each, so they're read away from the main thread too (the stutter fix above).
        list = await Task.Run(() => list.Select(WithPublisher).ToList());

        var back = Current.Observe(list, DateTime.Now);
        foreach (var r in back) ActivityLog.Write("Choose What Starts", $"'{r.Name}' ({KeepList.KindText(r.Kind)}) turned itself back on.");
        if (back.Count > 0) Save();
        return list.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Adds who signed the program and whether it's a Kodiak app (Ted, 2026-12-20). Windows' own need neither.</summary>
    private static KeepCandidate WithPublisher(KeepCandidate c)
    {
        if (c.IsWindows || c.Program.Length == 0) return c;
        var info = ProgramPublisher.Of(c.Program);
        return c with { Publisher = info.Publisher, IsKodiak = info.IsKodiak };
    }

    /// <summary>
    /// True when a new startup entry needs no question (Ted, 2026-12-20): it's a Kodiak app, it was allowed before, or its
    /// publisher is allowed. The reason is returned for the activity log.
    /// </summary>
    public static string? AllowedWithoutAsking(StartupItem item)
    {
        var program = FileIcons.ProgramOf(item.Command);
        var info = ProgramPublisher.Of(program);
        if (info.IsKodiak) return "a Kodiak app";
        if (Current.Kept.Contains(KeepList.IdOf(KeepKind.Startup, StartupRecord.KeyOf(item)), StringComparer.OrdinalIgnoreCase)) return "allowed before";
        if (Current.IsAllowedPublisher(info.Publisher)) return "allowed publisher " + info.Publisher;
        return null;
    }

    private static bool IsWindowsOrOurs(string program, string windows) =>
        program.Length > 0 && (RightClickMenu.IsWindowsFile(program, windows) ||
                               string.Equals(Path.GetFullPath(program), Path.GetFullPath(Integration.ExePath), StringComparison.OrdinalIgnoreCase));

    /// <summary>True when changing <paramref name="c"/> needs administrator rights that this copy doesn't have.</summary>
    public static bool NeedsAdmin(KeepCandidate c) => !Elevation.IsAdministrator &&
        (c.Kind == KeepKind.Service || c.Handle is StartupItem { IsMachineWide: true });

    /// <summary>
    /// Turns the items off (recording <paramref name="why"/>) or back on. Returns one line per item that couldn't be changed; items that
    /// need administrator rights are skipped and named.
    /// </summary>
    public static async Task<List<string>> SetAsync(IReadOnlyList<KeepCandidate> items, bool on, string why, bool keep = false)
    {
        var problems = new List<string>();
        var now = DateTime.Now;
        var services = items.Where(c => c.Kind == KeepKind.Service && c.Handle is ServiceInfo).ToList();
        if (services.Count > 0 && !Elevation.IsAdministrator)
        {
            problems.AddRange(services.Select(s => $"{s.Name}: changing a service needs administrator rights."));
            services.Clear();
        }
        if (services.Count > 0)
        {
            try
            {
                RegistryBackup.SaveText(WindowsServices.Backup(services.Select(c => (((ServiceInfo)c.Handle!).Name,
                    ServicesViewModel.ReadInt(((ServiceInfo)c.Handle!).Name, "Start"), ServicesViewModel.ReadInt(((ServiceInfo)c.Handle!).Name, "DelayedAutostart")))), "Services");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                problems.Add("The services' backup couldn't be saved, so no service was changed: " + e.Message);
                services.Clear();
            }
        }

        foreach (var c in items)
        {
            string? problem = null;
            string? before = null;
            try
            {
                switch (c.Handle)
                {
                    case StartupItem s:
                        StartupManager.SetEnabled(s, on);
                        break;
                    case ScheduledTaskItem t:
                        if (!t.TrySetEnabled(on)) problem = "Windows refused the change (usually administrator rights).";
                        break;
                    case ServiceInfo s:
                        if (!services.Contains(c)) continue;
                        var to = on ? StartBack(c) : ServiceStart.Manual;
                        before = s.Start.ToString();
                        var (code, output) = await ServicesViewModel.Sc(WindowsServices.ScArgs(s.Name, to)!);
                        if (code != 0) problem = ServicesViewModel.LastLine(output, code);
                        break;
                    default:
                        continue;
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                problem = NeedsAdmin(c) || e is not IOException ? "needs administrator rights." : e.Message;
            }
            // RunOnce and policy entries have no switch: the Startup page can remove them.
            catch (InvalidOperationException e) { problem = e.Message; }
            if (problem is not null)
            {
                problems.Add($"{c.Name}: {problem}");
                continue;
            }
            if (on) Current.NoteTurnedOn(c, now, keep);
            else Current.NoteTurnedOff(c, why, now, c.Kind == KeepKind.Service ? before : null);
            ActivityLog.Write("Choose What Starts", $"Turned {(on ? "on" : "off")} '{c.Name}' ({c.KindText}){(on ? "" : ": " + why)}");
        }
        Save();
        Changed?.Invoke();
        return problems;
    }

    /// <summary>A service's start type before the Keep List turned it off; Automatic when it isn't known.</summary>
    private static ServiceStart StartBack(KeepCandidate c) =>
        Current.Latest(c.Id)?.StartBefore is { } text && Enum.TryParse<ServiceStart>(text, out var s) &&
        s is ServiceStart.Automatic or ServiceStart.AutomaticDelayed ? s : ServiceStart.Automatic;

    /// <summary>Keeps or stops keeping one item.</summary>
    /// <summary>Allows (or stops allowing) everything signed by <paramref name="publisher"/> (Ted, 2026-12-20).</summary>
    public static void AllowPublisher(string publisher, bool allow)
    {
        if (!Current.AllowPublisher(publisher, allow, DateTime.Now)) return;
        ActivityLog.Write("Choose What Starts", $"{(allow ? "Allowed publisher" : "No longer allowed publisher")} '{publisher.Trim()}'");
        Save();
        Changed?.Invoke();
    }

    public static void Keep(KeepCandidate c, bool keep)
    {
        Current.Keep(c, keep, DateTime.Now);
        ActivityLog.Write("Choose What Starts", $"{(keep ? "Allowed" : "No longer allowed")} '{c.Name}' ({c.KindText})");
        Save();
    }

    /// <summary>The one button: turns off everything that starts with Windows and isn't kept. Asks first, naming them.</summary>
    public static async Task<bool> TurnOffNotKeptAsync(IReadOnlyList<KeepCandidate> all, System.Windows.Window? owner = null)
    {
        var off = Current.ToTurnOff(all);
        if (off.Count == 0)
        {
            Dialogs.Info("Everything that starts with Windows is Allowed, watched by Startup Guard or part of Windows, so there's nothing to turn off.", "Choose What Starts");
            return false;
        }
        var names = string.Join("\n", off.Take(25).Select(c => $"• {c.Name} ({c.KindText})")) + (off.Count > 25 ? $"\n… and {off.Count - 25} more" : "");
        if (!Dialogs.Confirm($"Turn off {(off.Count == 1 ? "1 item that isn't" : $"{off.Count} items that aren't")} ticked Allowed?\n\n{names}\n\n" +
                             "Nothing is deleted: each one is turned off and recorded with the date and why, so you can turn it back on from " +
                             "Choose What Starts any time. Services are set to Manual, so a program that needs one can still start it.",
                "Turn Off the Rest")) return false;
        var problems = await SetAsync(off, false, KeepList.WhyNotKept);
        if (problems.Count > 0)
        {
            var admin = problems.Count(p => p.Contains("administrator", StringComparison.OrdinalIgnoreCase));
            if (admin > 0 && !Elevation.IsAdministrator)
                Elevation.OfferRestart($"{admin} item{(admin == 1 ? " needs" : "s need")} administrator rights to turn off (services and startup entries for all users).");
            else Dialogs.Error($"{problems.Count} of {off.Count} couldn't be turned off:\n\n" + string.Join("\n", problems.Take(15)));
        }
        return true;
    }
}
