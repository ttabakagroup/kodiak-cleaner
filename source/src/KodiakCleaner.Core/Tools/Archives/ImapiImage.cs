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

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static void Write(string target, IReadOnlyList<SourceFile> files, IReadOnlyList<string> emptyFolders, string volumeName,
        IReadOnlyList<BootImage> boot, Action<long> wrote, CancellationToken ct)
    {
        dynamic image = Activator.CreateInstance(Type.GetTypeFromProgID("IMAPI2FS.MsftFileSystemImage")!)!;
        try
        {
            image.FileSystemsToCreate = FsiFileSystemIso9660 | FsiFileSystemJoliet | FsiFileSystemUdf;
            image.UDFRevision = 0x102;
            image.FreeMediaBlocks = 0; // 0 = no size limit (the default is a CD's 650 MB)
            image.VolumeName = volumeName;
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
            foreach (var f in files)
            {
                ct.ThrowIfCancellationRequested();
                if (f.EntryPath.Contains('/')) Folder(f.EntryPath[..f.EntryPath.LastIndexOf('/')]);
                root.AddFile(f.EntryPath.Replace('/', '\\'), new FileIStream(f.DiskPath));
            }

            if (boot.Count > 0)
            {
                var options = boot.Select(b =>
                {
                    dynamic o = Activator.CreateInstance(Type.GetTypeFromProgID("IMAPI2FS.BootOptions")!)!;
                    o.AssignBootImage(new FileIStream(b.Data));
                    o.PlatformId = (int)b.Platform; // 0 = BIOS, 0xEF = UEFI
                    o.Emulation = (int)b.Emulation;
                    return (object)o;
                }).ToArray();
                if (options.Length == 1) image.BootImageOptions = options[0];
                else image.BootImageOptionsArray = options;
            }

            dynamic result = image.CreateResultImage();
            var stream = (IStream)result.ImageStream;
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
        catch (COMException ex) when ((uint)ex.HResult == 0xC0AAB13Cu || (uint)ex.HResult == 0xC0AAB120u)
        {
            throw new ArchiveException("Windows' image builder refused a file name or folder depth in this ISO. Shorter names usually fix it.", ex);
        }
        finally { Marshal.FinalReleaseComObject(image); }
    }

    /// <summary>A file (or boot image bytes) as the COM stream IMAPI2FS reads. The file is opened on first read and closed at its end,
    /// so a disc with thousands of files doesn't hold thousands of handles.</summary>
    [ComVisible(true)]
    private sealed class FileIStream : IStream
    {
        private readonly string? _path;
        private readonly byte[]? _data;
        private readonly long _length;
        private Stream? _stream;
        private long _pos;

        public FileIStream(string path) { _path = path; _length = new FileInfo(path).Length; }
        public FileIStream(byte[] data) { _data = data; _length = data.Length; }

        private Stream Open() => _stream ??= _data is not null
            ? new MemoryStream(_data, writable: false)
            : new FileStream(_path!, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);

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
            pstatstg = new STATSTG { type = 2 /* STGTY_STREAM */, cbSize = _length, grfMode = 0 };

        public void Write(byte[] pv, int cb, IntPtr pcbWritten) => throw new COMException("Read only", unchecked((int)0x80030005));
        public void SetSize(long libNewSize) => throw new COMException("Read only", unchecked((int)0x80030005));
        public void CopyTo(IStream pstm, long cb, IntPtr pcbRead, IntPtr pcbWritten) => throw new NotSupportedException();
        public void Commit(int grfCommitFlags) { }
        public void Revert() { }
        public void LockRegion(long libOffset, long cb, int dwLockType) { }
        public void UnlockRegion(long libOffset, long cb, int dwLockType) { }
        public void Clone(out IStream ppstm) => ppstm = _data is not null ? new FileIStream(_data) : new FileIStream(_path!);
    }
}
