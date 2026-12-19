using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// What Drive Health (Ted, 2026-12-06) recommends for a drive. Unknown: the drive shared nothing it could be judged on.
/// Ordered best to worst so the worst of several findings is the largest value.
/// </summary>
public enum DriveOutlook { Unknown, Good, Watch, ReplaceSoon, ReplaceNow }

public static class DriveOutlookText
{
    public static string Name(DriveOutlook o) => o switch
    {
        DriveOutlook.Good => "Good",
        DriveOutlook.Watch => "Keep an Eye on It",
        DriveOutlook.ReplaceSoon => "Replace Soon",
        DriveOutlook.ReplaceNow => "Replace Now",
        _ => "Not Shared",
    };

    /// <summary>good, warn or bad: the chip colors the other check pages use.</summary>
    public static string Tone(DriveOutlook o) => o switch
    {
        DriveOutlook.Good => "good",
        DriveOutlook.Watch => "warn",
        DriveOutlook.ReplaceSoon or DriveOutlook.ReplaceNow => "bad",
        _ => "",
    };

    public static string Summary(DriveOutlook o) => o switch
    {
        DriveOutlook.Good => "Nothing points to a problem. Keep a backup anyway: about a quarter of drives fail without any warning.",
        DriveOutlook.Watch => "The drive works, but something is worth watching. Check it again in a few weeks and keep a backup.",
        DriveOutlook.ReplaceSoon => "Signs of wear or damage are showing. Back up its files and plan to replace it in the next few weeks.",
        DriveOutlook.ReplaceNow => "This drive is failing or about to. Copy anything you need off it now and replace it.",
        _ => "The drive didn't share its health through Windows (common for USB enclosures and some RAID setups).",
    };

    public static bool RecommendsReplacing(DriveOutlook o) => o is DriveOutlook.ReplaceSoon or DriveOutlook.ReplaceNow;
}

/// <summary>
/// One self-monitoring attribute of an ATA (SATA) drive: its number, plain name, the drive's normalized Current and Worst
/// values (higher is better, usually 100 or 200 when new), the maker's Threshold (Current at or below it means the drive
/// considers that part failed) and the Raw count. <see cref="PreFailure"/> attributes predict failure; the rest track age.
/// </summary>
public sealed record SmartAttribute(int Id, int Current, int Worst, int Threshold, long Raw, bool PreFailure)
{
    public string IdText => Id.ToString(CultureInfo.InvariantCulture) + " (" + Id.ToString("X2", CultureInfo.InvariantCulture) + ")";
    public string Name => SmartAttributes.Name(Id);
    public string Meaning => SmartAttributes.Meaning(Id);

    /// <summary>The raw value as people read it: temperatures keep only their low byte (the rest holds the lowest and highest).</summary>
    public long Value => SmartAttributes.IsTemperature(Id) ? Raw & 0xFF : Raw;

    public string ValueText => Value.ToString("N0", CultureInfo.CurrentCulture) + (SmartAttributes.IsTemperature(Id) ? " °C" : "");

    /// <summary>The drive itself says this part failed: Current fell to its threshold (a threshold of 0 never trips).</summary>
    public bool PastThreshold => Threshold > 0 && Current > 0 && Current <= Threshold;

    public DriveOutlook Status => SmartAttributes.Judge(this);
    public string StatusName => Status == DriveOutlook.Unknown ? "" : DriveOutlookText.Name(Status);
    public bool HasStatus => Status != DriveOutlook.Unknown;
    public string Tone => DriveOutlookText.Tone(Status);
    public string TypeName => PreFailure ? "Predicts Failure" : "Age and Use";
}

/// <summary>Reading the 512-byte self-monitoring data sector and threshold sector ATA drives return.</summary>
public static class SmartAttributes
{
    /// <summary>
    /// The attributes Drive Health weighs most, from large public studies of drives in data centers: replaced sectors (5),
    /// errors reported to the computer (187), command timeouts (188), sectors waiting to be replaced (197) and sectors the
    /// drive couldn't read (198). About three quarters of drives that failed had at least one of them above zero, against
    /// about 4% of drives that kept working.
    /// </summary>
    public static readonly int[] KeyIds = [5, 187, 188, 197, 198];

    private static readonly Dictionary<int, (string Name, string Meaning)> Known = new()
    {
        [1] = ("Read Error Rate", "How often reads needed the drive's error correction. Makers count it differently; large raw numbers are normal on many drives."),
        [2] = ("Throughput Performance", "The drive's own measure of its speed."),
        [3] = ("Spin-Up Time", "How long the platters take to reach full speed."),
        [4] = ("Start/Stop Count", "How many times the platters started spinning."),
        [5] = ("Replaced Sectors", "Worn sectors the drive moved to spare ones. A few can happen; a number that keeps growing means the surface is wearing out."),
        [7] = ("Seek Error Rate", "Errors moving the heads. Makers count it differently; large raw numbers are normal on many drives."),
        [8] = ("Seek Time Performance", "The drive's own measure of how fast its heads move."),
        [9] = ("Power-On Hours", "Hours the drive has been powered on in its life."),
        [10] = ("Spin Retry Count", "Times the platters needed a second try to spin up. Above zero can mean a motor or power problem."),
        [11] = ("Calibration Retry Count", "Times head calibration needed another try."),
        [12] = ("Power Cycle Count", "Times the drive was turned on."),
        [13] = ("Soft Read Error Rate", "Read errors the drive corrected."),
        [22] = ("Helium Level", "Helium left inside a sealed drive (100 is full)."),
        [160] = ("Uncorrectable Sector Count", "Sectors that couldn't be read."),
        [161] = ("Valid Spare Blocks", "Spare flash blocks left."),
        [163] = ("Initial Bad Blocks", "Bad flash blocks from the factory."),
        [164] = ("Total Erase Count", "Flash erases in the drive's life."),
        [165] = ("Maximum Erase Count", "The most-erased flash block's count."),
        [166] = ("Minimum Erase Count", "The least-erased flash block's count."),
        [167] = ("Average Erase Count", "The average flash block's erase count."),
        [168] = ("Maximum Rated Erase Count", "How many erases the flash is rated for."),
        [169] = ("Life Left", "Percent of the flash's rated life left."),
        [170] = ("Spare Blocks Left", "Spare flash blocks still available to replace worn ones."),
        [171] = ("Program Fail Count", "Times writing to flash failed."),
        [172] = ("Erase Fail Count", "Times erasing flash failed."),
        [173] = ("Wear Leveling Count", "How evenly the flash is worn, or the average erase count, depending on the maker."),
        [174] = ("Unexpected Power Loss", "Times power was cut without a proper shutdown."),
        [175] = ("Program Fail Count (Chip)", "Times writing to a flash chip failed."),
        [176] = ("Erase Fail Count (Chip)", "Times erasing a flash chip failed."),
        [177] = ("Wear Range Delta", "How evenly the flash is worn."),
        [179] = ("Used Spare Blocks", "Spare flash blocks already used to replace worn ones."),
        [180] = ("Unused Spare Blocks", "Spare flash blocks still available."),
        [181] = ("Program Fail Count", "Times writing to flash failed."),
        [182] = ("Erase Fail Count", "Times erasing flash failed."),
        [183] = ("Runtime Bad Blocks", "Blocks found bad while in use."),
        [184] = ("End-to-End Errors", "Data damaged between the drive's memory and its storage. Above zero is serious."),
        [187] = ("Reported Uncorrectable Errors", "Reads the drive couldn't fix even with error correction. Above zero means data was lost somewhere."),
        [188] = ("Command Timeouts", "Commands the drive didn't finish in time. A loose cable or power problem can also cause these."),
        [189] = ("High Fly Writes", "Writes made while a head flew too high."),
        [190] = ("Airflow Temperature", "Temperature of the air inside the drive."),
        [191] = ("Shock Events", "Knocks and drops the drive noticed."),
        [192] = ("Unsafe Shutdowns", "Times power was cut while the drive was busy."),
        [193] = ("Load Cycle Count", "Times the heads parked and unparked."),
        [194] = ("Temperature", "The drive's temperature now."),
        [195] = ("Hardware ECC Recovered", "Errors fixed by the drive's error correction. Makers count it differently."),
        [196] = ("Reallocation Events", "Times the drive moved data off a worn sector."),
        [197] = ("Pending Sectors", "Sectors that couldn't be read and wait to be replaced. Above zero means some data may already be unreadable."),
        [198] = ("Uncorrectable Sectors", "Sectors the drive's own scan couldn't read. Above zero means the surface is damaged."),
        [199] = ("Interface CRC Errors", "Data damaged on its way through the cable. Usually a loose or poor cable, not the drive."),
        [200] = ("Write Error Rate", "Errors while writing."),
        [201] = ("Soft Read Error Rate", "Read errors the drive corrected."),
        [202] = ("Data Address Mark Errors", "Errors finding data on the surface, or percent of life used on some SSDs."),
        [220] = ("Disk Shift", "How far the platters shifted, usually from a knock."),
        [222] = ("Loaded Hours", "Hours the heads were over the platters."),
        [223] = ("Load Retry Count", "Times loading the heads needed another try."),
        [224] = ("Load Friction", "Friction when loading the heads."),
        [225] = ("Load/Unload Cycle Count", "Times the heads loaded and unloaded."),
        [226] = ("Load-In Time", "How long loading the heads takes."),
        [230] = ("Head Amplitude", "Head signal strength, or life used on some SSDs."),
        [231] = ("Life Left", "Percent of rated life left (SSDs), or temperature on some drives."),
        [232] = ("Endurance Remaining", "Percent of rated life or spare blocks left."),
        [233] = ("Media Wearout Indicator", "Flash wear: 100 when new, counting down."),
        [234] = ("Average Erase Count", "The average flash block's erase count."),
        [235] = ("Good Block Count", "Usable flash blocks."),
        [240] = ("Head Flying Hours", "Hours the heads spent reading and writing."),
        [241] = ("Total Data Written", "Everything written in the drive's life, in the maker's units (often 512-byte sectors)."),
        [242] = ("Total Data Read", "Everything read in the drive's life, in the maker's units (often 512-byte sectors)."),
        [254] = ("Free Fall Protection", "Times the drive parked its heads because it was falling."),
    };

    public static string Name(int id) => Known.TryGetValue(id, out var k) ? k.Name : "Maker's Own Value";
    public static string Meaning(int id) => Known.TryGetValue(id, out var k) ? k.Meaning : "A value only the drive's maker documents.";
    public static bool IsTemperature(int id) => id is 190 or 194;

    /// <summary>
    /// The attribute table: a 2-byte version, then 30 entries of 12 bytes (id, 2 flag bytes, current, worst, 6 raw bytes,
    /// reserved). Thresholds come from the threshold sector (same 30 slots: id, threshold, 10 reserved). Raw values keep 48 bits.
    /// </summary>
    public static List<SmartAttribute> Parse(byte[]? data, byte[]? thresholds)
    {
        var list = new List<SmartAttribute>();
        if (data is null) return list;
        var limits = new Dictionary<int, int>();
        if (thresholds is not null)
            for (int at = 2; at + 12 <= thresholds.Length && at < 2 + 30 * 12; at += 12)
                if (thresholds[at] != 0) limits[thresholds[at]] = thresholds[at + 1];
        for (int at = 2; at + 12 <= data.Length && at < 2 + 30 * 12; at += 12)
        {
            int id = data[at];
            if (id == 0 || list.Any(a => a.Id == id)) continue;
            int flags = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 1, 2));
            long raw = 0;
            for (int b = 5; b >= 0; b--) raw = (raw << 8) | data[at + 5 + b];
            list.Add(new SmartAttribute(id, data[at + 3], data[at + 4], limits.GetValueOrDefault(id), raw, (flags & 1) != 0));
        }
        return list.OrderBy(a => a.Id).ToList();
    }

    /// <summary>
    /// One attribute's own status. Past its threshold: Replace Now for a failure-predicting attribute, Watch for an age one.
    /// Pending (197) and uncorrectable (198) sectors above zero: Replace Soon. Replaced sectors (5), reported uncorrectable
    /// errors (187), command timeouts (188), end-to-end errors (184), spin retries (10) and cable errors (199) above zero:
    /// Watch. Everything else: Good (Unknown for values the maker alone documents, which are shown but not judged).
    /// </summary>
    public static DriveOutlook Judge(SmartAttribute a)
    {
        if (a.PastThreshold) return a.PreFailure ? DriveOutlook.ReplaceNow : DriveOutlook.Watch;
        long low = a.Raw & 0xFFFFFFFF; // some makers keep other counts in the top two bytes
        return a.Id switch
        {
            197 or 198 when low > 0 => DriveOutlook.ReplaceSoon,
            184 when low > 0 => DriveOutlook.ReplaceSoon,
            5 or 187 or 188 or 10 or 199 when low > 0 => DriveOutlook.Watch,
            _ => Known.ContainsKey(a.Id) ? DriveOutlook.Good : DriveOutlook.Unknown,
        };
    }

    /// <summary>The low 32 bits of an attribute's raw value (null when the drive doesn't have it).</summary>
    public static long? Raw(IReadOnlyList<SmartAttribute> list, int id) =>
        list.FirstOrDefault(a => a.Id == id) is { } a ? a.Raw & 0xFFFFFFFF : null;

    /// <summary>
    /// The drive's last self-test, from byte 363 of the data sector: the top 4 bits are the result (0 passed, 1 stopped, 2
    /// interrupted, 3-8 failed, 15 running) and the low 4 bits, while running, the tenths of the test still to go.
    /// </summary>
    public static SelfTestState SelfTest(byte[]? data)
    {
        if (data is null || data.Length < 364) return new SelfTestState(SelfTestResult.Unknown, null);
        int b = data[363], status = b >> 4;
        return status switch
        {
            0 => new(SelfTestResult.Passed, null),
            1 => new(SelfTestResult.Stopped, null),
            2 => new(SelfTestResult.Interrupted, null),
            3 or 4 or 5 or 6 or 7 or 8 => new(SelfTestResult.Failed, null, status),
            15 => new(SelfTestResult.Running, Math.Clamp(100 - (b & 0x0F) * 10, 0, 100)),
            _ => new(SelfTestResult.Unknown, null),
        };
    }

    /// <summary>Minutes the drive says its short (byte 372) and extended (373, or the word at 375 when 373 is 255) tests take.</summary>
    public static (int? Short, int? Extended) SelfTestMinutes(byte[]? data)
    {
        if (data is null || data.Length < 377) return (null, null);
        int? shortMin = data[372] is > 0 and var s ? s : null;
        int ext = data[373] == 0xFF ? BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(375, 2)) : data[373];
        return (shortMin, ext > 0 ? ext : null);
    }
}

public enum SelfTestResult { Unknown, Passed, Running, Stopped, Interrupted, Failed }

/// <summary>A drive's self-test: its result, and how far a running one is.</summary>
public sealed record SelfTestState(SelfTestResult Result, int? Percent, int FailureCode = 0)
{
    public string Text => Result switch
    {
        SelfTestResult.Passed => "Passed",
        SelfTestResult.Running => $"Running ({Percent ?? 0}% done)",
        SelfTestResult.Stopped => "Stopped Before It Finished",
        SelfTestResult.Interrupted => "Interrupted by a Restart",
        SelfTestResult.Failed => FailureCode switch
        {
            5 => "Failed (Electrical Part)",
            6 => "Failed (Head Movement)",
            7 => "Failed (Couldn't Read Part of the Surface)",
            8 => "Failed (Likely Physical Damage)",
            _ => "Failed",
        },
        _ => "Not Run or Not Shared",
    };
}

/// <summary>
/// An NVMe drive's health log (log page 2, 512 bytes). Counts are 128-bit in the drive; anything past a long is capped.
/// Data units are 1,000 sectors of 512 bytes.
/// </summary>
public sealed record NvmeHealth
{
    /// <summary>Bit 0 spare below threshold, 1 temperature, 2 reliability degraded, 3 read-only, 4 volatile backup failed, 5 persistent memory read-only.</summary>
    public int CriticalWarning { get; init; }
    public int? TemperatureC { get; init; }
    public int AvailableSpare { get; init; }
    public int SpareThreshold { get; init; }
    public int PercentUsed { get; init; }
    public long DataReadBytes { get; init; }
    public long DataWrittenBytes { get; init; }
    public long PowerCycles { get; init; }
    public long PowerOnHours { get; init; }
    public long UnsafeShutdowns { get; init; }
    public long MediaErrors { get; init; }
    public long ErrorLogEntries { get; init; }
    public long WarningTempMinutes { get; init; }
    public long CriticalTempMinutes { get; init; }
    public long ControllerBusyMinutes { get; init; }

    public static NvmeHealth? Parse(ReadOnlySpan<byte> log)
    {
        if (log.Length < 200) return null;
        static long Big(ReadOnlySpan<byte> s)
        {
            var v = BinaryPrimitives.ReadUInt128LittleEndian(s[..16]);
            return v > (UInt128)long.MaxValue ? long.MaxValue : (long)v;
        }
        static long Units(long units) => units > long.MaxValue / 512_000 ? long.MaxValue : units * 512_000;
        int kelvin = BinaryPrimitives.ReadUInt16LittleEndian(log[1..3]);
        return new NvmeHealth
        {
            CriticalWarning = log[0],
            TemperatureC = kelvin is > 200 and < 500 ? kelvin - 273 : null,
            AvailableSpare = log[3],
            SpareThreshold = log[4],
            PercentUsed = log[5],
            DataReadBytes = Units(Big(log[32..])),
            DataWrittenBytes = Units(Big(log[48..])),
            ControllerBusyMinutes = Big(log[96..]),
            PowerCycles = Big(log[112..]),
            PowerOnHours = Big(log[128..]),
            UnsafeShutdowns = Big(log[144..]),
            MediaErrors = Big(log[160..]),
            ErrorLogEntries = Big(log[176..]),
            WarningTempMinutes = BinaryPrimitives.ReadUInt32LittleEndian(log[192..196]),
            CriticalTempMinutes = BinaryPrimitives.ReadUInt32LittleEndian(log[196..200]),
        };
    }

    public IEnumerable<string> CriticalWarnings()
    {
        if ((CriticalWarning & 1) != 0) yield return "Spare space has fallen below the drive's own safe level";
        if ((CriticalWarning & 2) != 0) yield return "Temperature is outside its safe range";
        if ((CriticalWarning & 4) != 0) yield return "The drive reports its reliability has degraded";
        if ((CriticalWarning & 8) != 0) yield return "The drive has switched itself to read-only to protect your data";
        if ((CriticalWarning & 16) != 0) yield return "The drive's power-loss backup has failed";
        if ((CriticalWarning & 32) != 0) yield return "Part of the drive's memory has become read-only";
    }
}

/// <summary>
/// Everything Drive Health learned about one drive in one check: who made it, what it is, how old and worn it is, its
/// self-monitoring values, and what Drive Health recommends. Saved to the drive's history so later checks can see trends.
/// Null values weren't shared.
/// </summary>
public sealed record DriveHealthSnapshot
{
    public DateTime When { get; init; }
    public int Disk { get; init; }
    public string Model { get; init; } = "";
    public string Make { get; init; } = "";
    public string Serial { get; init; } = "";
    public string Firmware { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Bus { get; init; } = "";
    public long Size { get; init; }
    public string Letters { get; init; } = "";
    public string Health { get; init; } = "";
    public bool? PredictsFailure { get; init; }
    public long? PowerOnHours { get; init; }
    public long? PowerCycles { get; init; }
    public int? TemperatureC { get; init; }
    public int? TemperatureMaxC { get; init; }
    public int? WearPercent { get; init; }
    public int? AvailableSpare { get; init; }
    public int? SpareThreshold { get; init; }
    public long? Reallocated { get; init; }
    public long? Pending { get; init; }
    public long? Uncorrectable { get; init; }
    public long? ReportedUncorrectable { get; init; }
    public long? CommandTimeouts { get; init; }
    public long? CableErrors { get; init; }
    public long? MediaErrors { get; init; }
    public long? UnsafeShutdowns { get; init; }
    public long? UncorrectedErrors { get; init; }
    public long? DataWrittenBytes { get; init; }
    public long? DataReadBytes { get; init; }
    public int? NvmeCriticalWarning { get; init; }
    public string SelfTest { get; init; } = "";
    public int LoggedErrors { get; init; }
    public string Surface { get; init; } = "";
    public int UnreadableAreas { get; init; }
    public int SlowAreas { get; init; }
    public DriveOutlook Outlook { get; init; }
    public List<string> Reasons { get; init; } = [];
    public string Estimate { get; init; } = "";
    /// <summary>The normalized Current value of the attributes that have a failure threshold, by id (for the forecast).</summary>
    public Dictionary<int, int>? Normalized { get; init; }
    /// <summary>Those attributes' thresholds, by id.</summary>
    public Dictionary<int, int>? Limits { get; init; }
    /// <summary>Errors the drive logged in its own error log over its whole life (ATA summary error log or NVMe error log).</summary>
    public long? DriveErrorCount { get; init; }
    /// <summary>Where the drive, its self-tests or the surface test found blocks it couldn't read.</summary>
    public List<BadBlock>? BadBlocks { get; init; }
    /// <summary>The hash of the line before this one in the drive's log, and this line's own hash (tamper evidence).</summary>
    public string? Prev { get; init; }
    public string? Hash { get; init; }
    /// <summary>Not kept in the history file (it's in the report).</summary>
    [JsonIgnore] public IReadOnlyList<SmartAttribute> Attributes { get; init; } = [];
    [JsonIgnore] public NvmeHealth? Nvme { get; init; }

    [JsonIgnore] public string Name => $"Disk {Disk}: {Model}";
    [JsonIgnore] public string OutlookName => DriveOutlookText.Name(Outlook);
    [JsonIgnore] public string Tone => DriveOutlookText.Tone(Outlook);
    [JsonIgnore] public string SizeText => Size > 0 ? Util.ByteSize.Format(Size) : "";
    [JsonIgnore] public string PowerOnText => PowerOnHours is { } h ? DriveHealthAdvisor.HoursText(h) : "";
    [JsonIgnore] public string TemperatureText => TemperatureC is { } t ? $"{t} °C" : "";
    [JsonIgnore] public string WearText => WearPercent is { } w ? $"{w}%" : "";
    [JsonIgnore] public string WhenText => When.ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);
    public override string ToString() => WhenText;
    [JsonIgnore] public string ReasonsText => Reasons.Count == 0 ? DriveOutlookText.Summary(Outlook) : string.Join("\n", Reasons.Select(r => "•  " + r));
}

/// <summary>
/// Drive Health's judgment and life estimate. Rules, not guesswork: the drive's and Windows' own failure flags, the
/// attributes large public drive studies tie to failure, NVMe critical warnings and spare space, wear, heat, logged
/// errors, the surface test, and how those numbers moved since earlier checks of the same drive.
/// </summary>
public static class DriveHealthAdvisor
{
    /// <summary>Hard drives past this many powered-on hours (about 5 years non-stop) fail noticeably more often.</summary>
    public const long OldHardDriveHours = 5 * 8766;

    public static string HoursText(long hours)
    {
        var years = hours / 8766.0;
        var h = hours.ToString("N0", CultureInfo.CurrentCulture) + " h";
        return years >= 0.1 ? h + string.Create(CultureInfo.CurrentCulture, $" ({years:0.0} years)") : h;
    }

    /// <summary>Judges a snapshot, given the drive's earlier snapshots (oldest first). Returns the outlook and reasons, worst first.</summary>
    public static (DriveOutlook Outlook, List<string> Reasons) Judge(DriveHealthSnapshot s, IReadOnlyList<DriveHealthSnapshot> history)
    {
        var found = new List<(DriveOutlook Level, string Text)>();
        void Add(DriveOutlook level, string text) => found.Add((level, text));
        string N(long n) => n.ToString("N0", CultureInfo.CurrentCulture);
        string Plural(long n, string one, string many) => n == 1 ? one : many;
        bool hdd = s.Kind == MediaKindText.Name(MediaKind.HardDrive);

        if (s.PredictsFailure == true) Add(DriveOutlook.ReplaceNow, "The drive's own self-monitoring predicts it will fail.");
        if (s.Health == "Unhealthy") Add(DriveOutlook.ReplaceNow, "Windows reports this drive as Unhealthy.");
        else if (s.Health == "Warning") Add(DriveOutlook.ReplaceSoon, "Windows reports a warning for this drive.");

        if (s.NvmeCriticalWarning is { } cw and > 0)
            foreach (var w in new NvmeHealth { CriticalWarning = cw }.CriticalWarnings())
                Add((cw & 0b101101) != 0 ? DriveOutlook.ReplaceNow : DriveOutlook.Watch, w + ".");
        if (s.AvailableSpare is { } spare && s.SpareThreshold is { } st and > 0 && spare > st && spare <= st * 2)
            Add(DriveOutlook.ReplaceSoon, $"Only {spare}% of its spare space is left (the drive's own safe level is {st}%).");

        foreach (var a in s.Attributes.Where(a => a.PastThreshold))
            Add(a.PreFailure ? DriveOutlook.ReplaceNow : DriveOutlook.Watch,
                $"{a.Name} has reached the maker's failure threshold ({a.Current}, threshold {a.Threshold}).");

        if (s.Pending > 0) Add(DriveOutlook.ReplaceSoon, $"{N(s.Pending.Value)} {Plural(s.Pending.Value, "sector is", "sectors are")} waiting to be replaced because {Plural(s.Pending.Value, "it", "they")} couldn't be read.");
        if (s.Uncorrectable > 0) Add(DriveOutlook.ReplaceSoon, $"The drive's own scan found {N(s.Uncorrectable.Value)} {Plural(s.Uncorrectable.Value, "sector", "sectors")} it couldn't read.");
        if (s.MediaErrors > 0) Add(DriveOutlook.ReplaceSoon, $"The drive counted {N(s.MediaErrors.Value)} data integrity {Plural(s.MediaErrors.Value, "error", "errors")} it couldn't fix.");
        if (s.Pending > 0 && s.Uncorrectable > 0 && s.Reallocated > 0)
            Add(DriveOutlook.ReplaceNow, "Replaced, pending and unreadable sectors together: the surface is failing.");

        // Trends since earlier checks of the same drive.
        var previous = history.Where(h => h.When < s.When).ToList();
        if (previous.Count > 0)
        {
            var first = previous[0];
            if (s.Reallocated is { } r && first.Reallocated is { } r0 && r > r0)
                Add(r - r0 >= 50 ? DriveOutlook.ReplaceNow : DriveOutlook.ReplaceSoon,
                    $"Replaced sectors grew from {N(r0)} to {N(r)} since {first.When:d MMM yyyy}. A growing count is one of the strongest signs a drive is failing.");
            if (s.Pending is { } p && first.Pending is { } p0 && p > p0 && p0 > 0)
                Add(DriveOutlook.ReplaceSoon, $"Pending sectors grew from {N(p0)} to {N(p)} since {first.When:d MMM yyyy}.");
            if (s.MediaErrors is { } m && first.MediaErrors is { } m0 && m > m0)
                Add(DriveOutlook.ReplaceSoon, $"Data integrity errors grew from {N(m0)} to {N(m)} since {first.When:d MMM yyyy}.");
            var last = previous[^1];
            if (s.DriveErrorCount is { } de && last.DriveErrorCount is { } de0 && de > de0)
                Add(DriveOutlook.Watch, $"The drive logged {N(de - de0)} new {Plural(de - de0, "error", "errors")} in its own error log since {last.When:d MMM yyyy}.");
            if (s.ReportedUncorrectable is { } ru && last.ReportedUncorrectable is { } ru0 && ru > ru0)
                Add(DriveOutlook.ReplaceSoon, $"Reads it couldn't correct grew from {N(ru0)} to {N(ru)} since {last.When:d MMM yyyy}.");
        }
        if (s.BadBlocks?.Count(b => b.Source != "Surface Test") is int own and > 0)
            Add(DriveOutlook.Watch, $"The drive's own logs name {own} {Plural(own, "block", "blocks")} it couldn't read (see Bad Blocks).");

        if (s.Reallocated > 0 && !found.Any(f => f.Text.StartsWith("Replaced sectors grew", StringComparison.Ordinal)))
            Add(DriveOutlook.Watch, $"{N(s.Reallocated.Value)} worn {Plural(s.Reallocated.Value, "sector was", "sectors were")} already replaced with spares. Watch whether this grows.");
        if (s.ReportedUncorrectable > 0) Add(DriveOutlook.Watch, $"The drive reported {N(s.ReportedUncorrectable.Value)} {Plural(s.ReportedUncorrectable.Value, "read", "reads")} it couldn't correct.");
        if (s.UncorrectedErrors > 0) Add(DriveOutlook.Watch, $"Windows counted {N(s.UncorrectedErrors.Value)} read or write {Plural(s.UncorrectedErrors.Value, "error", "errors")} the drive couldn't correct.");
        if (s.CommandTimeouts > 0) Add(DriveOutlook.Watch, $"{N(s.CommandTimeouts.Value)} {Plural(s.CommandTimeouts.Value, "command", "commands")} timed out. Check the cable and power connection too.");
        if (s.CableErrors > 0) Add(DriveOutlook.Watch, $"{N(s.CableErrors.Value)} {Plural(s.CableErrors.Value, "transfer was", "transfers were")} damaged in the cable. Reseat or replace the data cable; this is rarely the drive itself.");

        if (s.WearPercent >= 100) Add(DriveOutlook.ReplaceSoon, $"It has used up its rated life ({s.WearPercent}% worn). Many drives keep working past this, but the maker no longer promises it.");
        else if (s.WearPercent >= 90) Add(DriveOutlook.ReplaceSoon, $"{s.WearPercent}% of its rated life is used up.");
        else if (s.WearPercent >= 70) Add(DriveOutlook.Watch, $"{s.WearPercent}% of its rated life is used up.");

        int hot = hdd ? 55 : 70;
        if (s.TemperatureC >= hot) Add(DriveOutlook.Watch, $"It's running hot ({s.TemperatureC} °C). Heat shortens a drive's life; check its airflow.");
        if (hdd && s.PowerOnHours > OldHardDriveHours)
            Add(DriveOutlook.Watch, $"It has been powered on for {HoursText(s.PowerOnHours.Value)}. Hard drives this old fail more often, even when every value looks fine.");

        if (s.SelfTest.StartsWith("Failed", StringComparison.Ordinal)) Add(DriveOutlook.ReplaceNow, $"The drive's own self-test failed: {s.SelfTest}.");
        if (s.UnreadableAreas > 0) Add(DriveOutlook.ReplaceNow, $"The surface test found {s.UnreadableAreas} unreadable {Plural(s.UnreadableAreas, "area", "areas")}.");
        if (s.SlowAreas > 0) Add(DriveOutlook.Watch, $"The surface test found {s.SlowAreas} unusually slow {Plural(s.SlowAreas, "area", "areas")}, where the drive had to retry.");
        if (s.LoggedErrors > 0) Add(DriveOutlook.Watch, $"Windows logged {s.LoggedErrors} disk {Plural(s.LoggedErrors, "error", "errors")} for it in the last {DriveHealthCheck.EventDays} days.");

        bool shared = s.Health is "Healthy" or "Warning" or "Unhealthy" || s.Attributes.Count > 0 || s.NvmeCriticalWarning is not null
                      || s.WearPercent is not null || s.PowerOnHours is not null || s.Surface.Length > 0;
        var outlook = found.Count > 0 ? found.Max(f => f.Level) : shared ? DriveOutlook.Good : DriveOutlook.Unknown;
        return (outlook, found.OrderByDescending(f => f.Level).Select(f => f.Text).Distinct().ToList());
    }

    /// <summary>
    /// How long the drive may last, as honestly as the numbers allow. SSDs: the pace at which its rated life is being used
    /// (between this and an earlier check at least two weeks back, otherwise its whole powered-on life). Hard drives: no
    /// date can be given from these values; their age and any growing damage say more.
    /// </summary>
    public static string Estimate(DriveHealthSnapshot s, IReadOnlyList<DriveHealthSnapshot> history)
    {
        if (s.Outlook == DriveOutlook.ReplaceNow) return "";
        if (s.WearPercent is { } wear and < 100)
        {
            var earlier = history.Where(h => h.WearPercent is not null && (s.When - h.When).TotalDays >= 14).FirstOrDefault();
            if (earlier is { WearPercent: { } w0 } && wear > w0)
            {
                double perDay = (wear - w0) / (s.When - earlier.When).TotalDays;
                return $"At the pace since {earlier.When:d MMM yyyy}, its rated life runs out in about {Span((100 - wear) / perDay)}. "
                       + "Rated life isn't a failure date; most drives keep working well past it.";
            }
            if (wear > 0 && s.PowerOnHours is { } hours and > 0)
            {
                double moreHours = hours * (100.0 - wear) / wear;
                return $"At the same use, its rated life runs out after about {((long)moreHours).ToString("N0", CultureInfo.CurrentCulture)} more powered-on hours "
                       + string.Create(CultureInfo.CurrentCulture, $"({moreHours / 8766:0.0} years if it ran non-stop). ")
                       + "Check again in a few weeks for an estimate in months or years.";
            }
            if (wear == 0) return "Less than 1% of its rated life is used.";
        }
        if (s.Kind == MediaKindText.Name(MediaKind.HardDrive))
            return s.PowerOnHours is { } h
                ? $"Hard drives give no countdown. It's {HoursText(h)} old by powered-on time; most hard drives last 4 to 6 years of normal use. Check it monthly so changes show up early."
                : "Hard drives give no countdown. Check it monthly so changes show up early.";
        return "";
    }

    private static string Span(double days)
    {
        if (days > 365 * 2) return string.Create(CultureInfo.CurrentCulture, $"{days / 365.25:0} years");
        if (days > 60) return string.Create(CultureInfo.CurrentCulture, $"{days / 30.4:0} months");
        return string.Create(CultureInfo.CurrentCulture, $"{Math.Max(1, days):0} days");
    }
}

/// <summary>
/// Each drive's log (Ted, 2026-12-06): a folder per drive under the protected Drive Health log folder, holding History.jsonl
/// (one line per check, oldest first) and Reports\ (a copy of every report). Every line carries the previous line's hash
/// and its own, so a changed or removed line shows up when the log is checked. On Windows the folder only lets accounts add
/// to it (<see cref="DriveHealthLog"/>); deleting or rewriting it means changing its permissions first.
/// </summary>
public static class DriveHealthHistory
{
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter() } };
    public const string FileName = "History.jsonl";

    /// <summary>A folder name for a drive that stays the same as long as its model and serial do (and never contains a path character).</summary>
    public static string Key(string model, string serial)
    {
        var raw = (model.Trim() + " " + (serial.Trim().Length > 0 ? serial.Trim() : "No Serial")).Trim();
        var clean = new string(raw.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' ? c : '_').ToArray()).Trim('.', ' ');
        return clean.Length > 100 ? clean[..100] : clean.Length == 0 ? "Drive" : clean;
    }

    public static string FolderOf(string root, string model, string serial) => Path.Combine(root, Key(model, serial));
    public static string FileOf(string root, DriveHealthSnapshot s) => Path.Combine(FolderOf(root, s.Model, s.Serial), FileName);

    /// <summary>The line as stored: <paramref name="prev"/> chained in and the line's own SHA-256 (over the line with Hash empty).</summary>
    public static string Line(DriveHealthSnapshot s, string? prev = null)
    {
        var body = JsonSerializer.Serialize(s with { Prev = prev ?? "", Hash = null }, Json);
        return body[..^1] + ",\"Hash\":\"" + HashOf(body) + "\"}";
    }

    /// <summary>The line without its trailing Hash field, as it was hashed; null when it doesn't end in one.</summary>
    private static string? Body(string line)
    {
        var m = System.Text.RegularExpressions.Regex.Match(line.TrimEnd(), "^(.*),\"Hash\":\"([0-9a-f]{64})\"}$");
        return m.Success ? m.Groups[1].Value + "}" : null;
    }

    private static string HashOf(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    /// <summary>Adds a check to the drive's log, chained to the last line.</summary>
    public static void Append(string root, DriveHealthSnapshot s)
    {
        var path = FileOf(root, s);
        DriveHealthLog.EnsureFolder(Path.GetDirectoryName(path)!);
        string? prev = null;
        if (File.Exists(path))
            prev = File.ReadLines(path).Where(l => !string.IsNullOrWhiteSpace(l)).Select(TryRead).LastOrDefault(x => x is not null)?.Hash;
        DriveHealthLog.AppendText(path, Line(s, prev) + "\n");
    }

    /// <summary>Every earlier check of this drive, oldest first; lines that don't read are skipped.</summary>
    public static List<DriveHealthSnapshot> Load(string root, string model, string serial)
    {
        var path = Path.Combine(FolderOf(root, model, serial), FileName);
        if (!File.Exists(path)) return [];
        return Parse(File.ReadAllLines(path));
    }

    private static DriveHealthSnapshot? TryRead(string line)
    {
        try { return JsonSerializer.Deserialize<DriveHealthSnapshot>(line, Json); }
        catch (JsonException) { return null; }
    }

    public static List<DriveHealthSnapshot> Parse(IEnumerable<string> lines) =>
        lines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(TryRead).OfType<DriveHealthSnapshot>().OrderBy(s => s.When).ToList();

    /// <summary>
    /// Checks a log's chain: every line must hash to its own Hash and name the line before it. Returns how many lines were
    /// checked and, when something was changed, removed or added out of order, a sentence saying where.
    /// </summary>
    public static (int Lines, string? Problem) Verify(IEnumerable<string> lines)
    {
        string prev = "";
        int n = 0;
        foreach (var line in lines.Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            n++;
            var s = TryRead(line);
            if (s is null) return (n, $"Line {n} of the log can't be read: it was changed.");
            if (s.Hash is null) return (n, $"Line {n} has no check mark: it was added by hand or by an older version.");
            if ((s.Prev ?? "") != prev) return (n, $"A line before line {n} was removed or changed.");
            if (Body(line) is not { } body || HashOf(body) != s.Hash) return (n, $"Line {n} was changed after it was written.");
            prev = s.Hash;
        }
        return (n, null);
    }

    /// <summary>Copies an older version's history file (Reports\Drive Health\History\&lt;key&gt;.jsonl) into the log once.</summary>
    public static int Import(string oldFolder, string root)
    {
        if (!Directory.Exists(oldFolder)) return 0;
        int count = 0;
        foreach (var file in Directory.EnumerateFiles(oldFolder, "*.jsonl"))
        {
            var lines = Parse(File.ReadAllLines(file));
            if (lines.Count == 0) continue;
            var target = FileOf(root, lines[0]);
            if (File.Exists(target)) continue;
            foreach (var s in lines) { Append(root, s with { Prev = null, Hash = null }); count++; }
        }
        return count;
    }
}

/// <summary>
/// Drive Health's report files: a text file and a self-contained HTML page (no scripts, nothing remote) with the
/// recommendation, every detail the drive shared, its self-monitoring values and its history.
/// </summary>
public static class DriveHealthReportFile
{
    public static string FileName(DriveHealthSnapshot s, string extension) =>
        $"{DriveHealthHistory.Key(s.Model, s.Serial)} {s.When:yyyy-MM-dd HHmmss}{extension}";

    /// <summary>The facts in report order: name and value, skipping what the drive didn't share.</summary>
    public static List<(string Name, string Value)> Facts(DriveHealthSnapshot s)
    {
        var list = new List<(string, string)>();
        void Add(string name, string? value) { if (!string.IsNullOrWhiteSpace(value)) list.Add((name, value)); }
        string? Num(long? n) => n?.ToString("N0", CultureInfo.CurrentCulture);
        string? Bytes(long? b) => b is { } v and > 0 ? Util.ByteSize.Format(v) : null;
        Add("Disk", s.Disk.ToString(CultureInfo.InvariantCulture));
        Add("Model", s.Model);
        Add("Make", s.Make);
        Add("Serial Number", s.Serial);
        Add("Firmware", s.Firmware);
        Add("Type", s.Kind);
        Add("Connection", s.Bus);
        Add("Size", s.SizeText);
        Add("Drive Letters", s.Letters);
        Add("Windows Health", s.Health);
        Add("Drive Predicts Failure", s.PredictsFailure is { } p ? (p ? "Yes" : "No") : null);
        Add("Powered On", s.PowerOnText);
        Add("Times Turned On", Num(s.PowerCycles));
        Add("Temperature", s.TemperatureText + (s.TemperatureMaxC is { } m && m > (s.TemperatureC ?? 0) ? $" (highest {m} °C)" : ""));
        Add("Rated Life Used", s.WearText);
        Add("Spare Space Left", s.AvailableSpare is { } a ? $"{a}%" + (s.SpareThreshold is { } t ? $" (safe level {t}%)" : "") : null);
        Add("Replaced Sectors", Num(s.Reallocated));
        Add("Pending Sectors", Num(s.Pending));
        Add("Unreadable Sectors", Num(s.Uncorrectable));
        Add("Reported Uncorrectable Errors", Num(s.ReportedUncorrectable));
        Add("Command Timeouts", Num(s.CommandTimeouts));
        Add("Cable Errors", Num(s.CableErrors));
        Add("Data Integrity Errors", Num(s.MediaErrors));
        Add("Uncorrected Errors (Windows)", Num(s.UncorrectedErrors));
        Add("Unsafe Shutdowns", Num(s.UnsafeShutdowns));
        Add("Data Written", Bytes(s.DataWrittenBytes));
        Add("Data Read", Bytes(s.DataReadBytes));
        Add("Self-Test", s.SelfTest);
        Add("Surface Test", s.Surface);
        Add($"Logged Disk Errors ({DriveHealthCheck.EventDays} Days)", s.LoggedErrors.ToString(CultureInfo.CurrentCulture));
        Add("Drive's Own Error Log", Num(s.DriveErrorCount) is { } de ? de + " in its life" : null);
        Add("Bad Blocks Found", s.BadBlocks is { Count: > 0 } bb ? bb.Count.ToString(CultureInfo.CurrentCulture) : null);
        return list;
    }

    public static string Text(DriveHealthSnapshot s, IReadOnlyList<DriveHealthSnapshot> history, string appName)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{appName} Drive Health Report");
        sb.AppendLine($"Checked {s.When:yyyy-MM-dd HH:mm}");
        sb.AppendLine();
        sb.AppendLine($"{s.Name} ({s.SizeText} {s.Kind})".Replace(" )", ")", StringComparison.Ordinal));
        sb.AppendLine($"Recommendation: {s.OutlookName}");
        sb.AppendLine(DriveOutlookText.Summary(s.Outlook));
        if (s.Estimate.Length > 0) sb.AppendLine(s.Estimate);
        if (s.Reasons.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Why");
            foreach (var r in s.Reasons) sb.AppendLine("- " + r);
        }
        sb.AppendLine();
        sb.AppendLine("Details");
        foreach (var (n, v) in Facts(s)) sb.AppendLine($"  {n}: {v}");
        var prevCheck = history.Where(h => h.When < s.When).OrderBy(h => h.When).LastOrDefault();
        if (prevCheck is not null)
        {
            sb.AppendLine();
            sb.AppendLine($"Changes Since the Last Check ({prevCheck.WhenText})");
            sb.AppendLine("  " + DriveHealthChanges.Summary(prevCheck, s));
            foreach (var c in DriveHealthChanges.Compare(prevCheck, s)) sb.AppendLine($"  {c.Name}: {c.Before} -> {c.After} ({c.Change})");
        }
        var forecast = DriveHealthForecast.Forecast(s, history);
        sb.AppendLine();
        sb.AppendLine($"Failure Forecast: {forecast.RiskName}");
        sb.AppendLine("  " + forecast.RiskText);
        foreach (var l in forecast.Lines) sb.AppendLine("  - " + l);
        if (s.BadBlocks is { Count: > 0 } bad)
        {
            sb.AppendLine();
            sb.AppendLine("Bad Blocks");
            foreach (var b in bad) sb.AppendLine($"  {b.Source}: {b.Where}, {b.What}" + (b.Hour is null ? "" : $", at {b.HourText} powered on"));
        }
        if (s.Nvme is { } nv)
        {
            sb.AppendLine();
            sb.AppendLine("NVMe Health Log");
            foreach (var (n, v) in NvmeLines(nv)) sb.AppendLine($"  {n}: {v}");
        }
        if (s.Attributes.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Self-Monitoring Values (ID, Name, Current, Worst, Threshold, Raw, Status)");
            foreach (var a in s.Attributes)
                sb.AppendLine($"  {a.Id,3}  {a.Name,-30} {a.Current,3} {a.Worst,3} {a.Threshold,3}  {a.ValueText,-16} {a.StatusName}");
        }
        if (history.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("History");
            foreach (var h in history.Append(s).DistinctBy(h => h.When))
                sb.AppendLine($"  {h.WhenText}  {h.OutlookName,-18} {HistoryNumbers(h)}");
        }
        sb.AppendLine();
        sb.AppendLine("No tool can give an exact failure date; about a quarter of drives fail without warning. Keep a backup of anything you'd miss.");
        return sb.ToString();
    }

    public static List<(string Name, string Value)> NvmeLines(NvmeHealth n)
    {
        string Num(long v) => v.ToString("N0", CultureInfo.CurrentCulture);
        var list = new List<(string, string)>
        {
            ("Critical Warnings", n.CriticalWarning == 0 ? "None" : string.Join("; ", n.CriticalWarnings())),
            ("Rated Life Used", $"{n.PercentUsed}%"),
            ("Spare Space Left", $"{n.AvailableSpare}% (safe level {n.SpareThreshold}%)"),
            ("Data Integrity Errors", Num(n.MediaErrors)),
            ("Error Log Entries", Num(n.ErrorLogEntries)),
            ("Unsafe Shutdowns", Num(n.UnsafeShutdowns)),
            ("Times Turned On", Num(n.PowerCycles)),
            ("Powered On", DriveHealthAdvisor.HoursText(n.PowerOnHours)),
            ("Busy Time", Num(n.ControllerBusyMinutes) + " min"),
            ("Minutes Above Warning Temperature", Num(n.WarningTempMinutes)),
            ("Minutes Above Critical Temperature", Num(n.CriticalTempMinutes)),
        };
        if (n.TemperatureC is { } t) list.Insert(1, ("Temperature", $"{t} °C"));
        return list;
    }

    private static string HistoryNumbers(DriveHealthSnapshot h)
    {
        var parts = new List<string>();
        if (h.PowerOnHours is { } p) parts.Add($"{p:N0} h");
        if (h.WearPercent is { } w) parts.Add($"wear {w}%");
        if (h.TemperatureC is { } t) parts.Add($"{t} °C");
        if (h.Reallocated is { } r) parts.Add($"replaced {r:N0}");
        if (h.Pending is { } pe) parts.Add($"pending {pe:N0}");
        if (h.MediaErrors is { } m) parts.Add($"integrity errors {m:N0}");
        return string.Join(", ", parts);
    }

    public static string Html(DriveHealthSnapshot s, IReadOnlyList<DriveHealthSnapshot> history, string appName, ReportStyle style)
    {
        static string E(string x) => WebUtility.HtmlEncode(x);
        static string Color(string c) => System.Text.RegularExpressions.Regex.IsMatch(c, "^#[0-9A-Fa-f]{6}$") ? c : "inherit";
        var font = new string(style.Font.Where(ch => char.IsLetterOrDigit(ch) || ch is ' ' or ',' or '-').ToArray());
        var title = $"{appName} Drive Health Report";
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n")
          .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
          .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">\n")
          .Append("<title>").Append(E(title + " - " + s.Name)).Append("</title>\n<style>\n")
          .Append(":root{--bg:").Append(Color(style.Background)).Append(";--surface:").Append(Color(style.Surface))
          .Append(";--text:").Append(Color(style.Text)).Append(";--muted:").Append(Color(style.Muted))
          .Append(";--line:").Append(Color(style.Line)).Append(";--accent:").Append(Color(style.Accent))
          .Append(";--accent-text:").Append(Color(style.AccentText)).Append("}\n")
          .Append("*{box-sizing:border-box}\nbody{margin:0;background:var(--bg);color:var(--text);font:15px/1.5 ").Append(font).Append(",'Segoe UI',system-ui,sans-serif}\n")
          .Append("main{max-width:960px;margin:0 auto;padding:32px 20px 48px}\n")
          .Append("header{border-bottom:3px solid var(--accent);padding-bottom:16px;margin-bottom:20px}\n")
          .Append("h1{font-size:28px;margin:0 0 4px}\n.meta{color:var(--muted);margin:0}\n")
          .Append("section{background:var(--surface);border:1px solid var(--line);border-radius:10px;padding:18px 20px;margin:0 0 18px;break-inside:avoid}\n")
          .Append("h2{font-size:19px;margin:0 0 10px;color:var(--accent-text)}\n")
          .Append(".verdict{font-size:24px;font-weight:bold;border-left:6px solid var(--accent);padding-left:12px;margin:0 0 8px}\n")
          .Append("table{width:100%;border-collapse:collapse}\nth,td{text-align:left;vertical-align:top;padding:6px 8px 6px 0;border-top:1px solid var(--line)}\n")
          .Append("tr:first-child th,tr:first-child td{border-top:0}\nth{font-weight:normal;color:var(--muted)}\n")
          .Append(".facts th{width:34%}\n.num{text-align:right;font-variant-numeric:tabular-nums}\n")
          .Append("ul{margin:8px 0 0;padding-left:20px}\nfooter{color:var(--muted);font-size:13px;margin-top:28px}\n")
          .Append("</style>\n</head>\n<body>\n<main>\n<header>\n<h1>").Append(E(title)).Append("</h1>\n<p class=\"meta\">")
          .Append(E($"{s.Name} · {s.SizeText} {s.Kind} · checked {s.When:dddd, d MMMM yyyy, HH:mm}")).Append("</p>\n</header>\n");

        sb.Append("<section>\n<h2>Recommendation</h2>\n<p class=\"verdict\">").Append(E(s.OutlookName)).Append("</p>\n<p>")
          .Append(E(DriveOutlookText.Summary(s.Outlook))).Append("</p>\n");
        if (s.Estimate.Length > 0) sb.Append("<p>").Append(E(s.Estimate)).Append("</p>\n");
        if (s.Reasons.Count > 0)
        {
            sb.Append("<ul>");
            foreach (var r in s.Reasons) sb.Append("<li>").Append(E(r)).Append("</li>");
            sb.Append("</ul>\n");
        }
        sb.Append("</section>\n");

        var prevCheck = history.Where(h => h.When < s.When).OrderBy(h => h.When).LastOrDefault();
        if (prevCheck is not null)
        {
            sb.Append("<section>\n<h2>").Append(E($"Changes Since the Last Check ({prevCheck.WhenText})")).Append("</h2>\n<p>")
              .Append(E(DriveHealthChanges.Summary(prevCheck, s))).Append("</p>\n");
            var changes = DriveHealthChanges.Compare(prevCheck, s);
            if (changes.Count > 0)
            {
                sb.Append("<table>\n<tr><th>Value</th><th class=\"num\">Last Check</th><th class=\"num\">Now</th><th class=\"num\">Change</th></tr>\n");
                foreach (var c in changes)
                    sb.Append("<tr><td>").Append(c.Worse ? "<strong>" : "").Append(E(c.Name)).Append(c.Worse ? "</strong>" : "").Append("</td><td class=\"num\">")
                      .Append(E(c.Before)).Append("</td><td class=\"num\">").Append(E(c.After)).Append("</td><td class=\"num\">").Append(E(c.Change)).Append("</td></tr>\n");
                sb.Append("</table>\n");
            }
            sb.Append("</section>\n");
        }
        var forecast = DriveHealthForecast.Forecast(s, history);
        sb.Append("<section>\n<h2>Failure Forecast</h2>\n<p class=\"verdict\">").Append(E(forecast.RiskName)).Append("</p>\n<p>").Append(E(forecast.RiskText)).Append("</p>\n");
        if (forecast.Lines.Count > 0)
        {
            sb.Append("<ul>");
            foreach (var l in forecast.Lines) sb.Append("<li>").Append(E(l)).Append("</li>");
            sb.Append("</ul>\n");
        }
        sb.Append("</section>\n");
        if (s.BadBlocks is { Count: > 0 } bad)
        {
            sb.Append("<section>\n<h2>Bad Blocks</h2>\n<table>\n<tr><th>Found By</th><th>Where</th><th>What</th><th>When</th></tr>\n");
            foreach (var b in bad)
                sb.Append("<tr><td>").Append(E(b.Source)).Append("</td><td>").Append(E(b.Where)).Append("</td><td>").Append(E(b.What)).Append("</td><td>")
                  .Append(E(b.Hour is null ? "" : b.HourText + " powered on")).Append("</td></tr>\n");
            sb.Append("</table>\n</section>\n");
        }

        sb.Append("<section>\n<h2>Drive Details</h2>\n<table class=\"facts\">\n");
        foreach (var (n, v) in Facts(s)) sb.Append("<tr><th>").Append(E(n)).Append("</th><td>").Append(E(v)).Append("</td></tr>\n");
        sb.Append("</table>\n</section>\n");

        if (s.Nvme is { } nv)
        {
            sb.Append("<section>\n<h2>NVMe Health Log</h2>\n<table class=\"facts\">\n");
            foreach (var (n, v) in NvmeLines(nv)) sb.Append("<tr><th>").Append(E(n)).Append("</th><td>").Append(E(v)).Append("</td></tr>\n");
            sb.Append("</table>\n</section>\n");
        }

        if (s.Attributes.Count > 0)
        {
            sb.Append("<section>\n<h2>Self-Monitoring Values</h2>\n<table>\n<tr><th>ID</th><th>Name</th><th class=\"num\">Current</th><th class=\"num\">Worst</th><th class=\"num\">Threshold</th><th class=\"num\">Raw</th><th>Status</th></tr>\n");
            foreach (var a in s.Attributes)
                sb.Append("<tr><td>").Append(a.Id).Append("</td><td title=\"").Append(E(a.Meaning)).Append("\">").Append(E(a.Name))
                  .Append("</td><td class=\"num\">").Append(a.Current).Append("</td><td class=\"num\">").Append(a.Worst)
                  .Append("</td><td class=\"num\">").Append(a.Threshold).Append("</td><td class=\"num\">").Append(E(a.ValueText))
                  .Append("</td><td>").Append(E(a.StatusName)).Append("</td></tr>\n");
            sb.Append("</table>\n</section>\n");
        }

        var all = history.Append(s).DistinctBy(h => h.When).ToList();
        if (all.Count > 1)
        {
            sb.Append("<section>\n<h2>History</h2>\n<table>\n<tr><th>Checked</th><th>Recommendation</th><th>Values</th></tr>\n");
            foreach (var h in all)
                sb.Append("<tr><td>").Append(E(h.WhenText)).Append("</td><td>").Append(E(h.OutlookName)).Append("</td><td>").Append(E(HistoryNumbers(h))).Append("</td></tr>\n");
            sb.Append("</table>\n</section>\n");
        }

        sb.Append("<footer>No tool can give an exact failure date; about a quarter of drives fail without warning. Keep a backup of anything you'd miss. Made on this PC by ")
          .Append(E(appName)).Append("; nothing was sent anywhere.</footer>\n</main>\n</body>\n</html>\n");
        return sb.ToString();
    }
}
