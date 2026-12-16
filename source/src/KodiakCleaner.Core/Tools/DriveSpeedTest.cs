using System.Diagnostics;
using System.Runtime.InteropServices;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools;

/// <summary>How fast a drive wrote and read the test file.</summary>
/// <param name="RandomReadMBps">Small 4 KB reads at random places, the kind starting Windows and programs does most.</param>
public sealed record DriveSpeed(double WriteMBps, double ReadMBps, double RandomReadMBps, long Bytes)
{
    public string WriteText => DriveSpeedTest.Rate(WriteMBps);
    public string ReadText => DriveSpeedTest.Rate(ReadMBps);
    public string RandomText => DriveSpeedTest.Rate(RandomReadMBps);
}

/// <summary>What the speed test is doing, for the progress line.</summary>
public sealed record SpeedProgress(string Phase, double Percent);

/// <summary>
/// Drive Speed Test (Ted's audit, 2026-12-16, Drive Health): writes one test file of random bytes past Windows' cache, reads it back
/// the same way, times 4 KB reads at random places, then deletes the file. Only free space is used; nothing else on the drive is
/// touched. On Windows the file is opened unbuffered and write-through, so the numbers are the drive's own, not memory's.
/// </summary>
public static class DriveSpeedTest
{
    public const string FileName = "Kodiak Cleaner Speed Test.tmp";
    private const int Chunk = 4 << 20;   // 4 MB per write and read
    private const int Small = 4096;      // the random read size
    private const FileOptions NoBuffering = (FileOptions)0x20000000; // FILE_FLAG_NO_BUFFERING
    /// <summary>How long the random reads run.</summary>
    public static readonly TimeSpan RandomTime = TimeSpan.FromSeconds(3);

    /// <summary>The test file's size: 1 GB, or less on a drive with little free room (never more than a quarter of it); 0 = too full.</summary>
    public static long SizeFor(long freeBytes)
    {
        long size = Math.Min(1L << 30, freeBytes / 4);
        size -= size % Chunk;
        return size < 64L << 20 ? 0 : size;
    }

    /// <summary>"512 MB/s", or "–" when nothing was measured.</summary>
    public static string Rate(double mbps) =>
        mbps <= 0 ? "–" : mbps >= 100 ? $"{mbps:N0} MB/s" : $"{mbps:N1} MB/s";

    /// <summary>A plain-words verdict: what kind of drive these speeds are typical of.</summary>
    public static string Verdict(DriveSpeed s)
    {
        var read = s.ReadMBps;
        string like = read >= 1500 ? "a fast NVMe SSD"
            : read >= 700 ? "an NVMe SSD"
            : read >= 300 ? "a SATA SSD"
            : read >= 80 ? "a hard drive or a fast USB drive"
            : read >= 25 ? "a USB 2 stick or a slow card"
            : "a very slow drive";
        var random = s.RandomReadMBps >= 20 ? " Small random reads are quick, so Windows and programs start fast from it."
            : s.RandomReadMBps > 0 && s.RandomReadMBps < 2 ? " Small random reads are slow, which is normal for a hard drive and makes starting Windows and programs from it slow."
            : "";
        return $"Read {s.ReadText}, write {s.WriteText}: typical of {like}.{random}";
    }

    /// <summary>The report's lines for one test.</summary>
    public static IEnumerable<string> ReportLines(string drive, string folder, DriveSpeed s)
    {
        yield return "Drive: " + drive;
        yield return "Test file in: " + folder;
        yield return "Test file size: " + ByteSize.Format(s.Bytes);
        yield return "Sequential write: " + s.WriteText;
        yield return "Sequential read: " + s.ReadText;
        yield return "Random 4 KB reads: " + s.RandomText;
        yield return "";
        yield return Verdict(s);
    }

    /// <summary>
    /// Runs the test in <paramref name="folder"/> with a file of <paramref name="bytes"/> (a multiple of 4 MB). The file is deleted
    /// afterwards, also when stopped or when something goes wrong.
    /// </summary>
    public static unsafe DriveSpeed Run(string folder, long bytes, IProgress<SpeedProgress>? progress, CancellationToken ct)
    {
        if (bytes < Chunk || bytes % Chunk != 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        var path = Path.Combine(folder, FileName);
        var buffer = (byte*)NativeMemory.AlignedAlloc(Chunk, Small);
        try
        {
            var span = new Span<byte>(buffer, Chunk);
            Random.Shared.NextBytes(span); // random bytes, so a drive that compresses can't look faster than it is
            var options = FileOptions.WriteThrough | (OperatingSystem.IsWindows() ? NoBuffering : FileOptions.None);

            var watch = Stopwatch.StartNew();
            using (var h = File.OpenHandle(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, options, bytes))
            {
                for (long at = 0; at < bytes; at += Chunk)
                {
                    ct.ThrowIfCancellationRequested();
                    RandomAccess.Write(h, span, at);
                    progress?.Report(new SpeedProgress("Writing", 100.0 * (at + Chunk) / bytes));
                }
                RandomAccess.FlushToDisk(h);
            }
            double write = Mb(bytes, watch.Elapsed);

            watch.Restart();
            using (var h = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.None, OperatingSystem.IsWindows() ? NoBuffering : FileOptions.SequentialScan))
            {
                for (long at = 0; at < bytes; at += Chunk)
                {
                    ct.ThrowIfCancellationRequested();
                    RandomAccess.Read(h, span, at);
                    progress?.Report(new SpeedProgress("Reading", 100.0 * (at + Chunk) / bytes));
                }
            }
            double read = Mb(bytes, watch.Elapsed);

            long reads = 0;
            var small = span[..Small];
            long blocks = bytes / Small;
            watch.Restart();
            using (var h = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.None, OperatingSystem.IsWindows() ? NoBuffering : FileOptions.RandomAccess))
            {
                while (watch.Elapsed < RandomTime)
                {
                    ct.ThrowIfCancellationRequested();
                    RandomAccess.Read(h, small, Random.Shared.NextInt64(blocks) * Small);
                    if (++reads % 64 == 0) progress?.Report(new SpeedProgress("Random Reads", 100.0 * watch.Elapsed / RandomTime));
                }
            }
            double random = Mb(reads * Small, watch.Elapsed);
            return new DriveSpeed(write, read, random, bytes);
        }
        finally
        {
            NativeMemory.AlignedFree(buffer);
            try { File.Delete(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static double Mb(long bytes, TimeSpan t) => t.TotalSeconds <= 0 ? 0 : bytes / 1048576.0 / t.TotalSeconds;
}
