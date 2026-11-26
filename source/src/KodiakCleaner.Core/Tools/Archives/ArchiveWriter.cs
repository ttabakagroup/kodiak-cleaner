using System.Formats.Tar;
using System.IO.Compression;
using DiscUtils.Iso9660;

namespace KodiakCleaner.Core.Tools.Archives;

/// <summary>One file going into a new archive: where it sits inside it ('/'-path) and the file on disk it comes from.</summary>
public sealed record SourceFile(string EntryPath, string DiskPath);

/// <summary>What goes into a new or rebuilt archive.</summary>
public sealed class ArchiveContent
{
    public List<SourceFile> Files { get; } = new();
    /// <summary>Empty folders to keep ('/'-paths). Folders holding files are made automatically.</summary>
    public List<string> Folders { get; } = new();
    /// <summary>ISO only: the disc name (16 characters at most on ISO 9660).</summary>
    public string? VolumeName { get; set; }
    /// <summary>ISO only: boot images kept from the original disc, or the one the person picked.</summary>
    public List<BootImage> BootImages { get; } = new();

    public long TotalBytes => Files.Sum(f => new FileInfo(f.DiskPath).Length);

    /// <summary>Adds a file or a whole folder from disk under <paramref name="into"/> ('' = the top).</summary>
    public void AddFromDisk(string path, string into)
    {
        var prefix = into.Length == 0 ? "" : into.TrimEnd('/') + "/";
        if (File.Exists(path))
        {
            if (ArchiveTree.CleanPath(prefix + Path.GetFileName(path)) is { } p) Files.Add(new SourceFile(p, path));
            return;
        }
        if (!Directory.Exists(path)) return;
        var top = ArchiveTree.CleanPath(prefix + Path.GetFileName(path.TrimEnd('\\', '/')));
        if (top is null) return;
        Folders.Add(top);
        var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var d in Directory.EnumerateDirectories(path, "*", opts))
            if (ArchiveTree.CleanPath(top + "/" + Path.GetRelativePath(path, d)) is { } p) Folders.Add(p);
        foreach (var f in Directory.EnumerateFiles(path, "*", opts))
            if (ArchiveTree.CleanPath(top + "/" + Path.GetRelativePath(path, f)) is { } p) Files.Add(new SourceFile(p, f));
    }
}

/// <summary>
/// Writes ZIP, TAR, TAR.GZ and ISO files. Everything is written to a temporary file beside the target first and moved into place
/// only when it finished, so a cancelled or failed save never leaves a half-written file or harms the original.
/// </summary>
public static class ArchiveWriter
{
    /// <summary>ISO 9660 files must be under 4 GB; bigger ones need UDF, which only Windows' own image builder writes.</summary>
    public const long Iso9660FileLimit = uint.MaxValue;

    public static void Write(ArchiveFormat format, string target, ArchiveContent content, IProgress<long>? progress, CancellationToken ct)
    {
        if (!ArchiveFormats.CanWrite(format)) throw new ArchiveException($"Kodiak Cleaner can't write {ArchiveFormats.Name(format)} files.");
        var full = Path.GetFullPath(target);
        if (content.Files.Any(f => string.Equals(Path.GetFullPath(f.DiskPath), full, StringComparison.OrdinalIgnoreCase)))
            throw new ArchiveException("An archive can't contain itself. Pick another name or folder.");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temp = full + ".kodiak-part";
        try
        {
            long done = 0;
            Action<long> wrote = n => progress?.Report(done += n);
            switch (format)
            {
                case ArchiveFormat.Zip: WriteZip(temp, content, wrote, ct); break;
                case ArchiveFormat.Tar: WriteTar(temp, content, gzip: false, wrote, ct); break;
                case ArchiveFormat.TarGz: WriteTar(temp, content, gzip: true, wrote, ct); break;
                case ArchiveFormat.Iso: WriteIso(temp, content, wrote, ct); break;
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temp, full, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static IEnumerable<SourceFile> Ordered(ArchiveContent c) =>
        c.Files.GroupBy(f => f.EntryPath, StringComparer.OrdinalIgnoreCase).Select(g => g.Last())
            .OrderBy(f => f.EntryPath, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> EmptyFolders(ArchiveContent c)
    {
        var withFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in c.Files)
            for (var p = f.EntryPath; p.Contains('/');) { p = p[..p.LastIndexOf('/')]; withFiles.Add(p); }
        return c.Folders.Where(f => !withFiles.Contains(f)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
    }

    private static void CopyCounted(string from, Stream to, Action<long> wrote, CancellationToken ct)
    {
        using var input = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var buf = new byte[1 << 16];
        int n;
        while ((n = input.Read(buf, 0, buf.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            to.Write(buf, 0, n);
            wrote(n);
        }
    }

    private static void WriteZip(string temp, ArchiveContent content, Action<long> wrote, CancellationToken ct)
    {
        using var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false, System.Text.Encoding.UTF8);
        foreach (var folder in EmptyFolders(content)) zip.CreateEntry(folder + "/");
        foreach (var f in Ordered(content))
        {
            ct.ThrowIfCancellationRequested();
            // Already-packed files (media, archives) gain nothing from compressing again.
            var level = AlreadyCompressed(f.DiskPath) ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
            var entry = zip.CreateEntry(f.EntryPath, level);
            entry.LastWriteTime = ZipTime(File.GetLastWriteTime(f.DiskPath));
            using var s = entry.Open();
            CopyCounted(f.DiskPath, s, wrote, ct);
        }
    }

    /// <summary>ZIP can only store times from 1980 to 2107.</summary>
    private static DateTimeOffset ZipTime(DateTime t) =>
        t.Year < 1980 ? new DateTime(1980, 1, 1) : t.Year > 2107 ? new DateTime(2107, 12, 31) : t;

    private static readonly HashSet<string> Packed = new(StringComparer.OrdinalIgnoreCase)
    {
        ".7z", ".aac", ".avi", ".bz2", ".cab", ".docx", ".flac", ".gif", ".gz", ".heic", ".iso", ".jpeg", ".jpg", ".m4a", ".mkv",
        ".mov", ".mp3", ".mp4", ".msi", ".ogg", ".opus", ".png", ".pptx", ".rar", ".webm", ".webp", ".wim", ".esd", ".xlsx", ".xz", ".zip",
    };

    public static bool AlreadyCompressed(string path) => Packed.Contains(Path.GetExtension(path));

    private static void WriteTar(string temp, ArchiveContent content, bool gzip, Action<long> wrote, CancellationToken ct)
    {
        using var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
        using Stream outer = gzip ? new GZipStream(fs, CompressionLevel.Optimal) : fs;
        using var tar = new TarWriter(outer, TarEntryFormat.Pax, leaveOpen: true);
        foreach (var folder in EmptyFolders(content))
            tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, folder + "/") { Mode = (UnixFileMode)0b111_101_101 });
        foreach (var f in Ordered(content))
        {
            ct.ThrowIfCancellationRequested();
            using var input = new FileStream(f.DiskPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
            var entry = new PaxTarEntry(TarEntryType.RegularFile, f.EntryPath)
            {
                Mode = (UnixFileMode)0b110_100_100,
                ModificationTime = File.GetLastWriteTimeUtc(f.DiskPath),
                DataStream = new ReadCounter(input, wrote, ct),
            };
            tar.WriteEntry(entry);
        }
    }

    private static void WriteIso(string temp, ArchiveContent content, Action<long> wrote, CancellationToken ct)
    {
        var name = IsoVolumeName(content.VolumeName);
        // Windows' own image builder writes ISO 9660 + Joliet + UDF (files over 4 GB, two boot entries for BIOS and UEFI).
        if (OperatingSystem.IsWindows() && ImapiImage.IsAvailable)
        {
            ImapiImage.Write(temp, Ordered(content).ToList(), EmptyFolders(content).ToList(), name, content.BootImages, wrote, ct);
            return;
        }
        // Without it (older or trimmed Windows): ISO 9660 + Joliet, one boot entry, files under 4 GB.
        if (content.Files.FirstOrDefault(f => new FileInfo(f.DiskPath).Length > Iso9660FileLimit) is { } big)
            throw new ArchiveException($"'{Path.GetFileName(big.DiskPath)}' is over 4 GB, which needs a UDF disc image, and Windows' image builder isn't available on this PC.");
        var builder = new CDBuilder { UseJoliet = true, VolumeIdentifier = name };
        foreach (var folder in EmptyFolders(content)) builder.AddDirectory(folder.Replace('/', '\\'));
        var streams = new List<Stream>();
        try
        {
            foreach (var f in Ordered(content))
            {
                var s = new FileStream(f.DiskPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
                streams.Add(s);
                builder.AddFile(f.EntryPath.Replace('/', '\\'), new ReadCounter(s, wrote, ct));
            }
            if (content.BootImages.FirstOrDefault(b => b.Platform == BootPlatform.Bios) is { } boot)
            {
                var emulation = boot.Emulation switch
                {
                    1 => BootDeviceEmulation.Diskette1200KiB, 2 => BootDeviceEmulation.Diskette1440KiB,
                    3 => BootDeviceEmulation.Diskette2880KiB, 4 => BootDeviceEmulation.HardDisk, _ => BootDeviceEmulation.NoEmulation,
                };
                builder.SetBootImage(new MemoryStream(boot.Data), emulation, boot.LoadSegment == 0 ? 0x7C0 : boot.LoadSegment);
            }
            builder.Build(temp);
        }
        finally { foreach (var s in streams) s.Dispose(); }
    }

    /// <summary>A disc name ISO 9660 accepts: capitals, digits and underscores, 16 characters at most (Joliet/UDF keep the full name).</summary>
    public static string IsoVolumeName(string? wanted)
    {
        var raw = string.IsNullOrWhiteSpace(wanted) ? "NEW_DISC" : wanted.Trim();
        var clean = new string(raw.ToUpperInvariant().Select(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' ? c : '_').ToArray());
        return clean.Length > 16 ? clean[..16] : clean;
    }

    /// <summary>The name shown as the ISO's disc name, from its file name ("My Photos.iso" → "MY_PHOTOS").</summary>
    public static string VolumeNameFromFile(string path) => IsoVolumeName(Path.GetFileNameWithoutExtension(path));

    /// <summary>Counts bytes as they're read (progress) and stops when cancelled.</summary>
    private sealed class ReadCounter(Stream inner, Action<long> read, CancellationToken ct) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            ct.ThrowIfCancellationRequested();
            int n = inner.Read(buffer, offset, count);
            read(n);
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
