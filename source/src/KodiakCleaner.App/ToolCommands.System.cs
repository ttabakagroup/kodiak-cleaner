using System.IO;
using System.Security;
using Microsoft.Win32;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Programs;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>Tool commands for Windows' own lists: Startup, Services, Scheduled Tasks, Privacy Switches, Right-Click Menu, Fonts, Hosts, System Restore, Apps.</summary>
public static partial class Cli
{
    // ---------- Startup ----------

    private static int Startup(ToolArgs t)
    {
        var action = t.Action("list", "list", "on", "off", "remove");
        var items = StartupManager.List();
        StartupHistoryStore.Record(items);
        if (action == "list")
            return Table(t, new[] { "Name", "State", "Where", "Command" },
                items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(i => Row(i.Name, OnOff(i.Enabled) + (i.FileMissing ? ", Program Missing" : ""), i.Location, i.Command)),
                "Nothing starts with Windows.");
        var target = string.Join(" ", t.Targets(action));
        if (target.Length == 0) return Fail(BadArgs, $"Name the entry: /startup {action} \"Entry Name\".");
        var (item, code) = FindOne(items, target, i => new[] { i.Name }, i => $"{i.Name} ({i.Location})", "startup entry");
        if (item is null) return code;
        if (item.IsMachineWide && !Elevation.IsAdministrator) return NeedsAdmin($"Changing '{item.Name}' (it starts for every account)");
        try
        {
            if (action == "remove")
            {
                var backup = StartupManager.Delete(item);
                StartupHistoryStore.Removed(item, backup);
                ActivityLog.Write("Startup", $"Removed '{item.Name}' from the command line. Backup: {backup}");
                Output.Line($"Removed '{item.Name}' from startup. Backup: {backup}");
                Output.Line("If the program has its own \"Start with Windows\" setting, turn that off too, or it may put the entry back.");
                return Ok;
            }
            var on = action == "on";
            if (item.Enabled == on) { Output.Line($"'{item.Name}' is already {(on ? "on" : "off")}."); return Ok; }
            StartupManager.SetEnabled(item, on);
            ActivityLog.Write("Startup", $"Turned {(on ? "on" : "off")} '{item.Name}' from the command line");
            Output.Line($"Turned {(on ? "on" : "off")} '{item.Name}'.");
            return Ok;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException) { return NeedsAdmin($"Changing '{item.Name}'"); }
        catch (Exception e) when (e is IOException or OperationCanceledException or InvalidOperationException) { return Fail(Partly, $"'{item.Name}' couldn't be changed: {e.Message}"); }
    }

    // ---------- Services ----------

    private static int Services(ToolArgs t)
    {
        var action = t.Action("list", "list", "restart", "set", "start", "stop");
        List<ServiceInfo> all;
        try { all = ServicesViewModel.Read(); }
        catch (Exception e) when (e is System.Management.ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return Fail(Partly, "Windows didn't list its services: " + e.Message);
        }
        if (action == "list")
            return Table(t, new[] { "Name", "Display Name", "Start Type", "State" },
                all.Where(s => t.Has("windows") || !s.IsWindows).Select(s => Row(s.Name, s.DisplayName, s.StartText, s.State)),
                "No services found.", t.Has("windows") ? null : "Windows' own services are left out; add /windows to list them too.");
        var targets = t.Targets(action);
        if (targets.Count == 0) return Fail(BadArgs, $"Name the service: /services {action} NAME.");
        ServiceStart? to = null;
        if (action == "set")
        {
            if (targets.Count < 2) return Fail(BadArgs, "Say the start type: /services set NAME automatic|delayed|manual|disabled.");
            to = targets[^1].ToLowerInvariant() switch
            {
                "automatic" or "auto" => ServiceStart.Automatic,
                "delayed" or "automaticdelayed" => ServiceStart.AutomaticDelayed,
                "manual" or "demand" => ServiceStart.Manual,
                "disabled" or "off" => ServiceStart.Disabled,
                _ => null,
            };
            if (to is null) return Fail(BadArgs, $"'{targets[^1]}' isn't a start type. Use automatic, delayed, manual or disabled.");
            targets = targets.Take(targets.Count - 1).ToList();
        }
        var (s, code) = FindOne(all, string.Join(" ", targets), x => new[] { x.Name, x.DisplayName }, x => $"{x.DisplayName} ({x.Name})", "service");
        if (s is null) return code;
        if (!Elevation.IsAdministrator) return NeedsAdmin("Changing services");
        if (action == "restart")
        {
            if (s.IsProtected) return Fail(BadArgs, WindowsServices.Refusal(s, ServiceStart.Manual)!);
            if (Wait(ServicesViewModel.RestartOne(s)) is { } problem) return Fail(Partly, $"{s.DisplayName}: {problem}");
            ActivityLog.Write("Services", $"Restarted {s.DisplayName} ({s.Name}) from the command line");
            Output.Line($"Restarted {s.DisplayName}.");
            return Ok;
        }
        if (action is "start" or "stop")
        {
            if (s.IsProtected) return Fail(BadArgs, WindowsServices.Refusal(s, ServiceStart.Manual)!);
            var (rc, output) = Wait(ServicesViewModel.Sc(action, s.Name));
            ActivityLog.Write("Services", $"{(action == "start" ? "Start" : "Stop")} {s.DisplayName} ({s.Name}) from the command line: code {rc}");
            if (rc != 0 && rc != 1056 && rc != 1062) return Fail(Partly, $"{s.DisplayName}: {ServicesViewModel.LastLine(output, rc)}");
            Output.Line($"{(action == "start" ? "Started" : "Stopped")} {s.DisplayName}.");
            return Ok;
        }
        if (WindowsServices.Refusal(s, to!.Value) is { } refusal) return Fail(BadArgs, refusal);
        if (s.Start == to) { Output.Line($"{s.DisplayName} is already {s.StartText}."); return Ok; }
        try
        {
            RegistryBackup.SaveText(WindowsServices.Backup(new[] { (s.Name, ServicesViewModel.ReadInt(s.Name, "Start"), ServicesViewModel.ReadInt(s.Name, "DelayedAutostart")) }), "Services");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Fail(Partly, "The backup couldn't be saved, so nothing was changed: " + e.Message);
        }
        var (c2, out2) = Wait(ServicesViewModel.Sc(WindowsServices.ScArgs(s.Name, to.Value)!));
        ActivityLog.Write("Services", $"{s.DisplayName} ({s.Name}): {s.StartText} -> {WindowsServices.StartText(to.Value)}, code {c2} (command line)");
        if (c2 != 0) return Fail(Partly, $"{s.DisplayName}: {ServicesViewModel.LastLine(out2, c2)}");
        Output.Line($"{s.DisplayName} now starts {WindowsServices.StartText(to.Value)}. The old start type is backed up in {Settings.Data.Registry}.");
        return Ok;
    }

    // ---------- Scheduled Tasks ----------

    private static int Tasks(ToolArgs t)
    {
        var action = t.Action("list", "list", "on", "off", "backup", "delete", "restore");
        List<ScheduledTaskItem> all;
        try { all = ScheduledTaskTools.ReadAll(); }
        catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e)) { return Fail(Partly, "Task Scheduler couldn't be read: " + e.Message); }
        if (action == "list")
            return Table(t, new[] { "Task", "State", "Next Run", "Program" },
                all.Where(x => t.Has("windows") || !x.IsWindowsTask).OrderBy(x => x.TaskPath, StringComparer.OrdinalIgnoreCase)
                    .Select(x => Row(x.TaskPath, x.Status, x.NextRun, x.Program.Length > 0 ? x.Program : x.Command)),
                "No scheduled tasks found.", t.Has("windows") ? null : "Windows' own tasks are left out; add /windows to list them too.");
        var target = string.Join(" ", t.Targets(action));
        if (target.Length == 0) return Fail(BadArgs, $"Name the task: /tasks {action} \"\\Folder\\Task\".");
        if (action == "restore")
        {
            var backups = ScheduledTaskTools.Backups.List();
            var (b, bc) = FindOne(backups.GroupBy(x => x.TaskPath, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderByDescending(x => x.SavedAt).First()),
                target, x => new[] { x.TaskPath, x.Name }, x => $"{x.TaskPath} (saved {x.SavedAt:g})", "backed-up task");
            if (b is null) return bc;
            var current = all.FirstOrDefault(x => x.TaskPath.Equals(b.TaskPath, StringComparison.OrdinalIgnoreCase));
            if (ScheduledTaskTools.Restore(b, current) is { } problem) return Fail(Partly, $"{b.TaskPath}: {problem}");
            Output.Line($"Restored {b.TaskPath} from the backup saved {b.SavedAt:g}.");
            return Ok;
        }
        var (task, code) = FindOne(all, target, x => new[] { x.TaskPath, x.Name }, x => x.TaskPath, "task");
        if (task is null) return code;
        if (task.UsesPassword && action is "backup" or "delete") Output.Line(ScheduledTaskTools.PasswordCaution);
        switch (action)
        {
            case "backup":
                if (ScheduledTaskTools.BackUp(task, ScheduledTaskBackups.Manual) is { } p1) return Fail(Partly, $"{task.TaskPath}: {p1}");
                Output.Line($"Backed up {task.TaskPath} to {ScheduledTaskTools.Backups.Folder}.");
                return Ok;
            case "delete":
                if (ScheduledTaskTools.Delete(task) is { } p2) return Fail(Partly, $"{task.TaskPath}: {p2}");
                Output.Line($"Deleted {task.TaskPath}. Its backup is in {ScheduledTaskTools.Backups.Folder}; /tasks restore puts it back.");
                return Ok;
            default:
                var on = action == "on";
                if (task.Enabled == on) { Output.Line($"{task.TaskPath} is already {(on ? "on" : "off")}."); return Ok; }
                if (!task.TrySetEnabled(on)) return NeedsAdmin($"Turning {task.TaskPath} {(on ? "on" : "off")}");
                ActivityLog.Write("Scheduled Tasks", $"Turned {(on ? "on" : "off")} {task.TaskPath} from the command line");
                Output.Line($"Turned {(on ? "on" : "off")} {task.TaskPath}.");
                return Ok;
        }
    }

    // ---------- Privacy Switches ----------

    private static int PrivacySwitchCommand(ToolArgs t)
    {
        var action = t.Action("list", "list", "on", "off");
        if (action == "list")
            return Table(t, new[] { "ID", "State", "Who", "Switch" },
                PrivacySwitches.All.Select(s => Row(s.Id, OnOff(s.IsOn(PrivacySwitchesViewModel.Read)), s.NeedsAdmin ? "Everyone" : "Just You", s.Title)),
                "No privacy switches.", "On = the private choice. Off = Windows' default. Some take effect after you sign out or restart.");
        var target = string.Join(" ", t.Targets(action));
        if (target.Length == 0) return Fail(BadArgs, $"Name the switch: /privacyswitches {action} ID (or all).");
        var on = action == "on";
        List<PrivacySwitch> chosen;
        if (target.Equals("all", StringComparison.OrdinalIgnoreCase))
            chosen = PrivacySwitches.All.Where(s => !s.NeedsAdmin || Elevation.IsAdministrator).ToList();
        else
        {
            var (one, code) = FindOne(PrivacySwitches.All, target, s => new[] { s.Id, s.Title }, s => $"{s.Id}  {s.Title}", "privacy switch");
            if (one is null) return code;
            if (one.NeedsAdmin && !Elevation.IsAdministrator) return NeedsAdmin($"{one.Title} (a Windows policy for every account)");
            chosen = new() { one };
        }
        int changed = 0, failed = 0;
        foreach (var sw in chosen)
        {
            if (sw.IsOn(PrivacySwitchesViewModel.Read) == on) continue;
            try
            {
                RegistryBackup.SaveText(PrivacySwitches.Backup(sw.Values, PrivacySwitchesViewModel.Read), "Privacy_Switches");
                foreach (var (v, data) in PrivacySwitches.Changes(sw, on))
                {
                    using var root = RegistryKey.OpenBaseKey(v.Hive, RegistryView.Registry64);
                    if (data is null)
                    {
                        using var key = root.OpenSubKey(v.SubKey, writable: true);
                        key?.DeleteValue(v.Name, throwOnMissingValue: false);
                    }
                    else
                    {
                        using var key = root.CreateSubKey(v.SubKey, writable: true);
                        key.SetValue(v.Name, data, v.Kind);
                    }
                }
                ActivityLog.Write("Privacy Switches", $"{sw.Title}: {(on ? "on" : "off (Windows' default)")} (command line)");
                Output.Line($"{sw.Title}: {(on ? "on" : "off, Windows' default")}.");
                changed++;
            }
            catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
            {
                Problem($"{sw.Title}: {e.Message}");
                Output.Line($"{sw.Title}: Windows didn't allow the change ({e.Message}).");
                failed++;
            }
        }
        if (changed == 0 && failed == 0) Output.Line("Nothing to change.");
        else Output.Line($"Each change was backed up to {Settings.Data.Registry} first. Some take effect after you sign out or restart.");
        if (target.Equals("all", StringComparison.OrdinalIgnoreCase) && !Elevation.IsAdministrator && PrivacySwitches.All.Any(s => s.NeedsAdmin))
            Output.Line("Switches for every account were left as they are: they need administrator rights.");
        return failed > 0 ? Partly : Ok;
    }

    // ---------- Right-Click Menu Cleanup ----------

    private static int RightClick(ToolArgs t)
    {
        var action = t.Action("list", "list", "on", "off");
        var all = RightClickMenu.Read(t.Has("windows") || action != "list");
        if (action == "list")
            return Table(t, new[] { "Name", "Entry Name", "State", "Kind", "Where", "Program" },
                all.Where(e => t.Has("windows") || !e.IsWindows).OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
                    .Select(e => Row(e.Title, e.EntryName, OnOff(!e.IsOff), e.KindText, e.Place, e.File)),
                "No right-click entries found.", t.Has("windows") ? null : "Windows' own entries are left out; add /windows to list them too.");
        var target = string.Join(" ", t.Targets(action));
        if (target.Length == 0) return Fail(BadArgs, $"Name the entry: /rightclick {action} \"Entry Name\".");
        var (e, code) = FindOne(all, target, x => new[] { x.Title, x.KeyName }, x => $"{x.Title} ({x.Place}, {x.KindText})", "right-click entry");
        if (e is null) return code;
        var on = action == "on";
        if (e.IsOff != on) { Output.Line($"'{e.Title}' is already {(on ? "on" : "off")}."); return Ok; }
        if (e.NeedsAdmin && !Elevation.IsAdministrator) return NeedsAdmin($"Changing '{e.Title}' (it was added for every account)");
        if (on && e.Kind == MenuEntryKind.AddOn && RightClickMenu.BlockedForEveryone(e.Clsid))
            return Fail(BadArgs, "This add-on is blocked for every account by an administrator or another program, so it stays off.");
        try
        {
            RightClickMenu.Set(e, on);
            ActivityLog.Write("Right-Click Menu", $"{e.Title} ({e.Place}): {(on ? "on" : "off")} (command line)");
            Output.Line($"Turned {(on ? "on" : "off")} '{e.Title}' ({e.Place}). The old value is backed up in {Settings.Data.Registry}. Explorer shows the change once it restarts.");
            return Ok;
        }
        catch (Exception x) when (x is SecurityException or UnauthorizedAccessException or IOException)
        {
            return Fail(Partly, $"Windows didn't allow this change: {x.Message}");
        }
    }

    // ---------- Fonts ----------

    private static int Fonts(ToolArgs t)
    {
        var action = t.Action("list", "list", "remove");
        var all = InstalledFonts.Read();
        if (action == "list")
            return Table(t, new[] { "Font", "Size", "For", "File" },
                all.Where(f => t.Has("windows") || !f.IsWindows).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(f => Row(f.Name, ByteSize.Format(f.Bytes), f.ForEveryone ? "Everyone" : "Just You", f.File)),
                t.Has("windows") ? "No fonts found." : "You haven't added any fonts. Add /windows to list Windows' own.");
        var target = string.Join(" ", t.Targets(action));
        if (target.Length == 0) return Fail(BadArgs, "Name the font: /fonts remove \"Font Name\".");
        var (f, code) = FindOne(all, target, x => new[] { x.Name, x.ValueName, Path.GetFileName(x.File) }, x => x.Name, "font");
        if (f is null) return code;
        if (f.IsWindows) return Fail(BadArgs, $"{f.Name} came with Windows, so it stays: Windows and programs need it.");
        if (f.NeedsAdmin && !Elevation.IsAdministrator) return NeedsAdmin("Removing a font installed for everyone");
        try
        {
            InstalledFonts.Unregister(f);
            var note = File.Exists(f.File) && Recycle(f.File, folder: false) is { } why ? $" Its file is in use until you restart ({why})." : "";
            ActivityLog.Write("Fonts", $"Removed {f.Name} ({Path.GetFileName(f.File)}) from the command line");
            Output.Line($"Removed {f.Name}. The file went to the Recycle Bin, so you can install it again from there.{note}");
            return Ok;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            return Fail(Partly, $"{f.Name}: {e.Message}");
        }
    }

    // ---------- Hosts File ----------

    private static int Hosts(ToolArgs t)
    {
        var action = t.Action("list", "list", "add", "block", "on", "off", "remove");
        string text = File.Exists(HostsFile.DefaultPath) ? File.ReadAllText(HostsFile.DefaultPath) : "";
        var entries = HostsFile.Parse(text);
        if (action == "list")
            return Table(t, new[] { "Site", "Address", "State", "Comment" },
                entries.Select(e => Row(e.Hosts, e.Address, OnOff(e.IsOn), e.Comment)),
                "The hosts file has no entries: every site is looked up the normal way.");
        var targets = t.Targets(action);
        string what;
        Func<string, string> change;
        if (action is "add" or "block")
        {
            var (address, site) = action == "block"
                ? ("0.0.0.0", string.Join(" ", targets))
                : (targets.FirstOrDefault() ?? "", string.Join(" ", targets.Skip(1)));
            if (site.Length == 0) return Fail(BadArgs, action == "block" ? "Name the site: /hosts block SITE." : "Say the address and the site: /hosts add ADDRESS SITE.");
            if (HostsFile.Problem(address, site) is { } problem) return Fail(BadArgs, problem);
            what = $"Added {address} {site}";
            change = x => HostsFile.Add(x, address, site, action == "block" ? "Blocked with Kodiak Cleaner" : "");
        }
        else
        {
            var site = string.Join(" ", targets);
            if (site.Length == 0) return Fail(BadArgs, $"Name the site: /hosts {action} SITE.");
            var hits = entries.Where(e => e.Hosts.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(site, StringComparer.OrdinalIgnoreCase)).ToList();
            if (hits.Count == 0) return Fail(BadArgs, $"The hosts file has no entry for '{site}'. Run /hosts to see them.");
            what = action == "remove" ? $"Removed {site}" : $"{site}: {action}";
            change = action == "remove" ? x => HostsFile.Remove(x, hits) : x => HostsFile.SetOn(x, hits, action == "on");
        }
        if (!Elevation.IsAdministrator) return NeedsAdmin("Changing the hosts file");
        try
        {
            var after = change(text);
            if (after == text) { Output.Line("Nothing to change."); return Ok; }
            Directory.CreateDirectory(Settings.Data.HostsFile);
            File.WriteAllText(Path.Combine(Settings.Data.HostsFile, $"{DateTime.Now:yyyy-MM-dd_HHmmss}_hosts.txt"), text, HostsFile.FileEncoding);
            File.WriteAllText(HostsFile.DefaultPath, after, HostsFile.FileEncoding);
            ActivityLog.Write("Hosts File", what + " (command line)");
            try
            {
                using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"), "/flushdns")
                { CreateNoWindow = true, UseShellExecute = false });
                p?.WaitForExit(10000);
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) { }
            Output.Line($"{what}. The old file is in {Settings.Data.HostsFile}.");
            return Ok;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Fail(Partly, $"The hosts file couldn't be saved: {e.Message} If your security program protects the hosts file, allow the change there.");
        }
    }

    // ---------- System Restore ----------

    private static int RestorePointCommand(ToolArgs t)
    {
        var action = t.Action("list", "list", "create");
        if (!Elevation.IsAdministrator) return NeedsAdmin("System Restore");
        try
        {
            if (action == "list")
                return Table(t, new[] { "Number", "Created", "Kind", "Description" },
                    RestorePoints.List().OrderByDescending(p => p.Created).Select(p => Row(p.Sequence.ToString(), p.Created.ToString("g"), p.Kind, p.Description)),
                    "There are no restore points. Is System Protection on for the Windows drive?");
            var description = string.Join(" ", t.Targets("create"));
            if (description.Length == 0) description = $"{AppInfo.Name} (command line)";
            Output.Line($"Making a restore point: {description}...");
            _run?.Step(0, 1, "Making a restore point");
            var result = RestorePoints.CreateNow(description);
            ActivityLog.Write("System Restore", $"Restore point '{description}' from the command line: code {result}");
            if (result != 0) return Fail(Partly, $"Windows didn't make the restore point (code {result}). Is System Protection on for the Windows drive?");
            Output.Line("Done.");
            return Ok;
        }
        catch (Exception e) when (e is System.Management.ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return Fail(Partly, "System Restore couldn't be read: " + e.Message);
        }
    }

    // ---------- Apps and Updates ----------

    private static int Apps(ToolArgs t, string? only = null)
    {
        var action = t.Action(only ?? "list", "list", "remove", "updates", "update", "store");
        if (only == "updates" && action == "list") action = "updates";
        if (action is "list" or "store")
        {
            List<StoreApp> apps;
            try { apps = BuiltInApps.Parse(Wait(PowerShellRunner.RunAsync(BuiltInApps.ListScript))); }
            catch (Exception e) when (e is PowerShellRunner.Failed or System.Text.Json.JsonException) { return Fail(Partly, "Windows didn't list its apps: " + e.Message); }
            return Table(t, new[] { "App", "Version", "Advice", "Package" },
                apps.Select(a => (App: a, Known: BuiltInApps.Known.TryGetValue(a.Name, out var k) ? k : null))
                    .OrderBy(x => x.Known?.Title ?? BuiltInApps.Tidy(x.App.Name), StringComparer.CurrentCultureIgnoreCase)
                    .Select(x => Row(x.Known?.Title ?? BuiltInApps.Tidy(x.App.Name), x.App.Version, x.Known is null ? "" : (x.Known.Keep ? "Keep: " : "") + x.Known.Advice, x.App.FullName)),
                "No removable Store apps found.");
        }
        if (action == "remove")
        {
            var target = string.Join(" ", t.Targets("remove"));
            if (target.Length == 0) return Fail(BadArgs, "Name the app: /apps remove \"App Name\".");
            List<StoreApp> apps;
            try { apps = BuiltInApps.Parse(Wait(PowerShellRunner.RunAsync(BuiltInApps.ListScript))); }
            catch (Exception e) when (e is PowerShellRunner.Failed or System.Text.Json.JsonException) { return Fail(Partly, "Windows didn't list its apps: " + e.Message); }
            string Title(StoreApp a) => BuiltInApps.Known.TryGetValue(a.Name, out var k) ? k.Title : BuiltInApps.Tidy(a.Name);
            var (app, code) = FindOne(apps, target, a => new[] { Title(a), a.Name, a.FullName }, a => $"{Title(a)} ({a.Name})", "app");
            if (app is null) return code;
            try
            {
                Wait(PowerShellRunner.RunAsync(BuiltInApps.RemoveScript(app.FullName)));
                Settings.Current.RemovedApps.RemoveAll(r => r.FamilyName == app.FamilyName);
                Settings.Current.RemovedApps.Insert(0, new RemovedApp(Title(app), app.FamilyName, DateTime.Now));
                Settings.Current.Save();
                ActivityLog.Write("Built-In Apps", $"Removed {Title(app)} ({app.FullName}) from the command line.");
                Output.Line($"Removed {Title(app)}. You can get it again from the Microsoft Store.");
                return Ok;
            }
            catch (PowerShellRunner.Failed e) { return Fail(Partly, $"{Title(app)} wasn't removed: {e.Message}"); }
        }
        if (!Settings.Current.ProgramUpdatesAllowed)
            return Fail(BadArgs, "Program Updates is off. It asks Windows Package Manager, which looks the versions up online, so turn it on first in Apps and Updates (KodiakCleaner.exe --page=apps).");
        List<ProgramUpgrade> upgrades;
        try
        {
            if (action == "update") BeginRun("Program Updates", t.Has, t.Value, t.Silent);
            Output.Line("Asking Windows Package Manager which programs have updates...");
            var (_, output) = Wait(ProgramUpdatesViewModel.RunWinget(WingetUpgrades.ListArgs, RunToken));
            upgrades = WingetUpgrades.Parse(output).OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (System.ComponentModel.Win32Exception) { return Fail(Partly, "Windows Package Manager isn't installed. It comes with App Installer from the Microsoft Store."); }
        if (action == "updates")
            return Table(t, new[] { "Program", "ID", "Version", "Available" },
                upgrades.Select(u => Row(u.Name, u.Id, u.Version, u.Available)), "Every program Windows Package Manager knows about is up to date.");
        var which = string.Join(" ", t.Targets("update"));
        if (which.Length == 0) return Fail(BadArgs, "Name the program by its ID, or all: /apps update ID|all. /apps updates lists them.");
        List<ProgramUpgrade> chosen;
        if (which.Equals("all", StringComparison.OrdinalIgnoreCase)) chosen = upgrades;
        else
        {
            var (one, code) = FindOne(upgrades, which, u => new[] { u.Id, u.Name }, u => $"{u.Name} ({u.Id})", "program with an update");
            if (one is null) return code;
            chosen = new() { one };
        }
        if (chosen.Count == 0) { Output.Line("Every program is up to date."); return Ok; }
        int done = 0, ok = 0;
        foreach (var u in chosen)
        {
            if (Stopping) break;
            Step(done, chosen.Count, $"Updating {u.Name}");
            var (code, _) = Wait(ProgramUpdatesViewModel.RunWinget(WingetUpgrades.UpgradeArgs(u.Id), RunToken));
            ActivityLog.Write("Program Updates", $"{u.Name} ({u.Id}) {u.Version} -> {u.Available}: {(code == 0 ? "updated" : $"winget exit code {code}")} (command line)");
            if (code == 0) { ok++; Output.Line($"[{done + 1}/{chosen.Count}] {u.Name}: updated to {u.Available}."); }
            else { Problem($"{u.Name}: winget stopped with code {code}"); Output.Line($"[{done + 1}/{chosen.Count}] {u.Name}: didn't update (code {code})."); }
            done++;
        }
        Step(done, chosen.Count, "Done");
        Finished("Program Updates");
        return ok == chosen.Count ? Ok : Partly;
    }
}
