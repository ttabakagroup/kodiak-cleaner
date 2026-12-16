using System.Buffers.Binary;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KodiakCleaner.Core.Tools;

/// <summary>How likely a deleted file comes back whole.</summary>
public enum RecoveryChance
{
    /// <summary>None of its clusters has been used again (or its contents sit inside the file table record).</summary>
    Good,
    /// <summary>Some of its clusters now belong to other files: part of it will be other data.</summary>
    Partly,
    /// <summary>Every cluster has been used again; only the name is left.</summary>
    Overwritten,
}

/// <summary>A deleted file found in an NTFS file table.</summary>
public sealed class DeletedFile
{
    public required long Record { get; init; }
    public required string Name { get; init; }
    /// <summary>Its folder as far as it can still be traced ("\Users\Ted\Documents"), or "(Unknown Folder)".</summary>
    public required string Folder { get; init; }
    public required long Size { get; init; }
    public DateTime ModifiedUtc { get; init; }
    public RecoveryChance Chance { get; set; }
    /// <summary>Small files live inside the record itself.</summary>
    internal byte[]? Resident { get; init; }
    internal List<(long Vcn, long Lcn, long Count)> Runs { get; init; } = [];
    /// <summary>FAT32 and exFAT only (0 on NTFS): the cluster size, and the byte offset that cluster 0 would start at.</summary>
    internal int ClusterSize { get; init; }
    internal long HeapOffset { get; init; }

    public string Extension => Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();
    public string ChanceText => Chance switch
    {
        RecoveryChance.Good => "Good",
        RecoveryChance.Partly => "Partly Overwritten",
        _ => "Overwritten",
    };
}

/// <summary>
/// Deleted File Recovery (Ted, 2026-12-15): NTFS keeps a deleted file's record in its master file table, marked unused, until the record
/// is needed again, and its clusters keep the old contents until another file takes them. This reads the file table (the Disk Analyzer's
/// read-only reader) for records no longer in use, and the cluster bitmap ($Bitmap) to judge each file's chance. Recovering copies the
/// clusters to a file on ANOTHER drive (writing to the same drive could overwrite what's being recovered). Never writes to the scanned
/// drive. Files spread over several records, compressed and encrypted files are left out (their contents can't be put back reliably).
/// </summary>
public static class DeletedFileRecovery
{
    private const int BitmapRecord = 6;
    private const string UnknownFolder = "(Unknown Folder)";

    /// <summary>The volume path for a drive letter root ("D:\" to \\.\D:), or null when it isn't a local drive root.</summary>
    public static string? VolumeOf(string root) =>
        root.Length >= 2 && root[1] == ':' && char.IsAsciiLetter(root[0]) ? @"\\.\" + root[..2] : null;

    /// <summary>
    /// Lists deleted files on the NTFS volume at <paramref name="volume"/> (\\.\D: or, in tests, an image file). Null when it isn't NTFS or
    /// can't be read. <paramref name="progress"/> gets a percent of the table read.
    /// </summary>
    public static List<DeletedFile>? Scan(string volume, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        using var handle = File.OpenHandle(volume, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        // Camera cards and USB sticks are FAT32 or exFAT (audit 2026-12-15): FatRecovery reads those.
        return Scan(handle, progress, ct) ?? FatRecovery.Scan(handle, progress, ct);
    }

    /// <summary>The file systems Deleted File Recovery can read.</summary>
    public static bool CanRead(string driveFormat) =>
        driveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase) || driveFormat.Equals("FAT32", StringComparison.OrdinalIgnoreCase) ||
        driveFormat.Equals("exFAT", StringComparison.OrdinalIgnoreCase);

    internal static List<DeletedFile>? Scan(SafeFileHandle handle, IProgress<int>? progress, CancellationToken ct)
    {
        if (NtfsFileTable.ReadBoot(handle) is not { } vol) return null;
        int rs = vol.RecordSize;
        var first = new byte[Math.Max(rs, vol.SectorSize)];
        NtfsFileTable.ReadExactly(handle, first, vol.MftCluster * vol.ClusterSize);
        var rec0 = first.AsSpan(0, rs);
        if (!NtfsFileTable.Fixup(rec0)) return null;
        var mftRuns = new List<(long Vcn, long Lcn, long Count)>();
        if (!NtfsFileTable.MftRuns(rec0, mftRuns, out long length, out bool hasList)) return null;
        var mft = new NtfsFileTable.Runs(handle, vol.ClusterSize, mftRuns);
        if (hasList && !NtfsFileTable.MoreMftRuns(rec0, mft, rs, mftRuns)) return null;
        long records = length / rs;

        var folders = new Dictionary<long, (string Name, long Parent)>();
        var found = new List<Found>();
        List<(long Vcn, long Lcn, long Count)>? bitmapRuns = null;
        long bitmapSize = 0;

        long chunk = Math.Max(NtfsFileTable.ChunkBytes, Math.Max(rs, vol.ClusterSize));
        var buffer = new byte[chunk + vol.ClusterSize];
        long total = records * rs;
        for (long at = 0; at < total; at += chunk)
        {
            ct.ThrowIfCancellationRequested();
            long want = Math.Min(chunk, total - at);
            long read = (want + vol.ClusterSize - 1) / vol.ClusterSize * vol.ClusterSize;
            mft.Read(at, buffer.AsSpan(0, (int)read));
            for (int off = 0; off + rs <= want; off += rs)
            {
                long index = (at + off) / rs;
                var r = buffer.AsSpan(off, rs);
                if (!NtfsFileTable.Fixup(r)) continue;
                int flags = BinaryPrimitives.ReadUInt16LittleEndian(r[0x16..]);
                bool inUse = (flags & 1) != 0, isDir = (flags & 2) != 0;
                if ((BinaryPrimitives.ReadInt64LittleEndian(r[0x20..]) & NtfsFileTable.RecordMask) != 0) continue; // an extension record
                if (index == BitmapRecord && inUse)
                {
                    foreach (var (type, aoff, alen) in NtfsFileTable.AttributesOf(r))
                    {
                        var a = r.Slice(aoff, alen);
                        if (type != 0x80 || a[9] != 0 || a[8] == 0 || a.Length < 0x40) continue;
                        bitmapRuns = [];
                        bitmapSize = BinaryPrimitives.ReadInt64LittleEndian(a[0x30..]);
                        if (!NtfsFileTable.DecodeRuns(a, BinaryPrimitives.ReadInt64LittleEndian(a[0x10..]), bitmapRuns)) bitmapRuns = null;
                    }
                    continue;
                }
                if (isDir)
                {
                    if (inUse && Name(r) is { } dn) folders[index] = dn;
                    continue;
                }
                if (inUse || index < NtfsFileTable.FirstUserRecord) continue;
                if (Deleted(r, index) is { } file) found.Add(file);
            }
            progress?.Report((int)Math.Min(99, (at + want) * 100 / Math.Max(1, total)));
        }

        // Folder paths from the live folders; a folder deleted too (or reused) ends the trail.
        var paths = new Dictionary<long, string>();
        string PathOf(long record, int depth = 0)
        {
            if (record == NtfsFileTable.RootRecord) return "";
            if (paths.TryGetValue(record, out var p)) return p;
            if (depth > 256 || !folders.TryGetValue(record, out var f)) return UnknownFolder;
            var parent = PathOf(f.Parent, depth + 1);
            p = parent == UnknownFolder ? UnknownFolder : parent + "\\" + f.Name;
            paths[record] = p;
            return p;
        }
        var result = found.Select(f => new DeletedFile
        {
            Record = f.Record, Name = f.Name, Folder = PathOf(f.ParentRecord) is { Length: > 0 } folder ? folder : "\\",
            Size = f.Size, ModifiedUtc = f.ModifiedUtc, Resident = f.Resident, Runs = f.Runs,
        }).ToList();

        if (bitmapRuns is not null) Judge(result, new NtfsFileTable.Runs(handle, vol.ClusterSize, bitmapRuns), bitmapSize);
        progress?.Report(100);
        return result.OrderBy(f => f.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private sealed class Found
    {
        public long Record, ParentRecord, Size;
        public string Name = "";
        public DateTime ModifiedUtc;
        public byte[]? Resident;
        public List<(long Vcn, long Lcn, long Count)> Runs = [];
    }

    private static (string Name, long Parent)? Name(ReadOnlySpan<byte> r)
    {
        string? name = null;
        long parent = -1;
        int rank = -1;
        foreach (var (type, off, len) in NtfsFileTable.AttributesOf(r))
        {
            if (type != 0x30) continue;
            var fn = NtfsFileTable.Value(r.Slice(off, len));
            if (fn.Length < 0x42) continue;
            int nameLength = fn[0x40], space = fn[0x41];
            if (space == 2 || 0x42 + nameLength * 2 > fn.Length) continue;
            int rk = space is 1 or 3 ? 2 : 1;
            if (rk <= rank) continue;
            rank = rk;
            name = Encoding.Unicode.GetString(fn.Slice(0x42, nameLength * 2));
            parent = BinaryPrimitives.ReadInt64LittleEndian(fn) & NtfsFileTable.RecordMask;
        }
        return name is null ? null : (name, parent);
    }

    private static Found? Deleted(ReadOnlySpan<byte> r, long index)
    {
        if (Name(r) is not { } n) return null;
        var f = new Found { Record = index, Name = n.Name, ParentRecord = n.Parent };
        bool data = false;
        foreach (var (type, off, len) in NtfsFileTable.AttributesOf(r))
        {
            var a = r.Slice(off, len);
            switch (type)
            {
                case 0x10:
                    var si = NtfsFileTable.Value(a);
                    if (si.Length >= 0x10) f.ModifiedUtc = FromFileTime(BinaryPrimitives.ReadInt64LittleEndian(si[0x08..]));
                    break;
                case 0x20:
                    return null; // spread over several records: the rest may already be reused
                case 0x80:
                    if (a[9] != 0) break; // a named stream (Zone.Identifier...), not the contents
                    int attrFlags = BinaryPrimitives.ReadUInt16LittleEndian(a[0x0C..]);
                    if ((attrFlags & 0x00FF) != 0 || (attrFlags & 0x4000) != 0) return null; // compressed or encrypted
                    if (a[8] == 0)
                    {
                        f.Resident = NtfsFileTable.Value(a).ToArray();
                        f.Size = f.Resident.Length;
                    }
                    else
                    {
                        if (a.Length < 0x40 || BinaryPrimitives.ReadInt64LittleEndian(a[0x10..]) != 0) return null;
                        f.Size = BinaryPrimitives.ReadInt64LittleEndian(a[0x30..]);
                        if (!NtfsFileTable.DecodeRuns(a, 0, f.Runs)) return null;
                    }
                    data = true;
                    break;
            }
        }
        return data ? f : null;
    }

    private static DateTime FromFileTime(long ft)
    {
        try { return ft > 0 ? DateTime.FromFileTimeUtc(ft) : DateTime.MinValue; }
        catch (ArgumentOutOfRangeException) { return DateTime.MinValue; }
    }

    /// <summary>Counts each file's clusters that the volume's bitmap now marks as used.</summary>
    private static void Judge(List<DeletedFile> files, NtfsFileTable.Runs bitmap, long bitmapSize)
    {
        if (bitmapSize <= 0) return;
        long readSize = (bitmapSize + bitmap.ClusterSize - 1) / bitmap.ClusterSize * bitmap.ClusterSize;
        if (readSize > 512L << 20) return; // a bitmap over 512 MB (a 16 TB+ drive with 4 KB clusters): leave every chance as Good
        var bits = new byte[readSize];
        try { bitmap.Read(0, bits); }
        catch (InvalidDataException) { return; }
        foreach (var f in files)
        {
            if (f.Resident is not null) { f.Chance = RecoveryChance.Good; continue; }
            long used = 0, all = 0;
            foreach (var (_, lcn, count) in f.Runs)
            {
                if (lcn < 0) continue;
                for (long c = lcn; c < lcn + count; c++)
                {
                    all++;
                    long b = c >> 3;
                    if (b < bits.Length && (bits[b] & (1 << (int)(c & 7))) != 0) used++;
                }
            }
            f.Chance = all == 0 || used == 0 ? RecoveryChance.Good : used == all ? RecoveryChance.Overwritten : RecoveryChance.Partly;
        }
    }

    /// <summary>
    /// The folder a recovered file can go into: refused when it's on the drive being recovered from (writing there could overwrite the file).
    /// </summary>
    public static string? TargetProblem(string targetFolder, string scannedRoot, Func<string, string?>? volumeId = null)
    {
        const string SameDrive = "Choose a folder on another drive (a USB drive, for example). Saving onto the same drive could overwrite the files you're recovering.";
        var a = Path.GetPathRoot(Path.GetFullPath(targetFolder)) ?? "";
        var b = Path.GetPathRoot(Path.GetFullPath(scannedRoot)) ?? "";
        if (string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return SameDrive;
        // A letter made with subst, or a drive mounted into a folder, can be the same drive under another name (audit 2026-12-15):
        // compare the drives' own IDs. A folder whose drive can't be told apart is refused, never guessed.
        volumeId ??= VolumeIds.Of;
        var target = volumeId(targetFolder);
        var scanned = volumeId(scannedRoot);
        if (target is null || scanned is null)
            return OperatingSystem.IsWindows() ? "Kodiak Cleaner couldn't tell which drive that folder is on. Choose a folder on a USB drive or another drive." : null;
        return string.Equals(target, scanned, StringComparison.OrdinalIgnoreCase) ? SameDrive : null;
    }

    /// <summary>A name for the recovered copy that doesn't replace anything already in the folder ("report (2).docx").</summary>
    public static string FreeName(string folder, string name)
    {
        var bad = Path.GetInvalidFileNameChars().ToHashSet();
        name = new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray());
        if (name.Length == 0) name = "recovered";
        var target = Path.Combine(folder, name);
        for (int i = 2; File.Exists(target) || Directory.Exists(target); i++)
            target = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        return target;
    }

    /// <summary>Copies a deleted file's contents into <paramref name="target"/> (a new file on another drive). Sparse parts come back as zeros.</summary>
    public static void Recover(string volume, DeletedFile file, string target, CancellationToken ct = default)
    {
        using var handle = File.OpenHandle(volume, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Recover(handle, file, target, ct);
    }

    internal static void Recover(SafeFileHandle handle, DeletedFile file, string target, CancellationToken ct)
    {
        int clusterSize;
        long heap = file.HeapOffset;
        if (file.ClusterSize > 0) clusterSize = file.ClusterSize;
        else if (NtfsFileTable.ReadBoot(handle) is { } ntfs) clusterSize = ntfs.ClusterSize;
        else throw new InvalidDataException("The drive isn't NTFS any more.");
        var vol = (ClusterSize: clusterSize, Heap: heap);
        var part = target + ".kodiak-part";
        try { CopyClusters(handle, file, part, vol, ct); }
        catch
        {
            // Stopped or a read failed: never leave a half-written .kodiak-part behind (audit 2026-12-15).
            try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
        File.Move(part, target);
        if (file.ModifiedUtc > DateTime.MinValue)
            try { File.SetLastWriteTimeUtc(target, file.ModifiedUtc); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void CopyClusters(SafeFileHandle handle, DeletedFile file, string part, (int ClusterSize, long Heap) vol, CancellationToken ct)
    {
        using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            if (file.Resident is not null) output.Write(file.Resident);
            else
            {
                long left = file.Size;
                var buffer = new byte[Math.Max(vol.ClusterSize, 1 << 20) / vol.ClusterSize * vol.ClusterSize];
                foreach (var (_, lcn, count) in file.Runs.OrderBy(r => r.Vcn))
                {
                    long runBytes = count * vol.ClusterSize;
                    for (long done = 0; done < runBytes && left > 0;)
                    {
                        ct.ThrowIfCancellationRequested();
                        int n = (int)Math.Min(buffer.Length, runBytes - done);
                        var span = buffer.AsSpan(0, n);
                        if (lcn < 0) span.Clear();
                        else NtfsFileTable.ReadExactly(handle, span, vol.Heap + lcn * vol.ClusterSize + done);
                        int keep = (int)Math.Min(n, left);
                        output.Write(span[..keep]);
                        left -= keep;
                        done += n;
                    }
                }
            }
        }
    }

    /// <summary>"Found 1,234 deleted files; 980 can likely be recovered whole."</summary>
    public static string Summary(IReadOnlyCollection<DeletedFile> files)
    {
        if (files.Count == 0) return "No deleted files were found in this drive's file table.";
        int good = files.Count(f => f.Chance == RecoveryChance.Good);
        return $"Found {files.Count:N0} deleted file{(files.Count == 1 ? "" : "s")}; {good:N0} can likely be recovered whole.";
    }
}
