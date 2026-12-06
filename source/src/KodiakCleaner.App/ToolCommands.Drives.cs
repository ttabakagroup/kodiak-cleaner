using System.IO;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Tools.Archives;
using KodiakCleaner.Core.Tools.Discs;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Tool commands for drives and discs: Defrag and TRIM, Drive Wiper (free space), Integrity Check, Sector Viewer, Virtual Drives,
/// Windows Image, Disc Burner, USB Writer (list), Driver Cleaner (list). Whole-drive erases (Drive Wiper's Entire Drive, USB Writer)
/// stay in the window with their checks.
/// </summary>
public static partial class Cli
{
    /// <summary>"D", "D:" or "D:\" as "D".</summary>
    private static string? Letter(string typed)
    {
        var t = typed.Trim().TrimEnd('\\', '/').TrimEnd(':');
        return t.Length == 1 && char.IsLetter(t[0]) ? t.ToUpperInvariant() : null;
    }

    // ---------- Defrag and TRIM ----------

    private static int Optimize(ToolArgs t)
    {
        var action = t.Action("list", "list", "analyze", "run");
        var drives = DriveOptimizer.ListDrives().OrderBy(d => d.Root, StringComparer.OrdinalIgnoreCase).ToList();
        if (action == "list")
            return Table(t, new[] { "Drive", "Type", "Size", "Free", "Gets" },
                drives.Select(d => Row(d.Letter + ":", d.KindName, ByteSize.Format(d.Size), ByteSize.Format(d.Free), d.ActionName)), "No drives found.");
        if (!Elevation.IsAdministrator) return NeedsAdmin("Defrag and TRIM (Windows' own optimizer)");
        var targets = t.Targets(action);
        if (targets.Count == 0) return Fail(BadArgs, $"Name the drive: /optimize {action} D:{(action == "run" ? " (or all)" : "")}.");
        List<OptimizeDrive> chosen;
        if (action == "run" && targets[0].Equals("all", StringComparison.OrdinalIgnoreCase))
            chosen = drives.Where(d => d.Action != OptimizeAction.NotNeeded).ToList();
        else
        {
            chosen = new();
            foreach (var w in targets)
            {
                var letter = Letter(w);
                var d = drives.FirstOrDefault(x => x.Letter == letter);
                if (d is null) return Fail(BadArgs, $"'{w}' isn't a drive Defrag and TRIM can work on. Run /optimize to see them.");
                chosen.Add(d);
            }
        }
        BeginRun(action == "analyze" ? "Analyze Drives" : "Optimize Drives", t.Has, t.Value, t.Silent);
        int n = 0;
        foreach (var d in chosen)
        {
            if (Stopping) break;
            var label = $"{d.Letter}: ({d.ActionName})";
            var index = n;
            var pct = new Reporter<int>(p => _run?.Step(index * 100 + p, chosen.Count * 100, label));
            if (action == "analyze")
            {
                if (d.Action != OptimizeAction.Defragment) { Output.Line($"{d.Letter}: is {d.KindName}; only hard drives are analyzed."); n++; continue; }
                var f = Wait(DriveOptimizer.AnalyzeAsync(d, pct, RunToken));
                Output.Line(f is { } v ? $"{d.Letter}: {v}% fragmented" + (v >= 10 ? ", defragmenting is recommended." : ".") : $"{d.Letter}: analyzed.");
            }
            else
            {
                Output.Line($"{label}...");
                var code = Wait(DriveOptimizer.OptimizeAsync(d, pct, new Reporter<string>(_ => { }), RunToken));
                ActivityLog.Write("Defrag and TRIM", $"{d.Letter}: {d.ActionName} from the command line, code {code}");
                if (code == 0) Output.Line($"{d.Letter}: done.");
                else Problem($"{d.Letter}: {d.ActionName} didn't finish (Windows' optimizer stopped with code {code})");
            }
            n++;
        }
        Finished(action == "analyze" ? "Analyze" : "Optimize");
        return ProblemList.Count > 0 ? Partly : Ok;
    }

    // ---------- Drive Wiper ----------

    private static int Wiper(ToolArgs t)
    {
        var action = t.Action("list", "list", "freespace");
        var drives = DriveWiper.ListDrives();
        if (action == "list")
            return Table(t, new[] { "Drive", "Type", "Size", "Free", "Entire Drive" },
                drives.Select(d => Row(d.Letter + ":", d.KindName, ByteSize.Format(d.Size), ByteSize.Format(d.Free), d.CanWipeEntireDrive ? "Can Be Wiped (in the window)" : d.Reason ?? "No")),
                "No drives found.", "Free space can be wiped on any of these with /wiper freespace DRIVE:. Wiping an entire drive stays in the window.");
        var targets = t.Targets("freespace");
        var letter = targets.Count > 0 ? Letter(targets[0]) : null;
        var drive = drives.FirstOrDefault(d => d.Letter == letter);
        if (drive is null) return Fail(BadArgs, "Name the drive: /wiper freespace D:. Run /wiper to see them.");
        var method = (t.Value("passes") ?? "1") switch { "1" => WipeMethod.Zeros, "3" => WipeMethod.Dod3, "7" => WipeMethod.Dod7, _ => (WipeMethod?)null };
        if (method is null) return Fail(BadArgs, "/passes: takes 1, 3 or 7.");
        BeginRun($"Wipe Free Space {drive.Letter}:", t.Has, t.Value, t.Silent);
        var passes = WipeMethods.Passes(method.Value).Count;
        Output.Line($"Overwriting the {ByteSize.Format(drive.Free)} of free space on {drive.Letter}: with {WipeMethods.Name(method.Value)}. The drive is full until it finishes; Stop from the icon by the clock removes the filler files.");
        if (drive.Kind is MediaKind.Ssd or MediaKind.NvmeSsd) Output.Line("On SSDs, Windows already erases deleted data in the background, so this mostly adds wear.");
        var meter = new WipeMeter();
        try
        {
            FreeSpaceWiper.Wipe(drive.Root, passes, () => new DriveInfo(drive.Root).AvailableFreeSpace,
                new Reporter<WipeProgress>(p => _run?.Step((int)WipeMeter.Percent(p), 100, meter.Describe(p, timeLeft: true))), RunToken);
        }
        catch (OperationCanceledException)
        {
            Output.Line("Stopped. The filler files were removed.");
            return Partly;
        }
        ActivityLog.Write("Drive Wiper", $"Wiped free space on {drive.Letter}: with {WipeMethods.Name(method.Value)} (command line)");
        Output.Line($"Free space on {drive.Letter}: has been wiped.");
        return Ok;
    }

    // ---------- Integrity Check ----------

    private static int Integrity(ToolArgs t)
    {
        var action = t.Action("", "sfc", "dism", "chkdsk");
        if (action == "") return Fail(BadArgs, "Say which check: /integrity sfc, /integrity dism or /integrity chkdsk [D:]. Add /repair to repair.");
        if (!Elevation.IsAdministrator) return NeedsAdmin("Integrity Check (Windows' own tools)");
        var repair = t.Has("repair");
        string exe, title, what;
        string[] args;
        string? input = null;
        string windowsLetter = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\")[..1].ToUpperInvariant();
        switch (action)
        {
            case "sfc":
                (exe, args, title, what) = ("sfc.exe", IntegrityCheck.SfcArgs(repair), "Windows System Files", repair ? "Repair" : "Check");
                break;
            case "dism":
                (exe, args, title, what) = ("dism.exe", IntegrityCheck.DismArgs(repair), "Windows Component Store", repair ? "Repair" : "Check");
                break;
            default:
                var letter = t.Targets("chkdsk").FirstOrDefault() is { } w ? Letter(w) : windowsLetter;
                if (letter is null) return Fail(BadArgs, "Name the drive: /integrity chkdsk D:.");
                var info = new DriveInfo(letter + ":\\");
                if (!info.IsReady) return Fail(BadArgs, $"{letter}: isn't ready.");
                if (!IntegrityCheck.CanCheck(info.DriveFormat)) return Fail(BadArgs, $"{letter}: is {info.DriveFormat}, which chkdsk can't check.");
                what = repair ? (t.Has("badsectors") ? "Repair and Look for Bad Sectors" : "Repair") : "Check";
                (exe, args, title) = ("chkdsk.exe", IntegrityCheck.ChkdskArgs(letter, info.DriveFormat, repair, t.Has("badsectors"), letter == windowsLetter), "File System");
                what += $" {letter}:";
                if (repair) input = "Y\r\nY\r\n";
                break;
        }
        BeginRun($"Integrity Check: {title}, {what}", t.Has, t.Value, t.Silent);
        Output.Line($"> {exe} {string.Join(" ", args)}");
        var run = Wait(IntegrityCheck.RunAsync(exe, args, new Reporter<string>(line => { if (line.Trim().Length > 0 && IntegrityCheck.PercentOf(line) is null) Output.Line(line); }),
            new Reporter<int>(p => _run?.Step(p, 100, $"{title}: {what}")), RunToken, input));
        var result = action switch
        {
            "sfc" => IntegrityCheck.ReadSfc(run.Lines, repair),
            "dism" => IntegrityCheck.ReadDism(run.ExitCode, run.Lines, repair),
            _ => IntegrityCheck.ReadChkdsk(run.ExitCode, repair, repair && IntegrityCheck.IsScheduledAtRestart(what[^2..^1])),
        };
        try { IntegrityCheck.SaveReport(Settings.Data.Reports, title, what, run.Lines, result, DateTime.Now); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        ActivityLog.Write("Integrity Check", $"{title}: {what}, {IntegrityResultText.Name(result)} (exit code {run.ExitCode}, command line)");
        Output.Line("");
        Output.Line($"{title}: {IntegrityResultText.Name(result)}.");
        return result is IntegrityResult.Healthy or IntegrityResult.Repaired or IntegrityResult.RestartNeeded ? Ok : Partly;
    }

    // ---------- Sector Viewer ----------

    private static int Sectors(ToolArgs t)
    {
        if (t.Words.Count == 0) return Fail(BadArgs, "Name a disk number or an image file: /sectors 1 /sector:0.");
        if (!long.TryParse(t.Value("sector") ?? "0", out var first) || first < 0) return Fail(BadArgs, "/sector: takes a sector number.");
        var count = t.Int("count", 1, 1, 64);
        if (count is null) return Fail(BadArgs, "/count: takes 1 to 64.");
        SectorSource source;
        var what = string.Join(" ", t.Words);
        if (int.TryParse(what, out var number))
        {
            if (!Elevation.IsAdministrator) return NeedsAdmin("Reading a disk's sectors");
            var disk = DriveWiper.ListDisks().FirstOrDefault(d => d.Number == number);
            if (disk is null) return Fail(BadArgs, $"There's no Disk {number}. Run /wiper or /usbwriter to see the disks.");
            source = SectorSource.OpenDisk(number, disk.Name, disk.Size);
        }
        else
        {
            var path = FullPath(what);
            if (!File.Exists(path)) return Fail(BadArgs, $"'{path}' isn't a disk number or a file.");
            source = SectorSource.OpenFile(path);
        }
        using (source)
        {
            for (long s = first; s < first + count.Value; s++)
            {
                byte[] data;
                try { data = source.Read(s); }
                catch (Exception e) when (e is IOException or ArgumentOutOfRangeException) { return Fail(Partly, $"Sector {s:N0} can't be read: {e.Message}"); }
                var kind = SectorViewer.Kind(data, s, data.Length);
                Output.Line($"Sector {s:N0} of {what}" + (kind is null ? "" : $": {kind}"));
                foreach (var line in SectorViewer.HexLines(data, s * data.Length)) Output.Line(line);
                foreach (var f in SectorViewer.Describe(data, s, data.Length)) Output.Line($"  {f.Name}: {f.Value}");
                Output.Line("");
            }
        }
        return Ok;
    }

    // ---------- Virtual Drives ----------

    private static int VirtualDrivesCommand(ToolArgs t)
    {
        var action = t.Action("list", "list", "mount", "unmount");
        try
        {
            if (action == "list")
                return Table(t, new[] { "Drive", "Kind", "Size", "Image" },
                    Wait(VirtualDrives.ListAsync(RunToken)).Select(m => Row(m.Letters, m.Kind, ByteSize.Format(m.Size), m.ImagePath)),
                    "No ISO, VHD or VHDX files are open as drives.");
            var target = string.Join(" ", t.Targets(action));
            if (target.Length == 0) return Fail(BadArgs, $"Name the image: /virtualdrives {action} IMAGE.");
            if (action == "unmount" && Letter(target) is { } letter)
            {
                var mounted = Wait(VirtualDrives.ListAsync(RunToken)).FirstOrDefault(m => m.Letters.Contains(letter + ":", StringComparison.OrdinalIgnoreCase));
                if (mounted is null) return Fail(BadArgs, $"{letter}: isn't an open image. Run /virtualdrives to see them.");
                target = mounted.ImagePath;
            }
            var path = FullPath(target);
            if (!File.Exists(path)) return Fail(BadArgs, $"'{path}' isn't a file.");
            if (VirtualDrives.NeedsAdministrator(path) && !Elevation.IsAdministrator) return NeedsAdmin("Opening VHD and VHDX files");
            if (action == "mount")
            {
                var letters = Wait(VirtualDrives.MountAsync(path, t.Has("readonly"), RunToken));
                ActivityLog.Write("Virtual Drives", $"Mounted {path} as {letters} (command line)");
                Output.Line($"{Path.GetFileName(path)} is open as {letters}.");
                return Ok;
            }
            Wait(VirtualDrives.UnmountAsync(path, RunToken));
            ActivityLog.Write("Virtual Drives", $"Unmounted {path} (command line)");
            Output.Line($"Closed {Path.GetFileName(path)}.");
            return Ok;
        }
        catch (Exception e) when (e is PowerShellRunner.Failed or IOException or InvalidOperationException)
        {
            return Fail(Partly, VirtualDrives.Explain(e.Message));
        }
    }

    // ---------- Windows Image ----------

    private static int WindowsImageCommand(ToolArgs t)
    {
        if (t.Words.Count == 0) return Fail(BadArgs, "Name the image: /windowsimage install.wim (or .esd, or a Windows ISO).");
        var path = FullPath(string.Join(" ", t.Words));
        if (!File.Exists(path)) return Fail(BadArgs, $"'{path}' isn't a file.");
        IReadOnlyList<WimImage> editions;
        if (ArchiveFormats.Detect(path) is ArchiveFormat.Iso)
        {
            using var iso = ArchiveReader.Open(path);
            var item = iso.Items.FirstOrDefault(i => i.Path.Equals("sources/install.wim", StringComparison.OrdinalIgnoreCase))
                       ?? iso.Items.FirstOrDefault(i => i.Path.Equals("sources/install.esd", StringComparison.OrdinalIgnoreCase));
            if (item is null || iso.StreamOf(item) is not { } open) return Fail(BadArgs, "That ISO has no sources\\install.wim or install.esd, so it isn't a Windows image.");
            using var s = open();
            editions = Dism.ReadEditions(s);
        }
        else
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            editions = Dism.ReadEditions(s);
        }
        return Table(t, new[] { "Index", "Edition", "Size", "Description" },
            editions.Select(e => Row(e.Index.ToString(), e.Name, ByteSize.Format(e.SizeBytes), e.Description)), "No editions found: is it a Windows image?");
    }

    // ---------- Disc Burner ----------

    private static int Burner(ToolArgs t)
    {
        var action = t.Action("list", "list", "burn", "erase", "eject");
        if (!DiscBurner.IsAvailable) return Fail(Partly, "Windows' disc burning (IMAPI2) isn't available on this PC.");
        var recorders = DiscBurner.ListRecorders();
        if (action == "list")
            return Table(t, new[] { "Drive", "Writes", "Disc" },
                recorders.Select(r =>
                {
                    var m = DiscBurner.ReadMedia(r.Id);
                    var disc = !m.Present ? "No Disc" : $"{m.TypeName}{(m.Blank ? ", Blank" : "")}{(m.Rewritable ? ", Rewritable" : "")}, {ByteSize.Format(m.FreeBytes)} free";
                    return Row(r.Letter.Length > 0 ? r.Letter : r.Name, r.Writes, disc);
                }), "No disc drive that can write was found.");
        DiscRecorder? recorder;
        if (t.Value("drive") is { } d)
        {
            var letter = Letter(d);
            recorder = recorders.FirstOrDefault(r => Letter(r.Letter) == letter);
            if (recorder is null) return Fail(BadArgs, $"{d} isn't a disc drive that can write. Run /burner to see them.");
        }
        else if (recorders.Count == 1) recorder = recorders[0];
        else return Fail(BadArgs, recorders.Count == 0 ? "No disc drive that can write was found." : "There's more than one disc drive: add /drive:E:.");
        if (action == "eject") { DiscBurner.Eject(recorder.Id); Output.Line($"Ejected {recorder.Display}."); return Ok; }
        var percent = new Reporter<double>(p => _run?.Step((int)(p * 100), 100, action == "burn" ? "Burning" : "Erasing"));
        try
        {
            if (action == "erase")
            {
                BeginRun("Erase Disc", t.Has, t.Value, t.Silent);
                DiscBurner.Erase(recorder.Id, t.Has("full"), percent, RunToken);
                ActivityLog.Write("Disc Burner", $"Erased the disc in {recorder.Display} (command line)");
                Output.Line("The disc is erased.");
                return Ok;
            }
            var image = string.Join(" ", t.Targets("burn"));
            if (image.Length == 0) return Fail(BadArgs, "Name the image: /burner burn IMAGE.iso.");
            image = FullPath(image);
            if (!File.Exists(image)) return Fail(BadArgs, $"'{image}' isn't a file.");
            BeginRun("Burn " + Path.GetFileName(image), t.Has, t.Value, t.Silent);
            using var log = ArchiveLog.Start("Burn " + Path.GetFileName(image));
            DiscBurner.BurnImage(recorder.Id, image, t.Has("erase"), percent, RunToken, log);
            ActivityLog.Write("Disc Burner", $"Burned {image} in {recorder.Display} (command line)");
            Output.Line($"Burned {Path.GetFileName(image)}.");
            return Ok;
        }
        catch (System.Runtime.InteropServices.COMException e) { return Fail(Partly, DiscBurner.Explain(e)); }
    }

    // ---------- USB Writer ----------

    private static int UsbWriterList(ToolArgs t) =>
        Table(t, new[] { "Disk", "Drive", "Type", "Size", "Model" },
            UsbWriter.ListTargets(t.Has("all")).Select(d => Row(d.Number.ToString(), d.LetterText, d.KindName, ByteSize.Format(d.Size), d.Model)),
            "No USB drive is plugged in.", "Writing an image erases the whole drive, so it's done in the window: KodiakCleaner.exe --page=usbwriter.");

    // ---------- Driver Cleaner ----------

    private static int Drivers(ToolArgs t)
    {
        DriverVendor? vendor = null;
        if (t.Value("vendor") is { } v)
        {
            vendor = v.ToLowerInvariant() switch
            {
                "nvidia" => DriverVendor.Nvidia, "amd" => DriverVendor.Amd, "intel" => DriverVendor.Intel, "realtek" => DriverVendor.Realtek, _ => null,
            };
            if (vendor is null) return Fail(BadArgs, "/vendor: takes nvidia, amd, intel or realtek.");
        }
        var packages = DriverTools.ListPackages();
        var inUse = DriverTools.PackagesInUse();
        var vendors = vendor is { } one ? new[] { one } : Enum.GetValues<DriverVendor>();
        var rows = vendors.SelectMany(vd => packages.Where(p => DriverCleaner.IsCandidate(p, vd))
            .Select(p => Row(DriverCleaner.Name(vd), p.PublishedName, p.ClassName, p.Version, p.Date, inUse.Contains(p.PublishedName) ? "In Use" : "", p.Description)));
        return Table(t, new[] { "Maker", "Package", "Kind", "Version", "Date", "State", "Description" }, rows, "No driver packages from these makers.",
            "Removing drivers is done in the window (KodiakCleaner.exe --page=drivers), best in Safe Mode with a restart.");
    }
}
