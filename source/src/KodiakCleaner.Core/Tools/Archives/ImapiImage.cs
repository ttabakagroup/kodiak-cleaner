using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using STATSTG = System.Runtime.InteropServices.ComTypes.STATSTG;

namespace KodiakCleaner.Core.Tools.Archives;

/// <summary>
/// Builds ISO files with Windows' own image builder (IMAPI2FS, part of every Windows since Vista): ISO 9660 + Joliet + UDF, so files
/// over 4 GB fit (Windows setup's install.wim), and BIOS and UEFI boot entries side by side. Late-bound COM, nothing installed.
/// </summary>
public static class ImapiImage
{
    private const int FsiFileSystemIso9660 = 1, FsiFileSystemJoliet = 2, FsiFileSystemUdf = 4;

    public static bool IsAvailable => OperatingSystem.IsWindows() && Type.GetTypeFromProgID("IMAPI2FS.MsftFileSystemImage") is not null;

    /// <summary>A file this size or bigger can't go in ISO 9660 or Joliet (one extent holds just under 4 GB); only UDF takes it.</summary>
    public const long Iso9660MaxFile = 0xFFFFF800L;

    /// <summary>ISO 9660 (and Joliet) allow 8 folder levels; deeper needs UDF only.</summary>
    public const int Iso9660MaxDepth = 8;

    /// <summary>
    /// The file systems to write: the original disc's set when known (so a Windows setup disc keeps its layout), else all three.
    /// A file of 4 GB or more, or folders deeper than 8 levels, can only be held by UDF, so then the image is UDF only, as
    /// Windows' own setup discs keep their big install.wim in UDF.
    /// </summary>
    public static IsoFileSystems Choose(IsoFileSystems original, IReadOnlyList<SourceFile> files, IReadOnlyList<string> emptyFolders, out string why)
    {
        var wanted = original == IsoFileSystems.None ? IsoFileSystems.Iso9660 | IsoFileSystems.Joliet | IsoFileSystems.Udf : original;
        if (wanted.HasFlag(IsoFileSystems.Joliet)) wanted |= IsoFileSystems.Iso9660; // Joliet sits on ISO 9660
        why = original == IsoFileSystems.None ? "new disc: ISO 9660 + Joliet + UDF" : $"same as the original ({original})";
        if (wanted == IsoFileSystems.Udf) return wanted;
        if (files.FirstOrDefault(f => f.Size >= Iso9660MaxFile) is { } big)
        {
            why = $"'{big.EntryPath}' is {big.Size:N0} bytes (4 GB or more), which only UDF can hold: UDF only";
            return IsoFileSystems.Udf;
        }
        int Depth(string p) => p.Count(c => c == '/') + 1;
        int deepest = files.Select(f => Depth(f.EntryPath) - 1).Concat(emptyFolders.Select(Depth)).DefaultIfEmpty(0).Max();
        if (deepest > Iso9660MaxDepth)
        {
            why = $"folders go {deepest} levels deep and ISO 9660 allows {Iso9660MaxDepth}: UDF only";
            return IsoFileSystems.Udf;
        }
        return wanted;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static void Write(string target, IReadOnlyList<SourceFile> files, IReadOnlyList<string> emptyFolders, string? wantedName, string safeName,
        IsoFileSystems original, IReadOnlyList<BootImage> boot, Action<long> wrote, CancellationToken ct, ArchiveLog log)
    {
        var systems = Choose(original, files, emptyFolders, out var why);
        log.Line($"File systems: {systems} ({why})");
        try { Build(systems); }
        catch (COMException ex) when (systems != IsoFileSystems.Udf && (uint)ex.HResult is 0xC0AAB131u or 0xC0AAB132u)
        {
            // A limit only ISO 9660/Joliet has: UDF holds everything, as on Windows' own setup discs.
            log.Line($"Windows' image builder said {ArchiveLog.ErrorName((uint)ex.HResult)}: trying again as UDF only");
            if (File.Exists(target)) File.Delete(target);
            Build(IsoFileSystems.Udf);
        }

        void Build(IsoFileSystems fs)
        {
            dynamic image = Activator.CreateInstance(Type.GetTypeFromProgID("IMAPI2FS.MsftFileSystemImage")!)!;
            try
            {
                image.FileSystemsToCreate = (int)fs;
                if (fs.HasFlag(IsoFileSystems.Udf)) image.UDFRevision = 0x102; // UDF 1.02, as on Windows setup discs
                image.FreeMediaBlocks = 0; // 0 = no size limit (the default is a CD's 650 MB)
                SetName(image, wantedName, safeName, log);
                dynamic root = image.Root;

                var made = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void Folder(string path)
                {
                    if (path.Length == 0 || made.Contains(path)) return;
                    if (path.Contains('/')) Folder(path[..path.LastIndexOf('/')]);
                    root.AddDirectory(path.Replace('/', '\\'));
                    made.Add(path);
                }
                foreach (var f in emptyFolders) Folder(f);
                string current = "";
                try
                {
                    foreach (var f in files)
                    {
                        ct.ThrowIfCancellationRequested();
                        current = f.EntryPath;
                        if (f.EntryPath.Contains('/')) Folder(f.EntryPath[..f.EntryPath.LastIndexOf('/')]);
                        root.AddFile(f.EntryPath.Replace('/', '\\'), new FileIStream(f));
                    }
                }
                catch (COMException ex)
                {
                    log.Line($"Adding '{current}' failed");
                    throw new COMException($"{ex.Message} ({current})", ex.HResult);
                }
                log.Line($"Added {files.Count:N0} files and {made.Count:N0} folders");

                if (boot.Count > 0)
                {
                    var options = boot.Select(b =>
                    {
                        dynamic o = Activator.CreateInstance(Type.GetTypeFromProgID("IMAPI2FS.BootOptions")!)!;
                        o.AssignBootImage(new FileIStream(b.Data));
                        o.PlatformId = (int)b.Platform; // 0 = BIOS, 0xEF = UEFI
                        o.Emulation = (int)b.Emulation;
                        log.Line($"Boot entry: {b.Platform}, emulation {b.Emulation}, {b.Data.Length:N0} bytes");
                        return (object)o;
                    }).ToArray();
                    if (options.Length == 1) image.BootImageOptions = options[0];
                    else image.BootImageOptionsArray = options;
                }

                dynamic result = image.CreateResultImage();
                var stream = (IStream)result.ImageStream;
                log.Line("Writing the image");
                using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
                var buf = new byte[1 << 20];
                IntPtr readPtr = Marshal.AllocHGlobal(sizeof(int));
                try
                {
                    while (true)
                    {
                        ct.ThrowIfCancellationRequested();
                        stream.Read(buf, buf.Length, readPtr);
                        int n = Marshal.ReadInt32(readPtr);
                        if (n <= 0) break;
                        output.Write(buf, 0, n);
                        wrote(n);
                    }
                }
                finally { Marshal.FreeHGlobal(readPtr); Marshal.ReleaseComObject(stream); }
            }
            finally { Marshal.FinalReleaseComObject(image); }
        }
    }

    /// <summary>Keeps the original disc name when Windows' image builder takes it; otherwise the ISO 9660-safe one.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void SetName(dynamic image, string? wanted, string safe, ArchiveLog log)
    {
        if (!string.IsNullOrWhiteSpace(wanted) && wanted.Trim() != safe)
        {
            try { image.VolumeName = wanted.Trim(); log.Line($"Disc name: {wanted.Trim()}"); return; }
            catch (COMException ex) { log.Line($"Disc name '{wanted.Trim()}' refused ({ArchiveLog.ErrorName((uint)ex.HResult) ?? $"0x{ex.HResult:X8}"}): using {safe}"); }
        }
        image.VolumeName = safe;
        log.Line($"Disc name: {safe}");
    }

    /// <summary>Plain words for the image builder's errors (the code stays in the log).</summary>
    public static string Explain(int hresult, string message) => (uint)hresult switch
    {
        0xC0AAB132 => "A file is too big for the disc's file system. Kodiak Cleaner normally switches to UDF for files over 4 GB; see the log for which file.",
        0xC0AAB131 => "The folders go too many levels deep for an ISO 9660 disc.",
        0xC0AAB120 or 0xC0AAB121 => "The image is bigger than Windows' image builder can make.",
        0xC0AAB104 => "Windows' image builder didn't accept the disc name.",
        0xC0AAB110 or 0xC0AAB111 => "A file or folder name can't go on a disc (too long, or characters a disc doesn't allow). Shorter names usually fix it.",
        0xC0AAB112 => "Two files would have the same name on the disc.",
        0xC0AAB128 or 0xC0AAB129 or 0xC0AAB12A => "A file couldn't be read while the image was built. Is the disc image or file still there?",
        _ => $"Windows' image builder stopped: {message}",
    };

    /// <summary>A file (or boot image bytes) as the COM stream IMAPI2FS reads. The file is opened on first read and closed at its end,
    /// so a disc with thousands of files doesn't hold thousands of handles.</summary>
    [ComVisible(true)]
    private sealed class FileIStream : IStream
    {
        private readonly SourceFile? _file;
        private readonly byte[]? _data;
        private readonly long _length;
        private readonly long _time;
        private Stream? _stream;
        private long _pos;

        public FileIStream(SourceFile file) { _file = file; _length = file.Size; _time = FileTime(file.Time); }
        public FileIStream(byte[] data) { _data = data; _length = data.Length; _time = FileTime(DateTime.Now); }

        private static long FileTime(DateTime t)
        {
            try { return t.ToFileTimeUtc(); } catch (ArgumentOutOfRangeException) { return DateTime.UtcNow.ToFileTimeUtc(); }
        }

        private Stream Open() => _stream ??= _data is not null ? new MemoryStream(_data, writable: false) : _file!.OpenRead();

        public void Read(byte[] pv, int cb, IntPtr pcbRead)
        {
            var s = Open();
            s.Position = _pos;
            int total = 0;
            while (total < cb)
            {
                int n = s.Read(pv, total, cb - total);
                if (n <= 0) break;
                total += n;
            }
            _pos += total;
            if (pcbRead != IntPtr.Zero) Marshal.WriteInt32(pcbRead, total);
            if (_pos >= _length) { _stream?.Dispose(); _stream = null; }
        }

        public void Seek(long dlibMove, int dwOrigin, IntPtr plibNewPosition)
        {
            _pos = dwOrigin switch { 0 => dlibMove, 1 => _pos + dlibMove, _ => _length + dlibMove };
            if (plibNewPosition != IntPtr.Zero) Marshal.WriteInt64(plibNewPosition, _pos);
        }

        public void Stat(out STATSTG pstatstg, int grfStatFlag) =>
            pstatstg = new STATSTG
            {
                type = 2 /* STGTY_STREAM */, cbSize = _length, grfMode = 0,
                // The file's own date, so a rebuilt disc keeps the original dates.
                mtime = new System.Runtime.InteropServices.ComTypes.FILETIME { dwLowDateTime = (int)_time, dwHighDateTime = (int)(_time >> 32) },
                ctime = new System.Runtime.InteropServices.ComTypes.FILETIME { dwLowDateTime = (int)_time, dwHighDateTime = (int)(_time >> 32) },
                atime = new System.Runtime.InteropServices.ComTypes.FILETIME { dwLowDateTime = (int)_time, dwHighDateTime = (int)(_time >> 32) },
            };

        public void Write(byte[] pv, int cb, IntPtr pcbWritten) => throw new COMException("Read only", unchecked((int)0x80030005));
        public void SetSize(long libNewSize) => throw new COMException("Read only", unchecked((int)0x80030005));
        public void CopyTo(IStream pstm, long cb, IntPtr pcbRead, IntPtr pcbWritten) => throw new NotSupportedException();
        public void Commit(int grfCommitFlags) { }
        public void Revert() { }
        public void LockRegion(long libOffset, long cb, int dwLockType) { }
        public void UnlockRegion(long libOffset, long cb, int dwLockType) { }
        public void Clone(out IStream ppstm) => ppstm = _data is not null ? new FileIStream(_data) : new FileIStream(_file!);
    }
}
