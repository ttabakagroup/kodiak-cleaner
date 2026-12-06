using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// Reads Drive Health's snapshot of each physical disk from Windows: the storage stack (model, serial, type, size), the
/// storage classes (maker, firmware, health, reliability counters), the ATA self-monitoring sectors from root\wmi, the NVMe
/// health log through IOCTL_STORAGE_QUERY_PROPERTY, and the disk errors Windows logged. Queries only; nothing is written.
/// Most values need administrator rights; USB enclosures often share none.
/// </summary>
[SupportedOSPlatform("windows")]
public static class DriveHealthReader
{
    /// <summary>Every physical disk, in disk order. The event log is read once and shared.</summary>
    public static List<DriveHealthSnapshot> ReadAll(bool administrator, DateTime when, CancellationToken ct = default)
    {
        var xml = IntegrityCheck.QueryEvents(IntegrityCheck.DriveEventQueryArgs(DriveHealthCheck.EventDays));
        var volumes = SafeVolumes();
        var list = new List<DriveHealthSnapshot>();
        foreach (var d in DriveMedia.ListDisks())
        {
            ct.ThrowIfCancellationRequested();
            list.Add(Read(d, administrator, when, xml, volumes));
        }
        return list;
    }

    public static DriveHealthSnapshot? ReadOne(int number, bool administrator, DateTime when)
    {
        if (DriveMedia.ReadDisk(number) is not { } d) return null;
        var xml = IntegrityCheck.QueryEvents(IntegrityCheck.DriveEventQueryArgs(DriveHealthCheck.EventDays));
        return Read(d, administrator, when, xml, SafeVolumes());
    }

    private static List<VolumeOnDisk> SafeVolumes()
    {
        try { return DriveMedia.ListVolumes(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private static DriveHealthSnapshot Read(DiskMedia d, bool administrator, DateTime when, string? eventsXml, List<VolumeOnDisk> volumes)
    {
        var letters = volumes.Where(v => v.Disks.Contains(d.Number)).SelectMany(v => v.Paths)
            .Where(p => p.Length <= 3).Select(p => p.TrimEnd('\\')).Distinct().OrderBy(p => p).ToList();
        var wipe = new WipeDisk(d.Number, d.Model, d.Serial, d.Size, d.Kind, d.Removable, letters, null);
        DriveDetailsInfo quick;
        try { quick = DriveDetails.ReadQuick(wipe, administrator); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { quick = new DriveDetailsInfo(wipe); }
        DriveHealthReport report;
        try { report = DriveHealthCheck.ReadReport(d.Number); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { report = new DriveHealthReport(); }

        var (data, thresholds) = ReadAtaSectors(d.Number);
        var attributes = SmartAttributes.Parse(data, thresholds);
        NvmeHealth? nvme = d.BusType == DriveMedia.BusNvme ? ReadNvmeHealth(d.Number) : null;
        var events = eventsXml is null ? [] : IntegrityCheck.ParseDriveEvents(eventsXml, d.Number);
        long? Attr(int id) => SmartAttributes.Raw(attributes, id);
        var tempAttr = attributes.FirstOrDefault(a => a.Id == 194) ?? attributes.FirstOrDefault(a => a.Id == 190);
        int? attrTemp = tempAttr is { Value: > 0 and < 150 } ? (int)tempAttr.Value : null;
        int? temp = report.TemperatureC ?? nvme?.TemperatureC ?? attrTemp;
        int? wear = report.WearPercent ?? nvme?.PercentUsed;
        var selfTest = data is null ? "" : SmartAttributes.SelfTest(data) is { Result: not SelfTestResult.Unknown } st ? st.Text : "";

        // Where the drive itself says blocks couldn't be read (Ted, 2026-12-06): its error log and self-test log (ATA, administrator
        // only) or the NVMe error information log.
        var bad = new List<BadBlock>();
        long? driveErrors = null;
        if (attributes.Count > 0 && administrator)
        {
            var (total, unreadable) = DriveLogs.ErrorLog(DriveSelfTest.ReadLog(d.Number, 0x01));
            driveErrors = total;
            bad.AddRange(unreadable);
            foreach (var e in DriveLogs.SelfTests(DriveSelfTest.ReadLog(d.Number, 0x06)).Where(e => e.FailingLba is not null))
                bad.Add(new BadBlock($"{e.Test} Self-Test", e.FailingLba!.Value, e.Result, e.Hours));
        }
        if (nvme is not null)
        {
            driveErrors = nvme.ErrorLogEntries;
            bad.AddRange(DriveLogs.NvmeErrors(ReadNvmeErrorLog(d.Number)));
        }
        var limits = attributes.Where(a => a.Threshold > 0).ToDictionary(a => a.Id, a => a.Threshold);
        var normalized = attributes.Where(a => a.Threshold > 0).ToDictionary(a => a.Id, a => a.Current);

        return new DriveHealthSnapshot
        {
            When = when,
            Disk = d.Number,
            Model = d.Model,
            Make = quick.Manufacturer ?? DriveDetails.MakeFromModel(d.Model)?.Replace(" (from the model name)", "", StringComparison.Ordinal) ?? "",
            Serial = d.Serial,
            Firmware = quick.Firmware ?? "",
            Kind = d.KindName,
            Bus = DriveDetails.BusName(quick.BusType ?? d.BusType),
            Size = d.Size,
            Letters = string.Join(", ", letters),
            Health = report.HealthStatus is null ? "" : report.HealthName,
            PredictsFailure = report.PredictsFailure,
            PowerOnHours = report.PowerOnHours ?? nvme?.PowerOnHours ?? Attr(9),
            PowerCycles = nvme?.PowerCycles ?? Attr(12),
            TemperatureC = temp,
            TemperatureMaxC = report.TemperatureMaxC,
            WearPercent = wear,
            AvailableSpare = nvme?.AvailableSpare,
            SpareThreshold = nvme?.SpareThreshold,
            Reallocated = Attr(5),
            Pending = Attr(197),
            Uncorrectable = Attr(198),
            ReportedUncorrectable = Attr(187),
            CommandTimeouts = Attr(188),
            CableErrors = Attr(199),
            MediaErrors = nvme?.MediaErrors,
            UnsafeShutdowns = nvme?.UnsafeShutdowns ?? Attr(192) ?? Attr(174),
            UncorrectedErrors = report.UncorrectedErrors,
            DataWrittenBytes = nvme?.DataWrittenBytes,
            DataReadBytes = nvme?.DataReadBytes,
            NvmeCriticalWarning = nvme?.CriticalWarning,
            SelfTest = selfTest,
            LoggedErrors = events.Sum(e => e.Count),
            Attributes = attributes,
            Nvme = nvme,
            DriveErrorCount = driveErrors,
            BadBlocks = bad.Count > 0 ? bad.DistinctBy(b => (b.Source, b.Lba)).ToList() : null,
            Limits = limits.Count > 0 ? limits : null,
            Normalized = normalized.Count > 0 ? normalized : null,
        };
    }

    /// <summary>
    /// The ATA self-monitoring data and threshold sectors Windows' disk driver shares in root\wmi (administrator only),
    /// matched to the disk by Win32_DiskDrive's PNPDeviceID, which the instance name starts with.
    /// </summary>
    public static (byte[]? Data, byte[]? Thresholds) ReadAtaSectors(int number)
    {
        var pnp = SystemDetails.Query($"SELECT PNPDeviceID FROM Win32_DiskDrive WHERE Index = {number}")
            .Select(r => SystemDetails.Text(r, "PNPDeviceID")).FirstOrDefault(p => p is not null);
        if (pnp is null) return (null, null);
        bool Mine(Dictionary<string, object?> r) => SystemDetails.Text(r, "InstanceName")?.StartsWith(pnp, StringComparison.OrdinalIgnoreCase) == true;
        var data = SystemDetails.Query("SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictData", @"root\wmi")
            .FirstOrDefault(Mine)?.GetValueOrDefault("VendorSpecific") as byte[];
        var limits = SystemDetails.Query("SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictThresholds", @"root\wmi")
            .FirstOrDefault(Mine)?.GetValueOrDefault("VendorSpecific") as byte[];
        return (data, limits);
    }

    /// <summary>
    /// The NVMe health log (log page 2) through STORAGE_PROPERTY_QUERY with StorageDeviceProtocolSpecificProperty (50),
    /// ProtocolTypeNvme (3), NVMeDataTypeLogPage (2). Only asks; tries the device first, then the adapter (51). Null when
    /// Windows won't answer (some USB NVMe enclosures, older drivers).
    /// </summary>
    public static NvmeHealth? ReadNvmeHealth(int number)
    {
        using var h = DriveMedia.Native.Open($@"\\.\PhysicalDrive{number}", 0);
        if (h.IsInvalid) return null;
        foreach (var property in new[] { 50, 51 })
            if (NvmeLog(h, property, 2, 512) is { } log && NvmeHealth.Parse(log) is { } health) return health;
        return null;
    }

    /// <summary>The NVMe error information log (log page 1), the newest 16 entries of 64 bytes. Only asks.</summary>
    public static byte[]? ReadNvmeErrorLog(int number)
    {
        using var h = DriveMedia.Native.Open($@"\\.\PhysicalDrive{number}", 0);
        if (h.IsInvalid) return null;
        return NvmeLog(h, 50, 1, 64 * 16) ?? NvmeLog(h, 51, 1, 64 * 16);
    }

    internal static byte[]? NvmeLog(SafeFileHandle h, int propertyId, int logId, int length)
    {
        const int Header = 8, Specific = 40;
        var buffer = new byte[Header + Specific + length];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, propertyId);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(4), 0);        // PropertyStandardQuery
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(8), 3);        // ProtocolTypeNvme
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(12), 2);       // NVMeDataTypeLogPage
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(16), logId);   // log page
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(20), 0);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(24), Specific); // ProtocolDataOffset
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(28), length);   // ProtocolDataLength
        if (!DriveMedia.Native.DeviceIoControl(h, DriveMedia.Native.IoctlStorageQueryProperty, buffer, buffer.Length, buffer, buffer.Length, out var got, IntPtr.Zero))
            return null;
        int offset = Header + BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(24));
        int size = BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(28));
        if (offset <= Header || size <= 0 || got < offset + Math.Min(size, length)) return null;
        return buffer.AsSpan(offset, Math.Min(size, length)).ToArray();
    }
}

/// <summary>
/// Starts and stops an ATA drive's own self-test (SMART EXECUTE OFFLINE IMMEDIATE through SMART_SEND_DRIVE_COMMAND). The
/// drive tests itself: a short test (about 2 minutes) checks its electronics, heads and a sample of the surface; an
/// extended test reads the whole surface (hours on a large hard drive). Self-tests only read; the drive keeps working and
/// your files aren't touched. NVMe drives and most USB enclosures don't take this command through Windows. Also reads the
/// drive's own error and self-test logs, which Windows only hands over on the same kind of handle.
/// </summary>
[SupportedOSPlatform("windows")]
public static class DriveSelfTest
{
    private const uint SmartSendDriveCommand = 0x7C084;

    /// <summary>The 32-byte SENDCMDINPARAMS (plus 1 buffer byte) for SMART subcommand 0xD4 with the given test number.</summary>
    public static byte[] Command(byte test)
    {
        var b = new byte[33];
        // cBufferSize (4) = 0, then IDEREGS: Features, SectorCount, SectorNumber, CylLow, CylHigh, DriveHead, Command, Reserved.
        b[4] = 0xD4;          // EXECUTE OFFLINE IMMEDIATE
        b[5] = 0;
        b[6] = test;          // 1 short, 2 extended, 0x7F abort
        b[7] = 0x4F;          // SMART signature
        b[8] = 0xC2;
        b[9] = 0xA0;
        b[10] = 0xB0;         // SMART command
        return b;
    }

    public static bool Start(int number, bool extended) => Send(number, extended ? (byte)2 : (byte)1);

    public static bool Stop(int number) => Send(number, 0x7F);

    private static bool Send(int number, byte test)
    {
        using var h = DriveMedia.Native.Open($@"\\.\PhysicalDrive{number}", DriveMedia.Native.GenericRead | DriveMedia.Native.GenericWrite);
        if (h.IsInvalid) return false;
        var input = Command(test);
        var output = new byte[16 + 512];
        return DriveMedia.Native.DeviceIoControl(h, SmartSendDriveCommand, input, input.Length, output, output.Length, out _, IntPtr.Zero)
               && output[4] == 0; // DRIVERSTATUS.bDriverError
    }

    /// <summary>
    /// Reads one of the drive's own logs (SMART READ LOG, subcommand 0xD5, through SMART_RCV_DRIVE_DATA): 0x01 the summary error
    /// log, 0x06 the self-test log. A read; Windows only accepts the request on a handle opened for reading and writing, which is
    /// why it lives here beside the self-test. Null when the drive or its enclosure doesn't answer.
    /// </summary>
    public static byte[]? ReadLog(int number, byte address)
    {
        using var h = DriveMedia.Native.Open($@"\\.\PhysicalDrive{number}", DriveMedia.Native.GenericRead | DriveMedia.Native.GenericWrite);
        if (h.IsInvalid) return null;
        var input = LogCommand(address);
        var output = new byte[16 + 512];
        return DriveMedia.Native.DeviceIoControl(h, SmartRcvDriveData, input, input.Length, output, output.Length, out var got, IntPtr.Zero)
               && output[4] == 0 && got >= 16 + 512 ? output[16..] : null;
    }

    private const uint SmartRcvDriveData = 0x7C088;

    /// <summary>SENDCMDINPARAMS for SMART READ LOG of one 512-byte sector at <paramref name="address"/>.</summary>
    public static byte[] LogCommand(byte address)
    {
        var b = new byte[33];
        BinaryPrimitives.WriteInt32LittleEndian(b, 512); // cBufferSize
        b[4] = 0xD5;      // READ LOG
        b[5] = 1;         // one sector
        b[6] = address;   // log address
        b[7] = 0x4F;
        b[8] = 0xC2;
        b[9] = 0xA0;
        b[10] = 0xB0;
        return b;
    }

    /// <summary>The self-test state and the drive's own time estimates, from the data sector.</summary>
    public static (SelfTestState State, int? ShortMinutes, int? ExtendedMinutes) Read(int number)
    {
        var (data, _) = DriveHealthReader.ReadAtaSectors(number);
        var (s, e) = SmartAttributes.SelfTestMinutes(data);
        return (SmartAttributes.SelfTest(data), s, e);
    }
}
