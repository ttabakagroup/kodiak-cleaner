using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using KodiakCleaner.Core.Tools.Archives;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>One track on a CD, from its table of contents.</summary>
public sealed record CdTrack(int Number, long StartSector, long Sectors, bool IsAudio)
{
    public TimeSpan Duration => TimeSpan.FromSeconds(Sectors / 75.0);
    public long WavBytes => Sectors * AudioCd.RawSector + 44;
    public string DurationText => Duration.TotalHours >= 1 ? Duration.ToString(@"h\:mm\:ss") : Duration.ToString(@"m\:ss");
}

/// <summary>
/// Reads audio CDs through Windows' own CD-ROM driver: the table of contents (IOCTL_CDROM_READ_TOC) and raw 2352-byte
/// audio sectors (IOCTL_CDROM_RAW_READ, CDDA). Ripping writes plain 44.1 kHz 16-bit stereo WAV files; other formats are
/// converted from those by the app. Read-only: nothing is ever written to the disc.
/// </summary>
public static class AudioCd
{
    public const int RawSector = 2352, SectorsPerSecond = 75;
    private const uint IoctlCdromReadToc = 0x24000, IoctlCdromRawRead = 0x2403E;
    private const int ReadBatch = 20;

    /// <summary>Reads a CDROM_TOC (MSF addresses): tracks first to last, each ending where the next starts (lead-out AA for the last).</summary>
    public static IReadOnlyList<CdTrack> ParseToc(ReadOnlySpan<byte> toc)
    {
        if (toc.Length < 4) return Array.Empty<CdTrack>();
        int first = toc[2], last = toc[3];
        int count = last - first + 2; // + lead-out
        var starts = new List<(int Number, long Lba, bool Audio)>();
        for (int i = 0; i < count && 4 + i * 8 + 8 <= toc.Length; i++)
        {
            var t = toc.Slice(4 + i * 8, 8);
            int control = t[1] & 0x0F;
            int number = t[2];
            long lba = ((t[5] * 60L) + t[6]) * SectorsPerSecond + t[7] - 150;
            starts.Add((number, Math.Max(0, lba), (control & 0x04) == 0));
        }
        var tracks = new List<CdTrack>();
        for (int i = 0; i + 1 < starts.Count; i++)
        {
            var s = starts[i];
            if (s.Number == 0xAA) break;
            long length = starts[i + 1].Lba - s.Lba;
            // A data track after audio (enhanced CD) starts after an 11,400-sector gap the audio track doesn't own.
            if (s.Audio && !starts[i + 1].Audio && starts[i + 1].Number != 0xAA) length = Math.Max(0, length - 11400);
            if (length > 0) tracks.Add(new CdTrack(s.Number, s.Lba, length, s.Audio));
        }
        return tracks;
    }

    /// <summary>A 44-byte RIFF/WAVE header for CD audio (44,100 Hz, 16-bit, stereo).</summary>
    public static byte[] WavHeader(long dataBytes)
    {
        var h = new byte[44];
        var s = h.AsSpan();
        "RIFF"u8.CopyTo(s);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], (uint)Math.Min(uint.MaxValue, dataBytes + 36));
        "WAVEfmt "u8.CopyTo(s[8..]);
        BinaryPrimitives.WriteUInt32LittleEndian(s[16..], 16);
        BinaryPrimitives.WriteUInt16LittleEndian(s[20..], 1);           // PCM
        BinaryPrimitives.WriteUInt16LittleEndian(s[22..], 2);           // channels
        BinaryPrimitives.WriteUInt32LittleEndian(s[24..], 44100);
        BinaryPrimitives.WriteUInt32LittleEndian(s[28..], 44100 * 4);   // bytes per second
        BinaryPrimitives.WriteUInt16LittleEndian(s[32..], 4);           // block align
        BinaryPrimitives.WriteUInt16LittleEndian(s[34..], 16);
        "data"u8.CopyTo(s[36..]);
        BinaryPrimitives.WriteUInt32LittleEndian(s[40..], (uint)Math.Min(uint.MaxValue, dataBytes));
        return h;
    }

    /// <summary>"01 Track 01.wav" style names, safe for Windows.</summary>
    public static string TrackFileName(CdTrack t, string extension) => $"Track {t.Number:00}.{extension.TrimStart('.')}";

    /// <summary>The input of IOCTL_CDROM_RAW_READ: RAW_READ_INFO { DiskOffset = sector * 2048, SectorCount, TrackMode = CDDA (2) }.</summary>
    public static byte[] RawReadInfo(long sector, int count)
    {
        var b = new byte[16];
        BinaryPrimitives.WriteInt64LittleEndian(b, sector * 2048);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(8), count);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(12), 2);
        return b;
    }

    [SupportedOSPlatform("windows")]
    public static IReadOnlyList<CdTrack> ReadToc(string letter)
    {
        using var h = Open(letter);
        var toc = new byte[804];
        if (!DriveMedia.Native.DeviceIoControl(h, IoctlCdromReadToc, null, 0, toc, toc.Length, out int got, IntPtr.Zero) || got < 4)
        {
            int err = Marshal.GetLastWin32Error();
            throw err == 21 ? new ArchiveException($"There's no disc in {letter}, or it isn't ready yet.")
                : new ArchiveException($"Windows couldn't read the disc's track list (error {err}).");
        }
        return ParseToc(toc.AsSpan(0, got));
    }

    /// <summary>
    /// Rips audio tracks to WAV files in <paramref name="folder"/>. A batch the drive can't read is retried sector by sector;
    /// a sector that still fails becomes silence and is counted. Returns the files written and the unreadable sector count.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static (IReadOnlyList<string> Files, long BadSectors) RipToWav(string letter, IReadOnlyList<CdTrack> tracks, string folder,
        IProgress<UsbProgress>? progress, CancellationToken ct, ArchiveLog log)
    {
        Directory.CreateDirectory(folder);
        using var h = Open(letter);
        long total = tracks.Sum(t => t.Sectors), done = 0, bad = 0;
        var files = new List<string>();
        var buffer = new byte[ReadBatch * RawSector];
        foreach (var t in tracks.Where(t => t.IsAudio))
        {
            var path = Path.Combine(folder, TrackFileName(t, "wav"));
            log.Line($"Ripping track {t.Number} ({t.DurationText}) to {path}");
            var part = path + ".kodiak-part";
            try
            {
                using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    output.Write(WavHeader(t.Sectors * RawSector));
                    for (long s = 0; s < t.Sectors; s += ReadBatch)
                    {
                        ct.ThrowIfCancellationRequested();
                        int n = (int)Math.Min(ReadBatch, t.Sectors - s);
                        if (!RawRead(h, t.StartSector + s, n, buffer))
                        {
                            for (int i = 0; i < n; i++)
                            {
                                var one = buffer.AsSpan(i * RawSector, RawSector);
                                var single = new byte[RawSector];
                                if (RawRead(h, t.StartSector + s + i, 1, single) || RawRead(h, t.StartSector + s + i, 1, single)) single.CopyTo(one);
                                else { one.Clear(); bad++; }
                            }
                        }
                        output.Write(buffer, 0, n * RawSector);
                        done += n;
                        progress?.Report(new UsbProgress($"Ripping track {t.Number} of {tracks.Count}…", total == 0 ? null : done / (double)total));
                    }
                }
            }
            catch
            {
                // Stopped or the disc failed: never leave a half-ripped .kodiak-part behind (audit 2026-12-15).
                try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                throw;
            }
            File.Move(part, path, true);
            files.Add(path);
        }
        if (bad > 0) log.Line($"{bad:N0} sectors couldn't be read and were left silent");
        ActivityLog.Write("Archives and Discs", $"ripped {files.Count} tracks from the CD in {letter} to {folder}");
        return (files, bad);
    }

    [SupportedOSPlatform("windows")]
    private static bool RawRead(Microsoft.Win32.SafeHandles.SafeFileHandle h, long sector, int count, byte[] output)
        => DriveMedia.Native.DeviceIoControl(h, IoctlCdromRawRead, RawReadInfo(sector, count), 16, output, count * RawSector, out int got, IntPtr.Zero)
           && got == count * RawSector;

    [SupportedOSPlatform("windows")]
    private static Microsoft.Win32.SafeHandles.SafeFileHandle Open(string letter)
    {
        var h = DriveMedia.Native.Open($@"\\.\{letter.TrimEnd('\\', ':')}:", DriveMedia.Native.GenericRead);
        if (h.IsInvalid)
        {
            int err = Marshal.GetLastWin32Error();
            h.Dispose();
            throw new ArchiveException($"Windows wouldn't open the drive {letter} (error {err}).");
        }
        return h;
    }
}

/// <summary>The PCM samples inside a WAV file: format, where the data chunk starts and how long it is.</summary>
public sealed record WavPcm(int Channels, int SampleRate, int Bits, long DataOffset, long DataLength)
{
    public bool IsCdAudio => Channels == 2 && SampleRate == 44100 && Bits == 16;

    /// <summary>Rounded up to whole 2352-byte CD sectors.</summary>
    public static long Padded(long length) => (length + AudioCd.RawSector - 1) / AudioCd.RawSector * AudioCd.RawSector;

    public static WavPcm Read(string path)
    {
        using var fs = File.OpenRead(path);
        return Read(fs) ?? throw new ArchiveException($"'{Path.GetFileName(path)}' isn't a WAV file Kodiak Cleaner can read.");
    }

    /// <summary>Walks the RIFF chunks; null when it isn't uncompressed PCM WAV.</summary>
    public static WavPcm? Read(Stream s)
    {
        var head = new byte[12];
        if (s.Read(head, 0, 12) != 12 || head[0] != 'R' || head[1] != 'I' || head[2] != 'F' || head[3] != 'F' || head[8] != 'W' || head[9] != 'A') return null;
        int channels = 0, rate = 0, bits = 0, format = 0;
        var chunk = new byte[8];
        while (s.Read(chunk, 0, 8) == 8)
        {
            var id = System.Text.Encoding.ASCII.GetString(chunk, 0, 4);
            long size = BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(4));
            if (id == "fmt ")
            {
                var fmt = new byte[Math.Min(size, 40)];
                s.ReadExactly(fmt);
                format = BinaryPrimitives.ReadUInt16LittleEndian(fmt);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(2));
                rate = (int)BinaryPrimitives.ReadUInt32LittleEndian(fmt.AsSpan(4));
                bits = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(14));
                if (format == 0xFFFE && fmt.Length >= 26) format = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(24)); // extensible: the sub-format
                s.Position += size - fmt.Length + (size & 1);
            }
            else if (id == "data")
            {
                if (format != 1 || channels == 0) return null;
                long length = Math.Min(size, s.Length - s.Position);
                return new WavPcm(channels, rate, bits, s.Position, length);
            }
            else s.Position += size + (size & 1);
        }
        return null;
    }

    /// <summary>The samples only, then silence up to a whole CD sector.</summary>
    public Stream OpenPadded(string path) => new PaddedStream(File.OpenRead(path), DataOffset, DataLength, Padded(DataLength));

    private sealed class PaddedStream(Stream inner, long offset, long length, long padded) : Stream
    {
        private long _pos;
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => padded;
        public override long Position { get => _pos; set => _pos = value; }
        public override int Read(byte[] buffer, int off, int count)
        {
            if (_pos >= padded) return 0;
            count = (int)Math.Min(count, padded - _pos);
            int got = 0;
            if (_pos < length)
            {
                inner.Position = offset + _pos;
                int want = (int)Math.Min(count, length - _pos);
                while (got < want) { int n = inner.Read(buffer, off + got, want - got); if (n <= 0) break; got += n; }
                if (got < want) Array.Clear(buffer, off + got, want - got);
                got = want;
            }
            if (got < count) Array.Clear(buffer, off + got, count - got);
            _pos += count;
            return count;
        }
        public override long Seek(long o, SeekOrigin origin) => _pos = origin switch { SeekOrigin.Begin => o, SeekOrigin.Current => _pos + o, _ => padded + o };
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }
}
