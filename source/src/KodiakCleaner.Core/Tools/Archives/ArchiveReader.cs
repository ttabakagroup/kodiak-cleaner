using System.Diagnostics;
using DiscUtils;
using DiscUtils.Iso9660;
using DiscUtils.Udf;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Compressors;
using SharpCompress.Compressors.BZip2;
using SharpCompress.Compressors.Xz;
using SharpCompress.Readers;

namespace KodiakCleaner.Core.Tools.Archives;

/// <summary>Thrown with a plain sentence when a file can't be opened (wrong password, damaged, not an archive).</summary>
public class ArchiveException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The archive needs a password, or the one given was wrong: the page asks for one and tries again.</summary>
public sealed class PasswordNeededException(string message, Exception? inner = null) : ArchiveException(message, inner);

/// <summary>
/// An opened archive or image: its entries and a way to copy them out. Reading never changes the file. Every name is cleaned with
/// <see cref="ArchiveTree.CleanPath"/> and every write goes through <see cref="ArchiveTree.SafeTarget"/>, so a crafted archive can't
/// write outside the chosen folder.
/// </summary>
public abstract partial class ArchiveReader : IDisposable
{
    public string FilePath { get; protected init; } = "";
    public ArchiveFormat Format { get; protected init; }
    public IReadOnlyList<ArchiveItem> Items { get; protected set; } = Array.Empty<ArchiveItem>();
    /// <summary>A disc image that can start a PC (El Torito); its boot images are kept on Save and Save As ISO.</summary>
    public bool IsBootable { get; protected init; }
    public IReadOnlyList<BootImage> BootImages { get; protected init; } = Array.Empty<BootImage>();
    /// <summary>The disc's name (ISO volume label), used as the default name of a rebuilt ISO.</summary>
    public string? VolumeName { get; protected init; }
    /// <summary>Disc images: the file systems the disc carries (ISO 9660, Joliet, UDF), so a rebuilt ISO keeps the same set.</summary>
    public IsoFileSystems FileSystems { get; protected init; }

    /// <summary>
    /// Disc and disk images can hand out a file's bytes directly, so Save copies them straight from the original into the new
    /// image (no temporary copy, nothing re-encoded). Null for archives, which are extracted to a temporary folder instead.
    /// </summary>
    public virtual Func<Stream>? StreamOf(ArchiveItem file) => null;

    /// <summary>Encrypted entries need a password (7Z, RAR, ZIP).</summary>
    public bool IsEncrypted { get; protected init; }

    public long TotalSize => Items.Where(i => !i.IsFolder).Sum(i => i.Size);
    public int FileCount => Items.Count(i => !i.IsFolder);

    /// <summary>
    /// A folder whose contents are read only when it's opened: each edition of a Windows image holds 100,000 files or more, so
    /// an install.esd with eleven editions is listed one edition at a time. Its <see cref="ArchiveItem.Size"/> is already known.
    /// </summary>
    public virtual bool IsUnread(string folder) => false;

    /// <summary>Reads an <see cref="IsUnread"/> folder's contents into <see cref="Items"/>. False when there was nothing to read.</summary>
    public virtual bool ReadFolder(string folder, CancellationToken ct = default) => false;

    /// <summary>A line about the file itself for the status bar ("3 editions, LZMS"), or null.</summary>
    public virtual string? Summary => null;

    static ArchiveReader()
    {
        DiscUtils.Setup.SetupHelper.RegisterAssembly(typeof(DiscUtils.Ntfs.NtfsFileSystem).Assembly);
        DiscUtils.Setup.SetupHelper.RegisterAssembly(typeof(DiscUtils.Fat.FatFileSystem).Assembly);
        DiscUtils.Setup.SetupHelper.RegisterAssembly(typeof(DiscUtils.Vhd.Disk).Assembly);
        DiscUtils.Setup.SetupHelper.RegisterAssembly(typeof(DiscUtils.Vhdx.Disk).Assembly);
        DiscUtils.Setup.SetupHelper.RegisterAssembly(typeof(CDReader).Assembly);
        DiscUtils.Setup.SetupHelper.RegisterAssembly(typeof(UdfReader).Assembly);
    }

    /// <summary>Opens any supported file. <paramref name="password"/> is only used for encrypted archives and never stored.</summary>
    public static ArchiveReader Open(string path, string? password = null)
    {
        if (!File.Exists(path)) throw new ArchiveException($"'{Path.GetFileName(path)}' can't be found.");
        ArchiveFormat format;
        try { format = ArchiveFormats.Detect(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ArchiveException($"'{Path.GetFileName(path)}' can't be read: {ex.Message}", ex);
        }
        try
        {
            return format switch
            {
                ArchiveFormat.Zip or ArchiveFormat.SevenZip or ArchiveFormat.Rar or ArchiveFormat.Tar
                    or ArchiveFormat.TarGz or ArchiveFormat.TarBz2 or ArchiveFormat.TarXz => new PackedReader(path, format, password),
                ArchiveFormat.GZip or ArchiveFormat.BZip2 or ArchiveFormat.Xz => new SingleFileReader(path, format),
                ArchiveFormat.Cab => new CabReader(path),
                ArchiveFormat.Iso or ArchiveFormat.RawDisc => new DiscReader(path, format),
                ArchiveFormat.DiskImage or ArchiveFormat.Vhd or ArchiveFormat.Vhdx => new VolumeReader(path, format),
                ArchiveFormat.WindowsImage => new WimReader(path),
                _ => throw new ArchiveException($"'{Path.GetFileName(path)}' isn't an archive or disc image Kodiak Cleaner can open."),
            };
        }
        catch (ArchiveException) { throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw Translate(ex, Path.GetFileName(path), password, encrypted: false);
        }
    }

    /// <summary>Plain words for a library error: a missing or wrong password, or a damaged file.</summary>
    private static ArchiveException Translate(Exception ex, string name, string? password, bool encrypted)
    {
        if (ex is ArchiveException a) return a;
        bool crypt = ex.GetType().Name.Contains("Password", StringComparison.Ordinal) || ex.GetType().Name.Contains("Crypt", StringComparison.Ordinal);
        if (crypt || encrypted && password is not null && ex is not IOException)
            return new PasswordNeededException(password is null ? "This archive is protected with a password." : "That password isn't right.", ex);
        if (ex is IOException or UnauthorizedAccessException) return new ArchiveException(ex.Message, ex);
        return new ArchiveException($"'{name}' looks damaged or unfinished, so part of it can't be read. ({ex.Message})", ex);
    }

    /// <summary>The password given when the archive was opened; extraction uses it.</summary>
    protected string? Password { get; init; }

    /// <summary>
    /// Copies <paramref name="files"/> into <paramref name="folder"/>. Paths are kept below <paramref name="from"/> (the folder being
    /// shown, so extracting "boot" from inside "sources" doesn't recreate "sources"). Reports bytes written. Existing files are only
    /// replaced when <paramref name="overwrite"/> says so; otherwise they are skipped. Returns the paths written.
    /// </summary>
    public List<string> Extract(IReadOnlyCollection<ArchiveItem> files, string folder, string from, bool overwrite,
        IProgress<long>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        var wanted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files.Where(f => !f.IsFolder))
        {
            var rel = from.Length > 0 && f.Path.StartsWith(from + "/", StringComparison.OrdinalIgnoreCase) ? f.Path[(from.Length + 1)..] : f.Path;
            if (ArchiveTree.SafeTarget(folder, rel) is { } target) wanted[f.Key] = target;
        }
        var written = new List<string>();
        long done = 0;
        try
        {
        WriteOut(wanted, (key, target, copy) =>
        {
            ct.ThrowIfCancellationRequested();
            if (File.Exists(target) && !overwrite) return;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var part = target + ".kodiak-part";
            try
            {
                using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                    copy(new ProgressStream(output, n => progress?.Report(done += n), ct));
                File.Move(part, target, overwrite: true);
                written.Add(target);
            }
            finally { if (File.Exists(part)) File.Delete(part); }
        }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ArchiveException)
        {
            throw Translate(ex, Path.GetFileName(FilePath), Password, IsEncrypted);
        }
        return written;
    }

    /// <summary>Copies one file into a temporary folder (to open it, or to drag it out) and returns its path.</summary>
    public string ExtractToTemp(ArchiveItem file, CancellationToken ct)
    {
        var folder = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Archives", Guid.NewGuid().ToString("N")[..8]);
        var written = Extract(new[] { file }, folder, file.Parent, overwrite: true, null, ct);
        return written.Count == 1 ? written[0] : throw new ArchiveException($"'{file.Name}' couldn't be copied out.");
    }

    /// <summary>Calls <paramref name="each"/> for every wanted entry with its target and a function that copies its bytes.</summary>
    protected abstract void WriteOut(Dictionary<string, string> wanted, Action<string, string, Action<Stream>> each, CancellationToken ct);

    public virtual void Dispose() { }

    /// <summary>Removes the temporary copies made for opening and dragging files.</summary>
    public static void TidyTemp()
    {
        try
        {
            var root = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Archives");
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // a file still open in another program
    }

    // ---------------------------------------------------------------- ZIP, 7Z, RAR, TAR and TAR.*

    private sealed class PackedReader : ArchiveReader
    {
        private readonly string? _password;

        public PackedReader(string path, ArchiveFormat format, string? password)
        {
            FilePath = path; Format = format; _password = password; Password = password;
            var items = new List<ArchiveItem>();
            bool encrypted = false;
            if (format is ArchiveFormat.TarGz or ArchiveFormat.TarBz2 or ArchiveFormat.TarXz)
            {
                // Compressed tar files can only be read front to back.
                using var reader = ReaderFactory.OpenReader(path, Options());
                while (reader.MoveToNextEntry()) Add(reader.Entry, items, ref encrypted);
            }
            else
            {
                using var archive = ArchiveFactory.OpenArchive(path, Options());
                foreach (var e in archive.Entries) Add(e, items, ref encrypted);
            }
            Items = ArchiveTree.Complete(items);
            IsEncrypted = encrypted;
        }

        private ReaderOptions Options() => new() { Password = _password, LeaveStreamOpen = false };

        private static void Add(IEntry e, List<ArchiveItem> into, ref bool encrypted)
        {
            if (!string.IsNullOrEmpty(e.LinkTarget)) return; // links are never followed or recreated
            if (ArchiveTree.CleanPath(e.Key ?? "") is not { } clean) return;
            encrypted |= e.IsEncrypted;
            into.Add(new ArchiveItem(clean, e.IsDirectory, e.IsDirectory ? 0 : e.Size, e.IsDirectory ? 0 : e.CompressedSize, e.LastModifiedTime)
                { Key = e.Key! });
        }

        protected override void WriteOut(Dictionary<string, string> wanted, Action<string, string, Action<Stream>> each, CancellationToken ct)
        {
            if (wanted.Count == 0) return;
            if (Format is ArchiveFormat.TarGz or ArchiveFormat.TarBz2 or ArchiveFormat.TarXz)
            {
                using var reader = ReaderFactory.OpenReader(FilePath, Options());
                FromReader(reader, wanted, each, ct);
                return;
            }
            using var archive = ArchiveFactory.OpenArchive(FilePath, Options());
            // Solid archives (most 7Z and some RAR) must be read front to back in one pass; others open each entry directly.
            if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
            {
                using var reader = archive.ExtractAllEntries();
                FromReader(reader, wanted, each, ct);
                return;
            }
            foreach (var entry in archive.Entries)
            {
                ct.ThrowIfCancellationRequested();
                if (entry.IsDirectory || entry.Key is not { } key || !wanted.TryGetValue(key, out var target)) continue;
                each(key, target, s => { using var input = entry.OpenEntryStream(); input.CopyTo(s, 1 << 16); });
            }
        }

        private static void FromReader(IReader reader, Dictionary<string, string> wanted, Action<string, string, Action<Stream>> each, CancellationToken ct)
        {
            int left = wanted.Count;
            while (left > 0 && reader.MoveToNextEntry())
            {
                ct.ThrowIfCancellationRequested();
                if (reader.Entry.IsDirectory || reader.Entry.Key is not { } key || !wanted.TryGetValue(key, out var target)) continue;
                each(key, target, s => reader.WriteEntryTo(s));
                left--;
            }
        }
    }

    // ---------------------------------------------------------------- one compressed file: .gz, .bz2, .xz

    private sealed class SingleFileReader : ArchiveReader
    {
        public SingleFileReader(string path, ArchiveFormat format)
        {
            FilePath = path; Format = format;
            var inner = Path.GetFileNameWithoutExtension(path);
            if (inner.Length == 0) inner = "file";
            // The size inside is only known by reading it all; gzip keeps it (mod 4 GB) in its last four bytes.
            long size = 0;
            if (format == ArchiveFormat.GZip)
            {
                using var fs = File.OpenRead(path);
                if (fs.Length >= 4) { fs.Position = fs.Length - 4; var b = new byte[4]; ArchiveFormats.ReadAll(fs, b); size = BitConverter.ToUInt32(b); }
            }
            Items = new[] { new ArchiveItem(ArchiveTree.CleanPath(inner) ?? "file", false, size, new FileInfo(path).Length, File.GetLastWriteTime(path)) };
        }

        protected override void WriteOut(Dictionary<string, string> wanted, Action<string, string, Action<Stream>> each, CancellationToken ct)
        {
            foreach (var (key, target) in wanted)
                each(key, target, output =>
                {
                    using var fs = File.OpenRead(FilePath);
                    using Stream unpacked = Format switch
                    {
                        ArchiveFormat.GZip => new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress),
                        ArchiveFormat.BZip2 => BZip2Stream.Create(fs, CompressionMode.Decompress, true, false, false),
                        _ => new XZStream(fs),
                    };
                    unpacked.CopyTo(output, 1 << 16);
                });
        }
    }

    // ---------------------------------------------------------------- CAB, through Windows' own expand.exe

    private sealed class CabReader : ArchiveReader
    {
        private readonly string _temp;
        private readonly FolderView _view;

        public CabReader(string path)
        {
            FilePath = path; Format = ArchiveFormat.Cab;
            // expand.exe can only extract, so the whole cabinet goes to a private temporary folder once, then is read from there.
            _temp = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Archives", "cab-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(_temp);
            var expand = Path.Combine(Environment.SystemDirectory, "expand.exe");
            var psi = new ProcessStartInfo(expand) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
            psi.ArgumentList.Add(path);
            psi.ArgumentList.Add("-F:*");
            psi.ArgumentList.Add(_temp);
            using (var p = Process.Start(psi) ?? throw new ArchiveException("Windows' expand.exe couldn't be started."))
            {
                p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(600_000)) { try { p.Kill(); } catch (InvalidOperationException) { } }
            }
            _view = new FolderView(_temp);
            Items = _view.Items;
        }

        protected override void WriteOut(Dictionary<string, string> wanted, Action<string, string, Action<Stream>> each, CancellationToken ct) =>
            _view.WriteOut(wanted, each);

        public override void Dispose()
        {
            try { Directory.Delete(_temp, recursive: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>A plain folder read as if it were an archive (CAB contents).</summary>
    private sealed class FolderView(string root)
    {
        public IReadOnlyList<ArchiveItem> Items { get; } = ArchiveTree.Complete(
            new DirectoryInfo(root).EnumerateFiles("*", SearchOption.AllDirectories)
                .Select(f => new ArchiveItem(Path.GetRelativePath(root, f.FullName).Replace('\\', '/'), false, f.Length, f.Length, f.LastWriteTime)));

        public void WriteOut(Dictionary<string, string> wanted, Action<string, string, Action<Stream>> each)
        {
            foreach (var (key, target) in wanted)
                each(key, target, output => { using var s = File.OpenRead(Path.Combine(root, key)); s.CopyTo(output, 1 << 16); });
        }
    }

    // ---------------------------------------------------------------- ISO 9660 / UDF, including raw-sector BIN/CUE

    private sealed class DiscReader : ArchiveReader
    {
        private readonly Stream _stream;
        private readonly DiscFileSystem _fs;

        public DiscReader(string path, ArchiveFormat format)
        {
            FilePath = path; Format = format;
            if (format == ArchiveFormat.RawDisc)
            {
                var track = path.EndsWith(".cue", StringComparison.OrdinalIgnoreCase) ? RawSectors.ParseCue(path) : RawSectors.Sniff(path);
                if (track is null || !File.Exists(track.DataFile))
                    throw new ArchiveException("The data file this cue sheet names can't be found beside it.");
                _stream = RawSectors.Open(track);
            }
            else _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
            try
            {
                // UDF first: DVD and Blu-ray images (Windows setup discs among them) keep their real files there, and the
                // ISO 9660 side often only holds a note saying so.
                _stream.Position = 0;
                if (UdfReader.Detect(_stream)) { _stream.Position = 0; _fs = new UdfReader(_stream); }
                else
                {
                    _stream.Position = 0;
                    if (!CDReader.Detect(_stream)) throw new ArchiveException("This disc image has no files Kodiak Cleaner can read (an audio CD has none).");
                    _stream.Position = 0;
                    _fs = new CDReader(_stream, joliet: true);
                }
                VolumeName = string.IsNullOrWhiteSpace(_fs.VolumeLabel) ? null : _fs.VolumeLabel.Trim();
                FileSystems = ElTorito.FileSystems(_stream);
                var boot = ElTorito.ReadBootImages(_stream);
                BootImages = boot;
                IsBootable = boot.Count > 0;
                Items = ArchiveTree.Complete(ListFileSystem(_fs, ""));
            }
            catch { _stream.Dispose(); throw; }
        }

        protected override void WriteOut(Dictionary<string, string> wanted, Action<string, string, Action<Stream>> each, CancellationToken ct) =>
            WriteFromFileSystem(_fs, wanted, each);

        public override Func<Stream>? StreamOf(ArchiveItem file) => file.IsFolder || file.IsAdded ? null
            : () => _fs.OpenFile(file.Key, FileMode.Open, FileAccess.Read);

        public override void Dispose() { _fs.Dispose(); _stream.Dispose(); }
    }

    // ---------------------------------------------------------------- VHD, VHDX and raw disk images: each volume is a folder

    private sealed class VolumeReader : ArchiveReader
    {
        private readonly List<IDisposable> _open = new();
        private readonly Dictionary<string, DiscFileSystem> _volumes = new(StringComparer.OrdinalIgnoreCase);

        public VolumeReader(string path, ArchiveFormat format)
        {
            FilePath = path; Format = format;
            try
            {
                VolumeManager manager;
                if (format == ArchiveFormat.DiskImage)
                {
                    var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
                    _open.Add(fs);
                    // A bare FAT or NTFS volume (floppy images, some USB images) has no partition table.
                    var direct = FileSystemManager.DetectFileSystems(fs);
                    if (direct.Length > 0) { fs.Position = 0; AddVolume("", direct[0].Open(fs)); Finish(); return; }
                    fs.Position = 0;
                    manager = new VolumeManager(fs);
                }
                else
                {
                    VirtualDisk disk = format == ArchiveFormat.Vhd
                        ? new DiscUtils.Vhd.Disk(path, FileAccess.Read)
                        : new DiscUtils.Vhdx.Disk(path, FileAccess.Read);
                    _open.Add(disk);
                    manager = new VolumeManager(disk);
                }
                int n = 0;
                foreach (var volume in manager.GetLogicalVolumes())
                {
                    n++;
                    var kinds = FileSystemManager.DetectFileSystems(volume);
                    if (kinds.Length == 0) continue;
                    var fsys = kinds[0].Open(volume);
                    var label = string.IsNullOrWhiteSpace(fsys.VolumeLabel) ? "" : " " + fsys.VolumeLabel.Trim();
                    AddVolume(ArchiveTree.CleanPath($"Partition {n}{label} ({kinds[0].Name})") ?? $"Partition {n}", fsys);
                }
                if (_volumes.Count == 0) throw new ArchiveException("No partition in this disk image holds a file system Kodiak Cleaner can read (NTFS or FAT).");
                Finish();
            }
            catch { Dispose(); throw; }
        }

        private void AddVolume(string folder, DiscFileSystem fs) { _open.Add(fs); _volumes[folder] = fs; }

        private void Finish()
        {
            var items = new List<ArchiveItem>();
            foreach (var (folder, fs) in _volumes)
            {
                if (folder.Length > 0) items.Add(new ArchiveItem(folder, true, 0, 0, null));
                foreach (var i in ListFileSystem(fs, ""))
                    items.Add(folder.Length == 0 ? i : i with { Path = folder + "/" + i.Path, Key = folder + "/" + i.Key });
            }
            Items = ArchiveTree.Complete(items);
        }

        protected override void WriteOut(Dictionary<string, string> wanted, Action<string, string, Action<Stream>> each, CancellationToken ct)
        {
            foreach (var (folder, fs) in _volumes)
            {
                var prefix = folder.Length == 0 ? "" : folder + "/";
                var mine = wanted.Where(w => prefix.Length == 0 || w.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    .ToDictionary(w => w.Key[prefix.Length..], w => w.Value, StringComparer.OrdinalIgnoreCase);
                WriteFromFileSystem(fs, mine, (key, target, copy) => each(prefix + key, target, copy));
            }
        }

        public override void Dispose()
        {
            foreach (var d in Enumerable.Reverse(_open)) { try { d.Dispose(); } catch (Exception ex) when (ex is IOException or ObjectDisposedException) { } }
            _open.Clear();
        }
    }

    // ---------------------------------------------------------------- shared by the image readers

    /// <summary>Lists a file system's files and folders. Keys are its own '\'-paths; system metadata ($MFT and friends) is left out.</summary>
    private static List<ArchiveItem> ListFileSystem(DiscFileSystem fs, string under)
    {
        var items = new List<ArchiveItem>();
        var stack = new Stack<string>();
        stack.Push(under);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            string[] dirs, files;
            try { dirs = fs.GetDirectories(dir); files = fs.GetFiles(dir); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { continue; }
            foreach (var d in dirs)
            {
                var name = d.TrimEnd('\\');
                var leaf = name[(name.LastIndexOf('\\') + 1)..];
                if (leaf.StartsWith('$') || leaf.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)) continue;
                if (ArchiveTree.CleanPath(name) is not { } clean) continue;
                items.Add(new ArchiveItem(clean, true, 0, 0, SafeTime(() => fs.GetLastWriteTime(name))) { Key = name });
                stack.Push(name);
            }
            foreach (var f in files)
            {
                var leaf = f[(f.LastIndexOf('\\') + 1)..];
                if (leaf.StartsWith('$') && dir.Length == 0 && fs.GetType().Name.Contains("Ntfs")) continue;
                if (ArchiveTree.CleanPath(f) is not { } clean) continue;
                long size;
                try { size = fs.GetFileLength(f); } catch (Exception ex) when (ex is IOException or InvalidDataException) { continue; }
                items.Add(new ArchiveItem(clean, false, size, size, SafeTime(() => fs.GetLastWriteTime(f))) { Key = f });
            }
        }
        return items;
    }

    private static DateTime? SafeTime(Func<DateTime> read)
    {
        try { var t = read(); return t.Year < 1980 ? null : t; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or ArgumentException) { return null; }
    }

    private static void WriteFromFileSystem(DiscFileSystem fs, Dictionary<string, string> wanted, Action<string, string, Action<Stream>> each)
    {
        foreach (var (key, target) in wanted)
            each(key, target, output => { using var s = fs.OpenFile(key, FileMode.Open, FileAccess.Read); s.CopyTo(output, 1 << 16); });
    }
}

/// <summary>Counts bytes as they're written (for the progress bar) and stops when cancelled.</summary>
internal sealed class ProgressStream(Stream inner, Action<long> wrote, CancellationToken ct) : Stream
{
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
    public override void Flush() => inner.Flush();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => inner.SetLength(value);
    public override void Write(byte[] buffer, int offset, int count)
    {
        ct.ThrowIfCancellationRequested();
        inner.Write(buffer, offset, count);
        wrote(count);
    }
}

