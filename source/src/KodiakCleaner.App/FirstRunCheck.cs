using System.IO;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// First Run Check (Ted, 2026-12-16: "running some logs with checks on first run"): the first time a version starts, each newer tool's
/// reading part is tried once in the background and the results are saved in Reports\First Run Check. It changes nothing on the PC (one
/// 8 MB test file in Temp, deleted) and uses no network. The report's name holds the version, so it runs once per version; with Keep an
/// Activity Log off it doesn't run.
/// </summary>
public static class FirstRunCheck
{
    private const string Tool = "First Run Check";

    public static void RunIfNew()
    {
        if (!Settings.Current.KeepActivityLog) return;
        var what = "Version " + AppInfo.VersionName;
        try
        {
            var name = ToolReport.FileName(what, DateTime.MinValue)[20..]; // the part after "yyyy-MM-dd HH-mm-ss "
            if (Directory.Exists(ToolReports.Folder(Tool)) && Directory.EnumerateFiles(ToolReports.Folder(Tool), "* " + name).Any()) return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        _ = Task.Run(() => RunAsync(what));
    }

    private static async Task RunAsync(string what)
    {
        var lines = new List<string> { Elevation.IsAdministrator ? "Run as administrator" : "Run as a standard user (the drive and restore point checks need administrator rights)", "" };
        int failed = 0;
        async Task Check(string title, Func<Task<(bool Ok, string Text)>> work)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            (bool Ok, string Text) r;
            try { r = await work(); }
            catch (Exception e) { r = (false, $"{e.GetType().Name}: {e.Message}"); } // whatever goes wrong is what this check is for
            if (!r.Ok) failed++;
            lines.Add($"{(r.Ok ? "Passed" : "FAILED")}  {title}: {r.Text} ({clock.Elapsed.TotalSeconds:0.0} s)");
        }

        await Check("Windows Update Repair reads the services", async () =>
        {
            var s = await ViewModels.WindowsUpdateRepairViewModel.ReadStatusAsync();
            return (s.Services.All(v => v.State is not ("Not Found" or "Couldn't Read")),
                string.Join(", ", s.Services.Select(v => $"{v.Name} {v.State}")) + $"; cache {ByteSize.Format(s.CacheBytes)}; restart pending: {(s.RestartPending ? "yes" : "no")}");
        });
        await Check("Remove Old Driver Versions finds each driver's folder", () =>
        {
            var packages = DriverTools.ListPackages();
            int found = DriverTools.StoreFolders().Count;
            return Task.FromResult((found >= packages.Count, $"{found} of {packages.Count} found, {DriverTools.OldVersions(packages).Count} old versions"));
        });
        await Check("Drive Speed Test runs", () =>
        {
            var s = DriveSpeedTest.Run(Path.GetTempPath(), 8L << 20, null, CancellationToken.None);
            bool left = File.Exists(Path.Combine(Path.GetTempPath(), DriveSpeedTest.FileName));
            return Task.FromResult((s.ReadMBps > 0 && s.WriteMBps > 0 && !left, $"read {s.ReadText}, write {s.WriteText}{(left ? ", the test file wasn't deleted" : "")}"));
        });
        await Check("Network Repair reads the adapters", () => Task.FromResult((true, $"{NetworkRepair.Adapters().Count} found")));
        if (Elevation.IsAdministrator)
        {
            await Check("Restore points can be read", () => Task.FromResult((true, $"{RestorePoints.List().Count} found")));
            foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady && DeletedFileRecovery.CanRead(d.DriveFormat)))
                await Check($"Deleted File Recovery opens {d.Name} ({d.DriveFormat})", () =>
                {
                    using var h = File.OpenHandle(DeletedFileRecovery.VolumeOf(d.Name)!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    var boot = new byte[4096];
                    return Task.FromResult((RandomAccess.Read(h, boot, 0) == boot.Length && boot[510] == 0x55 && boot[511] == 0xAA, "boot sector read"));
                });
        }
        lines.Insert(0, failed == 0 ? "Result: every check passed" : $"Result: {failed} check{(failed == 1 ? "" : "s")} failed");
        ActivityLog.Write(Tool, lines[0]);
        ToolReports.Save(Tool, what, lines);
    }
}
