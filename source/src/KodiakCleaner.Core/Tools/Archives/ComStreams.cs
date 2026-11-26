using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using STATSTG = System.Runtime.InteropServices.ComTypes.STATSTG;

namespace KodiakCleaner.Core.Tools.Archives;

/// <summary>Files handed to Windows' disc COM components (the image builder and the disc burner) as the stream type they read.</summary>
public static class ComStreams
{
    /// <summary>A file (or boot image bytes) as the COM stream IMAPI2FS reads. The file is opened on first read and closed at its end,
    /// so a disc with thousands of files doesn't hold thousands of handles.</summary>
    [ComVisible(true)]
    public sealed class FileIStream : IStream
    {
        private readonly SourceFile? _file;
        private readonly byte[]? _data;
        private readonly Func<Stream>? _open;
        private readonly long _length;
        private readonly long _time;
        private Stream? _stream;
        private long _pos;

        public FileIStream(SourceFile file) { _file = file; _length = file.Size; _time = FileTime(file.Time); }
        public FileIStream(byte[] data) { _data = data; _length = data.Length; _time = FileTime(DateTime.Now); }
        /// <summary>Any stream the caller makes (an audio track's samples, padded to whole CD sectors).</summary>
        public FileIStream(Func<Stream> open, long length, DateTime time) { _open = open; _length = length; _time = FileTime(time); }

        private static long FileTime(DateTime t)
        {
            try { return t.ToFileTimeUtc(); } catch (ArgumentOutOfRangeException) { return DateTime.UtcNow.ToFileTimeUtc(); }
        }

        /// <summary>Called with the bytes each read handed over (a burner's progress, as it reads the image while it writes).</summary>
        public Action<int>? Progress { get; init; }

        private Stream Open() => _stream ??= _data is not null ? new MemoryStream(_data, writable: false) : _open is not null ? _open() : _file!.OpenRead();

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
            Progress?.Invoke(total);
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
        public void Clone(out IStream ppstm) => ppstm = _data is not null ? new FileIStream(_data) : _open is not null ? new FileIStream(_open, _length, DateTime.FromFileTimeUtc(_time)) : new FileIStream(_file!);
    }
}
