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
            File.AppendAllText(DriveHealthHistory.FileOf(dir, a), "{not json\n");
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
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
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
    public void Drive_health_never_writes_to_a_disk_except_the_self_test_command()
    {
        var tool = Repo.Read("src/KodiakCleaner.Core/Tools/DriveHealthTool.cs");
        Assert.DoesNotContain("GenericWrite", tool, StringComparison.Ordinal);
        var reader = Repo.Read("src/KodiakCleaner.Core/Tools/DriveHealthReader.cs");
        // The only write-access handle is the self-test's, which sends SMART subcommand 0xD4 (the drive tests itself; no data is written).
        Assert.Equal(1, reader.Split("GenericWrite").Length - 1);
        Assert.DoesNotContain("WriteFile", reader, StringComparison.Ordinal);
        Assert.DoesNotContain("0x7C088", reader, StringComparison.Ordinal);
    }
}
