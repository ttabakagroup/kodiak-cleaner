namespace KodiakCleaner.Core.Tools.Archives;

/// <summary>Which firmware a boot image starts on.</summary>
public enum BootPlatform { Bios = 0, Uefi = 0xEF }

/// <summary>The file systems on a disc image (same numbers as Windows' image builder uses).</summary>
[Flags]
public enum IsoFileSystems { None = 0, Iso9660 = 1, Joliet = 2, Udf = 4 }

/// <summary>One boot image from a disc's El Torito boot catalog (no emulation or floppy/hard disk emulation).</summary>
public sealed record BootImage(BootPlatform Platform, byte[] Data, byte Emulation, ushort LoadSegment);

/// <summary>
/// Reads every boot entry of an ISO's El Torito boot catalog (the BIOS default entry and any UEFI sections), so an edited or
/// converted ISO can stay bootable on both. DiscUtils only exposes the default entry, which misses UEFI.
/// </summary>
public static class ElTorito
{
    private const int Sector = 2048;

    public static bool IsBootable(Stream iso) => CatalogSector(iso) is not null;

    public static List<BootImage> ReadBootImages(Stream iso)
    {
        var images = new List<BootImage>();
        if (CatalogSector(iso) is not { } cat) return images;
        var catalog = new byte[Sector];
        iso.Position = cat * (long)Sector;
        if (ArchiveFormats.ReadAll(iso, catalog) < Sector) return images;
        // Validation entry (header id 1, key bytes 55 AA), then the default entry, then section headers (0x90 / 0x91 last).
        if (catalog[0] != 1 || catalog[30] != 0x55 || catalog[31] != 0xAA) return images;
        var platform = (BootPlatform)catalog[1];
        AddEntry(iso, catalog.AsSpan(32, 32), platform, images);
        int at = 64;
        while (at + 32 <= Sector)
        {
            byte header = catalog[at];
            if (header != 0x90 && header != 0x91) break;
            var sectionPlatform = (BootPlatform)catalog[at + 1];
            int count = BitConverter.ToUInt16(catalog, at + 2);
            at += 32;
            for (int i = 0; i < count && at + 32 <= Sector; i++, at += 32)
                AddEntry(iso, catalog.AsSpan(at, 32), sectionPlatform, images);
            if (header == 0x91) break;
        }
        return images;
    }

    private static void AddEntry(Stream iso, ReadOnlySpan<byte> entry, BootPlatform platform, List<BootImage> into)
    {
        if (entry[0] != 0x88) return; // not bootable
        byte emulation = (byte)(entry[1] & 0x0F);
        ushort segment = BitConverter.ToUInt16(entry[2..4]);
        int virtualSectors = BitConverter.ToUInt16(entry[6..8]);
        uint lba = BitConverter.ToUInt32(entry[8..12]);
        long start = lba * (long)Sector;
        if (start <= 0 || start >= iso.Length) return;
        long bytes = virtualSectors * 512L;
        // UEFI entries often say 0 or 1 sector: the real size is the FAT image's own sector count.
        if (platform == BootPlatform.Uefi || bytes <= 512) bytes = Math.Max(bytes, FatImageSize(iso, start));
        // Floppy emulation images are a fixed size.
        bytes = emulation switch { 1 => 1_228_800, 2 => 1_474_560, 3 => 2_949_120, _ => bytes };
        if (bytes <= 0) bytes = 4 * 512; // an isolinux-style loader: the usual four virtual sectors
        bytes = Math.Min(bytes, Math.Min(iso.Length - start, 64L << 20));
        var data = new byte[bytes];
        iso.Position = start;
        if (ArchiveFormats.ReadAll(iso, data) == data.Length) into.Add(new BootImage(platform, data, emulation, segment));
    }

    /// <summary>A FAT boot sector's total sectors × bytes per sector, or 0 when it isn't one.</summary>
    private static long FatImageSize(Stream iso, long start)
    {
        var bpb = new byte[512];
        iso.Position = start;
        if (ArchiveFormats.ReadAll(iso, bpb) < 512 || bpb[510] != 0x55 || bpb[511] != 0xAA) return 0;
        int bytesPerSector = BitConverter.ToUInt16(bpb, 11);
        long sectors = BitConverter.ToUInt16(bpb, 19);
        if (sectors == 0) sectors = BitConverter.ToUInt32(bpb, 32);
        return bytesPerSector is 512 or 1024 or 2048 or 4096 ? sectors * bytesPerSector : 0;
    }

    /// <summary>
    /// Which file systems a disc image carries: ISO 9660 (a primary volume descriptor), Joliet (a supplementary one with a UCS-2
    /// escape sequence) and UDF (a BEA01/NSR02/NSR03 sequence after the ISO descriptors). A rebuilt ISO uses the same set.
    /// </summary>
    public static IsoFileSystems FileSystems(Stream iso)
    {
        var found = IsoFileSystems.None;
        var vd = new byte[Sector];
        for (int sector = 16; sector < 64 && (sector + 1) * (long)Sector <= iso.Length; sector++)
        {
            iso.Position = sector * (long)Sector;
            if (ArchiveFormats.ReadAll(iso, vd) < Sector) break;
            var id = System.Text.Encoding.ASCII.GetString(vd, 1, 5);
            if (id == "CD001")
            {
                if (vd[0] == 1) found |= IsoFileSystems.Iso9660;
                if (vd[0] == 2 && vd[88] == 0x25 && vd[89] == 0x2F && vd[90] is 0x40 or 0x43 or 0x45) found |= IsoFileSystems.Joliet;
            }
            else if (id is "NSR02" or "NSR03") found |= IsoFileSystems.Udf;
            else if (id is not ("BEA01" or "TEA01" or "BOOT2" or "CDW02")) break;
        }
        return found;
    }

    /// <summary>The boot catalog's sector from the Boot Record volume descriptor, or null when the disc can't start a PC.</summary>
    private static uint? CatalogSector(Stream iso)
    {
        var vd = new byte[Sector];
        for (int sector = 16; sector < 64; sector++)
        {
            if ((sector + 1) * (long)Sector > iso.Length) return null;
            iso.Position = sector * (long)Sector;
            if (ArchiveFormats.ReadAll(iso, vd) < Sector) return null;
            if (System.Text.Encoding.ASCII.GetString(vd, 1, 5) != "CD001") return null;
            if (vd[0] == 255) return null; // terminator
            if (vd[0] == 0 && System.Text.Encoding.ASCII.GetString(vd, 7, 23).StartsWith("EL TORITO SPECIFICATION"))
            {
                uint cat = BitConverter.ToUInt32(vd, 71);
                return cat > 0 && cat * (long)Sector < iso.Length ? cat : null;
            }
        }
        return null;
    }
}
