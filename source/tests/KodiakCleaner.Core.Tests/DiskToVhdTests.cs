using System.Buffers.Binary;
using KodiakCleaner.Core.Tools.Discs;

namespace KodiakCleaner.Core.Tests;

public sealed class DiskToVhdTests
{
    [Fact]
    public void Used_ranges_merge_neighbours_and_keep_the_tail()
    {
        // clusters 0,1 used, 2 free, 3 used, 4..7 free; 8 clusters of 4096 in a volume 1 sector longer (backup boot sector)
        var bitmap = new byte[] { 0b0000_1011 };
        var used = DiskToVhd.UsedRanges(bitmap, 8, 4096, 8 * 4096 + 512);
        Assert.Equal(new (long, long)[] { (0, 8192), (12288, 4096), (32768, 512) }, used);

        // last cluster used: the tail joins it
        var full = DiskToVhd.UsedRanges(new byte[] { 0xFF }, 8, 4096, 8 * 4096 + 512);
        Assert.Equal(new (long, long)[] { (0, 8 * 4096 + 512) }, full);
    }

    [Fact]
    public void Plan_copies_gaps_from_the_disk_and_volumes_from_their_snapshot()
    {
        var plan = DiskToVhd.Plan(10_000, new[]
        {
            new VolumeCopy(1000, 4000, 1, new (long, long)[] { (0, 512), (2048, 1024) }),
            new VolumeCopy(6000, 2000, 0, null),
        });
        Assert.Equal(new[]
        {
            new CopyPiece(0, 1000, 0, 0),
            new CopyPiece(1000, 512, 1, 0),
            new CopyPiece(3048, 1024, 1, 2048),
            new CopyPiece(5000, 1000, 0, 5000),
            new CopyPiece(6000, 2000, 0, 6000),
            new CopyPiece(8000, 2000, 0, 8000),
        }, plan);
    }

    [Fact]
    public void Plan_ignores_volumes_past_the_end_or_overlapping()
    {
        var plan = DiskToVhd.Plan(4096, new[] { new VolumeCopy(1024, 2048, 1, null), new VolumeCopy(2048, 1024, 2, null), new VolumeCopy(3072, 4096, 3, null) });
        Assert.Equal(new[] { new CopyPiece(0, 1024, 0, 0), new CopyPiece(1024, 2048, 1, 0), new CopyPiece(3072, 1024, 0, 3072) }, plan);
    }

    [Theory]
    [InlineData(VirtualDiskKind.Vhdx)]
    [InlineData(VirtualDiskKind.Vhd)]
    public void Copy_writes_an_exact_size_virtual_disk_with_the_data(VirtualDiskKind kind)
    {
        const long size = 37L * 1024 * 1024 + 7 * 512; // odd size: the last sectors (GPT backup) must survive
        var disk = new byte[size];
        new Random(1).NextBytes(disk.AsSpan(0, 1 << 20));
        disk.AsSpan((int)size - 512).Fill(0xEE);
        var snapshot = new byte[8 << 20];
        snapshot.AsSpan(0, 4096).Fill(0x5A);
        var sources = new[] { disk, snapshot };
        var plan = DiskToVhd.Plan(size, new[] { new VolumeCopy(16 << 20, 8 << 20, 1, new (long, long)[] { (0, 4096) }) });

        using var file = new MemoryStream();
        using (var vd = DiskToVhd.Create(file, kind, size))
        {
            Assert.Equal(size, vd.Capacity);
            DiskToVhd.Copy(plan, (s, at, span) => { var src = sources[s]; int n = (int)Math.Min(span.Length, src.Length - at); src.AsSpan((int)at, n).CopyTo(span); return n; },
                vd.Content, null, CancellationToken.None);
        }
        file.Position = 0;
        using var back = kind == VirtualDiskKind.Vhdx ? (DiscUtils.VirtualDisk)new DiscUtils.Vhdx.Disk(file, DiscUtils.Streams.Ownership.None) : new DiscUtils.Vhd.Disk(file, DiscUtils.Streams.Ownership.None);
        Assert.True(back.Capacity >= size);
        var read = new byte[size];
        back.Content.Position = 0;
        back.Content.ReadExactly(read);
        Assert.True(read.AsSpan(0, 1 << 20).SequenceEqual(disk.AsSpan(0, 1 << 20)));
        Assert.True(read.AsSpan(16 << 20, 4096).IndexOfAnyExcept((byte)0x5A) < 0);
        Assert.True(read.AsSpan((16 << 20) + 4096, (8 << 20) - 4096).IndexOfAnyExcept((byte)0) < 0); // free space left out
        Assert.True(read.AsSpan((int)size - 512).IndexOfAnyExcept((byte)0xEE) < 0);
    }

    [Theory]
    [InlineData(VirtualDiskKind.Vhdx)]
    [InlineData(VirtualDiskKind.Vhd)]
    public void Blocks_of_zeros_are_never_written(VirtualDiskKind kind)
    {
        const long size = 1L << 30; // 1 GB of zeros with one sector of data
        var plan = DiskToVhd.Plan(size, Array.Empty<VolumeCopy>());
        using var file = new MemoryStream();
        using (var vd = DiskToVhd.Create(file, kind, size))
            DiskToVhd.Copy(plan, (s, at, span) => { span.Clear(); if (at <= 4096 && at + span.Length > 4096) span[(int)(4096 - at)] = 1; return span.Length; },
                vd.Content, null, CancellationToken.None);
        Assert.True(file.Length < 40 << 20, $"{file.Length:N0} bytes");
    }

    [Fact]
    public void Vhd_refuses_disks_over_2040_gb()
    {
        Assert.Null(DiskToVhd.SizeProblem(2000L << 30, VirtualDiskKind.Vhd));
        Assert.NotNull(DiskToVhd.SizeProblem(4000L << 30, VirtualDiskKind.Vhd));
        Assert.Null(DiskToVhd.SizeProblem(4000L << 30, VirtualDiskKind.Vhdx));
    }

    [Fact]
    public void Extents_are_read_with_their_offsets()
    {
        var b = new byte[8 + 48];
        BinaryPrimitives.WriteInt32LittleEndian(b, 2);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(8), 1); BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(16), 1048576); BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(24), 5 << 20);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(32), 3); BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(40), 0); BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(48), 512);
        Assert.Equal(new[] { (1, 1048576L, 5L << 20), (3, 0L, 512L) }, DiskToVhd.ParseExtents(b));
    }

    [Fact]
    public void Burners_show_a_friendly_name()
    {
        Assert.Equal("Blu-ray", DiscRecorder.WritesFrom(new[] { 2, 3, 5, 18 }));
        Assert.Equal("DVD", DiscRecorder.WritesFrom(new[] { 2, 3, 10 }));
        Assert.Equal("CD", DiscRecorder.WritesFrom(new[] { 3 }));
        Assert.Equal("", DiscRecorder.WritesFrom(Array.Empty<int>()));
        var r = new DiscRecorder(@"\\?\scsi#cdrom&ven_atapi", "ATAPI iHBS212", "E:") { Writes = "Blu-ray" };
        Assert.Equal("E:  ATAPI iHBS212  (Blu-ray)", r.ToString());
        Assert.DoesNotContain("scsi", r.ToString());
    }
}

public sealed class UsbSimpleTests
{
    [Fact]
    public void Hybrid_images_are_flashed_and_windows_gets_gpt_uefi()
    {
        var sector = new byte[512];
        Assert.False(UsbPlans.IsHybridImage(sector));
        sector[510] = 0x55; sector[511] = 0xAA;
        Assert.False(UsbPlans.IsHybridImage(sector)); // signature but no partition
        sector[446 + 4] = 0x17;
        Assert.True(UsbPlans.IsHybridImage(sector));

        var win = UsbPlans.Auto("windows", hybrid: false);
        Assert.False(win.Flash);
        Assert.True(win.Gpt);
        Assert.Equal(TargetSystem.Uefi, win.Target);
        Assert.Equal("NTFS", win.FileSystem); // Ted, 2026-11-28: install.esd stays one file
        Assert.True(UsbPlans.NeedsStartPartition(new BootableUsbOptions { Gpt = win.Gpt, Target = win.Target, FileSystem = win.FileSystem }));
        var small = UsbPlans.Auto("windows", hybrid: false, biggestFile: 3_900_000_000); // Ted, 2026-11-28: one FAT32 drive when it fits
        Assert.Equal("FAT32", small.FileSystem);
        Assert.True(small.Gpt);
        Assert.False(UsbPlans.NeedsStartPartition(new BootableUsbOptions { Gpt = small.Gpt, Target = small.Target, FileSystem = small.FileSystem }));
        Assert.Equal("NTFS", UsbPlans.Auto("windows", hybrid: false, biggestFile: UsbPlans.Fat32FileLimit).FileSystem);
        Assert.Equal(["select volume F", "remove all noerr", "gpt attributes=0xC000000000000000"], UsbPlans.HideStartScript("F:\\", gpt: true));
        // Ted, 2026-11-29: never the EFI system partition type (Windows Setup stopped with "multiple indistinguishable devices").
        Assert.DoesNotContain(UsbPlans.HideStartScript("F:\\", gpt: true), l => l.StartsWith("set id", StringComparison.Ordinal));
        var tiny = new BootableUsbOptions { Gpt = true, Target = TargetSystem.Uefi, FileSystem = "NTFS", SmallStartPartition = true };
        Assert.True(UsbPlans.UsesSmallStart(tiny));
        Assert.False(UsbPlans.UsesSmallStart(tiny with { FileSystem = "exFAT" }));
        Assert.False(UsbPlans.UsesSmallStart(tiny with { SmallStartPartition = false })); // Ted: best compatibility by default
        Assert.Contains("format fs=fat quick label=\"UEFI START\"", UsbPlans.SetupDriveScript(1, 64L << 30, tiny with { Label = "X" }, UsbPlans.SmallStartMb));
        foreach (var (res, _) in UsbPlans.SmallStartFiles) { using var f = UsbPlans.OpenSmallStartFile(res); Assert.True(f.Length > 20_000); }
        // The files are the upstream signed ones, unchanged (hashes in Core/UefiNtfs/README.md).
        using (var x64 = UsbPlans.OpenSmallStartFile("bootx64.efi"))
            Assert.Equal("5e22e6209ea557fce49cdbab7d06be4fc99e65d45c4fba01da928e763776bb94", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(x64)).ToLowerInvariant());
        using (var drv = UsbPlans.OpenSmallStartFile("ntfs_x64.efi"))
            Assert.Equal("d77e7f1c317a42467d3f7ade7b3e0a20996b9bf541492fbc15d6245d8d46dcac", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(drv)).ToLowerInvariant());
        Assert.Equal(["select volume F", "remove all noerr"], UsbPlans.HideStartScript("F:\\", gpt: false));
        Assert.Equal(4096, UsbPlans.DefaultClusterSize("NTFS", 128L << 30)); // Ted, 2026-11-28: "4096 Bytes (Default)"
        Assert.Equal(16384, UsbPlans.DefaultClusterSize("FAT32", 128L << 30)); // the 32 GB partition
        Assert.Equal(8192, UsbPlans.DefaultClusterSize("FAT32", 14L << 30));
        Assert.Equal(32768, UsbPlans.DefaultClusterSize("exFAT", 14L << 30));
        Assert.Equal(0, UsbPlans.DefaultClusterSize("NTFS", 0));
        Assert.True(UsbPlans.IsInstallEsd("/SOURCES/install.ESD"));
        Assert.False(UsbPlans.IsInstallEsd("sources/install.wim"));
        Assert.True(UsbPlans.IsInstallSwm("sources/install.swm") && UsbPlans.IsInstallSwm("sources/INSTALL2.SWM"));
        Assert.False(UsbPlans.IsConvertedInstall("sources/install.wim") || UsbPlans.IsConvertedInstall("sources/boot.swm"));
        Assert.True(new BootableUsbOptions().ConvertEsdToWim); // Ted, 2026-11-28: on by default
        Assert.True(UsbPlans.EstimatedWimBytes(3_500_000_000) >= UsbPlans.Fat32FileLimit); // a 3.5 GB ESD becomes a WIM FAT32 can't hold
        Assert.Equal("arm64", UsbPlans.ImageArchitecture(["EFI/BOOT/BOOTAA64.EFI", "casper/vmlinuz"]));
        Assert.Equal("amd64", UsbPlans.ImageArchitecture(["efi/boot/bootx64.efi", "efi/boot/bootaa64.efi"]));
        var arm = UsbPlans.Auto("linux", hybrid: false, arch: "arm64"); // Arm PCs are UEFI only
        Assert.True(arm.Gpt);
        Assert.Equal(TargetSystem.Uefi, arm.Target);
        Assert.True(UsbPlans.Auto("linux", hybrid: true, arch: "arm64").Flash);
        Assert.Contains(LinuxImages.All, d => d.Iso.Contains("arm64"));
        Assert.True(UsbPlans.Auto("linux", hybrid: true).Flash);
        Assert.True(UsbPlans.Auto("", hybrid: false).Flash);
        var other = UsbPlans.Auto("other", hybrid: false);
        Assert.False(other.Flash);
        Assert.Equal(TargetSystem.BiosAndUefi, other.Target);
        Assert.False(other.Gpt);
    }

    [Fact]
    public void Links_and_download_names_are_cleaned()
    {
        Assert.Equal("https://example.com/a.iso", ImageDownload.ParseLink(" example.com/a.iso ")!.ToString());
        Assert.Null(ImageDownload.ParseLink("ftp://example.com/a.iso"));
        Assert.Null(ImageDownload.ParseLink(""));
        var link = new Uri("https://example.com/dl/ubuntu-24.04-desktop-amd64.iso?x=1");
        Assert.Equal("ubuntu-24.04-desktop-amd64.iso", ImageDownload.FileNameFor(link));
        Assert.Equal("real name.img", ImageDownload.FileNameFor(link, "attachment; filename=\"real name.img\""));
        Assert.Equal("image.iso", ImageDownload.FileNameFor(new Uri("https://example.com/")));
        Assert.Equal("evil.iso", ImageDownload.FileNameFor(link, "attachment; filename=\"..\\\\..\\\\evil.iso\"").TrimStart('.'));
    }

    [Fact]
    public void Clone_refuses_the_same_drive_a_smaller_target_or_a_guarded_one()
    {
        var a = new KodiakCleaner.Core.Tools.WipeDisk(1, "A", "1", 64L << 30, KodiakCleaner.Core.Tools.MediaKind.FlashDrive, true, Array.Empty<string>(), null);
        var b = a with { Number = 2, Size = 128L << 30 };
        Assert.Null(DiskToVhd.CloneProblem(a, b));
        Assert.NotNull(DiskToVhd.CloneProblem(a, a));
        Assert.NotNull(DiskToVhd.CloneProblem(b, a));
        Assert.Equal("Windows is on it", DiskToVhd.CloneProblem(a, b with { Reason = "Windows is on it" }));
    }
}

public sealed class FactoryDefaultsTests
{
    [Fact]
    public void Flash_drives_get_mbr_fat32_and_internal_drives_stay_blank()
    {
        var flash = UsbPlans.FactoryFormat(KodiakCleaner.Core.Tools.MediaKind.FlashDrive, true, true, 16L << 30)!;
        Assert.Equal("FAT32", flash.FileSystem);
        Assert.False(flash.Gpt);
        Assert.Equal("exFAT", UsbPlans.FactoryFormat(KodiakCleaner.Core.Tools.MediaKind.FlashDrive, true, true, 128L << 30)!.FileSystem);
        Assert.NotNull(UsbPlans.FactoryFormat(KodiakCleaner.Core.Tools.MediaKind.Ssd, false, true, 1L << 40));
        Assert.Null(UsbPlans.FactoryFormat(KodiakCleaner.Core.Tools.MediaKind.NvmeSsd, false, false, 1L << 40));
    }
}
