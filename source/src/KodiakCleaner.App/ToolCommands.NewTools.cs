using System.IO;
using System.IO.Compression;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>Tool commands for the tools added 2026-12-15: Crash and Wake History, Deleted File Recovery, Driver Backup, File Shredder, Move to a New PC, Network Repair.</summary>
public static partial class Cli
{
    // ---------- Crash and Wake History ----------

    private const string EventLogTool = "wevtutil.exe";

    private static int CrashWake(ToolArgs t)
    {
        int days = t.Int("days", 30, 1, 365) ?? 30;
        var events = new List<CrashEvent>();
        foreach (var query in new[] { CrashHistory.SystemQuery(days), CrashHistory.ApplicationQuery(days) })
        {
            var run = IntegrityCheck.RunAsync(EventLogTool, query, new Progress<string>(), new Progress<int>(), CancellationToken.None).GetAwaiter().GetResult();
            events.AddRange(CrashHistory.Parse(string.Join("\n", run.Lines)));
        }
        var shown = events.Where(e => t.Has("all") || e.Kind is not (CrashKind.Started or CrashKind.ShutDown)).OrderByDescending(e => e.When).ToList();
        if (!t.Json) Output.Line(CrashHistory.Summary(shown, days));
        return Table(t, new[] { "When", "What", "Cause", "What to Try" },
            shown.Select(e => Row(e.WhenText, e.What, e.Cause, e.Hint)), $"Nothing happened in the last {days} days.");
    }

    // ---------- Deleted File Recovery ----------

    private static int Recovery(ToolArgs t)
    {
        var drive = t.Targets("list").FirstOrDefault() ?? t.Words.FirstOrDefault();
        if (drive is null || DeletedFileRecovery.VolumeOf(drive) is not { } volume) return Fail(BadArgs, "Name the drive: /recovery D:.");
        if (!Elevation.IsAdministrator) return NeedsAdmin("Reading a drive's file table");
        List<DeletedFile>? files;
        try { files = DeletedFileRecovery.Scan(volume); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { return Fail(BadArgs, $"{drive} couldn't be read: {e.Message}"); }
        if (files is null) return Fail(BadArgs, $"{drive} isn't an NTFS drive.");
        var shown = files.Where(f => t.Has("all") || f.Chance != RecoveryChance.Overwritten).ToList();
        if (!t.Json) Output.Line(DeletedFileRecovery.Summary(files));
        return Table(t, new[] { "Name", "Folder", "Size", "Chance" },
            shown.Select(f => Row(f.Name, f.Folder, ByteSize.Format(f.Size), f.ChanceText)), "No deleted files that can come back were found.",
            "Recover files in the window: KodiakCleaner.exe --page=recovery (copies go to another drive).");
    }

    // ---------- Driver Backup ----------

    private static int DriverBackupCommand(ToolArgs t)
    {
        var action = t.Action("list", "list", "backup", "oldversions");
        var drivers = DriverTools.ListPackages().OrderBy(p => p.Provider, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Description, StringComparer.OrdinalIgnoreCase).ToList();
        if (action == "oldversions")
        {
            var originalOf = DriverTools.StoreFolders().ToDictionary(f => f.Key, f => DriverVersions.OriginalName(f.Value), StringComparer.OrdinalIgnoreCase);
            return Table(t, new[] { "Device", "Maker", "Old Version", "Newest Version", "Package" },
                DriverVersions.Old(drivers, originalOf, DriverTools.AllPackagesInUse()).Select(o => Row(o.Description, o.Provider, o.Version, o.KeptVersion, o.PublishedName)),
                "No old driver versions: each driver has one copy, or the older ones are still in use.",
                "Remove them in the window (Driver Backup, Advanced, Remove Old Versions): they're backed up first.");
        }
        if (action == "list")
            return Table(t, new[] { "Device", "Maker", "Kind", "Version", "Package" },
                drivers.Select(d => Row(d.Description, d.Provider, d.ClassName, d.Version, d.PublishedName)), "No drivers besides Windows' own were found.");
        if (!Elevation.IsAdministrator) return NeedsAdmin("Backing up drivers");
        var root = t.Value("to") is { Length: > 0 } to ? to : Settings.Data.Drivers;
        var folder = Path.Combine(root, DriverBackup.FolderName(DateTime.Now));
        Directory.CreateDirectory(folder);
        int failed = 0;
        for (int i = 0; i < drivers.Count; i++)
        {
            var d = drivers[i];
            if (!t.Silent) Output.Line($"[{i + 1}/{drivers.Count}] {d.Description}");
            if (!DriverTools.ExportPackage(d.PublishedName, Path.Combine(folder, DriverBackup.PackageFolder(d)))) failed++;
        }
        File.WriteAllText(Path.Combine(folder, DriverBackup.ListFile), DriverBackup.ListCsv(drivers));
        File.WriteAllText(Path.Combine(folder, DriverBackup.RestoreFile), DriverBackup.RestoreScript());
        ActivityLog.Write("Driver Backup", $"Backed up {drivers.Count - failed} of {drivers.Count} drivers to {folder} from the command line");
        Output.Line($"Backed up {drivers.Count - failed} of {drivers.Count} drivers to {folder}. Restore Drivers.cmd there puts them back.");
        return failed == 0 ? Ok : Partly;
    }

    // ---------- File Shredder ----------

    private static int Shredder(ToolArgs t)
    {
        var paths = t.Words.Where(w => !w.Equals("list", StringComparison.OrdinalIgnoreCase)).ToList();
        if (paths.Count == 0) return Fail(BadArgs, "Name the files or folders: /shredder PATH [PATH...]. Shredding itself is done in the window.");
        var rows = new List<IReadOnlyList<string>>();
        foreach (var p in paths)
        {
            var full = Path.GetFullPath(p);
            if (FileShredder.Refusal(full, appFolder: Path.GetDirectoryName(Integration.ExePath)) is { } why) { rows.Add(Row(full, "", "", why)); continue; }
            var files = FileShredder.FilesIn(full);
            rows.Add(Row(full, files.Count.ToString("N0"), ByteSize.Format(FileShredder.SizeOf(files)), files.Count == 0 ? "Not found" : "Can be shredded"));
        }
        return Table(t, new[] { "Path", "Files", "Size", "Status" }, rows, "Nothing to show.",
            "Shredding can't be undone, so it's done in the window: KodiakCleaner.exe --shred=\"PATH\" adds a path to File Shredder.");
    }

    // ---------- Move to a New PC ----------

    private static int MovePcCommand(ToolArgs t)
    {
        var action = t.Action("make", "make");
        var target = t.Targets(action).FirstOrDefault();
        if (string.IsNullOrEmpty(target)) return Fail(BadArgs, "Name the ZIP to save: /movepc make \"D:\\Move Kit.zip\" [/nopasswords] [/nokey].");
        target = Path.GetFullPath(target);
        bool passwords = !t.Has("nopasswords");
        if (passwords && !Elevation.IsAdministrator) return NeedsAdmin("Saving Wi-Fi passwords (add /nopasswords to leave them out)");
        var temp = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Move Kit " + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(temp);
            int wifi = MoveKitWindows.ExportWifi(Path.Combine(temp, MoveKit.WifiFolder), passwords);
            var programs = MoveKitWindows.Programs();
            var key = t.Has("nokey") ? null : MoveKitWindows.ProductKey();
            var now = DateTime.Now;
            File.WriteAllText(Path.Combine(temp, MoveKit.InfoFile), MoveKit.InfoXml(Environment.MachineName, now, MoveKitWindows.Edition(), key));
            File.WriteAllText(Path.Combine(temp, MoveKit.ProgramsCsv), MoveKit.ProgramsCsvText(programs));
            File.WriteAllText(Path.Combine(temp, MoveKit.ProgramsPage), MoveKit.ProgramsHtml(Environment.MachineName, now, programs));
            File.WriteAllText(Path.Combine(temp, MoveKit.AddWifiScript), MoveKit.AddWifiScriptText());
            File.WriteAllText(Path.Combine(temp, MoveKit.ReadMe), MoveKit.ReadMeText(passwords));
            if (File.Exists(target)) return Fail(BadArgs, $"{target} already exists. Choose another name.");
            ZipFile.CreateFromDirectory(temp, target);
            ActivityLog.Write("Move to a New PC", $"Made a kit from the command line: {wifi} Wi-Fi networks, {programs.Count} programs, product key {(key is null ? "not included" : "included")}");
            Output.Line($"Saved {target}: {wifi} Wi-Fi networks{(passwords ? " with passwords" : "")}, {programs.Count} programs{(key is null ? "" : " and the Windows product key")}. Keep it private.");
            return Ok;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Fail(Partly, "The kit couldn't be saved: " + e.Message); }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    // ---------- Network Repair ----------

    private static int Network(ToolArgs t)
    {
        var action = t.Action("list", "list", "test", "repair");
        if (action == "test")
        {
            var checks = NetworkTest.RunHere();
            if (!t.Json) Output.Line(NetworkTest.Verdict(checks));
            Table(t, new[] { "Check", "Result", "Details" }, checks.Select(c => Row(c.Title, c.StateText, c.Detail)), "No checks ran.");
            return checks.Any(c => c.State == NetworkCheckState.Failed) ? Partly : Ok;
        }
        if (action == "list")
        {
            var adapters = NetworkRepair.Adapters();
            if (!t.Json) Output.Line(NetworkRepair.Summary(adapters));
            return Table(t, new[] { "Adapter", "Kind", "Status", "Addresses", "Router", "DNS Servers" },
                adapters.Select(a => Row(a.Name, a.Kind, a.Status, a.Addresses, a.Gateway, a.DnsServers)), "No network adapters found.");
        }
        var keys = t.Value("steps") is { Length: > 0 } list ? list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList()
                                                              : NetworkRepair.Recommended.Select(s => s.Key).ToList();
        var plan = NetworkRepair.Plan(keys);
        if (plan.Count == 0) return Fail(BadArgs, "No known steps. Steps: " + string.Join(", ", NetworkRepair.Steps.Select(s => s.Key)) + ".");
        if (plan.Any(s => s.NeedsAdmin) && !Elevation.IsAdministrator) return NeedsAdmin("Resetting the network");
        if (plan.Any(s => s.Key is "winsock" or "tcpip" or "proxy" or "full"))
        {
            try
            {
                var backup = KodiakCleaner.Core.RegistryTools.RegistryBackup.Save(NetworkRepair.BackupKeys.Select(k =>
                    new KodiakCleaner.Core.RegistryTools.RegistryLocation(k.Machine ? Microsoft.Win32.RegistryHive.LocalMachine : Microsoft.Win32.RegistryHive.CurrentUser,
                        Microsoft.Win32.RegistryView.Registry64, k.SubKey)), "network_repair");
                ActivityLog.Write("Network Repair", "Backed up the network settings to " + backup + " (command line)");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return Fail(Partly, "Nothing was changed: the network settings couldn't be backed up first (" + e.Message + ").");
            }
        }
        int failed = 0;
        foreach (var step in plan)
        {
            var why = NetworkRepairViewModel.RunStepAsync(step).GetAwaiter().GetResult();
            if (why is not null) failed++;
            Output.Line(why is null ? $"{step.Title}: done" : $"{step.Title}: {why}");
            ActivityLog.Write("Network Repair", (why is null ? $"{step.Title}: done" : $"{step.Title}: {why}") + " (command line)");
        }
        if (NetworkRepair.NeedsRestart(plan)) Output.Line("Restart the PC to finish.");
        return failed == 0 ? Ok : Partly;
    }

    // ---------- Windows Update Repair ----------

    private static int WindowsUpdateCommand(ToolArgs t)
    {
        var action = t.Action("status", "status", "repair", "removeold");
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (action == "status")
        {
            var status = WindowsUpdateRepairViewModel.ReadStatusAsync().GetAwaiter().GetResult();
            if (!t.Json) Output.Line(WindowsUpdateRepair.Summary(status));
            return Table(t, new[] { "Service", "Name", "Status" }, status.Services.Select(v => Row(v.Title, v.Name, v.State)), "No services found.");
        }
        if (!Elevation.IsAdministrator) return NeedsAdmin(action == "repair" ? "Repairing Windows Update" : "Removing the old copies");
        if (action == "removeold")
        {
            var (freed, problems) = WindowsUpdateRepair.RemoveOldCopies(windows);
            Output.Line($"Removed {ByteSize.Format(freed)} of old copies.");
            foreach (var p in problems) Output.Line("Couldn't remove " + p);
            ActivityLog.Write("Windows Update Repair", $"Removed {ByteSize.Format(freed)} of old copies (command line)");
            return problems.Count == 0 ? Ok : Partly;
        }
        var keys = t.Value("steps") is { Length: > 0 } list ? list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList()
                                                              : WindowsUpdateRepair.Recommended.Select(s => s.Key).ToList();
        var plan = WindowsUpdateRepair.Plan(keys);
        if (plan.Count == 0) return Fail(BadArgs, "No known steps. Steps: " + string.Join(", ", WindowsUpdateRepair.Steps.Select(s => s.Key)) + ".");
        int failed = 0;
        bool stopFailed = false;
        foreach (var step in plan)
        {
            if (stopFailed && step.Key is "cache" or "catroot") { Output.Line($"{step.Title}: skipped because the services didn't stop"); failed++; continue; }
            var why = WindowsUpdateRepairViewModel.RunStepAsync(step, windows).GetAwaiter().GetResult();
            if (why is not null) { failed++; if (step.Key == "stop") stopFailed = true; }
            var line = why is null ? $"{step.Title}: done" : $"{step.Title}: {why}";
            Output.Line(line);
            ActivityLog.Write("Windows Update Repair", line + " (command line)");
        }
        return failed == 0 ? Ok : Partly;
    }
}
