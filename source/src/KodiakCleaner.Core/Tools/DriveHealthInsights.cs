using System.Buffers.Binary;
using System.Globalization;

namespace KodiakCleaner.Core.Tools;

/// <summary>A spot on the drive that couldn't be read: who found it (the drive's error log, a self-test, the surface test), where and when.</summary>
public sealed record BadBlock(string Source, long Lba, string What, long? Hour = null, long Length = 0)
{
    /// <summary>"Sector 1,234,567 (at 602.8 MB)". Offsets assume 512-byte sectors, which is how drives number them.</summary>
    public string Where => $"Sector {Lba.ToString("N0", CultureInfo.CurrentCulture)} (at {Util.ByteSize.Format(Lba * 512)})"
                           + (Length > 0 ? $", {Util.ByteSize.Format(Length)}" : "");
    public string HourText => Hour is { } h ? DriveHealthAdvisor.HoursText(h) : "";
}

/// <summary>One entry of an ATA drive's own self-test log.</summary>
public sealed record SelfTestLogEntry(string Test, int Status, long Hours, long? FailingLba)
{
    public bool Failed => Status is >= 3 and <= 8;
    public string Result => new SelfTestState(Status switch
    {
        0 => SelfTestResult.Passed, 1 => SelfTestResult.Stopped, 2 => SelfTestResult.Interrupted, 15 => SelfTestResult.Running,
        >= 3 and <= 8 => SelfTestResult.Failed, _ => SelfTestResult.Unknown,
    }, null, Status).Text;
}

/// <summary>
/// The logs drives keep about themselves (read-only): ATA self-test log (log 6) and summary error log (log 1), and the NVMe
/// error information log (log page 1). These are where the drive's own firmware says "this block couldn't be read".
/// </summary>
public static class DriveLogs
{
    /// <summary>ATA self-test log: a 2-byte revision, then 21 entries of 24 bytes (test, status, hours, checkpoint, failing LBA).</summary>
    public static List<SelfTestLogEntry> SelfTests(byte[]? log)
    {
        var list = new List<SelfTestLogEntry>();
        if (log is null || log.Length < 506) return list;
        for (int i = 0; i < 21; i++)
        {
            int at = 2 + i * 24;
            if (log.AsSpan(at, 24).IndexOfAnyExcept((byte)0) < 0) continue;
            int status = log[at + 1] >> 4;
            long lba = BinaryPrimitives.ReadUInt32LittleEndian(log.AsSpan(at + 5, 4)) & 0x0FFFFFFF;
            string test = log[at] switch
            {
                1 or 0x81 => "Short",
                2 or 0x82 => "Extended",
                3 or 0x83 => "Conveyance",
                _ => "Other",
            };
            bool failed = status is >= 3 and <= 8;
            list.Add(new SelfTestLogEntry(test, status, BinaryPrimitives.ReadUInt16LittleEndian(log.AsSpan(at + 2, 2)),
                failed && lba is not 0 and not 0x0FFFFFFF ? lba : null));
        }
        return list.OrderByDescending(e => e.Hours).ToList();
    }

    /// <summary>
    /// ATA summary error log: the drive's lifetime error count (bytes 452-453) and its last five errors (90 bytes each from
    /// byte 2; the error itself at +60: error register, LBA bytes, device, and the power-on hour at +88). Errors with the
    /// "uncorrectable" bit are blocks the drive couldn't read.
    /// </summary>
    public static (long Total, List<BadBlock> Unreadable) ErrorLog(byte[]? log)
    {
        if (log is null || log.Length < 454) return (0, []);
        long total = BinaryPrimitives.ReadUInt16LittleEndian(log.AsSpan(452, 2));
        var list = new List<BadBlock>();
        for (int i = 0; i < 5; i++)
        {
            int at = 2 + i * 90;
            if (log.AsSpan(at, 90).IndexOfAnyExcept((byte)0) < 0) continue;
            int e = at + 60;
            byte error = log[e + 1];
            long lba = ((long)(log[e + 6] & 0x0F) << 24) | ((long)log[e + 5] << 16) | ((long)log[e + 4] << 8) | log[e + 3];
            long hour = BinaryPrimitives.ReadUInt16LittleEndian(log.AsSpan(e + 28, 2));
            if ((error & 0x40) != 0) list.Add(new BadBlock("Drive's Error Log", lba, "Couldn't Be Read", hour));
        }
        return (total, list);
    }

    /// <summary>NVMe error information log: 64-byte entries (error count, queue, command, status, LBA at +16). Media errors (status type 2) with an LBA are bad blocks.</summary>
    public static List<BadBlock> NvmeErrors(byte[]? log)
    {
        var list = new List<BadBlock>();
        if (log is null) return list;
        for (int at = 0; at + 64 <= log.Length; at += 64)
        {
            if (BinaryPrimitives.ReadUInt64LittleEndian(log.AsSpan(at, 8)) == 0) continue;
            int status = BinaryPrimitives.ReadUInt16LittleEndian(log.AsSpan(at + 12, 2));
            int code = (status >> 1) & 0xFF, type = (status >> 9) & 0x7;
            ulong lba = BinaryPrimitives.ReadUInt64LittleEndian(log.AsSpan(at + 16, 8));
            if (type != 2 || lba == ulong.MaxValue || lba > long.MaxValue / 512) continue;
            string what = code switch
            {
                0x80 => "Write Failed",
                0x81 => "Couldn't Be Read",
                0x82 or 0x83 or 0x84 => "Data Check Failed",
                0x85 => "Compare Failed",
                0x87 => "Never Written",
                _ => "Media Error",
            };
            if (!list.Any(b => b.Lba == (long)lba)) list.Add(new BadBlock("Drive's Error Log", (long)lba, what));
        }
        return list;
    }

    /// <summary>The surface test's unreadable areas as bad blocks.</summary>
    public static List<BadBlock> FromScan(IEnumerable<DriveRange> unreadable) =>
        unreadable.Select(r => new BadBlock("Surface Test", r.Start / 512, "Couldn't Be Read", null, r.Length)).ToList();
}

/// <summary>One value that changed between two checks.</summary>
public sealed record DriveChange(string Name, string Before, string After, string Change, bool Worse)
{
    public string Tone => Worse ? "bad" : "";
}

/// <summary>
/// Compares two checks of the same drive (Ted, 2026-12-06: "there are now this many more errors"): every error count, wear,
/// spare space, temperature, age and bad blocks, with a one-line summary.
/// </summary>
public static class DriveHealthChanges
{
    private static readonly (string Name, Func<DriveHealthSnapshot, long?> Get, bool Error)[] Counters =
    [
        ("Replaced Sectors", s => s.Reallocated, true),
        ("Pending Sectors", s => s.Pending, true),
        ("Unreadable Sectors", s => s.Uncorrectable, true),
        ("Reported Uncorrectable Errors", s => s.ReportedUncorrectable, true),
        ("Data Integrity Errors", s => s.MediaErrors, true),
        ("Uncorrected Errors (Windows)", s => s.UncorrectedErrors, true),
        ("Drive's Error Log", s => s.DriveErrorCount, true),
        ("Command Timeouts", s => s.CommandTimeouts, true),
        ("Cable Errors", s => s.CableErrors, true),
        ("Bad Blocks Found", s => s.BadBlocks?.Count, true),
        ("Rated Life Used (%)", s => s.WearPercent, true),
        ("Unsafe Shutdowns", s => s.UnsafeShutdowns, false),
        ("Times Turned On", s => s.PowerCycles, false),
        ("Powered On (h)", s => s.PowerOnHours, false),
    ];

    /// <summary>The errors counted together for "N more errors": everything above marked as an error except wear.</summary>
    public static long Errors(DriveHealthSnapshot s) =>
        Counters.Where(c => c.Error && c.Name != "Rated Life Used (%)" && c.Name != "Bad Blocks Found").Sum(c => c.Get(s) ?? 0);

    public static List<DriveChange> Compare(DriveHealthSnapshot before, DriveHealthSnapshot after)
    {
        string N(long v) => v.ToString("N0", CultureInfo.CurrentCulture);
        var list = new List<DriveChange>();
        foreach (var (name, get, error) in Counters)
        {
            if (get(before) is not { } b || get(after) is not { } a || a == b) continue;
            list.Add(new DriveChange(name, N(b), N(a), (a > b ? "+" : "") + N(a - b), error && a > b));
        }
        if (before.AvailableSpare is { } sb && after.AvailableSpare is { } sa && sa != sb)
            list.Add(new DriveChange("Spare Space Left (%)", N(sb), N(sa), (sa > sb ? "+" : "") + N(sa - sb), sa < sb));
        if (before.TemperatureC is { } tb && after.TemperatureC is { } ta && Math.Abs(ta - tb) >= 5)
            list.Add(new DriveChange("Temperature (°C)", N(tb), N(ta), (ta > tb ? "+" : "") + N(ta - tb), false));
        if (before.Outlook != after.Outlook && before.Outlook != DriveOutlook.Unknown)
            list.Add(new DriveChange("Recommendation", before.OutlookName, after.OutlookName, after.Outlook > before.Outlook ? "Worse" : "Better", after.Outlook > before.Outlook));
        return list.OrderByDescending(c => c.Worse).ToList();
    }

    /// <summary>"4 more drive errors since 2 Dec 2026 (Replaced Sectors 8 → 12). Run a Surface Test to see where." or "No new errors since …".</summary>
    public static string Summary(DriveHealthSnapshot before, DriveHealthSnapshot after)
    {
        long more = Errors(after) - Errors(before);
        var since = before.When.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
        if (more <= 0)
            return Compare(before, after).Any(c => c.Worse) ? $"Something got worse since {since}; see the changes below." : $"No new errors since {since}.";
        var worst = Compare(before, after).Where(c => c.Worse && c.Name != "Recommendation").Take(2).Select(c => $"{c.Name} {c.Before} → {c.After}");
        return $"{more.ToString("N0", CultureInfo.CurrentCulture)} more drive {(more == 1 ? "error" : "errors")} since {since} ({string.Join(", ", worst)}). "
               + "Check again, and run a Surface Test to see where the damage is.";
    }
}

public enum FailureRisk { Unknown, Low, Elevated, High, VeryHigh }

/// <summary>The forecast: a risk level, what it's based on, and the date the trend reaches a failure point (when there's one).</summary>
public sealed record DriveForecast(FailureRisk Risk, string RiskText, IReadOnlyList<string> Lines, DateTime? FailurePoint)
{
    public string RiskName => Risk switch
    {
        FailureRisk.Low => "Low",
        FailureRisk.Elevated => "Higher Than Usual",
        FailureRisk.High => "High",
        FailureRisk.VeryHigh => "Very High",
        _ => "Not Enough Data",
    };
    public string Tone => Risk switch { FailureRisk.Low => "good", FailureRisk.Elevated => "warn", FailureRisk.High or FailureRisk.VeryHigh => "bad", _ => "" };
    public string Text => string.Join("\n", new[] { RiskText }.Concat(Lines.Select(l => "•  " + l)));
}

/// <summary>
/// Failure forecast from the drive's history (Ted, 2026-12-06). Straight-line trends (least squares over every check, at
/// least two checks a week or more apart) of the values with a known end point: each failure-predicting attribute's normalized
/// value falling to its maker's threshold, SSD wear rising to 100%, NVMe spare space falling to its safe level. Growing error
/// counts are given as a pace. The risk level follows large public studies: drives showing replaced, pending or unreadable
/// sectors or uncorrectable errors failed many times more often than drives showing none, and growing counts more still.
/// </summary>
public static class DriveHealthForecast
{
    public const int MinDays = 7;

    public static DriveForecast Forecast(DriveHealthSnapshot now, IReadOnlyList<DriveHealthSnapshot> history)
    {
        var all = history.Where(h => h.When < now.When).Append(now).OrderBy(h => h.When).ToList();
        var lines = new List<string>();
        DateTime? earliest = null;
        void Point(string what, double? days, int checks, double span)
        {
            if (days is not { } d || d < 0 || d > 3650) return;
            var when = now.When.AddDays(d);
            if (earliest is null || when < earliest) earliest = when;
            lines.Add($"If the trend of the last {checks} checks over {span:0} days holds, {what} around {when.ToString("MMMM yyyy", CultureInfo.CurrentCulture)}.");
        }

        // Normalized attribute values falling toward the maker's failure threshold.
        foreach (var (id, limit) in now.Limits ?? [])
        {
            if (limit <= 0) continue;
            var pts = all.Where(h => h.Normalized?.ContainsKey(id) == true).Select(h => (h.When, (double)h.Normalized![id])).ToList();
            if (Trend(pts) is { Slope: < 0 } t)
                Point($"{SmartAttributes.Name(id)} reaches the maker's failure threshold ({limit})", (t.Last - limit) / -t.Slope, pts.Count, t.Span);
        }
        // Wear rising to 100%.
        var wear = all.Where(h => h.WearPercent is not null).Select(h => (h.When, (double)h.WearPercent!.Value)).ToList();
        if (now.WearPercent < 100 && Trend(wear) is { Slope: > 0 } w)
            Point("its rated life is used up", (100 - w.Last) / w.Slope, wear.Count, w.Span);
        // NVMe spare space falling to its safe level.
        if (now.SpareThreshold is { } st and > 0)
        {
            var spare = all.Where(h => h.AvailableSpare is not null).Select(h => (h.When, (double)h.AvailableSpare!.Value)).ToList();
            if (Trend(spare) is { Slope: < 0 } sp)
                Point($"spare space falls to the drive's safe level ({st}%)", (sp.Last - st) / -sp.Slope, spare.Count, sp.Span);
        }
        // Growing damage, as a pace.
        bool growing = false;
        foreach (var (name, get) in new (string, Func<DriveHealthSnapshot, long?>)[]
                 { ("replaced sectors", s => s.Reallocated), ("pending sectors", s => s.Pending), ("data integrity errors", s => s.MediaErrors), ("errors in the drive's own log", s => s.DriveErrorCount) })
        {
            var pts = all.Where(h => get(h) is not null).Select(h => (h.When, (double)get(h)!.Value)).ToList();
            if (Trend(pts) is { Slope: > 0 } g && pts[^1].Item2 > pts[0].Item2)
            {
                growing = true;
                lines.Add(string.Create(CultureInfo.CurrentCulture, $"About {Math.Max(1, g.Slope * 30):0} more {name} a month (from {pts[0].Item2:N0} to {pts[^1].Item2:N0} over {g.Span:0} days)."));
            }
        }

        bool signs = now.Reallocated > 0 || now.Pending > 0 || now.Uncorrectable > 0 || now.ReportedUncorrectable > 0 || now.MediaErrors > 0 || (now.BadBlocks?.Count ?? 0) > 0;
        var risk = now.Outlook switch
        {
            DriveOutlook.ReplaceNow => FailureRisk.VeryHigh,
            _ when growing || now.Outlook == DriveOutlook.ReplaceSoon || earliest < now.When.AddDays(180) => FailureRisk.High,
            _ when signs || now.Outlook == DriveOutlook.Watch => FailureRisk.Elevated,
            DriveOutlook.Good => FailureRisk.Low,
            _ => FailureRisk.Unknown,
        };
        string text = risk switch
        {
            FailureRisk.VeryHigh => "Failure may be days away or already under way.",
            FailureRisk.High => "Damage is present and growing or close to a failure point. Drives like this often fail within weeks to months.",
            FailureRisk.Elevated => "Drives showing signs like these failed several times more often than drives showing none in large public studies, but many keep working for years.",
            FailureRisk.Low => "Like most drives: in large studies about 1 to 2 in every 100 drives fail in a year.",
            _ => "The drive doesn't share enough to judge.",
        };
        if (all.Count < 2 || (now.When - all[0].When).TotalDays < MinDays)
            lines.Add($"A date can be estimated once this drive has two checks at least {MinDays} days apart.");
        else if (earliest is null && risk >= FailureRisk.Elevated)
            lines.Add("No value is trending toward a failure point yet, so no date can be given.");
        return new DriveForecast(risk, text, lines, earliest);
    }

    /// <summary>Least-squares slope per day, the fitted latest value and the span in days; null without two points a week apart.</summary>
    public static (double Slope, double Last, double Span)? Trend(IReadOnlyList<(DateTime When, double Value)> pts)
    {
        if (pts.Count < 2) return null;
        var t0 = pts[0].When;
        var xs = pts.Select(p => (p.When - t0).TotalDays).ToArray();
        double span = xs[^1] - xs[0];
        if (span < MinDays) return null;
        double mx = xs.Average(), my = pts.Average(p => p.Value);
        double sxx = xs.Sum(x => (x - mx) * (x - mx));
        if (sxx <= 0) return null;
        double slope = xs.Zip(pts, (x, p) => (x - mx) * (p.Value - my)).Sum() / sxx;
        return (slope, pts[^1].Value, span);
    }
}
