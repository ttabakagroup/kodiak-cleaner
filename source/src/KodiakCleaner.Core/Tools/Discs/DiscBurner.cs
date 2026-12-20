using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using KodiakCleaner.Core.Tools.Archives;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>A CD, DVD or Blu-ray drive that can write discs.</summary>
public sealed record DiscRecorder(string Id, string Name, string Letter)
{
    /// <summary>What it writes at best: "Blu-ray", "DVD" or "CD" (empty when Windows doesn't say).</summary>
    public string Writes { get; init; } = "";

    /// <summary>"E:  ATAPI iHBS212  (Blu-ray)": the letter, maker and model, never the device path in <see cref="Id"/>.</summary>
    public string Display => (Letter.Length > 0 ? $"{Letter}  " : "") + Name + (Writes.Length > 0 ? $"  ({Writes})" : "");

    // Drop-downs show this (records otherwise print every field, the device path included).
    public override string ToString() => Display;

    /// <summary>The best kind of disc in IMAPI's list of writable media types.</summary>
    public static string WritesFrom(IEnumerable<int> mediaTypes)
    {
        var t = mediaTypes.ToHashSet();
        return t.Overlaps([18, 19]) ? "Blu-ray" : t.Overlaps([5, 6, 7, 8, 9, 10, 11, 13]) ? "DVD" : t.Overlaps([2, 3]) ? "CD" : "";
    }
}

/// <summary>What's in a recorder right now.</summary>
public sealed record DiscMedia(int PhysicalType, bool Present, bool Blank, bool Writable, bool Rewritable, long FreeBytes, long TotalBytes)
{
    public string TypeName => DiscBurner.MediaName(PhysicalType);
}

/// <summary>
/// Burns, erases and copies CDs, DVDs and Blu-ray discs with Windows' own disc burning (IMAPI2, in every Windows since Vista):
/// nothing is installed. Late-bound COM so the library needs no interop assembly; everything blocks, so call it off the UI thread.
/// </summary>
public static class DiscBurner
{
    public const int SectorSize = 2048;
    private const string Client = "Kodiak Cleaner";

    /// <summary>IMAPI_MEDIA_PHYSICAL_TYPE as words.</summary>
    public static string MediaName(int type) => type switch
    {
        1 => "CD-ROM", 2 => "CD-R", 3 => "CD-RW",
        4 => "DVD-ROM", 5 => "DVD-RAM", 6 => "DVD+R", 7 => "DVD+RW", 8 => "DVD+R DL", 9 => "DVD-R", 10 => "DVD-RW", 11 => "DVD-R DL",
        12 => "Disk", 13 => "DVD+RW DL", 14 => "HD DVD-ROM", 15 => "HD DVD-R", 16 => "HD DVD-RAM",
        17 => "BD-ROM", 18 => "BD-R", 19 => "BD-RE",
        _ => "No Disc",
    };

    /// <summary>Rewritable kinds that can be erased: CD-RW, DVD-RW, DVD+RW, DVD+RW DL, BD-RE (DVD-RAM is written like a disk).</summary>
    public static bool IsRewritable(int type) => type is 3 or 7 or 10 or 13 or 19;

    /// <summary>Pressed discs can be copied to an image but never written.</summary>
    public static bool IsReadOnly(int type) => type is 1 or 4 or 14 or 17;

    public static bool IsAvailable => OperatingSystem.IsWindows() && Type.GetTypeFromProgID("IMAPI2.MsftDiscMaster2") is not null;

    [SupportedOSPlatform("windows")]
    private static dynamic Create(string progId) =>
        Activator.CreateInstance(Type.GetTypeFromProgID(progId) ?? throw new ArchiveException("Windows' disc burning (IMAPI2) isn't available on this PC."))!;

    /// <summary>Every drive Windows can burn with, A to Z by letter.</summary>
    [SupportedOSPlatform("windows")]
    public static List<DiscRecorder> ListRecorders()
    {
        var list = new List<DiscRecorder>();
        if (!IsAvailable) return list;
        dynamic master = Create("IMAPI2.MsftDiscMaster2");
        try
        {
            if (!(bool)master.IsSupportedEnvironment) return list;
            foreach (string id in master)
            {
                dynamic rec = Create("IMAPI2.MsftDiscRecorder2");
                try
                {
                    rec.InitializeDiscRecorder(id);
                    var name = $"{((string)rec.VendorId).Trim()} {((string)rec.ProductId).Trim()}".Trim();
                    string letter = "";
                    if (rec.VolumePathNames is object[] paths && paths.Length > 0) letter = ((string)paths[0]).TrimEnd('\\');
                    string writes = "";
                    try
                    {
                        dynamic data = Create("IMAPI2.MsftDiscFormat2Data");
                        try
                        {
                            data.Recorder = rec;
                            if (data.SupportedMediaTypes is object[] types) writes = DiscRecorder.WritesFrom(types.Select(Convert.ToInt32));
                        }
                        finally { Marshal.FinalReleaseComObject(data); }
                    }
                    catch (COMException) { }
                    list.Add(new DiscRecorder(id, name.Length == 0 ? "Disc Drive" : name, letter) { Writes = writes });
                }
                catch (COMException) { }
                finally { Marshal.FinalReleaseComObject(rec); }
            }
        }
        finally { Marshal.FinalReleaseComObject(master); }
        return list.OrderBy(r => r.Letter.Length == 0 ? "~" : r.Letter, StringComparer.Ordinal).ToList();
    }

    [SupportedOSPlatform("windows")]
    private static dynamic Recorder(string id)
    {
        dynamic rec = Create("IMAPI2.MsftDiscRecorder2");
        rec.InitializeDiscRecorder(id);
        return rec;
    }

    /// <summary>The disc in the drive: its kind, whether it's blank, and the space on it.</summary>
    [SupportedOSPlatform("windows")]
    public static DiscMedia ReadMedia(string recorderId)
    {
        dynamic rec = Recorder(recorderId);
        dynamic data = Create("IMAPI2.MsftDiscFormat2Data");
        try
        {
            data.Recorder = rec;
            data.ClientName = Client;
            int type;
            try { type = (int)data.CurrentPhysicalMediaType; }
            catch (COMException) { return new DiscMedia(0, false, false, false, false, 0, 0); } // no disc, or the tray is open
            bool supported = (bool)data.IsCurrentMediaSupported(rec);
            bool blank = false;
            long free = 0, total = 0;
            if (supported)
            {
                try { blank = (bool)data.MediaHeuristicallyBlank; } catch (COMException) { }
                try { free = (long)(int)data.FreeSectorsOnMedia * SectorSize; total = (long)(int)data.TotalSectorsOnMedia * SectorSize; } catch (COMException) { }
            }
            return new DiscMedia(type, true, blank, supported && !IsReadOnly(type), IsRewritable(type), free, total);
        }
        finally { Marshal.FinalReleaseComObject(data); Marshal.FinalReleaseComObject(rec); }
    }

    /// <summary>
    /// Writes a disc image (ISO) to the disc: one session, closed so every drive can read it. A rewritable disc that isn't blank is
    /// erased first when <paramref name="eraseFirst"/> says so. Reports the share of the image handed to the drive. Cancel stops
    /// the drive (a write-once disc is then unusable; rewritable ones can be erased).
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static void BurnImage(string recorderId, string isoPath, bool eraseFirst, IProgress<double>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        long length = new FileInfo(isoPath).Length;
        if (length % SectorSize != 0) throw new ArchiveException("This file isn't a disc image made of 2048-byte sectors (a plain ISO), so it can't be burned as it is.");
        var media = ReadMedia(recorderId);
        log.Line($"Burning {isoPath} ({length:N0} bytes) to a {media.TypeName}: blank {media.Blank}, free {media.FreeBytes:N0}");
        if (!media.Present) throw new ArchiveException("There's no disc in the drive.");
        if (!media.Writable) throw new ArchiveException($"A {media.TypeName} can't be written. Put in a blank CD-R, DVD±R, BD-R or a rewritable disc.");
        if (!media.Blank)
        {
            if (!media.Rewritable) throw new ArchiveException("This disc already has data on it and can't be erased. Put in a blank disc.");
            if (!eraseFirst) throw new ArchiveException("This rewritable disc has data on it. Tick Erase It First, or erase it on its own.");
            Erase(recorderId, full: false, null, ct, log);
            media = ReadMedia(recorderId);
        }
        if (media.FreeBytes > 0 && length > media.FreeBytes)
            throw new ArchiveException($"The image ({ByteSizeText(length)}) is bigger than the space on this {media.TypeName} ({ByteSizeText(media.FreeBytes)}).");

        dynamic rec = Recorder(recorderId);
        dynamic data = Create("IMAPI2.MsftDiscFormat2Data");
        using var stop = ct.Register(() => { try { data.CancelWrite(); } catch (COMException) { } });
        try
        {
            data.Recorder = rec;
            data.ClientName = Client;
            data.ForceMediaToBeClosed = true;
            long sent = 0;
            var stream = new ComStreams.FileIStream(new SourceFile("image.iso", isoPath)) { Progress = n => progress?.Report(Math.Min(1, (sent += n) / (double)length)) };
            data.Write(stream);
            ct.ThrowIfCancellationRequested();
            log.Line("Burn finished");
        }
        catch (COMException ex)
        {
            ct.ThrowIfCancellationRequested();
            throw new ArchiveException(Explain(ex), ex);
        }
        finally { Marshal.FinalReleaseComObject(data); Marshal.FinalReleaseComObject(rec); }
    }

    /// <summary>
    /// Burns an audio CD (Red Book, track at once, 2-second gaps) from WAV files that are already CD audio (44.1 kHz, 16-bit,
    /// stereo; the app converts anything else first). Each track is padded with silence to a whole CD sector. At most 99 tracks
    /// and the disc's own length. Reports the share of all audio handed to the drive.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static void BurnAudio(string recorderId, IReadOnlyList<string> wavFiles, IProgress<double>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        if (wavFiles.Count is 0 or > 99) throw new ArchiveException("An audio CD holds 1 to 99 tracks.");
        var tracks = wavFiles.Select(f => (Path: f, Pcm: WavPcm.Read(f))).ToList();
        foreach (var t in tracks.Where(t => !t.Pcm.IsCdAudio))
            throw new ArchiveException($"'{Path.GetFileName(t.Path)}' isn't CD audio (44.1 kHz, 16-bit, stereo). Convert it first.");
        long total = tracks.Sum(t => WavPcm.Padded(t.Pcm.DataLength));
        var media = ReadMedia(recorderId);
        log.Line($"Burning an audio CD: {tracks.Count} tracks, {total:N0} bytes, to a {media.TypeName}");
        if (!media.Present) throw new ArchiveException("There's no disc in the drive.");
        if (media.PhysicalType is not (2 or 3)) throw new ArchiveException("Audio CDs need a blank CD-R or CD-RW.");
        if (!media.Blank) throw new ArchiveException("This CD isn't blank. Put in a blank CD-R, or erase the CD-RW first.");
        long sectors = total / AudioCd.RawSector + tracks.Count * 150L;
        if (media.TotalBytes > 0 && sectors > media.TotalBytes / SectorSize)
            throw new ArchiveException($"The tracks run {TimeSpan.FromSeconds(sectors / 75.0):h\\:mm\\:ss}, longer than this CD holds.");

        dynamic rec = Recorder(recorderId);
        dynamic tao = Create("IMAPI2.MsftDiscFormat2TrackAtOnce");
        using var stop = ct.Register(() => { try { tao.CancelAddTrack(); } catch (COMException) { } });
        try
        {
            tao.Recorder = rec;
            tao.ClientName = Client;
            tao.PrepareMedia();
            long sent = 0;
            try
            {
                foreach (var (path, pcm) in tracks)
                {
                    ct.ThrowIfCancellationRequested();
                    log.Line($"Track {Path.GetFileName(path)}: {pcm.DataLength:N0} bytes");
                    var stream = new ComStreams.FileIStream(() => pcm.OpenPadded(path), WavPcm.Padded(pcm.DataLength), File.GetLastWriteTime(path))
                    { Progress = n => progress?.Report(Math.Min(1, (sent += n) / (double)total)) };
                    tao.AddAudioTrack(stream);
                }
            }
            finally { tao.ReleaseMedia(); } // closes the disc so CD players can read it
            ct.ThrowIfCancellationRequested();
            log.Line("Audio CD finished");
        }
        catch (COMException ex)
        {
            ct.ThrowIfCancellationRequested();
            throw new ArchiveException(Explain(ex), ex);
        }
        finally { Marshal.FinalReleaseComObject(tao); Marshal.FinalReleaseComObject(rec); }
    }

    /// <summary>Erases a rewritable disc: quick (the table of contents) or full (every sector, much slower).</summary>
    [SupportedOSPlatform("windows")]
    public static void Erase(string recorderId, bool full, IProgress<double>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        var media = ReadMedia(recorderId);
        if (!media.Rewritable) throw new ArchiveException(media.Present ? $"A {media.TypeName} can't be erased. Only rewritable discs (CD-RW, DVD±RW, BD-RE) can." : "There's no disc in the drive.");
        log.Line($"Erasing a {media.TypeName} ({(full ? "full" : "quick")})");
        dynamic rec = Recorder(recorderId);
        dynamic erase = Create("IMAPI2.MsftDiscFormat2Erase");
        try
        {
            erase.Recorder = rec;
            erase.ClientName = Client;
            erase.FullErase = full;
            progress?.Report(0);
            erase.EraseMedia(); // can't be stopped part way; the drive finishes on its own
            progress?.Report(1);
            log.Line("Erased");
        }
        catch (COMException ex) { throw new ArchiveException(Explain(ex), ex); }
        finally { Marshal.FinalReleaseComObject(erase); Marshal.FinalReleaseComObject(rec); }
    }

    /// <summary>Ejects the disc (opens the tray).</summary>
    [SupportedOSPlatform("windows")]
    public static void Eject(string recorderId)
    {
        dynamic rec = Recorder(recorderId);
        try { rec.EjectMedia(); }
        catch (COMException) { }
        finally { Marshal.FinalReleaseComObject(rec); }
    }

    /// <summary>
    /// Copies a data disc to an ISO file, sector by sector through the drive letter (no copy protection is touched). The length
    /// comes from Windows, or from the disc's own volume descriptor. Unreadable sectors stop the copy rather than leave a gap.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static void CopyDiscToImage(string letter, string isoPath, IProgress<double>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        using var input = OpenDisc(letter);
        long length = DiscLength(input);
        if (length <= 0) throw new ArchiveException("The disc's size couldn't be read. Is it a data disc? (Audio CDs are copied in Disc Burner's Audio CD part.)");
        log.Line($"Copying the disc in {letter} ({length:N0} bytes) to {isoPath}");
        ArchiveWriter.RequireSpace(Path.GetDirectoryName(Path.GetFullPath(isoPath))!, length, "the disc image", log);
        var temp = isoPath + ".kodiak-part";
        try
        {
            using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            {
                var buffer = new byte[64 * SectorSize];
                long done = 0;
                input.Position = 0;
                while (done < length)
                {
                    ct.ThrowIfCancellationRequested();
                    int want = (int)Math.Min(buffer.Length, length - done);
                    int got = ReadSectors(input, buffer, want, done);
                    output.Write(buffer, 0, got);
                    done += got;
                    progress?.Report(done / (double)length);
                }
            }
            File.Move(temp, isoPath, overwrite: true);
            log.Line("Copied");
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    /// <summary>
    /// Reads a burned disc back and compares it with the image, byte for byte. Waits up to a minute for Windows to see the new disc.
    /// Returns the first differing byte offset, or -1 when every byte matches.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static long Verify(string letter, string isoPath, IProgress<double>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        FileStream? disc = null;
        for (int i = 0; i < 30 && disc is null; i++)
        {
            try { disc = OpenDisc(letter); if (DiscLength(disc) <= 0) { disc.Dispose(); disc = null; } }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArchiveException) { disc = null; }
            if (disc is null) { ct.WaitHandle.WaitOne(2000); ct.ThrowIfCancellationRequested(); }
        }
        if (disc is null) throw new ArchiveException("Windows didn't show the burned disc to check it. Eject it and put it back in, then open it in File Explorer to see that the files are there.");
        using (disc)
        using (var image = new FileStream(isoPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
        {
            long length = image.Length;
            log.Line($"Verifying {letter} against {isoPath} ({length:N0} bytes)");
            var a = new byte[64 * SectorSize];
            var b = new byte[a.Length];
            long done = 0;
            while (done < length)
            {
                ct.ThrowIfCancellationRequested();
                int want = (int)Math.Min(a.Length, length - done);
                int got = ReadSectors(disc, a, want, done);
                image.Position = done;
                int read = 0;
                while (read < want && image.Read(b, read, want - read) is var r and > 0) read += r;
                int n = Math.Min(got, read);
                for (int k = 0; k < n; k++)
                    if (a[k] != b[k]) { log.Line($"Differs at byte {done + k:N0}"); return done + k; }
                done += want;
                progress?.Report(done / (double)length);
            }
            log.Line("Verified: every byte matches");
            return -1;
        }
    }

    [SupportedOSPlatform("windows")]
    private static FileStream OpenDisc(string letter)
    {
        var path = $@"\\.\{letter.TrimEnd('\\', ':')}:";
        var h = DriveMedia.Native.Open(path, DriveMedia.Native.GenericRead);
        if (h.IsInvalid)
        {
            int err = Marshal.GetLastWin32Error();
            h.Dispose();
            throw err == 21 ? new ArchiveException($"There's no disc in {letter}, or it isn't ready yet.")
                : new UnauthorizedAccessException($"Windows wouldn't open the disc in {letter} (error {err}).");
        }
        return new FileStream(h, FileAccess.Read, 0);
    }

    /// <summary>The disc's length: what Windows says, else the ISO 9660 volume space size (sector 16, bytes 80-83) times 2048.</summary>
    private static long DiscLength(FileStream disc)
    {
        long length = DriveMedia.Native.Length(disc.SafeFileHandle);
        if (length > 0) return length;
        var vd = new byte[SectorSize];
        disc.Position = 16L * SectorSize;
        if (disc.Read(vd, 0, vd.Length) == vd.Length && System.Text.Encoding.ASCII.GetString(vd, 1, 5) == "CD001")
            return BitConverter.ToUInt32(vd, 80) * (long)SectorSize;
        return 0;
    }

    /// <summary>Reads whole sectors at <paramref name="offset"/>; a sector the drive can't read is an error, never silently skipped.</summary>
    private static int ReadSectors(Stream disc, byte[] buffer, int count, long offset)
    {
        int aligned = (count + SectorSize - 1) / SectorSize * SectorSize;
        disc.Position = offset;
        int total = 0;
        try
        {
            while (total < aligned)
            {
                int n = disc.Read(buffer, total, aligned - total);
                if (n <= 0) break;
                total += n;
            }
        }
        catch (IOException ex)
        {
            throw new ArchiveException($"The disc couldn't be read near {offset / (1 << 20):N0} MB. It may be scratched or dirty.", ex);
        }
        if (total < count) throw new ArchiveException($"The disc ended early, at {offset + total:N0} bytes.");
        return count;
    }

    /// <summary>Plain words for IMAPI2's errors (the code stays in the log).</summary>
    public static string Explain(COMException ex) => (uint)ex.HResult switch
    {
        0xC0AA0202 => "There's no disc in the drive.",
        0xC0AA0204 => "This disc can't be written in this drive.",
        0xC0AA0206 => "The disc is write-protected, or already finished (closed).",
        0xC0AA0207 => "The drive is in use by another program. Close it, then try again.",
        0xC0AA0002 => "The burn was cancelled.",
        0xC0AA0205 => "The disc changed while it was being written.",
        0xC0AA0404 or 0xC0AA0403 => "The disc is full.",
        _ => $"Windows' disc burning stopped: {ex.Message} (0x{ex.HResult:X8})",
    };

    private static string ByteSizeText(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : $"{b / (double)(1L << 20):0} MB";
}
