using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>One running process as Windows reported it in a single snapshot.</summary>
/// <param name="CpuTime">Kernel plus user time so far, in 100 ns units.</param>
/// <param name="Memory">Private bytes (commit), what Task Manager calls the memory a process holds for itself.</param>
/// <param name="ReadBytes">Bytes read so far (files, devices and pipes), Windows' I/O read count.</param>
/// <param name="WriteBytes">Bytes written so far.</param>
/// <param name="WorkingSet">Memory in RAM right now (WorkingSetSize). The rest (ParentPid, Threads, Handles, SessionId) is for Task Manager.</param>
public sealed record ProcessSample(int Pid, long CreateTime, string ImageName, long CpuTime, long Memory, long ReadBytes, long WriteBytes,
    int ParentPid = 0, int Threads = 0, int Handles = 0, int SessionId = 0, long WorkingSet = 0)
{
    /// <summary>The same process across snapshots (a PID can be reused once its process has ended).</summary>
    public (int, long) Key => (Pid, CreateTime);
}

/// <summary>Everything read at one moment.</summary>
/// <param name="Gpu">Busiest GPU engine per PID, 0-100 (empty when Windows has no GPU counters).</param>
/// <param name="GpuMemory">Dedicated GPU memory per PID.</param>
/// <param name="DiskWrites">Total bytes written to every physical drive so far, or null when Windows doesn't share it.</param>
/// <param name="CpuBusy">Every core's busy time so far (100 ns), from Windows' processor totals; null when unknown.</param>
/// <param name="CpuDriver">The part of it spent on interrupts and deferred calls (drivers), which no process is charged for.</param>
public sealed record Snapshot(DateTime Utc, IReadOnlyList<ProcessSample> Processes,
    IReadOnlyDictionary<int, double> Gpu, IReadOnlyDictionary<int, long> GpuMemory, long? DiskReads = null, long? DiskWrites = null,
    long? CpuBusy = null, long? CpuDriver = null);

/// <summary>
/// One program's use over a minute or an hour. Percentages are averages over the whole period (a minute or an hour), so rows of
/// the same program and period add up: <c>Cpu</c> is the share of every processor core, <c>Gpu</c> the busiest GPU engine.
/// Peaks are the highest single reading. Rows are summed when a program had two (Resource Watch restarted mid-hour).
/// </summary>
public sealed record UsageRow(DateTime Start, string Id, double Cpu, double CpuPeak, long Memory, long Reads, long Writes,
    double Gpu, double GpuPeak, long GpuMemory, int Minutes)
{
    public static UsageRow Empty(DateTime start, string id) => new(start, id, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    public UsageRow Add(UsageRow o) => this with
    {
        Cpu = Cpu + o.Cpu, CpuPeak = Math.Max(CpuPeak, o.CpuPeak), Memory = Math.Max(Memory, o.Memory),
        Reads = Reads + o.Reads, Writes = Writes + o.Writes, Gpu = Gpu + o.Gpu, GpuPeak = Math.Max(GpuPeak, o.GpuPeak),
        GpuMemory = Math.Max(GpuMemory, o.GpuMemory), Minutes = Minutes + o.Minutes,
    };

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>One CSV line: start (UTC, minute), id, then the numbers. Ids never hold commas.</summary>
    public string ToLine() => string.Join(',', Start.ToString("yyyy-MM-ddTHH:mm", Inv), Id, Cpu.ToString("0.###", Inv),
        CpuPeak.ToString("0.#", Inv), Memory.ToString(Inv), Reads.ToString(Inv), Writes.ToString(Inv), Gpu.ToString("0.###", Inv),
        GpuPeak.ToString("0.#", Inv), GpuMemory.ToString(Inv), Minutes.ToString(Inv));

    public static UsageRow? Parse(string line)
    {
        var p = line.Split(',');
        if (p.Length < 11) return null;
        if (!DateTime.TryParseExact(p[0], "yyyy-MM-ddTHH:mm", Inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var start)) return null;
        try
        {
            return new UsageRow(DateTime.SpecifyKind(start, DateTimeKind.Utc), p[1], D(p[2]), D(p[3]), L(p[4]), L(p[5]), L(p[6]), D(p[7]), D(p[8]), L(p[9]),
                int.Parse(p[10], Inv));
        }
        catch (FormatException) { return null; }
        catch (OverflowException) { return null; }
        static double D(string s) => double.Parse(s, NumberStyles.Float, Inv);
        static long L(string s) => long.Parse(s, NumberStyles.Integer, Inv);
    }
}

/// <summary>Where a program's file came from, as far as its signature tells.</summary>
public enum SignatureKind
{
    /// <summary>Not checked yet, or the file couldn't be read.</summary>
    Unknown,
    /// <summary>Signed by Microsoft as part of Windows (catalog or file), or in the Windows folder.</summary>
    Windows,
    Signed,
    /// <summary>No signature, or one that doesn't check out.</summary>
    Unsigned,
}

/// <summary>A program Resource Watch has seen, keyed by its file path.</summary>
public sealed class WatchedApp
{
    public string Id { get; set; } = "";
    /// <summary>The program's full path, or "" when Windows wouldn't say (then <see cref="Image"/> names it).</summary>
    public string Path { get; set; } = "";
    public string Image { get; set; } = "";
    /// <summary>The file's description (FileDescription), else the file name without .exe.</summary>
    public string Name { get; set; } = "";
    public string Publisher { get; set; } = "";
    public SignatureKind Signature { get; set; }
    public DateTime FirstSeenUtc { get; set; }
    public DateTime LastSeenUtc { get; set; }
    public DateTime? FileCreatedUtc { get; set; }
    /// <summary>The file's size and time when its signature was checked, so a replaced file is checked again.</summary>
    public long FileSize { get; set; }
    public DateTime FileWrittenUtc { get; set; }
    public DateTime? LastAlertUtc { get; set; }
}

/// <summary>Names and ids for programs.</summary>
public static class AppIds
{
    /// <summary>Every program and Windows together (the sum of every process).</summary>
    public const string All = "_all";
    /// <summary>What the drives themselves counted, including writes Windows can't put on a program (drivers, the file system).</summary>
    public const string Drives = "_drives";
    /// <summary>Processor time no listed process was charged for (Hidden Activity, Ted 2026-12-09), driver work taken out.</summary>
    public const string Unseen = "_unseen";

    /// <summary>A short, stable id from the path (or the image name when there's no path), the same in every process.</summary>
    public static string For(string path, string image)
    {
        var key = path.Length > 0 ? path.ToLowerInvariant() : "image:" + image.ToLowerInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(hash, 0, 6).ToLowerInvariant();
    }

    public static bool IsSpecial(string id) => id.StartsWith('_');
}
