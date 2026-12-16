using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Deleted File Recovery on camera cards and USB sticks (audit 2026-12-15). fat32-deleted-files.img.gz: mkfs.fat -F 32 (512-byte
/// clusters) filled and emptied with mtools: DCIM\IMG_0001_Long_Name.jpg (70,000 bytes of (i*7) % 251) and notes.txt ("hello kodiak "
/// x100) were deleted; keep.txt and DCIM\big.bin stay. The exFAT image is built here byte by byte (no exFAT driver in the container).
/// </summary>
public class FatRecoveryTests
{
    private static string Fat32Image()
    {
        var gz = Path.Combine(AppContext.BaseDirectory, "Fixtures", "fat32-deleted-files.img.gz");
        var img = Path.Combine(Path.GetTempPath(), "kc-fat32-del-" + Guid.NewGuid().ToString("N") + ".img");
        using (var input = new GZipStream(File.OpenRead(gz), CompressionMode.Decompress))
        using (var output = File.Create(img))
            input.CopyTo(output);
        return img;
    }

    private static byte[] Photo(int n) => Enumerable.Range(0, n).Select(i => (byte)(i * 7 % 251)).ToArray();

    [Fact]
    public void Fat32_finds_deleted_files_with_long_names_and_recovers_them()
    {
        var img = Fat32Image();
        var dir = Directory.CreateTempSubdirectory("kc-fat-recover-").FullName;
        try
        {
            var files = DeletedFileRecovery.Scan(img)!; // NTFS first, then FAT
            Assert.NotNull(files);
            Assert.DoesNotContain(files, f => f.Name is "keep.txt" or "big.bin");
            var photo = Assert.Single(files, f => f.Name == "IMG_0001_Long_Name.jpg");
            Assert.Equal(@"\DCIM", photo.Folder);
            Assert.Equal(70_000, photo.Size);
            Assert.Equal(RecoveryChance.Good, photo.Chance);
            // notes.txt fits 8.3, so it has no long name: a deleted short name loses its first letter (mtools sets the lower-case flags).
            var notes = Assert.Single(files, f => f.Name.EndsWith("otes.txt", StringComparison.OrdinalIgnoreCase));
            Assert.Equal('_', notes.Name[0]);
            Assert.Equal(@"\", notes.Folder);

            var target = DeletedFileRecovery.FreeName(dir, photo.Name);
            DeletedFileRecovery.Recover(img, photo, target);
            Assert.Equal(Photo(70_000), File.ReadAllBytes(target));
            var note = DeletedFileRecovery.FreeName(dir, notes.Name);
            DeletedFileRecovery.Recover(img, notes, note);
            Assert.Equal(string.Concat(Enumerable.Repeat("hello kodiak ", 100)), File.ReadAllText(note));
            Assert.False(Directory.EnumerateFiles(dir, "*.kodiak-part").Any());
        }
        finally
        {
            File.Delete(img);
            Directory.Delete(dir, true);
        }
    }

    // ---------- exFAT, built by hand ----------

    private const int Sector = 512, Cluster = 4096, Heap = 64 * Sector, Clusters = 200;

    private static void Put(byte[] img, long cluster, int index, byte[] entry) => entry.CopyTo(img, Heap + (cluster - 2) * Cluster + index * 32);

    /// <summary>File + Stream + Name entries for one file; deleted clears each entry's in-use bit.</summary>
    private static List<byte[]> EntrySet(string name, bool folder, bool deleted, uint first, long size, bool contiguous)
    {
        int names = (name.Length + 14) / 15;
        var file = new byte[32];
        file[0] = 0x85; file[1] = (byte)(1 + names);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), (ushort)(folder ? 0x10 : 0x20));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), (uint)(((2026 - 1980) << 9 | 12 << 5 | 15) << 16 | (10 << 11 | 30 << 5)));
        var stream = new byte[32];
        stream[0] = 0xC0; stream[1] = (byte)(contiguous ? 0x03 : 0x01); stream[3] = (byte)name.Length;
        BinaryPrimitives.WriteUInt32LittleEndian(stream.AsSpan(20), first);
        BinaryPrimitives.WriteUInt64LittleEndian(stream.AsSpan(24), (ulong)size);
        var list = new List<byte[]> { file, stream };
        for (int i = 0; i < names; i++)
        {
            var n = new byte[32];
            n[0] = 0xC1;
            var part = name.Substring(i * 15, Math.Min(15, name.Length - i * 15));
            Encoding.Unicode.GetBytes(part).CopyTo(n, 2);
            list.Add(n);
        }
        if (deleted) foreach (var e in list) e[0] &= 0x7F;
        return list;
    }

    private static string ExFatImage()
    {
        var img = new byte[Heap + Clusters * Cluster];
        var b = img.AsSpan(0, 512);
        Encoding.ASCII.GetBytes("EXFAT   ").CopyTo(b[3..]);
        BinaryPrimitives.WriteUInt32LittleEndian(b[80..], 8);               // FAT at sector 8
        BinaryPrimitives.WriteUInt32LittleEndian(b[84..], 8);               // 8 sectors long
        BinaryPrimitives.WriteUInt32LittleEndian(b[88..], Heap / Sector);   // heap at sector 64
        BinaryPrimitives.WriteUInt32LittleEndian(b[92..], Clusters);
        BinaryPrimitives.WriteUInt32LittleEndian(b[96..], 4);               // root folder in cluster 4
        b[108] = 9; b[109] = 3; b[510] = 0x55; b[511] = 0xAA;
        void Link(uint c, uint next) => BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(8 * Sector + (int)(c * 4)), next);
        Link(2, 0xFFFFFFFF); Link(4, 0xFFFFFFFF); Link(5, 0xFFFFFFFF);
        // Bitmap (cluster 2): clusters 2, 4, 5 (folders) and 40 (a live file that took one of b.dat's clusters) in use.
        var bits = new byte[Cluster];
        foreach (var c in new[] { 2, 4, 5, 40 }) bits[(c - 2) / 8] |= (byte)(1 << ((c - 2) % 8));
        bits.CopyTo(img, Heap);
        var bitmapEntry = new byte[32];
        bitmapEntry[0] = 0x81;
        BinaryPrimitives.WriteUInt32LittleEndian(bitmapEntry.AsSpan(20), 2);
        BinaryPrimitives.WriteUInt64LittleEndian(bitmapEntry.AsSpan(24), 25);
        Put(img, 4, 0, bitmapEntry);
        int at = 1;
        foreach (var e in EntrySet("DCIM", true, false, 5, Cluster, true)) Put(img, 4, at++, e);
        foreach (var e in EntrySet("old.txt", false, true, 10, 11, true)) Put(img, 4, at++, e);
        // DCIM: a deleted photo in one piece (NoFatChain), a deleted file whose FAT chain still holds (20 -> 30), one partly reused.
        at = 0;
        foreach (var e in EntrySet("IMG_0002_A_Long_Camera_Name.jpg", false, true, 12, 3 * Cluster + 100, true)) Put(img, 5, at++, e);
        foreach (var e in EntrySet("chain.bin", false, true, 20, 2 * Cluster, false)) Put(img, 5, at++, e);
        foreach (var e in EntrySet("b.dat", false, true, 39, 2 * Cluster, true)) Put(img, 5, at++, e);
        Link(20, 30); Link(30, 0xFFFFFFFF);
        Encoding.ASCII.GetBytes("old notes!!").CopyTo(img, Heap + (10 - 2) * Cluster);
        for (int i = 0; i < 3 * Cluster + 100; i++) img[Heap + (12 - 2) * Cluster + i] = (byte)(i * 7 % 251);
        Array.Fill(img, (byte)'A', Heap + (20 - 2) * Cluster, Cluster);
        Array.Fill(img, (byte)'B', Heap + (30 - 2) * Cluster, Cluster);
        var path = Path.Combine(Path.GetTempPath(), "kc-exfat-" + Guid.NewGuid().ToString("N") + ".img");
        File.WriteAllBytes(path, img);
        return path;
    }

    [Fact]
    public void ExFat_finds_deleted_files_follows_chains_and_judges_reused_clusters()
    {
        var img = ExFatImage();
        var dir = Directory.CreateTempSubdirectory("kc-exfat-recover-").FullName;
        try
        {
            var files = DeletedFileRecovery.Scan(img)!;
            Assert.NotNull(files);
            Assert.Equal(4, files.Count);
            var old = Assert.Single(files, f => f.Name == "old.txt");
            Assert.Equal(@"\", old.Folder);
            var photo = Assert.Single(files, f => f.Name == "IMG_0002_A_Long_Camera_Name.jpg");
            Assert.Equal(@"\DCIM", photo.Folder);
            Assert.Equal(RecoveryChance.Good, photo.Chance);
            Assert.Equal(new DateTime(2026, 12, 15, 10, 30, 0, DateTimeKind.Local).ToUniversalTime(), photo.ModifiedUtc);
            Assert.Equal(RecoveryChance.Partly, Assert.Single(files, f => f.Name == "b.dat").Chance);

            var target = DeletedFileRecovery.FreeName(dir, photo.Name);
            DeletedFileRecovery.Recover(img, photo, target);
            Assert.Equal(Photo(3 * Cluster + 100), File.ReadAllBytes(target));

            var chain = Assert.Single(files, f => f.Name == "chain.bin");
            var chainTarget = DeletedFileRecovery.FreeName(dir, chain.Name);
            DeletedFileRecovery.Recover(img, chain, chainTarget);
            Assert.Equal(new string('A', Cluster) + new string('B', Cluster), File.ReadAllText(chainTarget));

            var oldTarget = DeletedFileRecovery.FreeName(dir, old.Name);
            DeletedFileRecovery.Recover(img, old, oldTarget);
            Assert.Equal("old notes!!", File.ReadAllText(oldTarget));
        }
        finally
        {
            File.Delete(img);
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Fat32_short_name_of_a_deleted_entry_loses_its_first_letter()
    {
        var dir = new byte[64];
        Encoding.ASCII.GetBytes("\u00E5OTES   TXT").CopyTo(dir, 0);
        dir[0] = 0xE5;
        dir[11] = 0x20;
        BinaryPrimitives.WriteUInt16LittleEndian(dir.AsSpan(26), 7);
        BinaryPrimitives.WriteUInt32LittleEndian(dir.AsSpan(28), 1300);
        var e = Assert.Single(FatRecovery.Fat32Entries(dir));
        Assert.Equal("_OTES.TXT", e.Name);
        Assert.True(e.Deleted);
        Assert.Equal(7u, e.FirstCluster);
    }

    [Fact]
    public void Same_drive_is_judged_by_the_drives_own_id()
    {
        string? Id(string p) => p.StartsWith("X:", StringComparison.OrdinalIgnoreCase) || p.StartsWith("C:", StringComparison.OrdinalIgnoreCase) ? "vol-c" : p.StartsWith("E:", StringComparison.OrdinalIgnoreCase) ? "vol-e" : null;
        if (!OperatingSystem.IsWindows()) return; // drive letters only mean something on Windows
        Assert.NotNull(DeletedFileRecovery.TargetProblem(@"X:\Recovered", @"C:\", Id)); // X: is a subst of a folder on C:
        Assert.Null(DeletedFileRecovery.TargetProblem(@"E:\Recovered", @"C:\", Id));
        Assert.NotNull(DeletedFileRecovery.TargetProblem(@"Q:\Recovered", @"C:\", Id)); // can't tell: refused
    }

    [Fact]
    public void Subst_targets_are_resolved()
    {
        Assert.Equal(@"C:\Users\Ted\Stuff\Recovered", VolumeIds.SubstTarget(@"X:\Recovered", @"\??\C:\Users\Ted\Stuff"));
        Assert.Equal(@"D:\Recovered", VolumeIds.SubstTarget(@"D:\Recovered", @"\Device\HarddiskVolume4"));
    }

    [Fact]
    public void A_stopped_recovery_leaves_no_part_file()
    {
        var img = Fat32Image();
        var dir = Directory.CreateTempSubdirectory("kc-fat-stop-").FullName;
        try
        {
            var photo = DeletedFileRecovery.Scan(img)!.Single(f => f.Name == "IMG_0001_Long_Name.jpg");
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() => DeletedFileRecovery.Recover(img, photo, Path.Combine(dir, "x.jpg"), cts.Token));
            Assert.Empty(Directory.EnumerateFileSystemEntries(dir));
        }
        finally
        {
            File.Delete(img);
            Directory.Delete(dir, true);
        }
    }
}
