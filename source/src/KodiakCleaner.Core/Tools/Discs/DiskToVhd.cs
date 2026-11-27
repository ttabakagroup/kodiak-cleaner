using System.Buffers.Binary;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DiscUtils.Streams;
using KodiakCleaner.Core.Tools.Archives;
using Microsoft.Win32.SafeHandles;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>What a saved drive becomes: a plain byte-for-byte .img, or a virtual disk.</summary>
public enum VirtualDiskKind { Img, Vhd, Vhdx }

/// <summary>A volume on the disk being copied: where it sits, and (when it's read from a snapshot) the parts NTFS uses.</summary>
/// <param name="Source">Which source stream the volume is read from (0 = the raw disk; 1 and up = a snapshot).</param>
/// <param name="Used">Byte ranges inside the volume that hold data; null = copy all of it.</param>
public sealed record VolumeCopy(long DiskOffset, long Length, int Source, IReadOnlyList<(long Offset, long Length)>? Used);

/// <summary>One stretch of the copy: <paramref name="Length"/> bytes from <paramref name="Source"/> at <paramref name="SourceOffset"/> to the disk offset.</summary>
public sealed record CopyPiece(long DiskOffset, long Length, int Source, long SourceOffset);

/// <summary>
/// Save Drive (Ted, 2026-11-27, disk to VHD): copies a whole physical disk into a plain .img or a dynamic VHDX or VHD (DiscUtils) that Hyper-V, Disk Management
/// or another PC can open. Read-only on the disk. NTFS volumes with a drive letter are read from a Volume Shadow Copy snapshot (Windows'
/// own, made through WMI Win32_ShadowCopy and deleted afterwards), so even the running Windows drive is copied as it was at one moment;
/// with Copy Only Used Space the snapshot's cluster bitmap leaves out free space. Everything else (partition tables, EFI and recovery
/// partitions) is copied byte for byte. All-zero blocks are never written, so the file only grows with real data.
/// </summary>
/// <summary>Reads <c>buffer.Length</c> bytes (or fewer) from source <c>source</c> at <c>offset</c>.</summary>
public delegate int SourceReader(int source, long offset, Span<byte> buffer);

public static class DiskToVhd
{
    /// <summary>The largest disk a VHD can hold (2040 GB); VHDX holds 64 TB.</summary>
    public const long VhdMax = 2040L << 30;
    private const int Chunk = 4 << 20;
    private const int ZeroCheck = 64 << 10;

    private static string Size(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : $"{b / (double)(1L << 20):0} MB";

    public static string Extension(VirtualDiskKind kind) => kind switch { VirtualDiskKind.Vhd => ".vhd", VirtualDiskKind.Vhdx => ".vhdx", _ => ".img" };

    /// <summary>Why this disk can't go into this kind of file, or null.</summary>
    public static string? SizeProblem(long diskLength, VirtualDiskKind kind) =>
        kind == VirtualDiskKind.Vhd && diskLength > VhdMax ? "A VHD holds at most 2,040 GB. Pick VHDX for a disk this large." : null;

    /// <summary>
    /// The used byte ranges of a volume from its NTFS cluster bitmap (bit set = cluster in use), next to each other merged, plus the
    /// tail after the last whole cluster (NTFS keeps its backup boot sector there).
    /// </summary>
    public static List<(long Offset, long Length)> UsedRanges(ReadOnlySpan<byte> bitmap, long clusters, int clusterSize, long volumeLength)
    {
        var list = new List<(long, long)>();
        long start = -1;
        clusters = Math.Min(clusters, (long)bitmap.Length * 8);
        for (long c = 0; c < clusters; c++)
        {
            bool used = (bitmap[(int)(c >> 3)] & (1 << (int)(c & 7))) != 0;
            if (used && start < 0) start = c;
            else if (!used && start >= 0) { list.Add((start * clusterSize, (c - start) * clusterSize)); start = -1; }
        }
        if (start >= 0) list.Add((start * clusterSize, (clusters - start) * clusterSize));
        long end = clusters * clusterSize;
        if (end < volumeLength)
        {
            if (list.Count > 0 && list[^1].Item1 + list[^1].Item2 == end) list[^1] = (list[^1].Item1, volumeLength - list[^1].Item1);
            else list.Add((end, volumeLength - end));
        }
        return list;
    }

    /// <summary>
    /// What to copy from where: the disk itself outside the volumes, and each volume from its own source (only its used ranges when
    /// known). Pieces come out in disk order and never overlap; volumes that overlap one another or run past the disk are copied raw.
    /// </summary>
    public static List<CopyPiece> Plan(long diskLength, IReadOnlyList<VolumeCopy> volumes)
    {
        var pieces = new List<CopyPiece>();
        long at = 0;
        foreach (var v in volumes.Where(v => v.Length > 0 && v.DiskOffset >= 0 && v.DiskOffset + v.Length <= diskLength).OrderBy(v => v.DiskOffset))
        {
            if (v.DiskOffset < at) continue; // overlaps the one before: the raw copy already covers it
            if (v.DiskOffset > at) pieces.Add(new CopyPiece(at, v.DiskOffset - at, 0, at));
            if (v.Used is null) pieces.Add(new CopyPiece(v.DiskOffset, v.Length, v.Source, v.Source == 0 ? v.DiskOffset : 0));
            else
                foreach (var (offset, length) in v.Used.Where(u => u.Length > 0 && u.Offset < v.Length).OrderBy(u => u.Offset))
                {
                    long len = Math.Min(length, v.Length - offset);
                    pieces.Add(new CopyPiece(v.DiskOffset + offset, len, v.Source, v.Source == 0 ? v.DiskOffset + offset : offset));
                }
            at = v.DiskOffset + v.Length;
        }
        if (at < diskLength) pieces.Add(new CopyPiece(at, diskLength - at, 0, at));
        return pieces;
    }

    /// <summary>Makes an empty dynamic VHD or VHDX exactly <paramref name="capacity"/> bytes long (rounded up to whole sectors).</summary>
    public static DiscUtils.VirtualDisk Create(Stream file, VirtualDiskKind kind, long capacity)
    {
        if (kind == VirtualDiskKind.Img) throw new ArgumentException("A plain image isn't a virtual disk.", nameof(kind));
        capacity = (capacity + 511) / 512 * 512;
        if (kind == VirtualDiskKind.Vhdx) return DiscUtils.Vhdx.Disk.InitializeDynamic(file, Ownership.None, capacity);
        // A VHD's size normally follows its cylinder/head/sector geometry, which would cut off the disk's last sectors (where GPT keeps
        // its backup), so the footer gets the exact size and the geometry is only the nearest fit below it.
        return DiscUtils.Vhd.Disk.InitializeDynamic(file, Ownership.None, capacity, DiscUtils.Geometry.FromCapacity(capacity));
    }

    /// <summary>
    /// Copies the planned pieces from the sources into the virtual disk. Reads are whole 512-byte sectors; blocks of zeros are skipped.
    /// <paramref name="progress"/> gets (bytes done, bytes planned).
    /// </summary>
    public static void Copy(IReadOnlyList<CopyPiece> plan, SourceReader read, Stream content,
        Action<long, long>? progress, CancellationToken ct, bool skipZeros = true)
    {
        long total = plan.Sum(p => p.Length), done = 0;
        var buffer = new byte[Chunk];
        foreach (var piece in plan)
        {
            for (long off = 0; off < piece.Length; off += Chunk)
            {
                ct.ThrowIfCancellationRequested();
                int count = (int)Math.Min(Chunk, piece.Length - off);
                int got = 0;
                while (got < count)
                {
                    int n = read(piece.Source, piece.SourceOffset + off + got, buffer.AsSpan(got, count - got));
                    if (n <= 0) throw new ArchiveException($"The disk couldn't be read at {Size(piece.DiskOffset + off + got)}.");
                    got += n;
                }
                if (!skipZeros)
                {
                    content.Position = piece.DiskOffset + off;
                    content.Write(buffer, 0, count);
                }
                else for (int b = 0; b < count; b += ZeroCheck)
                {
                    int len = Math.Min(ZeroCheck, count - b);
                    var part = buffer.AsSpan(b, len);
                    if (part.IndexOfAnyExcept((byte)0) < 0) continue;
                    content.Position = piece.DiskOffset + off + b;
                    content.Write(part);
                }
                done += count;
                progress?.Invoke(done, total);
            }
        }
    }

    // ------------------------------------------------------------------ Windows

    /// <summary>Copies disk <paramref name="disk"/> into <paramref name="target"/> (written as target.kodiak-part, then moved over).</summary>
    [SupportedOSPlatform("windows")]
    public static void Save(WipeDisk disk, string target, VirtualDiskKind kind, bool usedOnly, IProgress<UsbProgress>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        var shadows = new List<Shadow>();
        var sources = new List<SafeFileHandle>();
        var temp = target + ".kodiak-part";
        try
        {
            var (length, volumes, snapshotted) = OpenSources(disk, usedOnly, sources, shadows, progress, log);
            if (SizeProblem(length, kind) is { } tooBig) throw new ArchiveException(tooBig);
            log.Line($"Copying {disk.Name} ({length:N0} bytes) to {target} as {kind}, {(usedOnly ? "used space only" : "every byte")}");
            string targetRoot = Path.GetPathRoot(Path.GetFullPath(target)) ?? "";
            if (!snapshotted.Contains(targetRoot, StringComparer.OrdinalIgnoreCase) && targetRoot.Length > 0 && DriveMedia.DisksOf(targetRoot).Contains(disk.Number))
                throw new ArchiveException("The file can't be saved on the disk being copied, except on one of its NTFS drives. Pick a folder on another drive.");

            var plan = Plan(length, volumes);
            long planned = plan.Sum(p => p.Length);
            ArchiveWriter.RequireSpace(Path.GetDirectoryName(Path.GetFullPath(target))!, kind == VirtualDiskKind.Img ? length : planned + (64L << 20), kind == VirtualDiskKind.Img ? "the drive image" : "the virtual disk", log);
            using (var file = new FileStream(temp, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 20))
            {
                // A plain image is every byte (skipped blocks read back as zeros); a virtual disk only stores what was written.
                using var vd = kind == VirtualDiskKind.Img ? null : Create(file, kind, length);
                if (vd is null) file.SetLength(length);
                Copy(plan, (source, offset, span) => RandomAccess.Read(sources[source], span, offset), (Stream?)vd?.Content ?? file,
                    (done, total) => progress?.Report(new UsbProgress($"Copying… {Size(done)} of {Size(total)}", total == 0 ? 1 : done / (double)total)),
                    ct);
            }
            File.Move(temp, target, overwrite: true);
            log.Line("Saved");
        }
        finally
        {
            foreach (var h in sources) h.Dispose();
            foreach (var sh in shadows) sh.Delete(log);
            if (File.Exists(temp)) try { File.Delete(temp); } catch (IOException) { }
        }
    }

    /// <summary>Why <paramref name="source"/> can't be cloned onto <paramref name="target"/>, or null.</summary>
    public static string? CloneProblem(WipeDisk source, WipeDisk target) =>
        source.Number == target.Number ? "Pick two different drives: the copy can't go onto the drive it's read from."
        : !target.CanWipe ? target.Reason
        : target.Size < source.Size ? $"{target.Name} ({Size(target.Size)}) is smaller than {source.Name} ({Size(source.Size)}). Pick a drive at least as large."
        : null;

    /// <summary>
    /// Clone Drive (Ted, 2026-11-27): copies <paramref name="source"/> sector for sector onto <paramref name="target"/>, which the
    /// caller has checked (the Drive Wiper's guard, typed confirmation). NTFS drives on the source are read from snapshots like Save.
    /// Every planned byte is written, zeros too, since the target holds old data. A bigger target keeps its extra space unused.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static void Clone(WipeDisk source, WipeDisk target, bool usedOnly, bool verify, Action<WipeDisk> recheckTarget,
        IProgress<UsbProgress>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        if (CloneProblem(source, target) is { } problem) throw new ArchiveException(problem);
        var shadows = new List<Shadow>();
        var sources = new List<SafeFileHandle>();
        var locks = new List<IDisposable>();
        try
        {
            var (length, volumes, _) = OpenSources(source, usedOnly, sources, shadows, progress, log);
            recheckTarget(target);
            log.Line($"Cloning {source.Name} ({length:N0} bytes) onto {target.Name} ({target.Size:N0} bytes), {(usedOnly ? "used space only" : "every byte")}");
            locks.AddRange(DriveWiper.LockVolumes(target.Number));
            using var h = DriveMedia.Native.Open($@"\\.\PhysicalDrive{target.Number}", DriveMedia.Native.GenericRead | DriveMedia.Native.GenericWrite, 0x80000000); // write through
            if (h.IsInvalid) throw new UnauthorizedAccessException("Windows wouldn't open the target drive. Kodiak Cleaner needs administrator rights for this.");
            if (DriveMedia.Native.Length(h) is var targetLength && targetLength > 0 && targetLength < length)
                throw new ArchiveException($"{target.Name} is smaller than {source.Name}.");
            using var output = new FileStream(h, FileAccess.ReadWrite, 0);
            var plan = Plan(length, volumes);
            Copy(plan, (s, offset, span) => RandomAccess.Read(sources[s], span, offset), output,
                (done, total) => progress?.Report(new UsbProgress($"Cloning… {Size(done)} of {Size(total)}", total == 0 ? 1 : done / (double)total)),
                ct, skipZeros: false);
            output.Flush();
            log.Line("Cloned");
            if (verify)
            {
                long bad = Verify(plan, sources, h, progress, ct);
                log.Line(bad == 0 ? "Read back: matches" : $"Read back: {bad:N0} bytes differ");
                if (bad > 0) throw new ArchiveException($"The copy doesn't read back the same ({Size(bad)} differ). The target drive may be failing.");
            }
        }
        finally
        {
            foreach (var l in locks) l.Dispose();
            foreach (var x in sources) x.Dispose();
            foreach (var sh in shadows) sh.Delete(log);
        }
    }

    /// <summary>Reads every planned piece back from the target and compares it with the source; returns the bytes that differ.</summary>
    [SupportedOSPlatform("windows")]
    private static long Verify(IReadOnlyList<CopyPiece> plan, List<SafeFileHandle> sources, SafeFileHandle target, IProgress<UsbProgress>? progress, CancellationToken ct)
    {
        long total = plan.Sum(p => p.Length), done = 0, bad = 0;
        var a = new byte[Chunk];
        var b = new byte[Chunk];
        foreach (var piece in plan)
            for (long off = 0; off < piece.Length; off += Chunk)
            {
                ct.ThrowIfCancellationRequested();
                int count = (int)Math.Min(Chunk, piece.Length - off);
                int ra = RandomAccess.Read(sources[piece.Source], a.AsSpan(0, count), piece.SourceOffset + off);
                int rb = RandomAccess.Read(target, b.AsSpan(0, count), piece.DiskOffset + off);
                if (ra != count || rb != count || !a.AsSpan(0, count).SequenceEqual(b.AsSpan(0, count))) bad += count;
                done += count;
                progress?.Report(new UsbProgress($"Reading back… {Size(done)} of {Size(total)}", done / (double)Math.Max(1, total)));
            }
        return bad;
    }

    /// <summary>
    /// Opens a disk for reading (handle 0) and takes a snapshot of each of its NTFS drives (handles 1 and up). Returns the disk's
    /// length, its volumes and the snapshotted drive roots. The caller disposes the handles and deletes the snapshots.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static (long Length, List<VolumeCopy> Volumes, List<string> Snapshotted) OpenSources(WipeDisk disk, bool usedOnly,
        List<SafeFileHandle> sources, List<Shadow> shadows, IProgress<UsbProgress>? progress, ArchiveLog log)
    {
        var diskHandle = DriveMedia.Native.Open($@"\\.\PhysicalDrive{disk.Number}", DriveMedia.Native.GenericRead);
        if (diskHandle.IsInvalid) { diskHandle.Dispose(); throw new UnauthorizedAccessException("Windows wouldn't open the drive. Kodiak Cleaner needs administrator rights for this."); }
        sources.Add(diskHandle);
        long length = DriveMedia.Native.Length(diskHandle);
        if (length <= 0) length = disk.Size;
        var volumes = new List<VolumeCopy>();
        var snapshotted = new List<string>();
        foreach (var v in VolumesOn(disk.Number))
        {
            var letter = v.Paths.FirstOrDefault(p => p.Length == 3 && p[1] == ':');
            if (letter is null || !IsNtfs(letter)) { log.Line($"Volume at {v.Offset:N0} ({v.Length:N0} bytes): copied as it is"); continue; }
            progress?.Report(new UsbProgress($"Taking a snapshot of {letter.TrimEnd('\\')}…", null));
            var shadow = Shadow.Create(v.Name, log);
            shadows.Add(shadow);
            var h = DriveMedia.Native.Open(shadow.Device, DriveMedia.Native.GenericRead);
            if (h.IsInvalid) { h.Dispose(); throw new ArchiveException($"Windows made a snapshot of {letter.TrimEnd('\\')} but wouldn't open it."); }
            sources.Add(h);
            IReadOnlyList<(long, long)>? used = usedOnly ? UsedOf(h, v.Length, log) : null;
            volumes.Add(new VolumeCopy(v.Offset, v.Length, sources.Count - 1, used));
            snapshotted.Add(letter);
            log.Line($"{letter} at {v.Offset:N0}: snapshot {shadow.Device}{(used is null ? "" : $", {used.Sum(u => u.Item2):N0} bytes in use")}");
        }
        return (length, volumes, snapshotted);
    }

    private sealed record VolumeOnThisDisk(string Name, IReadOnlyList<string> Paths, long Offset, long Length);

    /// <summary>Volumes that lie wholly on this disk (a volume spanning disks is copied raw), with their place on it.</summary>
    [SupportedOSPlatform("windows")]
    private static List<VolumeOnThisDisk> VolumesOn(int number)
    {
        var list = new List<VolumeOnThisDisk>();
        foreach (var v in DriveMedia.ListVolumes())
        {
            using var h = DriveMedia.Native.Open(v.VolumeName.TrimEnd('\\'), 0);
            if (h.IsInvalid) continue;
            var extents = ExtentsOf(h);
            if (extents.Count == 1 && extents[0].Disk == number)
                list.Add(new VolumeOnThisDisk(v.VolumeName, v.Paths, extents[0].Offset, extents[0].Length));
        }
        return list;
    }

    /// <summary>VOLUME_DISK_EXTENTS: count, padding, then 24-byte entries (disk number, padding, starting offset, length).</summary>
    public static List<(int Disk, long Offset, long Length)> ParseExtents(ReadOnlySpan<byte> output)
    {
        var list = new List<(int, long, long)>();
        if (output.Length < 8) return list;
        int count = Math.Min(BinaryPrimitives.ReadInt32LittleEndian(output), (output.Length - 8) / 24);
        for (int i = 0; i < count; i++)
        {
            var e = output.Slice(8 + 24 * i, 24);
            list.Add((BinaryPrimitives.ReadInt32LittleEndian(e), BinaryPrimitives.ReadInt64LittleEndian(e[8..]), BinaryPrimitives.ReadInt64LittleEndian(e[16..])));
        }
        return list;
    }

    [SupportedOSPlatform("windows")]
    private static List<(int Disk, long Offset, long Length)> ExtentsOf(SafeFileHandle h)
    {
        var output = new byte[8 + 24 * 32];
        return DriveMedia.Native.DeviceIoControl(h, DriveMedia.Native.IoctlVolumeGetDiskExtents, null, 0, output, output.Length, out _, IntPtr.Zero)
            ? ParseExtents(output) : new();
    }

    [SupportedOSPlatform("windows")]
    private static bool IsNtfs(string root)
    {
        try { return new DriveInfo(root).DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    private const uint FsctlGetNtfsVolumeData = 0x90064, FsctlGetVolumeBitmap = 0x9006F;

    /// <summary>The used ranges of an NTFS snapshot from its cluster bitmap, or null (copy all of it) when Windows won't say.</summary>
    [SupportedOSPlatform("windows")]
    private static List<(long, long)>? UsedOf(SafeFileHandle volume, long length, ArchiveLog log)
    {
        var data = new byte[96];
        if (!DriveMedia.Native.DeviceIoControl(volume, FsctlGetNtfsVolumeData, null, 0, data, data.Length, out _, IntPtr.Zero))
        {
            log.Line($"No NTFS details (error {Marshal.GetLastWin32Error()}): copying the whole volume");
            return null;
        }
        long clusters = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(16));
        int clusterSize = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(44));
        if (clusters <= 0 || clusterSize < 512) return null;
        var output = new byte[16 + (clusters + 7) / 8];
        var input = new byte[8]; // starting cluster 0
        if (!DriveMedia.Native.DeviceIoControl(volume, FsctlGetVolumeBitmap, input, 8, output, output.Length, out _, IntPtr.Zero))
        {
            log.Line($"No cluster bitmap (error {Marshal.GetLastWin32Error()}): copying the whole volume");
            return null;
        }
        long bits = BinaryPrimitives.ReadInt64LittleEndian(output.AsSpan(8));
        return UsedRanges(output.AsSpan(16), Math.Min(bits, clusters), clusterSize, length);
    }

    /// <summary>A Volume Shadow Copy snapshot made for one copy and deleted afterwards.</summary>
    [SupportedOSPlatform("windows")]
    private sealed class Shadow
    {
        public string Id { get; private init; } = "";
        public string Device { get; private init; } = "";

        public static Shadow Create(string volume, ArchiveLog log)
        {
            using var cls = new ManagementClass(@"\\.\root\cimv2", "Win32_ShadowCopy", null);
            using var input = cls.GetMethodParameters("Create");
            input["Volume"] = volume.EndsWith('\\') ? volume : volume + "\\";
            input["Context"] = "ClientAccessible";
            using var output = cls.InvokeMethod("Create", input, null);
            uint code = Convert.ToUInt32(output["ReturnValue"]);
            if (code != 0) throw new ArchiveException($"Windows couldn't take a snapshot of the drive ({ShadowError(code)}).");
            var id = (string)output["ShadowID"];
            using var search = new ManagementObjectSearcher(@"\\.\root\cimv2", $"SELECT DeviceObject FROM Win32_ShadowCopy WHERE ID='{id.Replace("'", "")}'");
            var device = search.Get().Cast<ManagementObject>().Select(o => (string?)o["DeviceObject"]).FirstOrDefault()
                ?? throw new ArchiveException("Windows took a snapshot of the drive but didn't say where it is.");
            log.Line($"Snapshot {id} of {volume}");
            return new Shadow { Id = id, Device = device };
        }

        public void Delete(ArchiveLog log)
        {
            try
            {
                using var search = new ManagementObjectSearcher(@"\\.\root\cimv2", $"SELECT * FROM Win32_ShadowCopy WHERE ID='{Id.Replace("'", "")}'");
                foreach (ManagementObject o in search.Get()) using (o) o.Delete();
                log.Line($"Snapshot {Id} deleted");
            }
            catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException)
            {
                log.Line($"Snapshot {Id} couldn't be deleted: {e.Message}");
            }
        }
    }

    /// <summary>Win32_ShadowCopy.Create's return codes in plain words.</summary>
    public static string ShadowError(uint code) => code switch
    {
        1 => "access denied",
        3 => "the drive isn't supported",
        5 => "another snapshot is being made",
        8 => "Windows' snapshot service is busy",
        9 or 10 or 11 => "not enough room for the snapshot on the drive",
        12 => "the drive doesn't take snapshots",
        _ => $"error {code}",
    };
}
