using System.Buffers.Binary;
using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Drive Health (Ted, 2026-12-06): parsing the drive's own data, the recommendation, the estimate, history and reports.</summary>
public sealed class DriveHealthToolTests
{
    /// <summary>A 512-byte data sector with the given attributes (id, flags, current, worst, raw), plus self-test bytes.</summary>
    private static byte[] Data(params (int Id, int Flags, int Cur, int Worst, long Raw)[] attrs)
    {
        var b = new byte[512];
        b[0] = 0x10;
        for (int i = 0; i < attrs.Length; i++)
        {
            int at = 2 + i * 12;
            var (id, flags, cur, worst, raw) = attrs[i];
            b[at] = (byte)id;
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(at + 1), (ushort)flags);
            b[at + 3] = (byte)cur;
            b[at + 4] = (byte)worst;
            for (int k = 0; k < 6; k++) b[at + 5 + k] = (byte)(raw >> (8 * k));
        }
        return b;
    }

    private static byte[] Thresholds(params (int Id, int Threshold)[] list)
    {
        var b = new byte[512];
        for (int i = 0; i < list.Length; i++) { b[2 + i * 12] = (byte)list[i].Id; b[3 + i * 12] = (byte)list[i].Threshold; }
        return b;
    }

    [Fact]
    public void Parses_attributes_with_thresholds_names_and_48_bit_raw_values()
    {
        var data = Data((9, 0x32, 95, 95, 12_345), (5, 0x33, 100, 100, 8), (194, 0x22, 64, 40, 0x0028_0012_0024), (241, 0x32, 100, 100, 0x0001_0000_0000));
        var list = SmartAttributes.Parse(data, Thresholds((5, 10), (9, 0), (194, 0)));
        Assert.Equal(new[] { 5, 9, 194, 241 }, list.Select(a => a.Id));
        var replaced = list[0];
        Assert.Equal("Replaced Sectors", replaced.Name);
        Assert.True(replaced.PreFailure);
        Assert.Equal(10, replaced.Threshold);
        Assert.Equal(8, replaced.Raw);
        Assert.Equal(DriveOutlook.Watch, replaced.Status);
        Assert.Equal(36, list[2].Value);           // temperature keeps the low byte
        Assert.Equal(0x0001_0000_0000, list[3].Raw); // 48-bit raw kept
        Assert.Equal(12_345, SmartAttributes.Raw(list, 9));
        Assert.Null(SmartAttributes.Raw(list, 197));
    }

    [Fact]
    public void An_attribute_at_its_threshold_means_replace_now_only_when_it_predicts_failure()
    {
        Assert.Equal(DriveOutlook.ReplaceNow, new SmartAttribute(5, 9, 9, 10, 3000, PreFailure: true).Status);
        Assert.Equal(DriveOutlook.Watch, new SmartAttribute(193, 1, 1, 1, 900_000, PreFailure: false).Status);
        Assert.False(new SmartAttribute(5, 100, 100, 0, 0, true).PastThreshold); // threshold 0 never trips
        Assert.Equal(DriveOutlook.ReplaceSoon, new SmartAttribute(197, 100, 100, 0, 2, false).Status);
        Assert.Equal(DriveOutlook.Unknown, new SmartAttribute(250, 100, 100, 0, 7, false).Status);
        Assert.Equal("Maker's Own Value", new SmartAttribute(250, 100, 100, 0, 7, false).Name);
    }

    [Fact]
    public void Reads_the_self_test_status_and_the_drive_s_time_estimates()
    {
        var d = new byte[512];
        d[363] = 0xF3; // running, 30% left
        d[372] = 2; d[373] = 0xFF; BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(375), 600);
        var s = SmartAttributes.SelfTest(d);
        Assert.Equal(SelfTestResult.Running, s.Result);
        Assert.Equal(70, s.Percent);
        Assert.Equal((2, 600), SmartAttributes.SelfTestMinutes(d));
        d[363] = 0x70;
        Assert.Equal("Failed (Couldn't Read Part of the Surface)", SmartAttributes.SelfTest(d).Text);
        d[363] = 0;
        Assert.Equal(SelfTestResult.Passed, SmartAttributes.SelfTest(d).Result);
        Assert.Equal(SelfTestResult.Unknown, SmartAttributes.SelfTest(null).Result);
    }

    [Fact]
    public void Self_test_command_is_smart_execute_offline_immediate()
    {
        var c = DriveSelfTestCommand(2);
        Assert.Equal(33, c.Length);
        Assert.Equal(new byte[] { 0xD4, 0, 2, 0x4F, 0xC2, 0xA0, 0xB0 }, c[4..11]);
    }

    private static byte[] DriveSelfTestCommand(byte test) =>
#pragma warning disable CA1416 // only builds bytes; nothing is sent
        DriveSelfTest.Command(test);
#pragma warning restore CA1416

    [Fact]
    public void Parses_the_nvme_health_log()
    {
        var log = new byte[512];
        log[0] = 0b0000_0100;
        BinaryPrimitives.WriteUInt16LittleEndian(log.AsSpan(1), 273 + 41);
        log[3] = 100; log[4] = 10; log[5] = 7;
        BinaryPrimitives.WriteInt64LittleEndian(log.AsSpan(48), 2_000_000);  // data units written
        BinaryPrimitives.WriteInt64LittleEndian(log.AsSpan(112), 1_234);     // power cycles
        BinaryPrimitives.WriteInt64LittleEndian(log.AsSpan(128), 8_766);     // power-on hours
        BinaryPrimitives.WriteInt64LittleEndian(log.AsSpan(144), 55);        // unsafe shutdowns
        BinaryPrimitives.WriteInt64LittleEndian(log.AsSpan(160), 3);         // media errors
        log[32 + 15] = 0xFF;                                                // a huge 128-bit count is capped, not wrapped
        var n = NvmeHealth.Parse(log)!;
        Assert.Equal(41, n.TemperatureC);
        Assert.Equal(7, n.PercentUsed);
        Assert.Equal(2_000_000L * 512_000, n.DataWrittenBytes);
        Assert.Equal(long.MaxValue, n.DataReadBytes);
        Assert.Equal(1_234, n.PowerCycles);
        Assert.Equal(8_766, n.PowerOnHours);
        Assert.Equal(55, n.UnsafeShutdowns);
        Assert.Equal(3, n.MediaErrors);
        Assert.Equal(new[] { "The drive reports its reliability has degraded" }, n.CriticalWarnings());
        Assert.Null(NvmeHealth.Parse(new byte[100]));
    }

    private static DriveHealthSnapshot Drive(DateTime when, string kind = "Hard Drive") => new()
    {
        When = when, Disk = 1, Model = "Example HDD 4TB", Serial = "ZX12 34/56", Kind = kind, Health = "Healthy", PowerOnHours = 10_000,
    };

    [Fact]
    public void A_healthy_drive_is_good_and_a_drive_that_shares_nothing_is_unknown()
    {
        var now = new DateTime(2026, 12, 6, 12, 0, 0);
        Assert.Equal(DriveOutlook.Good, DriveHealthAdvisor.Judge(Drive(now) with { Reallocated = 0, Pending = 0 }, []).Outlook);
        Assert.Equal(DriveOutlook.Unknown, DriveHealthAdvisor.Judge(new DriveHealthSnapshot { When = now, Kind = "Flash Drive" }, []).Outlook);
    }

    [Theory]
    [InlineData(nameof(DriveHealthSnapshot.Pending), DriveOutlook.ReplaceSoon)]
    [InlineData(nameof(DriveHealthSnapshot.Uncorrectable), DriveOutlook.ReplaceSoon)]
    [InlineData(nameof(DriveHealthSnapshot.MediaErrors), DriveOutlook.ReplaceSoon)]
    [InlineData(nameof(DriveHealthSnapshot.Reallocated), DriveOutlook.Watch)]
    [InlineData(nameof(DriveHealthSnapshot.CableErrors), DriveOutlook.Watch)]
    [InlineData(nameof(DriveHealthSnapshot.CommandTimeouts), DriveOutlook.Watch)]
    public void Each_failure_sign_has_its_level(string field, DriveOutlook expected)
    {
        var s = Drive(DateTime.Now);
        s = field switch
        {
            nameof(DriveHealthSnapshot.Pending) => s with { Pending = 4 },
            nameof(DriveHealthSnapshot.Uncorrectable) => s with { Uncorrectable = 4 },
            nameof(DriveHealthSnapshot.MediaErrors) => s with { MediaErrors = 4 },
            nameof(DriveHealthSnapshot.Reallocated) => s with { Reallocated = 4 },
            nameof(DriveHealthSnapshot.CableErrors) => s with { CableErrors = 4 },
            _ => s with { CommandTimeouts = 4 },
        };
        var (outlook, reasons) = DriveHealthAdvisor.Judge(s, []);
        Assert.Equal(expected, outlook);
        Assert.Single(reasons);
    }

    [Fact]
    public void The_drive_s_own_failure_flags_mean_replace_now()
    {
        var now = DateTime.Now;
        Assert.Equal(DriveOutlook.ReplaceNow, DriveHealthAdvisor.Judge(Drive(now) with { PredictsFailure = true }, []).Outlook);
        Assert.Equal(DriveOutlook.ReplaceNow, DriveHealthAdvisor.Judge(Drive(now) with { Health = "Unhealthy" }, []).Outlook);
        Assert.Equal(DriveOutlook.ReplaceNow, DriveHealthAdvisor.Judge(Drive(now, "NVMe SSD") with { NvmeCriticalWarning = 8 }, []).Outlook);
        Assert.Equal(DriveOutlook.ReplaceNow, DriveHealthAdvisor.Judge(Drive(now) with { UnreadableAreas = 2, Surface = "x" }, []).Outlook);
        Assert.Equal(DriveOutlook.ReplaceNow, DriveHealthAdvisor.Judge(Drive(now) with { SelfTest = "Failed (Head Movement)" }, []).Outlook);
        Assert.Equal(DriveOutlook.ReplaceNow, DriveHealthAdvisor.Judge(Drive(now) with
        {
            Attributes = [new SmartAttribute(5, 5, 5, 36, 4000, true)],
        }, []).Outlook);
    }

    [Fact]
    public void Growing_replaced_sectors_since_an_earlier_check_mean_replace_soon_and_a_big_jump_replace_now()
    {
        var then = new DateTime(2026, 11, 1);
        var history = new List<DriveHealthSnapshot> { Drive(then) with { Reallocated = 8 } };
        var (o1, r1) = DriveHealthAdvisor.Judge(Drive(then.AddDays(30)) with { Reallocated = 24 }, history);
        Assert.Equal(DriveOutlook.ReplaceSoon, o1);
        Assert.Contains(r1, r => r.Contains("grew from 8 to 24", StringComparison.Ordinal));
        Assert.DoesNotContain(r1, r => r.Contains("Watch whether this grows", StringComparison.Ordinal));
        Assert.Equal(DriveOutlook.ReplaceNow, DriveHealthAdvisor.Judge(Drive(then.AddDays(30)) with { Reallocated = 300 }, history).Outlook);
        Assert.Equal(DriveOutlook.Watch, DriveHealthAdvisor.Judge(Drive(then.AddDays(30)) with { Reallocated = 8 }, history).Outlook);
    }

    [Fact]
    public void Old_or_hot_hard_drives_and_worn_ssds_are_worth_watching()
    {
        var now = DateTime.Now;
        Assert.Equal(DriveOutlook.Watch, DriveHealthAdvisor.Judge(Drive(now) with { PowerOnHours = 50_000 }, []).Outlook);
        Assert.Equal(DriveOutlook.Watch, DriveHealthAdvisor.Judge(Drive(now) with { TemperatureC = 58 }, []).Outlook);
        Assert.Equal(DriveOutlook.Good, DriveHealthAdvisor.Judge(Drive(now, "SSD") with { TemperatureC = 58, PowerOnHours = 50_000 }, []).Outlook);
        Assert.Equal(DriveOutlook.Watch, DriveHealthAdvisor.Judge(Drive(now, "SSD") with { WearPercent = 75 }, []).Outlook);
        Assert.Equal(DriveOutlook.ReplaceSoon, DriveHealthAdvisor.Judge(Drive(now, "SSD") with { WearPercent = 95 }, []).Outlook);
        Assert.Equal(DriveOutlook.ReplaceSoon, DriveHealthAdvisor.Judge(Drive(now, "NVMe SSD") with { AvailableSpare = 15, SpareThreshold = 10 }, []).Outlook);
    }

    [Fact]
    public void Ssd_life_estimate_uses_the_pace_since_an_earlier_check_or_else_its_powered_on_life()
    {
        var then = new DateTime(2026, 1, 1);
        var history = new List<DriveHealthSnapshot> { Drive(then, "SSD") with { WearPercent = 10 } };
        var now = Drive(then.AddDays(365), "SSD") with { WearPercent = 20 };
        Assert.Contains("about 8 years", DriveHealthAdvisor.Estimate(now, history), StringComparison.Ordinal);
        var first = Drive(then, "SSD") with { WearPercent = 20, PowerOnHours = 5_000 };
        Assert.Contains("20,000 more powered-on hours", DriveHealthAdvisor.Estimate(first, []).Replace(' ', ',').Replace('.', ','), StringComparison.Ordinal);
        Assert.StartsWith("Hard drives give no countdown", DriveHealthAdvisor.Estimate(Drive(then), []), StringComparison.Ordinal);
        Assert.Equal("", DriveHealthAdvisor.Estimate(Drive(then) with { Outlook = DriveOutlook.ReplaceNow }, []));
    }

    [Fact]
    public void History_round_trips_one_line_per_check_and_skips_damaged_lines()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kodiak-health-" + Guid.NewGuid().ToString("N"));
        try
        {
            var a = Drive(new DateTime(2026, 11, 1, 9, 0, 0)) with { Reallocated = 2, Outlook = DriveOutlook.Watch, Reasons = ["x"] };
            var b = Drive(new DateTime(2026, 12, 1, 9, 0, 0)) with
            {
                Reallocated = 9, Outlook = DriveOutlook.ReplaceSoon,
                Attributes = [new SmartAttribute(5, 100, 100, 10, 9, true)],
            };
            DriveHealthHistory.Append(dir, b);
            DriveHealthHistory.Append(dir, a);
            // On Windows the log folder only lets anyone add to a file (that's the point), so the damaged line is appended the same way.
            DriveHealthLog.AppendText(DriveHealthHistory.FileOf(dir, a), "{not json\n");
            var back = DriveHealthHistory.Load(dir, a.Model, a.Serial);
            Assert.Equal(2, back.Count);
            Assert.Equal(a.When, back[0].When);                 // oldest first
            Assert.Equal(DriveOutlook.ReplaceSoon, back[1].Outlook);
            Assert.Equal(9, back[1].Reallocated);
            Assert.Empty(back[1].Attributes);                   // kept in the report, not the history
            Assert.DoesNotContain("Attributes", DriveHealthHistory.Line(b), StringComparison.Ordinal);
            Assert.Equal("Example HDD 4TB ZX12 34_56", DriveHealthHistory.Key(a.Model, a.Serial));
            Assert.Equal("Drive_ No Serial", DriveHealthHistory.Key("Drive/", ""));
        }
        finally { Clean(dir); }
    }

    [Fact]
    public void Reports_hold_the_recommendation_every_detail_values_and_history_and_escape_html()
    {
        var then = new DateTime(2026, 11, 1, 9, 0, 0);
        var s = Drive(then.AddDays(30)) with
        {
            Model = "Bad <Drive>", Make = "Example", Firmware = "FW1.0", Reallocated = 24, PowerCycles = 300,
            Attributes = [new SmartAttribute(5, 90, 90, 10, 24, true)],
            Outlook = DriveOutlook.ReplaceSoon, Reasons = ["Replaced sectors grew from 8 to 24."], Estimate = "Hard drives give no countdown.",
        };
        var history = new List<DriveHealthSnapshot> { Drive(then) with { Model = "Bad <Drive>", Reallocated = 8, Outlook = DriveOutlook.Watch } };
        var style = new ReportStyle("#FFFFFF", "#FAFAFA", "#111111", "#666666", "#DDDDDD", "#2563EB", "#1558E9", "Fredoka");
        var html = DriveHealthReportFile.Html(s, history, "Kodiak Cleaner", style);
        Assert.Contains("Replace Soon", html, StringComparison.Ordinal);
        Assert.Contains("Bad &lt;Drive&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<Drive>", html, StringComparison.Ordinal);
        foreach (var part in new[] { "Serial Number", "ZX12 34/56", "Firmware", "FW1.0", "Powered On", "Replaced Sectors", "History", "Self-Monitoring Values" })
            Assert.Contains(part, html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        var text = DriveHealthReportFile.Text(s, history, "Kodiak Cleaner");
        Assert.Contains("Recommendation: Replace Soon", text, StringComparison.Ordinal);
        Assert.Contains("Serial Number: ZX12 34/56", text, StringComparison.Ordinal);
        Assert.Contains("- Replaced sectors grew from 8 to 24.", text, StringComparison.Ordinal);
        Assert.Matches(@"^Example HDD 4TB ZX12 34_56 2026-12-01 090000\.html$", DriveHealthReportFile.FileName(s with { Model = "Example HDD 4TB" }, ".html"));
    }

    [Fact]
    public void Drive_health_never_writes_data_to_a_disk()
    {
        var tool = Repo.Read("src/KodiakCleaner.Core/Tools/DriveHealthTool.cs");
        Assert.DoesNotContain("GenericWrite", tool, StringComparison.Ordinal);
        var insights = Repo.Read("src/KodiakCleaner.Core/Tools/DriveHealthInsights.cs");
        Assert.DoesNotContain("GenericWrite", insights, StringComparison.Ordinal);
        var reader = Repo.Read("src/KodiakCleaner.Core/Tools/DriveHealthReader.cs");
        // Windows asks for a read/write handle for SMART commands. The only two live in DriveSelfTest: the self-test (0xD4, the
        // drive tests itself) and READ LOG (0xD5, the drive's own logs come back). No data is ever written.
        var selfTest = reader[reader.IndexOf("public static class DriveSelfTest", StringComparison.Ordinal)..];
        Assert.Equal(2, reader.Split("GenericWrite").Length - 1);
        Assert.Equal(2, selfTest.Split("GenericWrite").Length - 1);
        Assert.DoesNotContain("WriteFile", reader, StringComparison.Ordinal);
        Assert.DoesNotContain("0xD6", reader, StringComparison.Ordinal);   // SMART WRITE LOG
        Assert.DoesNotContain("0x7C08C", reader, StringComparison.Ordinal);
    }

    [Fact]
    public void The_drive_log_is_a_chain_and_any_change_or_removal_is_found()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kodiak-health-" + Guid.NewGuid().ToString("N"));
        try
        {
            var t = new DateTime(2026, 11, 1, 9, 0, 0);
            DriveHealthHistory.Append(dir, Drive(t) with { Reallocated = 2 });
            DriveHealthHistory.Append(dir, Drive(t.AddDays(10)) with { Reallocated = 5, Model = "Example HDD 4TB" });
            DriveHealthHistory.Append(dir, Drive(t.AddDays(20)) with { Reallocated = 9 });
            var path = DriveHealthHistory.FileOf(dir, Drive(t));
            Assert.EndsWith(Path.Combine("Example HDD 4TB ZX12 34_56", "History.jsonl"), path, StringComparison.Ordinal);
            var lines = File.ReadAllLines(path);
            Assert.Equal((3, (string?)null), DriveHealthHistory.Verify(lines));

            var changed = lines.ToArray();
            changed[1] = changed[1].Replace("\"Reallocated\":5", "\"Reallocated\":0", StringComparison.Ordinal);
            Assert.Contains("changed", DriveHealthHistory.Verify(changed).Problem, StringComparison.Ordinal);
            Assert.Contains("removed", DriveHealthHistory.Verify([lines[0], lines[2]]).Problem, StringComparison.Ordinal);
            Assert.NotNull(DriveHealthHistory.Verify([lines[1], lines[2]]).Problem);
            Assert.Contains("no check mark", DriveHealthHistory.Verify([.. lines, "{\"When\":\"2026-12-01T00:00:00\"}"]).Problem, StringComparison.Ordinal);
        }
        finally { Clean(dir); }
    }

    [Fact]
    public void An_older_version_s_history_is_imported_once_into_the_log()
    {
        var root = Path.Combine(Path.GetTempPath(), "kodiak-health-" + Guid.NewGuid().ToString("N"));
        var old = Path.Combine(root, "old");
        var log = Path.Combine(root, "log");
        try
        {
            Directory.CreateDirectory(old);
            var a = Drive(new DateTime(2026, 11, 1)) with { Reallocated = 1 };
            File.WriteAllLines(Path.Combine(old, "Example HDD 4TB ZX12 34_56.jsonl"),
                [System.Text.Json.JsonSerializer.Serialize(a), System.Text.Json.JsonSerializer.Serialize(a with { When = a.When.AddDays(3) })]);
            Assert.Equal(2, DriveHealthHistory.Import(old, log));
            Assert.Equal(0, DriveHealthHistory.Import(old, log));
            Assert.Null(DriveHealthHistory.Verify(File.ReadAllLines(DriveHealthHistory.FileOf(log, a))).Problem);
            Assert.Equal(2, DriveHealthHistory.Load(log, a.Model, a.Serial).Count);
        }
        finally { Clean(root); }
    }

    [Fact]
    public void Reads_bad_blocks_from_the_ata_error_and_self_test_logs()
    {
        var err = new byte[512];
        int e = 2 + 60;                                    // first entry's error record
        err[e + 1] = 0x40;                                 // uncorrectable
        err[e + 3] = 0x78; err[e + 4] = 0x56; err[e + 5] = 0x34; err[e + 6] = 0xE2;   // LBA 0x2345678
        BinaryPrimitives.WriteUInt16LittleEndian(err.AsSpan(e + 28), 12_345);
        int e2 = 2 + 90 + 60;
        err[e2 + 1] = 0x04;                                // aborted, not a bad block
        err[e2 + 3] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(err.AsSpan(452), 37);
        var (total, bad) = DriveLogs.ErrorLog(err);
        Assert.Equal(37, total);
        var b = Assert.Single(bad);
        Assert.Equal(0x2345678, b.Lba);
        Assert.Equal(12_345, b.Hour);
        Assert.StartsWith("Sector ", b.Where, StringComparison.Ordinal);

        var st = new byte[512];
        st[2] = 2; st[3] = 0x70;                           // extended, failed with read element
        BinaryPrimitives.WriteUInt16LittleEndian(st.AsSpan(4), 9_000);
        BinaryPrimitives.WriteUInt32LittleEndian(st.AsSpan(7), 1_000_000);
        st[26] = 1; st[27] = 0x00;                         // short, passed
        BinaryPrimitives.WriteUInt16LittleEndian(st.AsSpan(28), 9_500);
        var tests = DriveLogs.SelfTests(st);
        Assert.Equal(2, tests.Count);
        Assert.Equal(9_500, tests[0].Hours);               // newest first
        Assert.False(tests[0].Failed);
        Assert.True(tests[1].Failed);
        Assert.Equal(1_000_000, tests[1].FailingLba);
        Assert.Empty(DriveLogs.SelfTests(null));
        Assert.Equal((0, 0), (DriveLogs.ErrorLog(new byte[10]).Total, DriveLogs.ErrorLog(null).Unreadable.Count));
    }

    [Fact]
    public void Reads_media_errors_from_the_nvme_error_log()
    {
        var log = new byte[64 * 3];
        BinaryPrimitives.WriteUInt64LittleEndian(log.AsSpan(0), 5);
        BinaryPrimitives.WriteUInt16LittleEndian(log.AsSpan(12), (ushort)((2 << 9) | (0x81 << 1)));   // media error: unrecovered read
        BinaryPrimitives.WriteUInt64LittleEndian(log.AsSpan(16), 4_096);
        BinaryPrimitives.WriteUInt64LittleEndian(log.AsSpan(64), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(log.AsSpan(76), (ushort)((0 << 9) | (0x02 << 1)));   // generic error, not a block
        var bad = DriveLogs.NvmeErrors(log);
        var b = Assert.Single(bad);
        Assert.Equal(4_096, b.Lba);
        Assert.Equal("Couldn't Be Read", b.What);
        Assert.Equal("Surface Test", Assert.Single(DriveLogs.FromScan([new DriveRange(1_048_576, 65_536)])).Source);
    }

    [Fact]
    public void Says_how_many_more_errors_since_the_last_check()
    {
        var before = Drive(new DateTime(2026, 12, 1, 9, 0, 0)) with { Reallocated = 8, Pending = 0, PowerOnHours = 10_000, Outlook = DriveOutlook.Watch };
        var after = before with { When = before.When.AddDays(5), Reallocated = 12, Pending = 2, PowerOnHours = 10_120, Outlook = DriveOutlook.ReplaceSoon };
        var changes = DriveHealthChanges.Compare(before, after);
        Assert.Contains(changes, c => c.Name == "Replaced Sectors" && c.Change == "+4" && c.Worse);
        Assert.Contains(changes, c => c.Name == "Powered On (h)" && !c.Worse);
        Assert.Contains(changes, c => c.Name == "Recommendation" && c.Change == "Worse");
        Assert.True(changes[0].Worse);                     // worse changes first
        var text = DriveHealthChanges.Summary(before, after);
        Assert.StartsWith("6 more drive errors since 1 Dec 2026", text, StringComparison.Ordinal);
        Assert.Contains("Surface Test", text, StringComparison.Ordinal);
        Assert.StartsWith("No new errors since", DriveHealthChanges.Summary(before, before with { PowerOnHours = 10_200 }), StringComparison.Ordinal);
        Assert.Empty(DriveHealthChanges.Compare(before, before));
    }

    [Fact]
    public void Forecasts_a_date_from_values_trending_toward_the_maker_s_limit()
    {
        var t = new DateTime(2026, 9, 1, 9, 0, 0);
        var limits = new Dictionary<int, int> { [5] = 10 };
        var history = new List<DriveHealthSnapshot>
        {
            Drive(t) with { Reallocated = 10, Normalized = new() { [5] = 100 }, Limits = limits, Outlook = DriveOutlook.Watch },
            Drive(t.AddDays(30)) with { Reallocated = 40, Normalized = new() { [5] = 90 }, Limits = limits, Outlook = DriveOutlook.Watch },
        };
        var now = Drive(t.AddDays(60)) with { Reallocated = 70, Normalized = new() { [5] = 80 }, Limits = limits, Outlook = DriveOutlook.ReplaceSoon };
        var f = DriveHealthForecast.Forecast(now, history);
        Assert.Equal(FailureRisk.High, f.Risk);
        Assert.Equal("bad", f.Tone);
        // 80 → 10 at 1/3 a day = 210 days after the last check.
        Assert.Equal(now.When.AddDays(210).Date, f.FailurePoint!.Value.Date);
        Assert.Contains(f.Lines, l => l.Contains("failure threshold (10)", StringComparison.Ordinal));
        Assert.Contains(f.Lines, l => l.StartsWith("About 30 more replaced sectors a month", StringComparison.Ordinal));

        var single = DriveHealthForecast.Forecast(Drive(t) with { Outlook = DriveOutlook.Good }, []);
        Assert.Equal(FailureRisk.Low, single.Risk);
        Assert.Null(single.FailurePoint);
        Assert.Contains(single.Lines, l => l.StartsWith("A date can be estimated once", StringComparison.Ordinal));
        Assert.Equal(FailureRisk.VeryHigh, DriveHealthForecast.Forecast(now with { Outlook = DriveOutlook.ReplaceNow }, history).Risk);
        Assert.Null(DriveHealthForecast.Trend([(t, 1), (t.AddDays(3), 5)]));          // under a week apart
    }

    [Fact]
    public void New_errors_and_bad_blocks_raise_the_recommendation()
    {
        var then = new DateTime(2026, 12, 1, 9, 0, 0);
        var prev = Drive(then) with { DriveErrorCount = 3, ReportedUncorrectable = 0, Reallocated = 0, Pending = 0 };
        var more = DriveHealthAdvisor.Judge(Drive(then.AddDays(2)) with { DriveErrorCount = 5, ReportedUncorrectable = 0, Reallocated = 0, Pending = 0 }, [prev]);
        Assert.True(more.Outlook >= DriveOutlook.Watch);
        var unc = DriveHealthAdvisor.Judge(Drive(then.AddDays(2)) with { DriveErrorCount = 3, ReportedUncorrectable = 2, Reallocated = 0, Pending = 0 }, [prev]);
        Assert.True(unc.Outlook >= DriveOutlook.ReplaceSoon);
        var blocks = DriveHealthAdvisor.Judge(Drive(then.AddDays(2)) with
        {
            Reallocated = 0, Pending = 0, BadBlocks = [new BadBlock("Drive's Error Log", 1234, "Couldn't Be Read")],
        }, []);
        Assert.True(blocks.Outlook >= DriveOutlook.Watch);
        Assert.Contains(blocks.Reasons, r => r.Contains("Bad Blocks", StringComparison.Ordinal));
    }

    [Fact]
    public void Reports_hold_the_changes_the_forecast_and_the_bad_blocks()
    {
        var then = new DateTime(2026, 11, 1, 9, 0, 0);
        var prev = Drive(then) with { Reallocated = 8, Outlook = DriveOutlook.Watch };
        var s = Drive(then.AddDays(30)) with
        {
            Reallocated = 24, Outlook = DriveOutlook.ReplaceSoon, Reasons = ["x"],
            BadBlocks = [new BadBlock("Surface Test", 2048, "Couldn't Be Read <x>", null, 65_536)],
        };
        var style = new ReportStyle("#FFFFFF", "#FAFAFA", "#111111", "#666666", "#DDDDDD", "#2563EB", "#1558E9", "Fredoka");
        var html = DriveHealthReportFile.Html(s, [prev], "Kodiak Cleaner", style);
        var text = DriveHealthReportFile.Text(s, [prev], "Kodiak Cleaner");
        foreach (var doc in new[] { html, text })
        {
            Assert.Contains("Changes Since the Last Check", doc, StringComparison.Ordinal);
            Assert.Contains("Failure Forecast", doc, StringComparison.Ordinal);
            Assert.Contains("Bad Blocks", doc, StringComparison.Ordinal);
            Assert.Contains("Sector 2,048", doc.Replace('.', ',').Replace(' ', ' '), StringComparison.Ordinal);
        }
        Assert.Contains("&lt;x&gt;", html, StringComparison.Ordinal);
        Assert.Contains("Bad Blocks Found", string.Join("|", DriveHealthReportFile.Facts(s).Select(f => f.Name)), StringComparison.Ordinal);
    }

    [Fact]
    public void An_uninstall_removal_request_only_counts_while_fresh_and_is_used_once()
    {
        var root = Path.Combine(Path.GetTempPath(), "kodiak-health-" + Guid.NewGuid().ToString("N"), "Drive Health");
        try
        {
            var now = new DateTime(2026, 12, 6, 8, 0, 0, DateTimeKind.Utc);
            Assert.False(DriveHealthLog.HasLogs(root));
            Assert.False(DriveHealthLog.TakeRequest(root, now));
            DriveHealthLog.RequestRemoval(root, now);
            Assert.Equal("Remove Drive Health Logs.txt", Path.GetFileName(DriveHealthLog.RequestFile(root)));
            Assert.True(DriveHealthLog.TakeRequest(root, now.AddMinutes(5)));
            Assert.False(DriveHealthLog.TakeRequest(root, now.AddMinutes(5)));     // used up
            DriveHealthLog.RequestRemoval(root, now);
            Assert.False(DriveHealthLog.TakeRequest(root, now.AddHours(2)));       // stale: left from an earlier try
            DriveHealthHistory.Append(root, Drive(now));
            Assert.True(DriveHealthLog.HasLogs(root));
        }
        finally { Clean(Path.GetDirectoryName(root)!); }
    }

    [Fact]
    public void Scheduled_scans_have_their_own_argument_task_and_rules()
    {
        Assert.Equal("/drivehealthscan:quick", DriveHealthScan.ArgFor(DriveScanKind.Quick));
        Assert.Equal(DriveScanKind.Deep, DriveHealthScan.ParseArg("/DriveHealthScan:DEEP"));
        Assert.Null(DriveHealthScan.ParseArg("/drivehealthscan:everything"));
        Assert.Null(DriveHealthScan.ParseArg("/drivehealth"));
        Assert.Equal(@"KodiakCleaner.Beta\Drive Health Deep Scan", DriveHealthScan.TaskName("KodiakCleaner.Beta", DriveScanKind.Deep));

        var start = new DateTime(2026, 12, 7, 20, 0, 0);
        var quick = DriveHealthScan.TaskXml(DriveScanKind.Quick, @"C:\Program Files\Kodiak Cleaner\KodiakCleaner.exe", @"PC\Ted", start,
            KodiakCleaner.Core.Updates.UpdateTaskEvery.Day, administrator: false, "Scan <drives> & say");
        Assert.Contains("<Arguments>/drivehealthscan:quick</Arguments>", quick, StringComparison.Ordinal);
        Assert.Contains("<RunLevel>LeastPrivilege</RunLevel>", quick, StringComparison.Ordinal);
        Assert.Contains("<DaysInterval>1</DaysInterval>", quick, StringComparison.Ordinal);
        Assert.Contains("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>", quick, StringComparison.Ordinal);
        Assert.Contains("<ExecutionTimeLimit>PT15M</ExecutionTimeLimit>", quick, StringComparison.Ordinal);
        Assert.Contains("Scan &lt;drives&gt; &amp; say", quick, StringComparison.Ordinal);
        Assert.Contains("<StartBoundary>2026-12-07T20:00:00</StartBoundary>", quick, StringComparison.Ordinal);
        var deep = DriveHealthScan.TaskXml(DriveScanKind.Deep, "k.exe", "u", start, KodiakCleaner.Core.Updates.UpdateTaskEvery.ThirtyDays, administrator: true, "d");
        Assert.Contains("<RunLevel>HighestAvailable</RunLevel>", deep, StringComparison.Ordinal);
        Assert.Contains("<DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries>", deep, StringComparison.Ordinal);
        Assert.Contains("<StopIfGoingOnBatteries>true</StopIfGoingOnBatteries>", deep, StringComparison.Ordinal);
        Assert.Contains("<ExecutionTimeLimit>P3D</ExecutionTimeLimit>", deep, StringComparison.Ordinal);
        Assert.Contains("<StartWhenAvailable>true</StartWhenAvailable>", deep, StringComparison.Ordinal);
        System.Xml.Linq.XDocument.Parse(deep.Replace("encoding=\"UTF-16\"", ""));          // well formed
    }

    [Fact]
    public void A_deep_scan_reads_the_smallest_drive_first_and_can_skip_good_ones()
    {
        var t = new DateTime(2026, 12, 6);
        var drives = new List<DriveHealthSnapshot>
        {
            Drive(t) with { Disk = 0, Size = 1_000_000_000_000, Outlook = DriveOutlook.Good },
            Drive(t) with { Disk = 1, Size = 4_000_000_000_000, Outlook = DriveOutlook.ReplaceSoon },
            Drive(t) with { Disk = 2, Size = 16_000_000_000, Outlook = DriveOutlook.Watch },
            Drive(t) with { Disk = 3, Size = 0, Outlook = DriveOutlook.Unknown },
        };
        Assert.Equal(new[] { 2, 0, 1 }, DriveHealthScan.DeepTargets(drives, DeepScanDrives.All).Select(d => d.Disk));
        Assert.Equal(new[] { 2, 1 }, DriveHealthScan.DeepTargets(drives.Take(3), DeepScanDrives.NeedWatching).Select(d => d.Disk));
    }

    [Fact]
    public void A_scheduled_scan_speaks_up_only_when_a_drive_needs_attention()
    {
        var t = new DateTime(2026, 12, 6);
        var good = Drive(t) with { Disk = 0, Model = "SSD", Letters = "C:", Outlook = DriveOutlook.Good };
        Assert.Null(DriveHealthScan.Notice([good]));
        Assert.Null(DriveHealthScan.Notice([]));
        var bad = Drive(t) with { Disk = 1, Model = "HDD", Letters = "D:", Outlook = DriveOutlook.ReplaceSoon };
        var watch = Drive(t) with { Disk = 2, Model = "USB", Letters = "", Outlook = DriveOutlook.Watch };
        var text = DriveHealthScan.Notice([good, watch, bad], new Dictionary<int, long> { [0] = 3 })!;
        Assert.StartsWith("HDD (D:): Replace Soon.", text, StringComparison.Ordinal);
        Assert.Contains("SSD (C:): 3 more drive errors since the last scan.", text, StringComparison.Ordinal);
        Assert.Contains("USB: Keep an Eye on It.", text, StringComparison.Ordinal);
        Assert.EndsWith("Open Drive Health for the reasons.", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Deletes a test folder that may hold a protected drive log. On Windows nobody can delete inside one until its permissions
    /// are reset (DriveHealthLog.Protect), so it goes the way the uninstall removes the real log; the test's own account owns
    /// the files, so it may reset them. A folder that still won't go is left in Temp rather than failing the test.
    /// </summary>
    private static void Clean(string dir)
    {
        if (!Directory.Exists(dir)) return;
        if (OperatingSystem.IsWindows() && DriveHealthLog.Remove(dir)) return;
        try { Directory.Delete(dir, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    [Fact]
    public void On_windows_the_log_can_be_added_to_but_not_changed_or_deleted()
    {
        if (!OperatingSystem.IsWindows()) return;   // the folder's permissions are Windows' own
        var dir = Path.Combine(Path.GetTempPath(), "kodiak-health-" + Guid.NewGuid().ToString("N"));
        try
        {
            var t = new DateTime(2026, 12, 6, 9, 0, 0);
            DriveHealthHistory.Append(dir, Drive(t));
            DriveHealthHistory.Append(dir, Drive(t.AddDays(1)));
            var file = DriveHealthHistory.FileOf(dir, Drive(t));
            Assert.Equal(2, DriveHealthHistory.Load(dir, Drive(t).Model, Drive(t).Serial).Count);
            Assert.ThrowsAny<UnauthorizedAccessException>(() => File.WriteAllText(file, "replaced"));
            Assert.Null(DriveHealthHistory.Verify(File.ReadAllLines(file)).Problem);
            // Removing a log is meant to take an administrator (the build machine runs as one), so only a standard user is refused.
            if (!IsAdministrator()) Assert.ThrowsAny<UnauthorizedAccessException>(() => File.Delete(file));
        }
        finally { Clean(dir); }
    }

    /// <summary>
    /// The permissions themselves, whoever runs the test (Ted, 2026-12-06): an administrator's or a backup-privileged account's
    /// delete can succeed on the build machine whatever the folder says, so this reads what the folder and a log file allow.
    /// Nobody but SYSTEM may delete, overwrite or take ownership; only Administrators and SYSTEM may change permissions; and
    /// Owner Rights is read-only, so the account that wrote a log can't unlock it.
    /// </summary>
    [Fact]
    public void On_windows_only_system_may_delete_or_overwrite_a_log_and_its_owner_cant_unlock_it()
    {
        if (!OperatingSystem.IsWindows()) return;
        var dir = Path.Combine(Path.GetTempPath(), "kodiak-health-" + Guid.NewGuid().ToString("N"));
        try
        {
            var s = Drive(new DateTime(2026, 12, 6, 9, 0, 0));
            DriveHealthHistory.Append(dir, s);
            var file = DriveHealthHistory.FileOf(dir, s);
            var system = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.LocalSystemSid, null);
            var admins = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid, null);
            const System.Security.AccessControl.FileSystemRights unlock =
                System.Security.AccessControl.FileSystemRights.Delete | System.Security.AccessControl.FileSystemRights.DeleteSubdirectoriesAndFiles
                | System.Security.AccessControl.FileSystemRights.TakeOwnership;
            var folderRules = new DirectoryInfo(Path.GetDirectoryName(file)!).GetAccessControl()
                .GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).OfType<System.Security.AccessControl.FileSystemAccessRule>().ToList();
            var fileRules = new FileInfo(file).GetAccessControl()
                .GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).OfType<System.Security.AccessControl.FileSystemAccessRule>().ToList();
            Assert.True(new DirectoryInfo(Path.GetDirectoryName(file)!).GetAccessControl().AreAccessRulesProtected);
            foreach (var r in folderRules.Concat(fileRules).Where(r => r.AccessControlType == System.Security.AccessControl.AccessControlType.Allow && !system.Equals(r.IdentityReference)))
            {
                Assert.Equal((System.Security.AccessControl.FileSystemRights)0, r.FileSystemRights & unlock);
                if (!admins.Equals(r.IdentityReference))
                    Assert.Equal((System.Security.AccessControl.FileSystemRights)0, r.FileSystemRights & System.Security.AccessControl.FileSystemRights.ChangePermissions);
            }
            foreach (var r in fileRules.Where(r => r.AccessControlType == System.Security.AccessControl.AccessControlType.Allow && !system.Equals(r.IdentityReference)))
                Assert.Equal((System.Security.AccessControl.FileSystemRights)0, r.FileSystemRights & System.Security.AccessControl.FileSystemRights.WriteData);
            var owner = Assert.Single(fileRules, r => DriveHealthLog.OwnerRights.Equals(r.IdentityReference));
            Assert.Equal((System.Security.AccessControl.FileSystemRights)0, owner.FileSystemRights
                & (System.Security.AccessControl.FileSystemRights.ChangePermissions | System.Security.AccessControl.FileSystemRights.AppendData | System.Security.AccessControl.FileSystemRights.WriteData));
            Assert.True(DriveHealthLog.IsProtected(Path.GetDirectoryName(file)!));
        }
        finally { Clean(dir); }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool IsAdministrator() =>
        new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
}
