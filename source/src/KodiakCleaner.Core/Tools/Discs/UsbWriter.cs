using KodiakCleaner.Core.Util;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using KodiakCleaner.Core.Tools.Archives;
using Microsoft.Win32.SafeHandles;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>What the USB tools report while they run: a step in words and, when it can tell, how far along (0 to 1).</summary>
public sealed record UsbProgress(string Step, double? Fraction);

/// <summary>
/// Writes to and reads from whole USB drives: flash an image byte for byte (with read-back), save a drive as an image, make a
/// Windows or Linux USB drive from an ISO, and install Windows onto a USB drive. Every drive goes through Drive Wiper's guard
/// (<see cref="DriveWiper.ListDisks"/>: never the Windows disk or anything Kodiak Cleaner, your files or programs live on) and is
/// checked again right before it's written. Needs administrator rights.
/// </summary>
[SupportedOSPlatform("windows")]
public static unsafe class UsbWriter
{
    private const int Chunk = 4 * 1024 * 1024;

    /// <summary>Disks the USB tools may write: allowed by the guard and on USB, SD or removable media (all allowed disks when <paramref name="anyDisk"/>).</summary>
    public static List<WipeDisk> ListTargets(bool anyDisk = false) =>
        DriveWiper.ListDisks().Where(d => d.CanWipe && (anyDisk || IsUsbOrRemovable(d))).ToList();

    /// <summary>On USB, an SD reader or removable media: what the USB tools list without Show Non-USB Drives.</summary>
    public static bool IsUsbOrRemovable(WipeDisk d) => d.Removable || DriveMedia.ReadDisk(d.Number)?.IsUsb == true;

    /// <summary>Disks that may be read (saved as an image): every disk when <paramref name="anyDisk"/>, else USB, SD and removable ones.</summary>
    public static List<WipeDisk> ListSources(bool anyDisk = false) =>
        DriveWiper.ListDisks().Where(d => anyDisk || IsUsbOrRemovable(d)).ToList();

    /// <summary>Looks again right before writing: the same disk (number, model, serial, size) must still be there and allowed.</summary>
    public static void Recheck(WipeDisk disk)
    {
        var now = DriveWiper.ListDisks().FirstOrDefault(d => d.Number == disk.Number);
        if (now is null || !now.CanWipe || now.Size != disk.Size || now.Serial != disk.Serial || now.Model != disk.Model)
            throw new InvalidOperationException(now is { CanWipe: false } ? now.Reason : "The drive changed since it was listed. Refresh the list and choose it again.");
    }

    // ---------------------------------------------------------------------------------------------- flash an image

    /// <summary>
    /// Opens an image for flashing: a plain .img/.iso/.bin/.raw, or one inside .gz, .xz, .bz2 or a ZIP (its biggest file). Returns
    /// the stream of the image's bytes, its size when known, and the source file's position (for progress on compressed images).
    /// </summary>
    public static (Stream Data, long? Size, Func<double> Progress, IDisposable Owner) OpenImage(string path)
    {
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        double Pos() => fs.Length == 0 ? 1 : fs.Position / (double)fs.Length;
        try
        {
            switch (ArchiveFormats.Detect(fs, path))
            {
                case ArchiveFormat.GZip:
                {
                    // gzip keeps the size (mod 4 GB) in its last four bytes: trust it only for images under 4 GB.
                    fs.Position = fs.Length - 4;
                    var tail = new byte[4];
                    fs.ReadExactly(tail);
                    long isize = BitConverter.ToUInt32(tail);
                    fs.Position = 0;
                    return (new GZipStream(fs, CompressionMode.Decompress), fs.Length < (4L << 30) && isize >= fs.Length / 4 ? isize : null, Pos, fs);
                }
                case ArchiveFormat.Xz:
                    fs.Position = 0;
                    return (new SharpCompress.Compressors.Xz.XZStream(fs), null, Pos, fs);
                case ArchiveFormat.BZip2:
                    fs.Position = 0;
                    return (SharpCompress.Compressors.BZip2.BZip2Stream.Create(fs, SharpCompress.Compressors.CompressionMode.Decompress, false, false, false), null, Pos, fs);
                case ArchiveFormat.Zip:
                {
                    fs.Position = 0;
                    var zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);
                    var entry = zip.Entries.Where(e => e.Length > 0).OrderByDescending(e => e.Length).FirstOrDefault()
                        ?? throw new ArchiveException("This ZIP has no image in it.");
                    return (entry.Open(), entry.Length, Pos, zip);
                }
                default:
                    fs.Position = 0;
                    return (fs, fs.Length, Pos, fs);
            }
        }
        catch { fs.Dispose(); throw; }
    }

    /// <summary>
    /// Writes an image to the whole drive, byte for byte, then (when <paramref name="verify"/>) reads it back and compares SHA-256.
    /// Every volume on the drive is locked and dismounted first. Returns the image's SHA-256.
    /// </summary>
    public static string Flash(WipeDisk disk, string imagePath, bool verify, IProgress<UsbProgress>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        Recheck(disk);
        var (data, size, sourcePos, owner) = OpenImage(imagePath);
        using var _ = owner;
        if (size is { } known && known > disk.Size)
            throw new ArchiveException($"The image ({ByteText(known)}) is bigger than the drive ({ByteText(disk.Size)}).");
        log.Line($"Flashing {imagePath} ({(size is { } s ? $"{s:N0} bytes" : "size unknown, compressed")}) to {disk.Name} ({disk.Size:N0} bytes)");
        var job = JobProgress.For(progress);
        progress = job;
        double bytes = size ?? new FileInfo(imagePath).Length;
        job.Plan([("write", bytes), ("verify", verify ? bytes * JobProgress.ReadBack : 0)]);
        job.Begin("write");
        progress?.Report(new UsbProgress($"Locking {disk.Drives}…", null));
        var locks = DriveWiper.LockVolumes(disk.Number);
        long written = 0;
        string hash;
        var buffer = (byte*)NativeMemory.AlignedAlloc(Chunk, 4096);
        try
        {
            using var h = OpenDisk(disk.Number, write: true);
            long length = DriveMedia.Native.Length(h);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var span = new Span<byte>(buffer, Chunk);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                int got = Fill(data, span);
                if (got == 0) break;
                sha.AppendData(span[..got]);
                int write = (got + 511) & ~511; // whole sectors; the tail of the last one is zeros
                if (write > got) span[got..write].Clear();
                if (written + write > length) throw new ArchiveException($"The image is bigger than the drive ({ByteText(length)}).");
                RandomAccess.Write(h, span[..write], written);
                written += write;
                progress?.Report(new UsbProgress($"Writing… {ByteText(written)}{(size is { } t ? $" of {ByteText(t)}" : "")}",
                    size is { } total and > 0 ? Math.Min(1, written / (double)total) : sourcePos()));
                if (got < Chunk) break;
            }
            // A drive that held a GPT image before (ChromeOS leaves about thirty partitions) keeps its backup partition table in the
            // last sectors; clear the last 1 MB past the image so Windows doesn't find the old partitions there (Ted, 2026-11-27).
            const int Tail = 1 << 20;
            if (length - written >= Tail + 4096)
            {
                span[..Tail].Clear();
                RandomAccess.Write(h, span[..Tail], (length - Tail) & ~4095L);
                log.Line("Cleared the last 1 MB (an old backup partition table)");
            }
            DriveMedia.Native.Control(h, DriveMedia.Native.IoctlDiskUpdateProperties);
            hash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
        }
        finally
        {
            NativeMemory.AlignedFree(buffer);
            foreach (var l in locks) l.Dispose();
        }
        log.Line($"Wrote {written:N0} bytes, SHA-256 {hash}");
        ActivityLog.Write("Archives and Discs", $"flashed {Path.GetFileName(imagePath)} to {disk.Name} ({ByteText(disk.Size)})");
        if (verify)
        {
            job.Begin("verify");
            progress?.Report(new UsbProgress("Reading the drive back to check it…", 0));
            var (data2, _, _, owner2) = OpenImage(imagePath);
            using (owner2)
            using (var h = OpenDisk(disk.Number, write: false))
            {
                long mismatch = Compare(h, data2, written, p => progress?.Report(new UsbProgress($"Checking… {p:P0}", p)), ct);
                if (mismatch >= 0)
                {
                    log.Line($"Read-back differs at byte {mismatch:N0}");
                    throw new ArchiveException($"The drive didn't read back the same as the image (first difference at {ByteText(mismatch)}). The drive may be failing, or a fake-capacity drive.");
                }
            }
            log.Line("Verified: the drive reads back the same as the image");
        }
        RefreshDisk(disk.Number);
        return hash;
    }

    private static int Fill(Stream s, Span<byte> buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = s.Read(buffer[total..]);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    private static long Compare(SafeFileHandle h, Stream image, long length, Action<double> progress, CancellationToken ct)
    {
        var a = (byte*)NativeMemory.AlignedAlloc(Chunk, 4096);
        var b = new byte[Chunk];
        try
        {
            var disk = new Span<byte>(a, Chunk);
            for (long at = 0; at < length; at += Chunk)
            {
                ct.ThrowIfCancellationRequested();
                int count = (int)Math.Min(Chunk, length - at);
                int got = Fill(image, b.AsSpan(0, count));
                if (got < count) Array.Clear(b, got, count - got);
                if (RandomAccess.Read(h, disk[..count], at) < count) return at;
                if (!disk[..count].SequenceEqual(b.AsSpan(0, count)))
                    for (int i = 0; i < count; i++) if (disk[i] != b[i]) return at + i;
                progress(Math.Min(1, (at + count) / (double)length));
            }
            return -1;
        }
        finally { NativeMemory.AlignedFree(a); }
    }

    private static SafeFileHandle OpenDisk(int number, bool write)
    {
        var h = DriveMedia.Native.Open($@"\\.\PhysicalDrive{number}",
            DriveMedia.Native.GenericRead | (write ? DriveMedia.Native.GenericWrite : 0), 0x80000000 | 0x20000000); // write through, no buffering
        if (h.IsInvalid)
        {
            h.Dispose();
            throw new UnauthorizedAccessException("Windows wouldn't open the drive. Kodiak Cleaner needs administrator rights for this.");
        }
        return h;
    }

    private static void RefreshDisk(int number)
    {
        try
        {
            using var h = DriveMedia.Native.Open($@"\\.\PhysicalDrive{number}", DriveMedia.Native.GenericRead);
            if (!h.IsInvalid) DriveMedia.Native.Control(h, DriveMedia.Native.IoctlDiskUpdateProperties);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // ---------------------------------------------------------------------------------------------- bootable USB from an ISO

    /// <summary>
    /// Makes a bootable USB drive from a Windows or Linux ISO by copying its files (what most PCs start from): the drive is
    /// partitioned and formatted as chosen, every file is copied straight from the ISO, a Windows install.wim over 4 GB is split for
    /// FAT32 with Windows' own DISM, BIOS start-up code is written with the ISO's own bootsect.exe, Windows Setup gets the answer
    /// file for the picked setup steps, and Linux gets its persistence file. Windows To Go installs Windows itself instead.
    /// Returns the new drive letter.
    /// </summary>
    public static string MakeBootable(WipeDisk disk, string isoPath, BootableUsbOptions o, IProgress<UsbProgress>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        Recheck(disk);
        var job = JobProgress.For(progress);
        progress = job;
        using var iso = ArchiveReader.Open(isoPath);
        var paths = iso.Items.Where(i => !i.IsFolder).Select(i => i.Path).ToList();
        bool windows = UsbPlans.IsWindowsSetup(paths);
        var linux = UsbPlans.DetectLinux(paths);
        log.Line($"Bootable USB from {isoPath}: {(windows ? "Windows setup" : linux is { } l ? $"Linux ({l})" : "other")} image, {paths.Count:N0} files, " +
                 $"{(o.Gpt ? "GPT" : "MBR")}, {o.Target}, {o.FileSystem}, cluster {o.ClusterSize}, label '{o.Label}', quick {o.QuickFormat}, bad-block passes {o.BadBlockPasses}");
        if (windows && o.WindowsOption == WindowsImageOption.WindowsToGo) return InstallWindowsToGo(disk, isoPath, iso, o, progress, ct, log);

        long total = iso.TotalSize;
        if (total > disk.Size) throw new ArchiveException($"The ISO's files ({ByteText(total)}) don't fit on the drive ({ByteText(disk.Size)}).");
        bool startPart = UsbPlans.NeedsStartPartition(o);
        if (startPart && !windows)
            throw new ArchiveException("Only Windows images can be NTFS or exFAT for UEFI PCs. Pick FAT32, or BIOS (Older PCs) as the target system.");
        bool small = UsbPlans.UsesSmallStart(o);
        if (o.SmallStartPartition && startPart && !small) log.Line("The small start-up partition needs NTFS, so Microsoft's start-up files are used.");
        var startFiles = startPart && !small ? iso.Items.Where(i => !i.IsFolder && UsbPlans.IsStartFile(i.Path)).ToList() : [];
        int startMb = small ? UsbPlans.SmallStartMb : UsbPlans.StartPartitionMb(startFiles.Sum(i => i.Size));

        bool fat32 = o.FileSystem.Equals("FAT32", StringComparison.OrdinalIgnoreCase);

        // install.esd converted to install.wim (Ted, 2026-11-28) isn't copied as it is; DISM writes the WIM below.
        // So is a split install.swm set (Ted: "always converted into a .wim"); an image that already has install.wim keeps it.
        bool hasWim = iso.Items.Any(i => !i.IsFolder && i.Path.Replace('\\', '/').TrimStart('/').Equals("sources/install.wim", StringComparison.OrdinalIgnoreCase));
        var install = windows && o.ConvertEsdToWim && !hasWim ? iso.Items.Where(i => !i.IsFolder && UsbPlans.IsInstallSwm(i.Path)).ToList() : [];
        // Copy every file except a too-big install.wim, which DISM splits below.
        var big = fat32 ? iso.Items.Where(i => !i.IsFolder && !install.Contains(i) && i.Size >= 4L * 1024 * 1024 * 1024).ToList() : [];
        foreach (var b in big.Where(b => !b.Path.EndsWith(".wim", StringComparison.OrdinalIgnoreCase) && !b.Path.EndsWith(".esd", StringComparison.OrdinalIgnoreCase)))
            throw new ArchiveException($"'{b.Path}' is over 4 GB, which FAT32 can't hold. Pick NTFS (BIOS only) or flash the image instead.");
        var copy = iso.Items.Where(i => !i.IsFolder && !big.Contains(i) && !install.Contains(i)).ToList();
        long copyBytes = copy.Sum(i => i.Size), startBytes = startFiles.Sum(i => i.Size);
        // One overall percentage for the whole job (Ted, 2026-11-28), each step weighed by about how long it takes.
        job.Plan([
            ("badblocks", o.BadBlockPasses > 0 ? disk.Size * (double)(o.BadBlockPasses + 1) : 0),
            ("partition", o.QuickFormat ? JobProgress.QuickSetup : disk.Size),
            ("copy", copyBytes),
            ("start", startPart ? (small ? JobProgress.Tiny : startBytes) : 0),
            ("split", big.Sum(b => b.Size * 2.0)),
            ("convert", install.Sum(i => i.Size) * (o.FastConvert ? JobProgress.ConvertEsdFast : JobProgress.ConvertEsd)),
            ("bootfiles", windows && o.Use2023BootFiles ? JobProgress.Tiny : 0),
            ("persistence", !windows && linux is not null ? o.PersistenceMb * 1048576.0 : 0),
            ("verify", o.Verify ? (copyBytes + startBytes) * JobProgress.ReadBack : 0),
            ("finish", JobProgress.Tiny),
        ]);

        if (o.BadBlockPasses > 0) { job.Begin("badblocks"); CheckBadBlocks(disk, o.BadBlockPasses, progress, ct, log); }
        job.Begin("partition");
        progress?.Report(new UsbProgress("Partitioning and formatting the drive…", null));
        List<string> made;
        try { made = Partition(disk, UsbPlans.SetupDriveScript(disk.Number, disk.Size, o, startMb), log, startPart ? 2 : 1); }
        catch (ArchiveException ex) when (o.Gpt && disk.Size <= 2048L << 30)
        {
            // GPT when possible (Ted, 2026-11-28); a USB drive that won't take it is set up as MBR, which UEFI PCs start just the same.
            log.Line($"GPT didn't work ({ex.Message}). Setting the drive up as MBR instead.");
            progress?.Report(new UsbProgress("The drive didn't take GPT, so it's being set up as MBR…", null));
            o = o with { Gpt = false };
            made = Partition(disk, UsbPlans.SetupDriveScript(disk.Number, disk.Size, o, startMb), log, startPart ? 2 : 1);
        }
        var letter = made[0].TrimEnd('\\');
        string? startRoot = null;
        if (startPart)
        {
            var roots = made;
            startRoot = roots.FirstOrDefault(r => FormatOf(r) is "FAT32" or "FAT" or "FAT12" or "FAT16") ?? throw new ArchiveException("The start-up partition didn't get a drive letter.");
            letter = (roots.FirstOrDefault(r => r != startRoot) ?? throw new ArchiveException("The main partition didn't get a drive letter.")).TrimEnd('\\');
            log.Line($"Main partition {letter}, start-up partition {startRoot} ({startMb} MB)");
        }
        var root = letter + "\\";
        long copied = 0;
        job.Begin("copy");
        var batch = new DirectProgress<long>(n => progress?.Report(new UsbProgress($"Copying files… {ByteText(n)} of {ByteText(copyBytes)}", n / (double)Math.Max(1, copyBytes))));
        iso.Extract(copy, root, "", overwrite: true, batch, ct);
        copied = copy.Sum(i => i.Size);
        log.Line($"Copied {copy.Count:N0} files ({copied:N0} bytes)");
        if (startRoot is not null)
        {
            // UEFI reads only FAT32: its start-up files (and the boot.wim they start) go on the small partition too.
            job.Begin("start");
            progress?.Report(new UsbProgress("Copying the UEFI start-up files…", null));
            if (small)
            {
                // The small start-up partition (opt-in): a signed loader and NTFS driver that start Setup from the NTFS partition.
                foreach (var (resource, rel) in UsbPlans.SmallStartFiles)
                {
                    var target = Path.Combine(startRoot, rel.Replace('/', '\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    using var src = UsbPlans.OpenSmallStartFile(resource);
                    using var dst = File.Create(target);
                    src.CopyTo(dst);
                }
                log.Line($"Wrote the small start-up partition's {UsbPlans.SmallStartFiles.Count} files to {startRoot}");
            }
            else
            {
                iso.Extract(startFiles, startRoot, "", overwrite: true, new DirectProgress<long>(n => progress?.Report(new UsbProgress(
                    $"Copying the UEFI start-up files… {ByteText(n)} of {ByteText(startBytes)}", n / (double)Math.Max(1, startBytes)))), ct);
                log.Line($"Copied {startFiles.Count:N0} start-up files to {startRoot}");
            }
        }

        foreach (var wim in big)
        {
            job.Begin("split");
            progress?.Report(new UsbProgress($"Splitting {wim.Name} into pieces FAT32 can hold (Windows' DISM)…", null));
            var temp = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Archives", "wim-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                ArchiveWriter.RequireSpace(Path.GetTempPath(), wim.Size + (64L << 20), "the temporary copy of " + wim.Name, log);
                var local = iso.Extract([wim], temp, wim.Parent, overwrite: true, null, ct).Single();
                var swm = Path.Combine(root, wim.Parent.Replace('/', '\\'), Path.GetFileNameWithoutExtension(wim.Name) + ".swm");
                Dism.SplitImage(local, swm, 3800, log, ct);
            }
            finally { try { Directory.Delete(temp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        }

        if (install.Count > 0) job.Begin("convert");
        if (install.Count > 0 && !ConvertInstall(iso, install, root, fat32, o.FastConvert, o.Verify, o.ConvertEditions, progress, ct, log))
        {
            // DISM couldn't read it (old encrypted ESDs from 2015-2016 download media, for one): copy it as it is, as the image had it.
            iso.Extract(install, root, "", overwrite: true, null, ct);
            copy.AddRange(install);
            log.Line($"Copied the original {string.Join(", ", install.Select(i => i.Name))} instead");
        }

        var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (windows && o.Use2023BootFiles)
        {
            job.Begin("bootfiles");
            progress?.Report(new UsbProgress("Putting in the 2023-signed start-up files…", null));
            foreach (var r in new[] { root, startRoot }.OfType<string>())
                foreach (var rel in Use2023BootFiles(r, UsbPlans.WindowsArchitecture(paths), log)) replaced.Add(rel);
        }

        if (windows)
        {
            if (!o.Gpt && o.Target != TargetSystem.Uefi) WriteBiosBootCode(root, letter, log);
            if (o.Setup is { Any: true } setup)
            {
                File.WriteAllText(Path.Combine(root, "autounattend.xml"), UsbPlans.Autounattend(setup, UsbPlans.WindowsArchitecture(paths)), new System.Text.UTF8Encoding(false));
                log.Line("Wrote autounattend.xml");
            }
        }
        else if (linux is { } kind && o.PersistenceMb > 0)
        {
            job.Begin("persistence");
            progress?.Report(new UsbProgress($"Making {o.PersistenceMb:N0} MB of persistence…", null));
            AddPersistence(root, kind, o.PersistenceMb, log);
        }
        if (o.ExtendedLabel) WriteExtendedLabel(root, iso, windows, isoPath, paths, o.Label, log);
        if (o.Verify)
        {
            // Check the drive afterwards (Ted, 2026-11-27): every copied file is read back from the drive and compared with the image.
            // autorun.inf is replaced by Extended Label and Icon Files, so the image's copy isn't compared.
            // So are the start-up files swapped for the 2023-signed ones.
            bool Replaced(ArchiveItem i) => (o.ExtendedLabel && i.Path.Replace('\\', '/').TrimStart('/').Equals("autorun.inf", StringComparison.OrdinalIgnoreCase))
                || replaced.Contains(i.Path.Replace('\\', '/').TrimStart('/'));
            var checks = copy.Where(i => !Replaced(i)).Select(i => (i, root)).Concat(startRoot is null ? [] : startFiles.Where(i => !Replaced(i)).Select(i => (i, startRoot))).ToList();
            job.Begin("verify");
            VerifyFiles(iso, checks, progress, ct, log);
        }
        job.Begin("finish");
        progress?.Report(new UsbProgress("Finishing up…", null));
        if (startRoot is not null)
        {
            var hide = UsbPlans.HideStartScript(startRoot, o.Gpt);
            var (ran, output) = DriveWiper.RunDiskpart(hide);
            log.Line("diskpart: " + string.Join(" | ", hide));
            var hideError = ran ? WipeMethods.DiskpartError(output) : WipeMethods.DiskpartError(output) ?? "no reason given";
            // Never fails the drive over this: it starts PCs the same with the partition showing.
            log.Line(hideError is null ? $"Hid the start-up partition ({startRoot} no longer shows in File Explorer)" : $"Couldn't hide the start-up partition: {hideError}");
        }
        if (!o.Gpt && o.Target != TargetSystem.Uefi && !windows)
            log.Line("Note: BIOS start-up for a non-Windows image copied as files needs its own boot loader; flashing the image is the sure way.");
        ActivityLog.Write("Archives and Discs", $"made a bootable USB drive from {Path.GetFileName(isoPath)} on {disk.Name}");
        return letter;
    }

    /// <summary>
    /// One install.wim from install.esd or a split install.swm set (Ted, 2026-11-28): the files are copied to a private temp folder, then
    /// every edition is exported with DISM (/Compress:max /CheckIntegrity; a split set read through /SWMFile) into sources\install.wim on
    /// the drive, or, on FAT32, into a temp WIM that's split into install.swm pieces when it's 4 GB or more. Returns false, after
    /// logging why, when DISM can't read the image (such as an encrypted ESD), so the caller copies it as it is.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static bool ConvertInstall(ArchiveReader iso, List<ArchiveItem> install, string root, bool fat32, bool fast, bool verify, IReadOnlyList<int>? only, IProgress<UsbProgress>? progress, CancellationToken ct, ArchiveLog log)
    {
        var buffer4M = new byte[4 << 20];
        var temp = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Archives", "wim-" + Guid.NewGuid().ToString("N")[..8]);
        var first = install.OrderBy(i => i.Name.Length).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).First(); // install.esd or install.swm
        bool split = UsbPlans.IsInstallSwm(first.Path);
        string kind = split ? "the split install.swm image" : "install.esd";
        long bytes = install.Sum(i => i.Size);
        try
        {
            progress?.Report(new UsbProgress($"Getting {kind} ready to convert…", null));
            ArchiveWriter.RequireSpace(Path.GetTempPath(), bytes * 3 + (64L << 20), "converting " + kind + " to install.wim", log);
            var locals = iso.Extract(install, temp, first.Parent, overwrite: true, null, ct);
            var source = locals.First(l => Path.GetFileName(l).Equals(first.Name, StringComparison.OrdinalIgnoreCase));
            string? pattern = split ? Path.Combine(Path.GetDirectoryName(source)!, "install*.swm") : null;
            IReadOnlyList<WimImage> editions;
            try { editions = Dism.GetImages(source, log, ct); }
            catch (ArchiveException ex)
            {
                log.Line($"Couldn't read {kind} to convert it ({ex.Message}). It may be an encrypted image from older Microsoft download media, which Windows' DISM can't open.");
                return false;
            }
            if (editions.Count == 0) { log.Line($"DISM found no editions in {kind}."); return false; }
            // Only the editions picked (Ted, 2026-11-28); a pick that matches none of them keeps every edition.
            if (only is { Count: > 0 } && editions.Where(e => only.Contains(e.Index)).ToList() is { Count: > 0 } picked && picked.Count < editions.Count)
            {
                log.Line($"Converting {picked.Count} of {editions.Count} editions: {string.Join(", ", picked.Select(e => e.Name))}");
                editions = picked;
            }
            var sources = Path.Combine(root, first.Parent.Replace('/', '\\'));
            Directory.CreateDirectory(sources);
            // Always made on this PC's own drive, then copied over in one go: DISM writes all over the file while it works, which a USB
            // drive does slowly (Ted, 2026-11-28: speed it up).
            var wim = Path.Combine(temp, "install.wim");
            for (int n = 0; n < editions.Count; n++)
            {
                var e = editions[n];
                int done = n;
                var (from, width) = UsbPlans.EditionShare(n, editions.Count);
                progress?.Report(new UsbProgress($"Converting {kind} to install.wim: {e.Name} ({n + 1} of {editions.Count})…", from));
                Dism.ExportImage(source, e.Index, wim, log, ct, pct => progress?.Report(new UsbProgress(
                    $"Converting {kind} to install.wim: {e.Name} ({done + 1} of {editions.Count}), {pct:0}%", from + width * pct / 100)), pattern, fast);
            }
            long size = new FileInfo(wim).Length;
            log.Line($"Converted {kind} ({bytes:N0} bytes) to install.wim ({size:N0} bytes), {editions.Count} edition(s)");
            // The finished file (or its install.swm pieces, split here on the PC too) goes to the drive in one pass each, and with Check
            // the Drive Afterwards on, each is read back from the drive and compared before the PC's copy is deleted (Ted, 2026-11-28).
            var pieces = new List<string>();
            if (fat32 && size >= UsbPlans.Fat32FileLimit)
            {
                progress?.Report(new UsbProgress("Splitting install.wim into pieces FAT32 can hold (Windows' DISM)…", null));
                var swmFolder = Path.Combine(temp, "swm");
                Directory.CreateDirectory(swmFolder);
                Dism.SplitImage(wim, Path.Combine(swmFolder, "install.swm"), 3800, log, ct);
                pieces.AddRange(Directory.GetFiles(swmFolder, "install*.swm").OrderBy(f => f.Length).ThenBy(f => f, StringComparer.OrdinalIgnoreCase));
            }
            else pieces.Add(wim);
            long all = pieces.Sum(f => new FileInfo(f).Length), moved = 0;
            var sums = new List<(string Drive, string Hash, long Length)>();
            foreach (var piece in pieces)
            {
                var target = Path.Combine(sources, Path.GetFileName(piece));
                var name = Path.GetFileName(piece);
                string hash = CopyHashed(piece, target, buffer4M, ct, n =>
                {
                    moved += n;
                    progress?.Report(new UsbProgress($"Copying {name} to the drive… {ByteText(moved)} of {ByteText(all)}", null));
                });
                sums.Add((target, hash, new FileInfo(piece).Length));
            }
            log.Line($"Copied {string.Join(", ", pieces.Select(Path.GetFileName))} ({all:N0} bytes) to {sources}");
            if (verify)
            {
                long read = 0;
                foreach (var (target, hash, length) in sums)
                {
                    var name = Path.GetFileName(target);
                    if (!File.Exists(target) || new FileInfo(target).Length != length)
                        throw new ArchiveException($"{name} on the drive isn't the size it was written at. The drive may be failing, or a fake-capacity drive.");
                    string back;
                    using (var dst = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan))
                        back = HashOf(dst, buffer4M, ct, n =>
                        {
                            read += n;
                            progress?.Report(new UsbProgress($"Checking {name} on the drive… {read * 100 / Math.Max(1, all)}%", null));
                        });
                    if (back != hash)
                    {
                        log.Line($"Read-back of {name} differs (written {hash}, drive {back})");
                        throw new ArchiveException($"{name} doesn't read back the same as it was written. The drive may be failing, or a fake-capacity drive.");
                    }
                }
                log.Line($"Verified {string.Join(", ", sums.Select(x => Path.GetFileName(x.Drive)))}: each reads back the same as written");
            }
            return true;
        }
        finally { try { Directory.Delete(temp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    }

    /// <summary>
    /// This PC's 2023-signed start-up files (Windows\Boot\EFI_EX, put there by recent Windows 11 updates), or null when it has none or
    /// its processor isn't the image's (amd64 or arm64).
    /// </summary>
    public static string? BootFiles2023Folder(string architecture = "amd64")
    {
        var pc = RuntimeInformation.OSArchitecture switch { Architecture.Arm64 => "arm64", Architecture.X64 => "amd64", _ => "" };
        if (pc != architecture) return null;
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Boot", "EFI_EX");
        return File.Exists(Path.Combine(folder, "bootmgfw_EX.efi")) ? folder : null;
    }

    /// <summary>
    /// Swaps the drive's start-up files for the 2023-signed ones (Ted, 2026-11-28): bootmgfw_EX.efi as efi\boot\bootx64.efi (bootaa64.efi on
    /// Arm), bootmgr_EX.efi as bootmgr.efi, and the _EX fonts, only where the drive already has that file. Returns the replaced paths.
    /// </summary>
    private static List<string> Use2023BootFiles(string root, string architecture, ArchiveLog log)
    {
        var done = new List<string>();
        var folder = BootFiles2023Folder(architecture);
        if (folder is null) { log.Line("No 2023-signed start-up files on this PC for this image, so the image's own were kept."); return done; }
        var fonts = Path.Combine(Path.GetDirectoryName(folder)!, "Fonts_EX");
        var pairs = new List<(string From, string To)>
        {
            (Path.Combine(folder, "bootmgfw_EX.efi"), architecture == "arm64" ? "efi/boot/bootaa64.efi" : "efi/boot/bootx64.efi"),
            (Path.Combine(folder, "bootmgr_EX.efi"), "bootmgr.efi"),
        };
        if (Directory.Exists(fonts))
            foreach (var f in Directory.GetFiles(fonts, "*_EX.ttf"))
                pairs.Add((f, "efi/microsoft/boot/fonts/" + Path.GetFileName(f)[..^7] + ".ttf"));
        foreach (var (from, to) in pairs)
        {
            var target = Path.Combine(root, to.Replace('/', '\\'));
            if (!File.Exists(from) || !File.Exists(target)) continue;
            File.SetAttributes(target, FileAttributes.Normal);
            File.Copy(from, target, overwrite: true);
            done.Add(to);
        }
        log.Line($"Put in {done.Count} 2023-signed start-up file(s) on {root}: {string.Join(", ", done)}");
        return done;
    }

    /// <summary>
    /// Extended Label and Icon Files (Ted, 2026-11-28): autorun.inf (replacing the image's own, whose run lines USB drives ignore) with a
    /// long drive name and an icon: setup.exe's own for Windows Setup, else autorun.ico, a lettered tile for the image's family.
    /// </summary>
    private static void WriteExtendedLabel(string root, ArchiveReader iso, bool windows, string isoPath, List<string> paths, string driveName, ArchiveLog log)
    {
        try
        {
            bool setupExe = windows && paths.Any(p => p.Replace('\\', '/').TrimStart('/').Equals("setup.exe", StringComparison.OrdinalIgnoreCase));
            var family = UsbPlans.IconFamily(windows, iso.VolumeName, Path.GetFileName(isoPath));
            string icon = setupExe ? "setup.exe,0" : "autorun.ico";
            if (!setupExe)
            {
                using var src = UsbPlans.OpenIcon(family);
                using var dst = File.Create(Path.Combine(root, "autorun.ico"));
                src.CopyTo(dst);
            }
            // Explorer shows autorun.inf's label instead of the volume's, so it repeats the drive name the user chose (Ted, 2026-11-28:
            // "The label name seems to have changed"); the long image title is only used when the drive has no name.
            var label = UsbPlans.ExplorerLabel(driveName, windows, iso.VolumeName, Path.GetFileName(isoPath), windows ? UsbPlans.WindowsArchitecture(paths) : "amd64");
            var inf = Path.Combine(root, "autorun.inf");
            if (File.Exists(inf)) File.SetAttributes(inf, FileAttributes.Normal);
            File.WriteAllText(inf, UsbPlans.AutorunInf(label, icon), System.Text.Encoding.Unicode);
            log.Line($"Wrote autorun.inf: label '{label}', icon {icon}{(setupExe ? "" : $" ({family})")}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Line("Couldn't write the drive name and icon: " + ex.Message); // never fails the drive over this
        }
    }

    /// <summary>
    /// Multi-Boot USB (Ted, 2026-11-27): partitions the drive (`MultiBoot.Script`), writes the start-up files and the menu to KODIAK BOOT,
    /// then copies each ISO into KODIAK ISOS\ISOs (and, with Check the Drive Afterwards, reads each back and compares SHA-256).
    /// Returns the ISO partition's letter.
    /// </summary>
    public static string MakeMultiBoot(WipeDisk disk, IReadOnlyList<string> isos, bool verify, IProgress<UsbProgress>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        Recheck(disk);
        var sizes = isos.Select(p => new FileInfo(p).Length).ToList();
        long total = sizes.Sum();
        if (total + ((MultiBoot.BootMb + 64L) << 20) > disk.Size)
            throw new ArchiveException($"The ISOs ({ByteText(total)}) don't fit on the drive ({ByteText(disk.Size)}).");
        var plan = MultiBoot.Plan(sizes, disk.Size);
        log.Line($"Multi-boot USB on {disk.Name}: {isos.Count} ISOs, {total:N0} bytes, data {plan.DataFileSystem}");

        progress?.Report(new UsbProgress("Partitioning and formatting the drive…", null));
        var roots = Partition(disk, MultiBoot.Script(disk.Number, plan.DataFileSystem), log, 2);
        string Root(string label) => roots.FirstOrDefault(r => VolumeLabel(r).Equals(label, StringComparison.OrdinalIgnoreCase))
                                      ?? throw new ArchiveException($"The {label} partition didn't get a drive letter.");
        string boot = Root(MultiBoot.BootLabel), data = Root(MultiBoot.IsoLabel);
        log.Line($"Start-up partition {boot}, ISO partition {data}");

        progress?.Report(new UsbProgress("Writing the start-up files and the menu…", null));
        foreach (var (resource, path) in MultiBoot.BootFiles)
        {
            var target = Path.Combine(boot, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var source = MultiBoot.OpenBootFile(resource);
            using var output = File.Create(target);
            source.CopyTo(output);
        }
        foreach (var path in MultiBoot.MenuPaths)
        {
            var target = Path.Combine(boot, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, MultiBoot.Menu(), new System.Text.UTF8Encoding(false));
        }
        log.Line($"Wrote {MultiBoot.BootFiles.Count} start-up files and the menu");

        AddIsos(Path.Combine(data, MultiBoot.IsoFolder), isos, verify, progress, ct, log);
        ActivityLog.Write("Archives and Discs", $"made a multi-boot USB drive with {isos.Count} ISOs on {disk.Name}");
        return data.TrimEnd('\\');
    }

    /// <summary>Copies ISOs into a multi-boot drive's ISOs folder (also used to add more later), optionally reading each back.</summary>
    public static void AddIsos(string folder, IReadOnlyList<string> isos, bool verify, IProgress<UsbProgress>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        Directory.CreateDirectory(folder);
        long total = isos.Sum(p => new FileInfo(p).Length), done = 0;
        var buffer = new byte[4 << 20];
        foreach (var iso in isos)
        {
            ct.ThrowIfCancellationRequested();
            var name = Path.GetFileName(iso);
            var target = Path.Combine(folder, name);
            string sourceHash;
            using (var input = new FileStream(iso, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan))
            using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.WriteThrough))
            using (var sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256))
            {
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, n);
                    sha.AppendData(buffer, 0, n);
                    done += n;
                    progress?.Report(new UsbProgress($"Copying {name}… {ByteText(done)} of {ByteText(total)}", done / (double)Math.Max(1, total)));
                }
                sourceHash = Convert.ToHexString(sha.GetHashAndReset());
            }
            log.Line($"Copied {name} ({new FileInfo(target).Length:N0} bytes), SHA-256 {sourceHash}");
            if (!verify) continue;
            progress?.Report(new UsbProgress($"Reading {name} back to check it…", null));
            using var back = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
            var readHash = HashOf(back, buffer, ct, null);
            if (!readHash.Equals(sourceHash, StringComparison.OrdinalIgnoreCase))
                throw new ArchiveException($"{name} didn't read back the same as the original. The drive may be failing or not as big as it says.");
            log.Line($"Checked {name}: reads back the same");
        }
    }

    private static string VolumeLabel(string root)
    {
        try { return new DriveInfo(root).VolumeLabel; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return ""; }
    }

    /// <summary>
    /// Reads each file back from the drive and compares its SHA-256 with the image's copy. A missing, short or different file stops with
    /// its name: the drive (or a fake-capacity one) didn't keep what was written.
    /// </summary>
    public static void VerifyFiles(ArchiveReader iso, IReadOnlyList<(ArchiveItem Item, string Root)> files, IProgress<UsbProgress>? progress, CancellationToken ct, ArchiveLog log)
    {
        long total = Math.Max(1, files.Sum(f => f.Item.Size)), done = 0;
        int checkedCount = 0;
        var buffer = new byte[1 << 20];
        foreach (var (item, root) in files)
        {
            ct.ThrowIfCancellationRequested();
            if (iso.StreamOf(item) is not { } open) continue; // a reader that can't hand out one file's bytes: nothing to compare with
            var onDrive = ArchiveTree.SafeTarget(root, item.Path) ?? throw new ArchiveException($"'{item.Path}' has a name that can't be checked.");
            if (!File.Exists(onDrive)) throw new ArchiveException($"'{item.Path}' is missing from the drive after copying. The drive may be failing.");
            string a, b;
            using (var src = open()) a = HashOf(src, buffer, ct, null);
            using (var dst = new FileStream(onDrive, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan))
                b = HashOf(dst, buffer, ct, n =>
                {
                    done += n;
                    progress?.Report(new UsbProgress($"Checking the drive: reading each file back… {done * 100 / total}%", done / (double)total));
                });
            if (a != b)
            {
                log.Line($"Read-back of {item.Path} differs (image {a}, drive {b})");
                throw new ArchiveException($"'{item.Path}' doesn't read back the same as in the image. The drive may be failing, or a fake-capacity drive.");
            }
            checkedCount++;
        }
        log.Line($"Verified {checkedCount:N0} files: each reads back the same as in the image");
    }

    /// <summary>Copies a file in one pass, returning the SHA-256 of what was written.</summary>
    private static string CopyHashed(string from, string to, byte[] buffer, CancellationToken ct, Action<long> copied)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using (var src = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan))
        using (var dst = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
        {
            int n;
            while ((n = src.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                dst.Write(buffer, 0, n);
                sha.AppendData(buffer, 0, n);
                copied(n);
            }
            dst.Flush(flushToDisk: true);
        }
        return Convert.ToHexString(sha.GetHashAndReset());
    }

    private static string HashOf(Stream s, byte[] buffer, CancellationToken ct, Action<long>? read)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int n;
        while ((n = s.Read(buffer, 0, buffer.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            sha.AppendData(buffer, 0, n);
            read?.Invoke(n);
        }
        return Convert.ToHexString(sha.GetHashAndReset());
    }

    /// <summary>Destructive bad-block check: writes each pass over the whole drive, the last one read back and compared.</summary>
    private static void CheckBadBlocks(WipeDisk disk, int passes, IProgress<UsbProgress>? progress, CancellationToken ct, ArchiveLog log)
    {
        var patterns = passes >= 2 ? new[] { new WipePass(0x55), new WipePass(0xAA) } : new[] { new WipePass(0xAA) };
        log.Line($"Bad-block check: {patterns.Length} pass(es)");
        var locks = DriveWiper.LockVolumes(disk.Number);
        try
        {
            using var h = OpenDisk(disk.Number, write: true);
            long length = DriveMedia.Native.Length(h);
            var report = new DirectProgress<OverwriteProgress>(p => progress?.Report(new UsbProgress(
                $"Checking for bad blocks: pass {p.Pass} of {p.Passes}{(p.Verifying ? ", reading back" : "")}…", p.Total > 0 ? p.Done / (double)p.Total : null)));
            long bad = Overwriter.Run(h, length, patterns, verifyLast: true, report, ct);
            log.Line(bad == 0 ? "No bad blocks" : $"{bad:N0} bytes didn't read back");
            if (bad > 0) throw new ArchiveException($"The drive has bad blocks: {ByteText(bad)} didn't read back as written. Don't trust it with a bootable system.");
        }
        finally { foreach (var l in locks) l.Dispose(); }
    }

    /// <summary>
    /// Runs a diskpart script and returns the drive letters (F:\\) of the volumes it made on the disk, once Windows has mounted them.
    /// The letter the drive had before is never trusted (Ted, 2026-11-28: "Could not find a part of the path 'F:\\'"): only a volume
    /// that is new since the wipe and whose root can be opened counts, and a new volume Windows leaves without a letter gets a free one.
    /// </summary>
    private static List<string> Partition(WipeDisk disk, List<string> script, ArchiveLog log, int want = 1)
    {
        var locks = DriveWiper.LockVolumes(disk.Number);
        foreach (var l in locks) l.Dispose(); // dismounted; diskpart takes it from here
        var before = DriveMedia.ListVolumes().Where(v => v.Disks.Contains(disk.Number)).Select(v => v.VolumeName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        log.Line("diskpart: " + string.Join(" | ", script));
        var (ok, _, error) = DriveWiper.RunDiskpartSteps(disk.Number, script, log.Line, firstTries: 2);
        if (!ok) throw new ArchiveException("diskpart couldn't set up the drive: " + (error ?? "no reason given"));
        var roots = ReadyRoots(disk.Number, want, before, log);
        if (roots.Count == 0) throw new ArchiveException("The drive was formatted but Windows didn't give it a drive letter.");
        log.Line("New volume(s) ready: " + string.Join(", ", roots));
        return roots;
    }

    /// <summary>
    /// Waits (up to 45 s) until <paramref name="want"/> volumes on the disk have a drive letter whose root opens. Volumes listed before
    /// diskpart ran are left out when new ones exist (an MBR drive can bring back the same volume name, so then all count). After 10 s a
    /// new volume still without a letter is given a free one.
    /// </summary>
    private static List<string> ReadyRoots(int disk, int want, HashSet<string> before, ArchiveLog log)
    {
        var start = DateTime.UtcNow;
        bool lettered = false;
        var roots = new List<string>();
        while (true)
        {
            var vols = DriveMedia.ListVolumes().Where(v => v.Disks.Contains(disk)).ToList();
            var fresh = vols.Where(v => !before.Contains(v.VolumeName)).ToList();
            if (fresh.Count == 0) fresh = vols;
            roots = fresh.SelectMany(v => v.Paths).Where(p => p.Length == 3 && RootReady(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (roots.Count >= want) return roots;
            var waited = DateTime.UtcNow - start;
            if (!lettered && waited > TimeSpan.FromSeconds(10))
            {
                lettered = true;
                foreach (var v in fresh.Where(v => !v.Paths.Any(p => p.Length == 3)))
                {
                    var free = FreeLetter();
                    if (free is null) break;
                    bool done = MountPoints.SetVolumeMountPointW(free + ":\\", v.VolumeName.EndsWith('\\') ? v.VolumeName : v.VolumeName + "\\");
                    log.Line(done ? $"Gave the new volume the letter {free}:" : $"Couldn't give the new volume the letter {free}: (error {Marshal.GetLastWin32Error()})");
                }
            }
            if (waited > TimeSpan.FromSeconds(45)) return roots;
            Thread.Sleep(500);
        }
    }

    /// <summary>True when a drive letter's root can be opened (Windows has finished mounting the new file system).</summary>
    private static bool RootReady(string root)
    {
        try
        {
            if (!new DriveInfo(root).IsReady || !Directory.Exists(root)) return false;
            _ = Directory.EnumerateFileSystemEntries(root).Take(1).Count(); // throws until the file system is really there
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>A drive letter nothing uses, from the end of the alphabet.</summary>
    private static char? FreeLetter()
    {
        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        return Enumerable.Range('G', 'Z' - 'G' + 1).Select(c => (char)c).Where(c => !used.Contains(c)).Reverse().Cast<char?>().FirstOrDefault();
    }

    private static class MountPoints
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetVolumeMountPointW(string mountPoint, string volumeName);
    }

    private static string FormatOf(string root)
    {
        try { return new DriveInfo(root).DriveFormat.ToUpperInvariant(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return ""; }
    }

    /// <summary>Writes Windows' BIOS start-up code to the drive with the ISO's own bootsect.exe (boot\bootsect.exe).</summary>
    private static void WriteBiosBootCode(string root, string letter, ArchiveLog log)
    {
        var bootsect = Path.Combine(root, "boot", "bootsect.exe");
        if (!File.Exists(bootsect)) { log.Line("No boot\\bootsect.exe on the image: BIOS start-up code not written"); return; }
        var (code, output) = Run(bootsect, $"/nt60 {letter} /force /mbr", log);
        if (code != 0) throw new ArchiveException("Windows' bootsect couldn't write the BIOS start-up code: " + output.Trim().Split('\n').LastOrDefault());
    }

    private static void AddPersistence(string root, LinuxLive kind, int mb, ArchiveLog log)
    {
        var file = Path.Combine(root, UsbPlans.PersistenceFileName(kind));
        long bytes = Math.Clamp(mb * (1L << 20), Ext2Image.MinBytes, Ext2Image.MaxBytes);
        if (kind == LinuxLive.Casper) Ext2Image.Write(file, bytes, "casper-rw");
        else Ext2Image.Write(file, bytes, "persistence", "persistence.conf", "/ union\n");
        var option = UsbPlans.PersistenceBootOption(kind);
        foreach (var menu in new[] { @"boot\grub\grub.cfg", @"EFI\BOOT\grub.cfg", @"isolinux\isolinux.cfg", @"isolinux\txt.cfg", @"isolinux\live.cfg", @"syslinux\syslinux.cfg" })
        {
            var path = Path.Combine(root, menu);
            if (!File.Exists(path)) continue;
            File.WriteAllText(path, UsbPlans.AddBootOption(File.ReadAllText(path), option));
            log.Line($"Added '{option}' to {menu}");
        }
        log.Line($"Made {UsbPlans.PersistenceFileName(kind)} ({bytes:N0} bytes)");
    }

    // ---------------------------------------------------------------------------------------------- Windows To Go

    /// <summary>
    /// Installs Windows onto the USB drive so it starts and runs from it: start-up partition plus NTFS, the chosen edition applied
    /// with DISM, start-up files made with bcdboot, the answer file for the picked setup steps, and Windows told to leave the PC's
    /// own disks offline (SAN policy 4, as Windows To Go does).
    /// </summary>
    private static string InstallWindowsToGo(WipeDisk disk, string isoPath, ArchiveReader iso, BootableUsbOptions o, IProgress<UsbProgress>? progress, CancellationToken ct, ArchiveLog log)
    {
        if (disk.Size < 32L * 1024 * 1024 * 1024) throw new ArchiveException("Windows needs a USB drive of at least 32 GB to run from.");
        var image = iso.Items.FirstOrDefault(i => i.Path.Equals("sources/install.wim", StringComparison.OrdinalIgnoreCase))
            ?? iso.Items.FirstOrDefault(i => i.Path.Equals("sources/install.esd", StringComparison.OrdinalIgnoreCase))
            ?? iso.Items.FirstOrDefault(i => i.Path.Equals("sources/install.swm", StringComparison.OrdinalIgnoreCase))
            ?? throw new ArchiveException("This ISO has no sources\\install.wim, install.esd or install.swm to install from.");
        // A split set (install.swm, install2.swm, …) comes out whole; DISM reads it from piece 1 with /SWMFile.
        var pieces = image.Name.EndsWith(".swm", StringComparison.OrdinalIgnoreCase)
            ? iso.Items.Where(i => !i.IsFolder && i.Parent.Equals(image.Parent, StringComparison.OrdinalIgnoreCase) && UsbPlans.IsInstallSwm(i.Path)).ToList()
            : new List<ArchiveItem> { image };
        if (o.BadBlockPasses > 0) CheckBadBlocks(disk, o.BadBlockPasses, progress, ct, log);
        var (boot, win) = FreeLetters();
        progress?.Report(new UsbProgress("Partitioning the drive…", null));
        Partition(disk, UsbPlans.WindowsToGoScript(disk.Number, o.Gpt, boot, win, o.Label.Length > 0 ? o.Label : "Windows"), log, 2);
        var temp = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Archives", "wtg-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            progress?.Report(new UsbProgress($"Copying {image.Name}{(pieces.Count > 1 ? $" and its {pieces.Count - 1} other pieces" : "")} out of the ISO…", null));
            ArchiveWriter.RequireSpace(Path.GetTempPath(), pieces.Sum(i => i.Size) + (64L << 20), "the temporary copy of " + image.Name, log);
            iso.Extract(pieces, temp, image.Parent, overwrite: true, null, ct);
            var local = Path.Combine(temp, image.Name);
            var pattern = pieces.Count > 1 ? WimParts.DismPattern(local) : null;
            progress?.Report(new UsbProgress("Installing Windows onto the drive (Windows' DISM). This takes a while…", null));
            Dism.ApplyImage(local, o.ImageIndex, $"{win}:\\", log, ct, p => progress?.Report(new UsbProgress($"Installing Windows… {p:0}%", p / 100)), pattern);
        }
        finally { try { Directory.Delete(temp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

        progress?.Report(new UsbProgress("Making the start-up files (bcdboot)…", null));
        var (code, output) = Run(Path.Combine(Environment.SystemDirectory, "bcdboot.exe"), $"{win}:\\Windows /s {boot}: /f ALL", log);
        if (code != 0) throw new ArchiveException("Windows' bcdboot couldn't make the start-up files: " + output.Trim().Split('\n').LastOrDefault());

        // Keep the PC's own disks offline while Windows runs from the USB drive, as Windows To Go does.
        File.WriteAllText($"{win}:\\san_policy.xml", SanPolicyXml(UsbPlans.WindowsArchitecture(iso.Items.Select(i => i.Path))));
        Run(Path.Combine(Environment.SystemDirectory, "dism.exe"), $"/Image:{win}:\\ /Apply-Unattend:{win}:\\san_policy.xml /English", log);
        if (o.Setup is { Any: true } setup)
        {
            var panther = $"{win}:\\Windows\\Panther";
            Directory.CreateDirectory(panther);
            File.WriteAllText(Path.Combine(panther, "unattend.xml"), UsbPlans.Autounattend(setup with { SkipHardwareChecks = false }, UsbPlans.WindowsArchitecture(iso.Items.Select(i => i.Path))));
        }
        ActivityLog.Write("Archives and Discs", $"installed Windows from {Path.GetFileName(isoPath)} to {disk.Name} (Windows To Go)");
        return $"{win}:";
    }

    private static string SanPolicyXml(string arch) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<unattend xmlns=\"urn:schemas-microsoft-com:unattend\">\n  <settings pass=\"offlineServicing\">\n" +
        $"    <component name=\"Microsoft-Windows-PartitionManager\" processorArchitecture=\"{arch}\" publicKeyToken=\"31bf3856ad364e35\" language=\"neutral\" versionScope=\"nonSxS\">\n" +
        "      <SanPolicy>4</SanPolicy>\n    </component>\n  </settings>\n</unattend>\n";

    /// <summary>Two drive letters nothing uses, from the end of the alphabet.</summary>
    private static (char Boot, char Windows) FreeLetters()
    {
        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        var free = Enumerable.Range('G', 'Z' - 'G' + 1).Select(c => (char)c).Where(c => !used.Contains(c)).Reverse().Take(2).ToList();
        if (free.Count < 2) throw new ArchiveException("Two free drive letters are needed and there aren't any.");
        return (free[0], free[1]);
    }

    internal static (int Code, string Output) Run(string exe, string args, ArchiveLog log, Action<string>? line = null, CancellationToken ct = default)
    {
        log.Line($"Running {Path.GetFileName(exe)} {args}");
        var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi) ?? throw new ArchiveException($"{Path.GetFileName(exe)} didn't start.");
        using var kill = ct.Register(() => { try { p.Kill(true); } catch (InvalidOperationException) { } });
        var output = new System.Text.StringBuilder();
        p.OutputDataReceived += (_, e) => { if (e.Data is null) return; lock (output) output.AppendLine(e.Data); line?.Invoke(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data is null) return; lock (output) output.AppendLine(e.Data); };
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        p.WaitForExit();
        ct.ThrowIfCancellationRequested();
        var text = output.ToString();
        log.Line($"{Path.GetFileName(exe)} exit code {p.ExitCode}");
        foreach (var l in text.Split('\n').Select(x => x.TrimEnd()).Where(x => x.Length > 0 && !x.Contains('%')).TakeLast(40)) log.Line("  " + l);
        return (p.ExitCode, text);
    }

    private static string ByteText(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : $"{b / (double)(1L << 20):0} MB";
}
