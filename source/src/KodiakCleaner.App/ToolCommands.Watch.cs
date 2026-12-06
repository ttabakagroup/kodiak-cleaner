using System.IO;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Tools.TaskManager;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>Tool commands that look and report: Check My PC, Browser Extensions, System Information, Boot Timer, Resource Watch, Task Manager.</summary>
public static partial class Cli
{
    // ---------- Check My PC ----------

    private static int Checkup(ToolArgs t)
    {
        var results = PcCheckup.Order(CheckupViewModel.Collect());
        var summary = PcCheckup.Summary(results);
        ActivityLog.Write("Check My PC", summary + " (command line)");
        Table(t, new[] { "Check", "Result", "Found", "Tool" },
            results.Select(r => Row(r.Title, r.Level switch { CheckLevel.Good => "Good", CheckLevel.Notice => "Notice", _ => "Warning" }, r.Detail,
                r.ActionPage.Length > 0 ? "/" + r.ActionPage : "")),
            "Nothing could be checked.", summary + " Nothing was changed.");
        // Exit 1 when something wants a look, so a script can act on it.
        return results.Any(r => r.Level != CheckLevel.Good) ? Partly : Ok;
    }

    // ---------- Browser Extensions ----------

    private static int Extensions(ToolArgs t)
    {
        var action = t.Action("list", "list");
        if (t.Words.Count > 0 && action != "list") return Unknown(t, t.Words[0], "list");
        var found = BrowserExtensions.FindAll(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        var blocked = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> BlockedIn(string browser)
        {
            if (!blocked.TryGetValue(browser, out var set))
            {
                try { set = ExtensionControl.Blocked(browser); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { set = new(); }
                blocked[browser] = set;
            }
            return set;
        }
        string State(BrowserExtension e) => BlockedIn(e.Browser).Contains(e.Id) ? "Blocked" : e.Enabled switch { true => "On", false => "Off", null => "" };
        var browserFilter = t.Value("browser");
        return Table(t, new[] { "Browser", "Profile", "Name", "Version", "State", "Id" },
            found.Where(e => browserFilter is null || e.Browser.Contains(browserFilter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.Browser, StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(e => Row(e.Browser, e.Profile, e.Name, e.Version, State(e), e.Id)),
            "No browser extensions were found.", "Remove extensions from the browser's own Extensions page, so browser sync stays right.");
    }

    // ---------- System Information ----------

    private static int SysInfo(ToolArgs t)
    {
        var action = t.Action("summary", "summary", "all");
        if (t.Words.Count > 0 && t.Words[0].ToLowerInvariant() is not ("summary" or "all")) return Unknown(t, t.Words[0], "summary", "all");
        var save = t.Has("save");
        var facts = Wait(SystemInfoViewModel.CollectSummaryAsync(CancellationToken.None));
        if (action == "all" || save) facts = facts.Concat(SystemDetails.Collect(null, CancellationToken.None)).ToList();
        if (save)
        {
            var format = (t.Value("save") ?? "html").ToLowerInvariant() switch
            {
                "" or "html" => ReportFormat.Html,
                "text" or "txt" => ReportFormat.Text,
                "csv" => ReportFormat.Csv,
                _ => (ReportFormat?)null,
            };
            if (format is null) return Fail(BadArgs, "/save takes html, text or csv.");
            var now = DateTime.Now;
            var title = $"{AppInfo.Name} {AppInfo.VersionName}: System Report for {Environment.MachineName}";
            var content = SystemReport.Create(format.Value, facts, title, now, CleanReports.Style());
            Directory.CreateDirectory(Settings.Data.Reports);
            var path = Path.Combine(Settings.Data.Reports, SystemReport.FileName(now, format.Value));
            File.WriteAllText(path, content, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: format != ReportFormat.Html));
            ActivityLog.Write("System Information", $"Saved a report from the command line: {path}");
            if (t.Has("open")) Shell.OpenFile(path);
            if (t.Json) { Output.Line(CliTable.Json(new[] { "Report" }, new[] { Row(path) })); return Ok; }
            Output.Line("Saved " + path);
            return Ok;
        }
        return Table(t, new[] { "Group", "Name", "Value" }, facts.Select(f => Row(f.Group, f.Name, f.Value)), "Nothing could be read.");
    }

    // ---------- Boot Timer ----------

    private static int BootTimerReport(ToolArgs t)
    {
        if (t.Words.Count > 0) return Fail(BadArgs, "/boottimer only shows the last timing. Time a restart from the Boot Timer page, which restarts the PC.");
        var last = BootTimer.Load(BootProbe.StateFile).Last;
        if (last is null)
        {
            if (t.Json) { Output.Line("[]"); return Ok; }
            Output.Line("No restart has been timed yet. Open Boot Timer and click Restart and Time It.");
            return Ok;
        }
        string? F(TimeSpan? s) => s is { } v ? BootTimer.Format(v) : "";
        if (!t.Json)
        {
            Output.Line($"Restart asked for: {last.RequestedUtc.ToLocalTime():g}");
            Output.Line($"Total: {BootTimer.Format(last.Total)}   Shutting down and restarting: {F(last.ShutdownAndRestart)}   " +
                        $"Windows starting: {F(last.WindowsStarting)}   Desktop loading: {F(last.DesktopLoading)}");
            Output.Line("");
        }
        return Table(t, new[] { "Name", "Kind", "Started", "Processor Time", "Disk", "Impact" },
            BootTimer.Rank(last.Items).Select(i => Row(i.Name, i.Kind,
                i.StartedAfterSignIn is { } s ? BootTimer.Format(TimeSpan.FromSeconds(s)) : "",
                BootTimer.Format(TimeSpan.FromMilliseconds(i.CpuMs)), ByteSize.Format(i.DiskBytes), i.Impact.ToString())),
            "No startup programs were timed.");
    }

    // ---------- Resource Watch ----------

    private static int Resources(ToolArgs t)
    {
        if (t.Words.Count > 0) return Fail(BadArgs, "/resources takes no words. Use /seconds:N, /top:N and /sort:cpu|memory|disk.");
        if (t.Int("seconds", 5, 1, 600) is not { } seconds) return Fail(BadArgs, "/seconds: takes 1 to 600.");
        if (t.Int("top", 15, 1, 500) is not { } top) return Fail(BadArgs, "/top: takes 1 to 500.");
        var sort = (t.Value("sort") ?? "cpu").ToLowerInvariant();
        if (sort is not ("cpu" or "memory" or "disk")) return Fail(BadArgs, "/sort: takes cpu, memory or disk.");
        var sampler = new ProcessSampler();
        var first = sampler.Take(null, null);
        Thread.Sleep(TimeSpan.FromSeconds(seconds));
        var second = sampler.Take(null, null);
        double dt = (second.Utc - first.Utc).TotalSeconds;
        int cores = Environment.ProcessorCount;
        var before = first.Processes.ToDictionary(p => p.Key);
        var rows = second.Processes.Where(p => p.Pid != 0).Select(p =>
        {
            before.TryGetValue(p.Key, out var b);
            double cpu = Math.Max(0, p.CpuTime - (b?.CpuTime ?? p.CpuTime)) / 1e7 / (dt * cores) * 100;
            long disk = Math.Max(0, p.ReadBytes - (b?.ReadBytes ?? p.ReadBytes)) + Math.Max(0, p.WriteBytes - (b?.WriteBytes ?? p.WriteBytes));
            return (p, cpu, disk);
        });
        rows = sort switch
        {
            "memory" => rows.OrderByDescending(r => r.p.Memory),
            "disk" => rows.OrderByDescending(r => r.disk),
            _ => rows.OrderByDescending(r => r.cpu),
        };
        return Table(t, new[] { "Name", "PID", "CPU %", "Memory", "Disk per Second" },
            rows.Take(top).Select(r => Row(r.p.ImageName, r.p.Pid.ToString(), r.cpu.ToString("0.0"), ByteSize.Format(r.p.Memory),
                ByteSize.Format((long)(r.disk / dt)) + "/s")),
            "No programs could be read.", $"Measured over {seconds} s. Resource Watch's history and limits are on its page.");
    }

    // ---------- Task Manager ----------

    private static int TaskManagerCommand(ToolArgs t)
    {
        var action = t.Action("list", "list", "end");
        var processes = new ProcessSampler().Take(null, null).Processes.Where(p => p.Pid != 0).ToList();
        if (action == "list")
        {
            if (t.Words.Count > 0) return Unknown(t, t.Words[0], "list", "end");
            if (t.Int("top", 0, 0, 100000) is not { } top) return Fail(BadArgs, "/top: takes a number.");
            var list = processes.OrderByDescending(p => p.Memory).AsEnumerable();
            if (top > 0) list = list.Take(top);
            return Table(t, new[] { "Name", "PID", "Memory", "Threads" },
                list.Select(p => Row(p.ImageName, p.Pid.ToString(), ByteSize.Format(p.Memory), p.Threads.ToString())), "No programs could be read.");
        }

        var targets = t.Targets("end");
        if (targets.Count == 0) return Fail(BadArgs, "Name the program or PID to end, for example: KodiakCleaner.exe /taskmanager end notepad.exe");
        int failed = 0, ended = 0;
        foreach (var target in targets)
        {
            var hits = int.TryParse(target, out var pid)
                ? processes.Where(p => p.Pid == pid).ToList()
                : processes.Where(p => p.ImageName.Equals(target, StringComparison.OrdinalIgnoreCase)
                                       || Path.GetFileNameWithoutExtension(p.ImageName).Equals(target, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hits.Count == 0) { Output.Line($"No running program matches '{target}'."); failed++; continue; }
            foreach (var p in hits)
            {
                var r = ProcessControl.End(p.Pid, p.CreateTime, p.ImageName);
                if (r.Done)
                {
                    ended++;
                    Output.Line($"Ended {p.ImageName} ({p.Pid}).");
                    ActivityLog.Write("Task Manager", $"Ended {p.ImageName} ({p.Pid}) from the command line");
                }
                else { failed++; Output.Line($"{p.ImageName} ({p.Pid}) wasn't ended: {r.Problem}"); }
            }
        }
        return failed == 0 ? Ok : ended > 0 ? Partly : NotFinished;
    }
}
