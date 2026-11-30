namespace KodiakCleaner.Core.Tools.Archives;

/// <summary>Every kind of file Archives and Discs opens. Which ones it can also write is <see cref="ArchiveFormats.CanWrite"/>.</summary>
public enum ArchiveFormat
{
    Unknown,
    Zip,
    SevenZip,
    Rar,
    Tar,
    TarGz,
    TarBz2,
    TarXz,
    GZip,
    BZip2,
    Xz,
    Cab,
    /// <summary>An ISO 9660 / UDF disc image with 2048-byte sectors (.iso, and .img when it holds a disc).</summary>
    Iso,
    /// <summary>A disc image with raw 2352-byte sectors: BIN/CUE, MDF, and IMG made by CD copiers.</summary>
    RawDisc,
    /// <summary>A disk image holding a partition table or a bare FAT/NTFS volume (.img floppy and USB images).</summary>
    DiskImage,
    Vhd,
    Vhdx,
    /// <summary>A Windows image: install.wim, install.esd or one piece of a split install.swm set (read with wimlib).</summary>
    WindowsImage,
}

public static class ArchiveFormats
{
    /// <summary>The name shown in the Type column, the status bar and the format pickers.</summary>
    public static string Name(ArchiveFormat f) => f switch
    {
        ArchiveFormat.Zip => "ZIP Archive",
        ArchiveFormat.SevenZip => "7Z Archive",
        ArchiveFormat.Rar => "RAR Archive",
        ArchiveFormat.Tar => "TAR Archive",
        ArchiveFormat.TarGz => "TAR.GZ Archive",
        ArchiveFormat.TarBz2 => "TAR.BZ2 Archive",
        ArchiveFormat.TarXz => "TAR.XZ Archive",
        ArchiveFormat.GZip => "GZ Compressed File",
        ArchiveFormat.BZip2 => "BZ2 Compressed File",
        ArchiveFormat.Xz => "XZ Compressed File",
        ArchiveFormat.Cab => "CAB Archive",
        ArchiveFormat.Iso => "ISO Disc Image",
        ArchiveFormat.RawDisc => "BIN Disc Image",
        ArchiveFormat.DiskImage => "IMG Disk Image",
        ArchiveFormat.Vhd => "VHD Virtual Disk",
        ArchiveFormat.Vhdx => "VHDX Virtual Disk",
        ArchiveFormat.WindowsImage => "Windows Image",
        _ => "Unknown",
    };

    /// <summary>The formats Save As and New can write. 7Z and RAR are open and extract only: no writer under a licence that fits.</summary>
    public static readonly IReadOnlyList<ArchiveFormat> Writable = new[]
    {
        ArchiveFormat.Iso, ArchiveFormat.Tar, ArchiveFormat.TarGz, ArchiveFormat.Zip,
    };

    public static bool CanWrite(ArchiveFormat f) => Writable.Contains(f);

    /// <summary>Formats Windows itself can mount as a virtual drive (Mount-DiskImage).</summary>
    public static bool CanMount(ArchiveFormat f) => f is ArchiveFormat.Iso or ArchiveFormat.Vhd or ArchiveFormat.Vhdx;

    /// <summary>Disc images: the Total bar measures them against CD, DVD and Blu-ray sizes.</summary>
    public static bool IsDiscImage(ArchiveFormat f) => f is ArchiveFormat.Iso or ArchiveFormat.RawDisc;

    public static string Extension(ArchiveFormat f) => f switch
    {
        ArchiveFormat.Zip => ".zip",
        ArchiveFormat.Tar => ".tar",
        ArchiveFormat.TarGz => ".tar.gz",
        ArchiveFormat.Iso => ".iso",
        _ => "",
    };

    /// <summary>Every extension the Open dialog offers (A to Z).</summary>
    public static readonly IReadOnlyList<string> OpenExtensions = new[]
    {
        "7z", "bin", "bz2", "cab", "cue", "esd", "gz", "img", "iso", "mdf", "rar", "swm", "tar", "taz", "tbz", "tbz2", "tgz", "txz", "vhd", "vhdx", "wim", "xz", "zip",
    };

    public static string OpenFilter =>
        "Archives and Disc Images|" + string.Join(";", OpenExtensions.Select(e => "*." + e)) + "|All Files (*.*)|*.*";

    public static string SaveFilter(ArchiveFormat f) => f switch
    {
        ArchiveFormat.Zip => "ZIP Archive (*.zip)|*.zip",
        ArchiveFormat.Tar => "TAR Archive (*.tar)|*.tar",
        ArchiveFormat.TarGz => "TAR.GZ Archive (*.tar.gz)|*.tar.gz;*.tgz",
        ArchiveFormat.Iso => "ISO Disc Image (*.iso)|*.iso",
        _ => "All Files (*.*)|*.*",
    };

    /// <summary>Works out a file's format from its first bytes, then its name. Never trusts the name over the contents.</summary>
    public static ArchiveFormat Detect(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Detect(fs, path);
    }

    public static ArchiveFormat Detect(Stream s, string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower.EndsWith(".cue")) return ArchiveFormat.RawDisc;
        var head = new byte[512];
        s.Position = 0;
        int n = ReadAll(s, head);
        bool Starts(params byte[] magic) => n >= magic.Length && head.AsSpan(0, magic.Length).SequenceEqual(magic);

        if (Starts(0x50, 0x4B, 0x03, 0x04) || Starts(0x50, 0x4B, 0x05, 0x06)) return ArchiveFormat.Zip;
        if (Starts(0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C)) return ArchiveFormat.SevenZip;
        if (Starts(0x52, 0x61, 0x72, 0x21, 0x1A, 0x07)) return ArchiveFormat.Rar;
        if (Starts(0x4D, 0x53, 0x43, 0x46)) return ArchiveFormat.Cab;
        if (Starts((byte)'M', (byte)'S', (byte)'W', (byte)'I', (byte)'M', 0, 0, 0)) return ArchiveFormat.WindowsImage;
        if (Starts((byte)'c', (byte)'o', (byte)'n', (byte)'e', (byte)'c', (byte)'t', (byte)'i', (byte)'x')) return ArchiveFormat.Vhd;
        if (Starts((byte)'v', (byte)'h', (byte)'d', (byte)'x', (byte)'f', (byte)'i', (byte)'l', (byte)'e')) return ArchiveFormat.Vhdx;
        bool tarName = lower.EndsWith(".tar.gz") || lower.EndsWith(".tgz") || lower.EndsWith(".taz") || lower.EndsWith(".tar.bz2")
            || lower.EndsWith(".tbz") || lower.EndsWith(".tbz2") || lower.EndsWith(".tar.xz") || lower.EndsWith(".txz");
        if (Starts(0x1F, 0x8B)) return tarName ? ArchiveFormat.TarGz : ArchiveFormat.GZip;
        if (Starts((byte)'B', (byte)'Z', (byte)'h')) return tarName ? ArchiveFormat.TarBz2 : ArchiveFormat.BZip2;
        if (Starts(0xFD, (byte)'7', (byte)'z', (byte)'X', (byte)'Z', 0x00)) return tarName ? ArchiveFormat.TarXz : ArchiveFormat.Xz;
        if (n >= 262 && head.AsSpan(257, 5).SequenceEqual("ustar"u8)) return ArchiveFormat.Tar;
        if (RawSectors.HasSync(head)) return ArchiveFormat.RawDisc;
        if (HasIsoDescriptor(s)) return ArchiveFormat.Iso;
        // A VHD made as a fixed disk has its footer at the end, not the start.
        if (s.Length >= 512)
        {
            var foot = new byte[512];
            s.Position = s.Length - 512;
            if (ReadAll(s, foot) == 512 && foot.AsSpan(0, 8).SequenceEqual("conectix"u8)) return ArchiveFormat.Vhd;
        }
        // A boot sector signature: a USB or floppy image with a partition table or a bare FAT/NTFS volume.
        if (n == 512 && head[510] == 0x55 && head[511] == 0xAA) return ArchiveFormat.DiskImage;
        if (lower.EndsWith(".tar") && n >= 512) return ArchiveFormat.Tar; // old-style tar without the ustar mark
        return ArchiveFormat.Unknown;
    }

    /// <summary>ISO 9660 and UDF both put a volume descriptor ("CD001", "BEA01", "NSR02/3") at sector 16 onwards.</summary>
    private static bool HasIsoDescriptor(Stream s)
    {
        if (s.Length < 17 * 2048) return false;
        var buf = new byte[6];
        for (int sector = 16; sector < 20 && (sector + 1) * 2048L <= s.Length; sector++)
        {
            s.Position = sector * 2048L;
            if (ReadAll(s, buf) < 6) return false;
            var id = System.Text.Encoding.ASCII.GetString(buf, 1, 5);
            if (id is "CD001" or "BEA01" or "NSR02" or "NSR03") return true;
        }
        return false;
    }

    internal static int ReadAll(Stream s, byte[] buf)
    {
        int total = 0;
        while (total < buf.Length)
        {
            int got = s.Read(buf, total, buf.Length - total);
            if (got <= 0) break;
            total += got;
        }
        return total;
    }
}
