using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using KodiakCleaner.Core.Tools.Archives;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>One labelled field inside a sector (shown beside the hex).</summary>
public sealed record SectorField(int Offset, int Length, string Name, string Value);

/// <summary>
/// Read-only sector viewer: opens an image file or a whole disk (\\.\PhysicalDriveN, read access only, never written),
/// reads one sector at a time and explains the well-known ones (MBR, GPT, FAT, NTFS, exFAT, ISO 9660 and El Torito).
/// </summary>
public sealed class SectorSource : IDisposable
{
    private readonly Stream _stream;
    public string Name { get; }
    public int SectorSize { get; }
    public long Length { get; }
    public long SectorCount => (Length + SectorSize - 1) / SectorSize;

    private SectorSource(Stream stream, string name, int sectorSize, long length)
    {
        _stream = stream; Name = name; SectorSize = sectorSize; Length = length;
    }

    /// <summary>A file: 2048-byte sectors for ISO images, 512 for everything else.</summary>
    public static SectorSource OpenFile(string path)
    {
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        bool iso = SectorViewer.LooksLikeIso(fs);
        return new SectorSource(fs, Path.GetFileName(path), iso ? 2048 : 512, fs.Length);
    }

    /// <summary>A whole disk, read-only (needs administrator rights).</summary>
    [SupportedOSPlatform("windows")]
    public static SectorSource OpenDisk(int number, string name, long size, int sectorSize = 512)
    {
        var h = DriveMedia.Native.Open($@"\\.\PhysicalDrive{number}", DriveMedia.Native.GenericRead);
        if (h.IsInvalid)
        {
            int err = Marshal.GetLastWin32Error();
            h.Dispose();
            throw err == 5 ? new UnauthorizedAccessException("Reading a whole disk needs administrator rights.")
                : new ArchiveException($"Windows wouldn't open disk {number} (error {err}).");
        }
        long length = DriveMedia.Native.Length(h);
        return new SectorSource(new FileStream(h, FileAccess.Read, 0), name, sectorSize, length > 0 ? length : size);
    }

    public static SectorSource FromStream(Stream s, string name, int sectorSize) => new(s, name, sectorSize, s.Length);

    public byte[] Read(long sector)
    {
        if (sector < 0 || sector >= SectorCount) throw new ArgumentOutOfRangeException(nameof(sector));
        var buffer = new byte[SectorSize];
        _stream.Position = sector * SectorSize;
        int total = 0;
        while (total < buffer.Length)
        {
            int n = _stream.Read(buffer, total, buffer.Length - total);
            if (n <= 0) break;
            total += n;
        }
        return buffer;
    }

    public void Dispose() => _stream.Dispose();
}

public static class SectorViewer
{
    public static bool LooksLikeIso(Stream s)
    {
        if (s.Length < 17 * 2048) return false;
        var vd = new byte[6];
        s.Position = 16 * 2048;
        return s.Read(vd, 0, 6) == 6 && Encoding.ASCII.GetString(vd, 1, 5) == "CD001";
    }

    /// <summary>Classic hex dump: offset, 16 bytes, printable ASCII.</summary>
    public static IReadOnlyList<string> HexLines(ReadOnlySpan<byte> data, long baseOffset)
    {
        var lines = new List<string>((data.Length + 15) / 16);
        var sb = new StringBuilder(80);
        for (int i = 0; i < data.Length; i += 16)
        {
            sb.Clear();
            sb.Append((baseOffset + i).ToString("X8")).Append("  ");
            int n = Math.Min(16, data.Length - i);
            for (int j = 0; j < 16; j++)
            {
                sb.Append(j < n ? data[i + j].ToString("X2") : "  ").Append(j == 7 ? "  " : " ");
            }
            sb.Append(' ');
            for (int j = 0; j < n; j++) { byte b = data[i + j]; sb.Append(b is >= 32 and < 127 ? (char)b : '.'); }
            lines.Add(sb.ToString());
        }
        return lines;
    }

    /// <summary>What this sector is ("Master Boot Record", …), or null when it isn't one we know.</summary>
    public static string? Kind(ReadOnlySpan<byte> s, long sector, int sectorSize)
    {
        if (s.Length >= 512 && Ascii(s, 3, 8) == "NTFS    ") return "NTFS Boot Sector";
        if (s.Length >= 512 && Ascii(s, 3, 8) == "EXFAT   ") return "exFAT Boot Sector";
        if (s.Length >= 512 && Ascii(s, 82, 8) == "FAT32   ") return "FAT32 Boot Sector";
        if (s.Length >= 512 && (Ascii(s, 54, 8) == "FAT16   " || Ascii(s, 54, 8) == "FAT12   ")) return "FAT Boot Sector";
        if (s.Length >= 92 && Ascii(s, 0, 8) == "EFI PART") return "GPT Header";
        if (sectorSize == 2048 && s.Length >= 7 && Ascii(s, 1, 5) == "CD001")
            return s[0] switch
            {
                0 when Ascii(s, 7, 23).StartsWith("EL TORITO") => "El Torito Boot Record",
                0 => "Boot Record",
                1 => "ISO 9660 Primary Volume Descriptor",
                2 => "Joliet Volume Descriptor",
                255 => "Volume Descriptor Set Terminator",
                _ => "Volume Descriptor",
            };
        if (sectorSize == 2048 && s.Length >= 6 && Ascii(s, 1, 5) is "NSR02" or "NSR03" or "BEA01" or "TEA01") return "UDF Volume Structure";
        if (sector == 0 && s.Length >= 512 && s[510] == 0x55 && s[511] == 0xAA) return "Master Boot Record";
        return null;
    }

    /// <summary>The labelled fields of a sector we know, empty otherwise.</summary>
    public static IReadOnlyList<SectorField> Describe(ReadOnlySpan<byte> s, long sector, int sectorSize)
    {
        var f = new List<SectorField>();
        switch (Kind(s, sector, sectorSize))
        {
            case "Master Boot Record":
                f.Add(new(440, 4, "Disk Signature", U32(s, 440).ToString("X8")));
                for (int i = 0; i < 4; i++)
                {
                    int o = 446 + i * 16;
                    byte type = s[o + 4];
                    if (type == 0) { f.Add(new(o, 16, $"Partition {i + 1}", "Empty")); continue; }
                    f.Add(new(o, 16, $"Partition {i + 1}",
                        $"{PartitionType(type)} (0x{type:X2}){(s[o] == 0x80 ? ", active" : "")}, starts at sector {U32(s, o + 8):N0}, {Size(U32(s, o + 12) * 512L)}"));
                }
                f.Add(new(510, 2, "Boot Signature", "55 AA"));
                break;
            case "GPT Header":
                f.Add(new(0, 8, "Signature", "EFI PART"));
                f.Add(new(24, 8, "This Header", $"sector {U64(s, 24):N0}"));
                f.Add(new(32, 8, "Backup Header", $"sector {U64(s, 32):N0}"));
                f.Add(new(40, 16, "Usable Sectors", $"{U64(s, 40):N0} to {U64(s, 48):N0}"));
                f.Add(new(56, 16, "Disk GUID", new Guid(s.Slice(56, 16)).ToString().ToUpperInvariant()));
                f.Add(new(72, 8, "Partition Entries", $"start at sector {U64(s, 72):N0}"));
                f.Add(new(80, 4, "Number of Entries", U32(s, 80).ToString("N0")));
                f.Add(new(84, 4, "Entry Size", $"{U32(s, 84)} bytes"));
                break;
            case "NTFS Boot Sector":
                f.Add(new(3, 8, "File System", "NTFS"));
                f.Add(new(11, 2, "Bytes per Sector", U16(s, 11).ToString()));
                f.Add(new(13, 1, "Sectors per Cluster", s[13].ToString()));
                f.Add(new(40, 8, "Total Sectors", U64(s, 40).ToString("N0")));
                f.Add(new(48, 8, "Master File Table", $"cluster {U64(s, 48):N0}"));
                f.Add(new(72, 8, "Serial Number", U64(s, 72).ToString("X16")));
                break;
            case "exFAT Boot Sector":
                f.Add(new(3, 8, "File System", "exFAT"));
                f.Add(new(72, 8, "Volume Length", $"{U64(s, 72):N0} sectors"));
                f.Add(new(100, 4, "Serial Number", U32(s, 100).ToString("X8")));
                f.Add(new(108, 1, "Bytes per Sector", (1 << s[108]).ToString()));
                f.Add(new(109, 1, "Sectors per Cluster", (1 << s[109]).ToString()));
                break;
            case "FAT32 Boot Sector":
            case "FAT Boot Sector":
                bool fat32 = Ascii(s, 82, 8) == "FAT32   ";
                f.Add(new(3, 8, "Made By", Ascii(s, 3, 8).Trim()));
                f.Add(new(11, 2, "Bytes per Sector", U16(s, 11).ToString()));
                f.Add(new(13, 1, "Sectors per Cluster", s[13].ToString()));
                f.Add(new(14, 2, "Reserved Sectors", U16(s, 14).ToString()));
                f.Add(new(16, 1, "Copies of the Table", s[16].ToString()));
                f.Add(new(32, 4, "Total Sectors", (U16(s, 19) != 0 ? U16(s, 19) : U32(s, 32)).ToString("N0")));
                f.Add(new(fat32 ? 67 : 39, 4, "Serial Number", U32(s, fat32 ? 67 : 39).ToString("X8")));
                f.Add(new(fat32 ? 71 : 43, 11, "Volume Label", Ascii(s, fat32 ? 71 : 43, 11).Trim()));
                break;
            case "ISO 9660 Primary Volume Descriptor":
            case "Joliet Volume Descriptor":
                bool joliet = s[0] == 2;
                f.Add(new(8, 32, "System", Text(s, 8, 32, joliet)));
                f.Add(new(40, 32, "Volume Name", Text(s, 40, 32, joliet)));
                f.Add(new(80, 4, "Volume Size", $"{U32(s, 80):N0} blocks ({Size(U32(s, 80) * (long)U16(s, 128))})"));
                f.Add(new(128, 2, "Block Size", U16(s, 128).ToString()));
                f.Add(new(318, 128, "Publisher", Text(s, 318, 128, joliet)));
                f.Add(new(574, 128, "Made With", Text(s, 574, 128, joliet)));
                f.Add(new(813, 17, "Created", IsoDate(Ascii(s, 813, 16))));
                break;
            case "El Torito Boot Record":
                f.Add(new(7, 32, "Boot System", Ascii(s, 7, 32).Trim('\0', ' ')));
                f.Add(new(71, 4, "Boot Catalog", $"block {U32(s, 71):N0}"));
                break;
        }
        return f;
    }

    /// <summary>"2026112622571379" as "2026-11-26 22:57:13".</summary>
    public static string IsoDate(string d) => d.Length >= 14 && d.All(char.IsDigit) && d[..4] != "0000"
        ? $"{d[..4]}-{d[4..6]}-{d[6..8]} {d[8..10]}:{d[10..12]}:{d[12..14]}" : "Not Set";

    public static string PartitionType(byte type) => type switch
    {
        0x01 or 0x04 or 0x06 or 0x0E => "FAT",
        0x07 => "NTFS or exFAT",
        0x0B or 0x0C => "FAT32",
        0x05 or 0x0F => "Extended",
        0x27 => "Windows Recovery",
        0x82 => "Linux Swap",
        0x83 => "Linux",
        0xEE => "GPT Protective",
        0xEF => "EFI System",
        _ => "Other",
    };

    private static string Size(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes / (double)(1L << 20):0.0} MB";
    private static ushort U16(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt16LittleEndian(s[o..]);
    private static uint U32(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt32LittleEndian(s[o..]);
    private static ulong U64(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt64LittleEndian(s[o..]);
    private static string Ascii(ReadOnlySpan<byte> s, int o, int n) => o + n <= s.Length ? Encoding.ASCII.GetString(s.Slice(o, n)) : "";
    private static string Text(ReadOnlySpan<byte> s, int o, int n, bool ucs2)
        => (ucs2 ? Encoding.BigEndianUnicode.GetString(s.Slice(o, n)) : Encoding.ASCII.GetString(s.Slice(o, n))).Trim('\0', ' ');
}
