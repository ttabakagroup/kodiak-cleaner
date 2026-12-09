using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>
/// Reads every running process in one call (NtQuerySystemInformation, SystemProcessInformation): processor time, private memory and
/// read/write byte counts, without opening any process, so it needs no administrator rights and sees Windows' own processes too.
/// Program paths are looked up once per process (QueryFullProcessImageName with the least access there is) and cached.
/// </summary>
public sealed class ProcessSampler
{
    private byte[] _buffer = new byte[512 * 1024];
    private readonly Dictionary<(int, long), string> _paths = new();

    public Snapshot Take(GpuSampler? gpu, DriveCounters? drives)
    {
        var list = ReadProcesses();
        var keys = list.Select(p => p.Key).ToHashSet();
        foreach (var k in _paths.Keys.Where(k => !keys.Contains(k)).ToList()) _paths.Remove(k);
        var (gpuUse, gpuMem) = gpu?.Read() ?? (new Dictionary<int, double>(), new Dictionary<int, long>());
        var (reads, writes) = drives?.Read() ?? (null, null);
        var times = ProcessorTimes();
        return new Snapshot(DateTime.UtcNow, list, gpuUse, gpuMem, reads, writes, times?.Busy, times?.Driver);
    }

    private byte[] _cpuBuffer = new byte[48 * 64];

    /// <summary>
    /// Every core's busy time so far (kernel minus idle, plus user) and the part spent on interrupts and deferred calls (driver work
    /// no process is charged for), in 100 ns units, from SystemProcessorPerformanceInformation. Null when Windows won't say.
    /// </summary>
    public unsafe (long Busy, long Driver)? ProcessorTimes()
    {
        int cores = Math.Max(1, Environment.ProcessorCount);
        if (_cpuBuffer.Length < cores * 48) _cpuBuffer = new byte[cores * 48];
        int status;
        int returned;
        fixed (byte* b = _cpuBuffer) status = NtQuerySystemInformation(SystemProcessorPerformanceInformation, (IntPtr)b, _cpuBuffer.Length, out returned);
        if (status != 0 || returned < 48) return null;
        long busy = 0, driver = 0;
        fixed (byte* b = _cpuBuffer)
            for (int off = 0; off + 48 <= returned; off += 48)
            {
                // SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION: IdleTime, KernelTime (includes idle), UserTime, DpcTime, InterruptTime, InterruptCount.
                long idle = *(long*)(b + off), kernel = *(long*)(b + off + 8), user = *(long*)(b + off + 16);
                long dpc = *(long*)(b + off + 24), interrupt = *(long*)(b + off + 32);
                busy += Math.Max(0, kernel - idle) + user;
                driver += dpc + interrupt;
            }
        return (busy, driver);
    }

    /// <summary>The program file behind a process, or "" when Windows won't say (protected processes, System, Idle).</summary>
    public string PathOf(ProcessSample p)
    {
        if (_paths.TryGetValue(p.Key, out var path)) return path;
        path = "";
        if (p.Pid > 4)
        {
            var h = OpenProcess(ProcessQueryLimitedInformation, false, p.Pid);
            if (h != IntPtr.Zero)
            {
                try
                {
                    var sb = new StringBuilder(1024);
                    int size = sb.Capacity;
                    if (QueryFullProcessImageNameW(h, 0, sb, ref size)) path = sb.ToString(0, size);
                }
                finally { CloseHandle(h); }
            }
        }
        _paths[p.Key] = path;
        return path;
    }

    private unsafe List<ProcessSample> ReadProcesses()
    {
        while (true)
        {
            int status;
            int needed;
            fixed (byte* b = _buffer) status = NtQuerySystemInformation(SystemProcessInformation, (IntPtr)b, _buffer.Length, out needed);
            if (status == StatusInfoLengthMismatch)
            {
                _buffer = new byte[Math.Max(needed, _buffer.Length) + 64 * 1024];
                continue;
            }
            if (status != 0) throw new Win32Exception(RtlNtStatusToDosError(status));
            break;
        }
        var list = new List<ProcessSample>(400);
        fixed (byte* start = _buffer)
        {
            int offset = 0;
            while (true)
            {
                byte* p = start + offset;
                // SYSTEM_PROCESS_INFORMATION (x64): offsets from winternl.h / the documented layout.
                long create = *(long*)(p + 32);
                long user = *(long*)(p + 40);
                long kernel = *(long*)(p + 48);
                ushort nameLength = *(ushort*)(p + 56);
                IntPtr nameBuffer = *(IntPtr*)(p + 64);
                int pid = (int)*(long*)(p + 80);
                long privateBytes = *(long*)(p + 184);
                long readBytes = *(long*)(p + 232);
                long writeBytes = *(long*)(p + 240);
                int threads = *(int*)(p + 4);
                int parent = (int)*(long*)(p + 88);
                int handles = *(int*)(p + 96);
                int session = *(int*)(p + 100);
                long workingSet = *(long*)(p + 144);
                string name = pid == 0 ? "System Idle Process"
                    : nameBuffer == IntPtr.Zero ? "System" : Marshal.PtrToStringUni(nameBuffer, nameLength / 2);
                if (pid != 0) // the idle process is "nothing running", not a program
                    list.Add(new ProcessSample(pid, create, name, user + kernel, privateBytes, readBytes, writeBytes, parent, threads, handles, session, workingSet));
                int next = *(int*)p;
                if (next == 0) break;
                offset += next;
            }
        }
        return list;
    }

    private const int SystemProcessInformation = 5;
    private const int SystemProcessorPerformanceInformation = 8;
    private const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);
    private const uint ProcessQueryLimitedInformation = 0x1000;

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, IntPtr info, int length, out int returned);
    [DllImport("ntdll.dll")]
    private static extern int RtlNtStatusToDosError(int status);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, StringBuilder name, ref int size);
}

/// <summary>
/// GPU use per process from Windows' own performance counters (the ones Task Manager reads): the busiest engine of each process
/// ("GPU Engine" Utilization Percentage, added up per engine type) and its dedicated GPU memory. Missing counters (older Windows,
/// no WDDM 2 driver) just mean no GPU column.
/// </summary>
public sealed class GpuSampler : IDisposable
{
    private IntPtr _query;
    private IntPtr _engine, _memory;
    public bool Available { get; }

    public GpuSampler()
    {
        try
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out _query) != 0) return;
            if (PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _engine) != 0) return;
            PdhAddEnglishCounterW(_query, @"\GPU Process Memory(*)\Dedicated Usage", IntPtr.Zero, out _memory);
            Available = PdhCollectQueryData(_query) == 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }

    public (Dictionary<int, double> Use, Dictionary<int, long> Memory) Read()
    {
        var use = new Dictionary<int, double>();
        var mem = new Dictionary<int, long>();
        if (!Available || PdhCollectQueryData(_query) != 0) return (use, mem);
        // Per process, per engine type ("engtype_3D", "engtype_VideoDecode"...): the sum of that type's engines; the busiest type wins.
        var perType = new Dictionary<(int, string), double>();
        foreach (var (instance, value) in Array(_engine, double.NaN))
            if (GpuInstance.Parse(instance) is { } g)
                perType[(g.Pid, g.EngineType)] = perType.GetValueOrDefault((g.Pid, g.EngineType)) + value;
        foreach (var ((pid, _), v) in perType) use[pid] = Math.Min(100, Math.Max(use.GetValueOrDefault(pid), v));
        if (_memory != IntPtr.Zero)
            foreach (var (instance, value) in Array(_memory, 0))
                if (GpuInstance.Parse(instance) is { } g) mem[g.Pid] = mem.GetValueOrDefault(g.Pid) + (long)value;
        return (use, mem);
    }

    private static unsafe List<(string, double)> Array(IntPtr counter, double _)
    {
        var result = new List<(string, double)>();
        int size = 0, count = 0;
        int status = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble | PdhFmtNoCap100, ref size, ref count, IntPtr.Zero);
        if (status != PdhMoreData || size == 0) return result;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (PdhGetFormattedCounterArrayW(counter, PdhFmtDouble | PdhFmtNoCap100, ref size, ref count, buffer) != 0) return result;
            // PDH_FMT_COUNTERVALUE_ITEM_W: name pointer, then PDH_FMT_COUNTERVALUE { DWORD status; (pad); double value }.
            int itemSize = IntPtr.Size + 16;
            for (int i = 0; i < count; i++)
            {
                var item = buffer + i * itemSize;
                var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) ?? "";
                int cStatus = Marshal.ReadInt32(item + IntPtr.Size);
                double value = *(double*)(item + IntPtr.Size + 8);
                if (cStatus is 0 or 1) result.Add((name, value)); // PDH_CSTATUS_VALID_DATA / NEW_DATA
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return result;
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }

    private const int PdhFmtDouble = 0x00000200, PdhFmtNoCap100 = 0x00008000;
    private const int PdhMoreData = unchecked((int)0x800007D2);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhOpenQueryW(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")]
    private static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhGetFormattedCounterArrayW(IntPtr counter, int format, ref int size, ref int count, IntPtr items);
    [DllImport("pdh.dll")]
    private static extern int PdhCloseQuery(IntPtr query);
}

/// <summary>Reads a GPU counter instance name: "pid_1234_luid_0x0_0x1_phys_0_eng_0_engtype_3D".</summary>
public static class GpuInstance
{
    public static (int Pid, string EngineType)? Parse(string instance)
    {
        var parts = instance.Split('_');
        int i = Array.IndexOf(parts, "pid");
        if (i < 0 || i + 1 >= parts.Length || !int.TryParse(parts[i + 1], out var pid)) return null;
        int t = Array.IndexOf(parts, "engtype");
        return (pid, t >= 0 && t + 1 < parts.Length ? string.Join('_', parts[(t + 1)..]) : "");
    }
}

/// <summary>
/// Bytes read and written by every physical drive so far (IOCTL_DISK_PERFORMANCE, the counters behind Windows' disk counters), so
/// writes Windows can't put on any program (drivers, the file system) still show. Opens each drive with no access rights at all,
/// which needs no administrator rights and can't change anything.
/// </summary>
public sealed class DriveCounters
{
    public bool Available { get; private set; } = true;

    public (long? Reads, long? Writes) Read()
    {
        if (!Available) return (null, null);
        long reads = 0, writes = 0;
        int found = 0;
        for (int n = 0; n < 32; n++)
        {
            using var h = CreateFileW($@"\\.\PhysicalDrive{n}", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid) continue;
            var perf = new byte[88];
            if (!DeviceIoControl(h, IoctlDiskPerformance, IntPtr.Zero, 0, perf, perf.Length, out _, IntPtr.Zero)) continue;
            // DISK_PERFORMANCE: BytesRead (0), BytesWritten (8), ...
            reads += BitConverter.ToInt64(perf, 0);
            writes += BitConverter.ToInt64(perf, 8);
            found++;
        }
        if (found == 0) { Available = false; return (null, null); }
        return (reads, writes);
    }

    private const uint IoctlDiskPerformance = 0x00070020;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr overlapped);
}
