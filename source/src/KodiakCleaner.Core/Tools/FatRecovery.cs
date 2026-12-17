using System.Buffers.Binary;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// Deleted File Recovery for camera cards and USB sticks (audit 2026-12-15): FAT32 and exFAT drives. Deleting a file there only marks its
/// folder entry as deleted (FAT32: first letter replaced by 0xE5; exFAT: the entry's in-use bit cleared) and frees its clusters; the
/// contents stay until another file takes them. This walks every folder from the root (deleted folders too, as far as they still read),
/// lists the deleted entries and judges each file's chance from the allocation table (FAT32) or allocation bitmap (exFAT).
/// FAT32 forgets a deleted file's cluster chain, so its contents are read as one piece from its first cluster (cameras write files
/// in one piece, so this almost always works); exFAT keeps the chain or marks the file as one piece. Read-only: never writes.
/// </summary>
public static class FatRecovery
{
    /// <summary>Which FAT-type file system a boot sector belongs to.</summary>
    public enum Kind { None, Fat32, ExFat }

    /// <summary>A FAT32 or exFAT volume's layout.</summary>
    internal sealed record Layout(Kind Kind, int SectorSize, int ClusterSize, long FatOffset, long FatBytes, long HeapOffset, long ClusterCount, uint RootCluster)
    {
        /// <summary>Byte offset of cluster <paramref name="n"/> (clusters are numbered from 2).</summary>
        public long OffsetOf(long n) => HeapOffset + (n - 2) * ClusterSize;
    }

    /// <summary>Reads the boot sector: FAT32, exFAT or neither.</summary>
    internal static Layout? ReadBoot(SafeFileHandle handle)
    {
        var boot = new byte[4096];
        int got = RandomAccess.Read(handle, boot.AsSpan(0, 512), 0);
        if (got < 512) return null;
        return ParseBoot(boot.AsSpan(0, 512));
    }

    internal static Layout? ParseBoot(ReadOnlySpan<byte> b)
    {
        if (b.Length < 512 || b[510] != 0x55 || b[511] != 0xAA) return null;
        if (Encoding.ASCII.GetString(b.Slice(3, 8)) == "EXFAT   ")
        {
            int bpsShift = b[108], spcShift = b[109];
            if (bpsShift is < 9 or > 12 || spcShift > 25 - bpsShift) return null;
            int sector = 1 << bpsShift, cluster = sector << spcShift;
            long fatOffset = BinaryPrimitives.ReadUInt32LittleEndian(b[80..]) * (long)sector;
            long fatLength = BinaryPrimitives.ReadUInt32LittleEndian(b[84..]) * (long)sector;
            long heap = BinaryPrimitives.ReadUInt32LittleEndian(b[88..]) * (long)sector;
            long count = BinaryPrimitives.ReadUInt32LittleEndian(b[92..]);
            uint root = BinaryPrimitives.ReadUInt32LittleEndian(b[96..]);
            if (count == 0 || root < 2) return null;
            return new Layout(Kind.ExFat, sector, cluster, fatOffset, fatLength, heap, count, root);
        }
        if (Encoding.ASCII.GetString(b.Slice(82, 8)) == "FAT32   ")
        {
            int sector = BinaryPrimitives.ReadUInt16LittleEndian(b[11..]);
            int spc = b[13];
            int reserved = BinaryPrimitives.ReadUInt16LittleEndian(b[14..]);
            int fats = b[16];
            long fatSectors = BinaryPrimitives.ReadUInt32LittleEndian(b[36..]);
            long total = BinaryPrimitives.ReadUInt32LittleEndian(b[32..]);
            uint root = BinaryPrimitives.ReadUInt32LittleEndian(b[44..]);
            if (sector is not (512 or 1024 or 2048 or 4096) || spc == 0 || (spc & (spc - 1)) != 0 || fats == 0 || fatSectors == 0 || root < 2) return null;
            long dataSector = reserved + fats * fatSectors;
            long count = (total - dataSector) / spc;
            if (count <= 0) return null;
            return new Layout(Kind.Fat32, sector, sector * spc, reserved * (long)sector, fatSectors * sector, dataSector * sector, count, root);
        }
        return null;
    }

    /// <summary>Lists the deleted files on a FAT32 or exFAT volume (\\.\E: or, in tests, an image file). Null when it's neither.</summary>
    public static List<DeletedFile>? Scan(string volume, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        using var handle = File.OpenHandle(volume, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Scan(handle, progress, ct);
    }

    internal static List<DeletedFile>? Scan(SafeFileHandle handle, IProgress<int>? progress, CancellationToken ct)
    {
        if (ReadBoot(handle) is not { } v) return null;
        if (v.FatBytes > 512L << 20) return null; // a table this big isn't a card or stick
        var fat = new byte[v.FatBytes];
        NtfsFileTable.ReadExactly(handle, fat, v.FatOffset);
        var reader = new Reader(handle, v, fat);
        byte[]? bitmap = v.Kind == Kind.ExFat ? reader.ExFatBitmap() : null;
        var found = new List<DeletedFile>();
        var seen = new HashSet<uint>();
        var pending = new Stack<(uint Cluster, string Path, bool Deleted, long Length, bool Contiguous)>();
        pending.Push((v.RootCluster, "", false, 0, false));
        int folders = 0;
        while (pending.Count > 0 && folders < 100_000)
        {
            ct.ThrowIfCancellationRequested();
            var (cluster, path, deleted, length, contiguous) = pending.Pop();
            if (!seen.Add(cluster)) continue;
            folders++;
            byte[] dir;
            try { dir = reader.Folder(cluster, deleted, length, contiguous); }
            catch (InvalidDataException) { continue; }
            var entries = v.Kind == Kind.ExFat ? ExFatEntries(dir) : Fat32Entries(dir);
            foreach (var e in entries)
            {
                var full = path + "\\" + e.Name;
                if (e.IsFolder)
                {
                    if (e.FirstCluster >= 2 && e.FirstCluster < v.ClusterCount + 2 && (!e.Deleted || !deleted))
                        pending.Push((e.FirstCluster, full, deleted || e.Deleted, e.Size, e.Contiguous));
                    continue;
                }
                if (!e.Deleted && !deleted) continue;
                found.Add(reader.File(e, path.Length == 0 ? "\\" : path, bitmap));
            }
            progress?.Report(Math.Min(99, folders));
        }
        progress?.Report(100);
        return found.OrderBy(f => f.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>One folder entry, live or deleted.</summary>
    internal sealed record Entry(string Name, bool IsFolder, bool Deleted, uint FirstCluster, long Size, DateTime Modified, bool Contiguous);

    /// <summary>FAT32 entries: long names gathered from the entries before each short one; a deleted short name lost its first letter.</summary>
    internal static List<Entry> Fat32Entries(ReadOnlySpan<byte> dir)
    {
        var list = new List<Entry>();
        var lfn = new List<string>();
        for (int at = 0; at + 32 <= dir.Length; at += 32)
        {
            var e = dir.Slice(at, 32);
            if (e[0] == 0x00) break;
            byte attr = e[11];
            if (attr == 0x0F)
            {
                var sb = new StringBuilder();
                foreach (var (o, n) in new[] { (1, 5), (14, 6), (28, 2) })
                    for (int i = 0; i < n; i++)
                    {
                        char c = (char)BinaryPrimitives.ReadUInt16LittleEndian(e[(o + i * 2)..]);
                        if (c is '\0' or '￿') goto done;
                        sb.Append(c);
                    }
                done:
                lfn.Insert(0, sb.ToString());
                continue;
            }
            var longName = string.Concat(lfn);
            lfn.Clear();
            if ((attr & 0x08) != 0) continue; // volume label
            bool deleted = e[0] == 0xE5;
            var shortName = ShortName(e, deleted);
            if (shortName is "." or "..") continue;
            var name = longName.Length > 0 ? longName : shortName;
            if (name.Length == 0) continue;
            uint first = (uint)(BinaryPrimitives.ReadUInt16LittleEndian(e[20..]) << 16 | BinaryPrimitives.ReadUInt16LittleEndian(e[26..]));
            long size = BinaryPrimitives.ReadUInt32LittleEndian(e[28..]);
            list.Add(new Entry(name, (attr & 0x10) != 0, deleted, first, size,
                DosTime(BinaryPrimitives.ReadUInt16LittleEndian(e[24..]), BinaryPrimitives.ReadUInt16LittleEndian(e[22..])), true));
        }
        return list;
    }

    private static string ShortName(ReadOnlySpan<byte> e, bool deleted)
    {
        var raw = e[..11].ToArray();
        if (deleted) raw[0] = (byte)'_';
        else if (raw[0] == 0x05) raw[0] = 0xE5;
        var baseName = Encoding.Latin1.GetString(raw, 0, 8).TrimEnd();
        var ext = Encoding.Latin1.GetString(raw, 8, 3).TrimEnd();
        // Windows keeps "notes.txt" as NOTES.TXT with two case flags instead of a long name.
        if ((e[12] & 0x08) != 0) baseName = baseName.ToLowerInvariant();
        if ((e[12] & 0x10) != 0) ext = ext.ToLowerInvariant();
        return ext.Length > 0 ? baseName + "." + ext : baseName;
    }

    /// <summary>exFAT entry sets: a File entry (0x85, or 0x05 when deleted), its Stream Extension and its File Name entries.</summary>
    internal static List<Entry> ExFatEntries(ReadOnlySpan<byte> dir)
    {
        var list = new List<Entry>();
        for (int at = 0; at + 32 <= dir.Length; at += 32)
        {
            byte type = dir[at];
            if (type == 0x00) break;
            if ((type & 0x7F) != 0x05) continue;
            bool deleted = (type & 0x80) == 0;
            int secondary = dir[at + 1];
            if (secondary < 2 || at + (secondary + 1) * 32 > dir.Length) continue;
            var file = dir.Slice(at, 32);
            var stream = dir.Slice(at + 32, 32);
            if ((stream[0] & 0x7F) != 0x40) continue;
            int nameLength = stream[3];
            var name = new StringBuilder();
            for (int i = 2; i <= secondary && name.Length < nameLength; i++)
            {
                var n = dir.Slice(at + i * 32, 32);
                if ((n[0] & 0x7F) != 0x41) break;
                for (int c = 0; c < 15 && name.Length < nameLength; c++) name.Append((char)BinaryPrimitives.ReadUInt16LittleEndian(n[(2 + c * 2)..]));
            }
            if (name.Length == 0) continue;
            bool isFolder = (BinaryPrimitives.ReadUInt16LittleEndian(file[4..]) & 0x10) != 0;
            uint stamp = BinaryPrimitives.ReadUInt32LittleEndian(file[12..]);
            list.Add(new Entry(name.ToString(), isFolder, deleted, BinaryPrimitives.ReadUInt32LittleEndian(stream[20..]),
                (long)Math.Min(BinaryPrimitives.ReadUInt64LittleEndian(stream[24..]), long.MaxValue), DosTime((ushort)(stamp >> 16), (ushort)stamp),
                (stream[1] & 0x02) != 0));
            at += secondary * 32;
        }
        return list;
    }

    /// <summary>A FAT date and time (local time on the camera or PC that wrote it).</summary>
    internal static DateTime DosTime(ushort date, ushort time)
    {
        int year = 1980 + (date >> 9), month = (date >> 5) & 15, day = date & 31;
        int hour = time >> 11, minute = (time >> 5) & 63, second = (time & 31) * 2;
        try { return month is >= 1 and <= 12 && day >= 1 ? new DateTime(year, month, day, Math.Min(hour, 23), Math.Min(minute, 59), Math.Min(second, 59), DateTimeKind.Local).ToUniversalTime() : DateTime.MinValue; }
        catch (ArgumentOutOfRangeException) { return DateTime.MinValue; }
    }

    private sealed class Reader(SafeFileHandle handle, Layout v, byte[] fat)
    {
        private const uint EndOfChain = 0x0FFFFFF8;

        private uint Next(uint cluster)
        {
            long at = (long)cluster * 4;
            if (at + 4 > fat.Length) return 0;
            uint n = BinaryPrimitives.ReadUInt32LittleEndian(fat.AsSpan((int)at));
            return v.Kind == Kind.Fat32 ? n & 0x0FFFFFFF : n;
        }

        private bool Valid(uint c) => c >= 2 && c < v.ClusterCount + 2;

        /// <summary>Clusters in a live chain, at most <paramref name="max"/>.</summary>
        private List<uint> Chain(uint first, int max)
        {
            var list = new List<uint>();
            var seen = new HashSet<uint>();
            for (uint c = first; Valid(c) && list.Count < max && seen.Add(c); c = Next(c))
            {
                list.Add(c);
                uint n = Next(c);
                if (v.Kind == Kind.Fat32 ? n >= EndOfChain : n == 0xFFFFFFFF) break;
            }
            return list;
        }

        /// <summary>A folder's entries. A deleted folder's chain is gone, so its first cluster only (FAT32) or its length in one piece.</summary>
        public byte[] Folder(uint first, bool deleted, long length, bool contiguous)
        {
            List<uint> clusters;
            if (contiguous && length > 0)
            {
                long n = Math.Min(4096, (length + v.ClusterSize - 1) / v.ClusterSize);
                clusters = Enumerable.Range(0, (int)n).Select(i => first + (uint)i).Where(Valid).ToList();
            }
            else if (deleted && v.Kind == Kind.Fat32) clusters = Valid(first) ? [first] : [];
            else clusters = Chain(first, 4096);
            // In small pieces, stopping at the end-of-folder mark: an 18 TB exFAT drive has 8 MB clusters, and reading each folder's whole
            // cluster took minutes (Ted's PC, 2026-12-16).
            int piece = Math.Min(64 << 10, v.ClusterSize);
            using var data = new MemoryStream();
            var buffer = new byte[piece];
            foreach (var c in clusters)
                for (int at = 0; at < v.ClusterSize; at += piece)
                {
                    NtfsFileTable.ReadExactly(handle, buffer, v.OffsetOf(c) + at);
                    data.Write(buffer);
                    if (buffer[piece - 32] == 0) return data.ToArray();
                }
            return data.ToArray();
        }

        /// <summary>exFAT's allocation bitmap (one bit per cluster from cluster 2), from the root folder's Bitmap entry.</summary>
        public byte[]? ExFatBitmap()
        {
            try
            {
                var root = Folder(v.RootCluster, false, 0, false);
                for (int at = 0; at + 32 <= root.Length; at += 32)
                {
                    if (root[at] == 0) break;
                    if (root[at] != 0x81) continue;
                    uint first = BinaryPrimitives.ReadUInt32LittleEndian(root.AsSpan(at + 20));
                    long size = (long)BinaryPrimitives.ReadUInt64LittleEndian(root.AsSpan(at + 24));
                    if (size <= 0 || size > 64L << 20) return null;
                    var chain = Chain(first, (int)((size + v.ClusterSize - 1) / v.ClusterSize));
                    var bits = new byte[chain.Count * (long)v.ClusterSize];
                    for (int i = 0; i < chain.Count; i++)
                        NtfsFileTable.ReadExactly(handle, bits.AsSpan(i * v.ClusterSize, v.ClusterSize), v.OffsetOf(chain[i]));
                    return bits;
                }
            }
            catch (InvalidDataException) { }
            return null;
        }

        private bool InUse(uint c, byte[]? bitmap)
        {
            if (v.Kind == Kind.Fat32) return Next(c) != 0;
            if (bitmap is null) return false;
            long bit = c - 2;
            return bit / 8 < bitmap.Length && (bitmap[bit / 8] & (1 << (int)(bit % 8))) != 0;
        }

        /// <summary>A deleted file with its clusters: exFAT's chain when it still holds, else one piece from the first cluster.</summary>
        public DeletedFile File(Entry e, string folder, byte[]? bitmap)
        {
            long need = (e.Size + v.ClusterSize - 1) / v.ClusterSize;
            var runs = new List<(long Vcn, long Lcn, long Count)>();
            if (need > 0 && Valid(e.FirstCluster))
            {
                List<uint>? chain = null;
                if (v.Kind == Kind.ExFat && !e.Contiguous)
                {
                    chain = Chain(e.FirstCluster, (int)Math.Min(need, int.MaxValue));
                    if (chain.Count != need) chain = null;
                }
                if (chain is null) runs.Add((0, e.FirstCluster, Math.Min(need, v.ClusterCount + 2 - e.FirstCluster)));
                else
                {
                    long vcn = 0;
                    foreach (var c in chain)
                    {
                        if (runs.Count > 0 && runs[^1].Lcn + runs[^1].Count == c) runs[^1] = (runs[^1].Vcn, runs[^1].Lcn, runs[^1].Count + 1);
                        else runs.Add((vcn, c, 1));
                        vcn++;
                    }
                }
            }
            long all = 0, used = 0;
            foreach (var (_, lcn, count) in runs)
                for (long i = 0; i < count; i++) { all++; if (InUse((uint)(lcn + i), bitmap)) used++; }
            var chance = need == 0 ? RecoveryChance.Good
                : runs.Count == 0 || all < need || used == all ? RecoveryChance.Overwritten
                : used == 0 ? RecoveryChance.Good : RecoveryChance.Partly;
            return new DeletedFile
            {
                Record = e.FirstCluster, Name = e.Name, Folder = folder, Size = e.Size, ModifiedUtc = e.Modified, Chance = chance,
                Resident = need == 0 ? [] : null, Runs = runs, ClusterSize = v.ClusterSize, HeapOffset = v.HeapOffset - 2L * v.ClusterSize,
            };
        }
    }
}
