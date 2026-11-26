using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Tools.Archives;

/// <summary>
/// Disc images with raw 2352-byte sectors (BIN/CUE, MDF, CD-copier IMG) read as plain 2048-byte data sectors, so the ISO and UDF
/// readers can open them and Save As can write a normal ISO. Only the first data track is read (audio tracks have no files).
/// </summary>
public static class RawSectors
{
    public const int RawSize = 2352;
    public const int DataSize = 2048;
    private static readonly byte[] Sync = { 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00 };

    /// <summary>A raw sector starts with the 12-byte sync pattern.</summary>
    public static bool HasSync(ReadOnlySpan<byte> head) => head.Length >= 16 && head[..12].SequenceEqual(Sync);

    /// <summary>The data file a .cue names, its sector size and where the user data sits in each sector.</summary>
    public sealed record Track(string DataFile, int SectorSize, int DataOffset, long StartSector);

    /// <summary>Reads a CUE sheet: the first FILE and its first data TRACK (MODE1/2048, MODE1/2352, MODE2/2336, MODE2/2352).</summary>
    public static Track? ParseCue(string cuePath)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(cuePath)) ?? ".";
        string? file = null;
        foreach (var raw in File.ReadLines(cuePath))
        {
            var line = raw.Trim();
            var f = Regex.Match(line, "^FILE\\s+\"?(?<name>[^\"]+?)\"?\\s+(BINARY|MOTOROLA)\\s*$", RegexOptions.IgnoreCase);
            if (f.Success) { file = f.Groups["name"].Value; continue; }
            var t = Regex.Match(line, "^TRACK\\s+\\d+\\s+(?<mode>MODE1/2048|MODE1/2352|MODE2/2336|MODE2/2352)", RegexOptions.IgnoreCase);
            if (!t.Success || file is null) continue;
            // The data file must sit beside the cue: a cue can't point anywhere else on the PC.
            var path = Path.Combine(folder, Path.GetFileName(file.Replace('\\', '/')));
            return t.Groups["mode"].Value.ToUpperInvariant() switch
            {
                "MODE1/2048" => new Track(path, 2048, 0, 0),
                "MODE1/2352" => new Track(path, RawSize, 16, 0),
                "MODE2/2336" => new Track(path, 2336, 8, 0),
                _ => new Track(path, RawSize, 24, 0),
            };
        }
        return null;
    }

    /// <summary>Works out the layout of a raw image without a cue from its first sector's mode byte (1 = 16, 2 = 24).</summary>
    public static Track? Sniff(string path)
    {
        using var fs = File.OpenRead(path);
        var head = new byte[16];
        if (ArchiveFormats.ReadAll(fs, head) < 16 || !HasSync(head)) return null;
        return new Track(path, RawSize, head[15] == 2 ? 24 : 16, 0);
    }

    /// <summary>Opens the track's data as a read-only stream of 2048-byte sectors.</summary>
    public static Stream Open(Track track)
    {
        var fs = new FileStream(track.DataFile, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        return track.SectorSize == DataSize && track.DataOffset == 0 ? fs : new CookedStream(fs, track);
    }

    /// <summary>Maps 2048-byte reads onto the user data inside each raw sector.</summary>
    private sealed class CookedStream : Stream
    {
        private readonly Stream _raw;
        private readonly Track _track;
        private long _pos;

        public CookedStream(Stream raw, Track track) { _raw = raw; _track = track; }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => (_raw.Length / _track.SectorSize - _track.StartSector) * DataSize;
        public override long Position { get => _pos; set => _pos = value; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (count > 0 && _pos < Length)
            {
                long sector = _pos / DataSize;
                int within = (int)(_pos % DataSize);
                int take = (int)Math.Min(Math.Min(count, DataSize - within), Length - _pos);
                _raw.Position = (_track.StartSector + sector) * _track.SectorSize + _track.DataOffset + within;
                int got = _raw.Read(buffer, offset, take);
                if (got <= 0) break;
                _pos += got; offset += got; count -= got; total += got;
            }
            return total;
        }

        public override long Seek(long offset, SeekOrigin origin) => _pos = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _pos + offset,
            _ => Length + offset,
        };

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) _raw.Dispose(); base.Dispose(disposing); }
    }
}
