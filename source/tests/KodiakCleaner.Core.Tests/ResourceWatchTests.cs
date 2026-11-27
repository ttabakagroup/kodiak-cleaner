using KodiakCleaner.Core.Tools.ResourceWatch;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class ResourceWatchTests
{
    private static readonly DateTime T0 = new(2026, 11, 27, 10, 0, 0, DateTimeKind.Utc);
    private const double Gb = ResourceLimits.Gb;

    private static ProcessSample P(int pid, string name, double cpuSeconds, long writes, long memory = 100, long reads = 0, long created = 1) =>
        new(pid, created, name, (long)(cpuSeconds * 1e7), memory, reads, writes);

    private static Snapshot S(DateTime t, params ProcessSample[] p) =>
        new(t, p, new Dictionary<int, double>(), new Dictionary<int, long>());

    [Fact]
    public void Minute_rows_add_up_processes_of_one_program_and_use_the_difference()
    {
        var acc = new UsageAccumulator(p => p.ImageName, cores: 2);
        acc.Add(S(T0, P(1, "a", 0, 0), P(2, "a", 0, 0), P(3, "b", 0, 0)));
        // 30 s later: a's two processes used 15 s and 15 s of processor time (30 of 60 core-seconds = 50%); b wrote 1 GB.
        acc.Add(S(T0.AddSeconds(30), P(1, "a", 15, 0), P(2, "a", 15, 0), P(3, "b", 0, (long)Gb)));
        var r = acc.Add(S(T0.AddSeconds(60), P(1, "a", 15, 0), P(2, "a", 15, 0), P(3, "b", 0, (long)Gb)));
        var a = Assert.Single(r.Minutes, m => m.Id == "a");
        Assert.Equal(25, a.Cpu, 3); // 50% for half the minute
        Assert.Equal(50, a.CpuPeak, 3);
        Assert.Equal(200, a.Memory); // both processes' memory at once
        var b = Assert.Single(r.Minutes, m => m.Id == "b");
        Assert.Equal((long)Gb, b.Writes);
        var all = Assert.Single(r.Minutes, m => m.Id == AppIds.All);
        Assert.Equal((long)Gb, all.Writes);
    }

    [Fact]
    public void Sleep_gaps_count_nothing_and_new_processes_count_from_their_start()
    {
        var acc = new UsageAccumulator(p => p.ImageName, cores: 1);
        acc.Add(S(T0, P(1, "a", 0, 0)));
        // Two minutes later (the PC slept): nothing counted across the gap.
        acc.Add(S(T0.AddMinutes(2), P(1, "a", 100, 999)));
        // A process that started after the last snapshot: all it did so far happened in this interval.
        var created = T0.AddMinutes(2).AddSeconds(1).ToFileTimeUtc();
        acc.Add(S(T0.AddMinutes(2).AddSeconds(5), P(1, "a", 100, 999), P(7, "c", 1, 500, created: created)));
        var r = acc.Add(S(T0.AddMinutes(3), P(1, "a", 100, 999)));
        Assert.Equal(0, r.Minutes.Single(m => m.Id == "a").Writes);
        Assert.Equal(500, r.Minutes.Single(m => m.Id == "c").Writes);
    }

    [Fact]
    public void Started_lists_programs_new_since_the_last_snapshot_and_everything_at_first()
    {
        var acc = new UsageAccumulator(p => p.ImageName, cores: 1);
        var first = acc.Add(S(T0, P(1, "a", 0, 0)));
        Assert.True(first.First);
        Assert.Equal(new[] { "a" }, first.Started);
        var next = acc.Add(S(T0.AddSeconds(5), P(1, "a", 0, 0), P(2, "b", 0, 0)));
        Assert.Equal(new[] { "b" }, next.Started);
        Assert.Empty(acc.Add(S(T0.AddSeconds(10), P(1, "a", 0, 0), P(2, "b", 0, 0))).Started);
    }

    [Fact]
    public void Hours_close_at_the_hour_and_hold_hourly_averages()
    {
        var acc = new UsageAccumulator(p => p.ImageName, cores: 1);
        var hours = new List<UsageRow>();
        double cpu = 0;
        for (int s = 0; s <= 3600 + 60; s += 5)
        {
            cpu += s <= 30 * 60 ? 5 : 0; // fully busy for the first half hour
            hours.AddRange(acc.Add(S(T0.AddSeconds(s), P(1, "a", cpu, s * 1000L))).Hours);
        }
        var a = Assert.Single(hours, h => h.Id == "a");
        Assert.Equal(T0, a.Start);
        Assert.InRange(a.Cpu, 49, 51);
        Assert.Equal(60, a.Minutes);
        Assert.InRange(a.Writes, 3590_000L, 3600_000L);
    }

    [Fact]
    public void Rows_and_events_round_trip_through_their_lines()
    {
        var row = new UsageRow(T0, "abc", 12.5, 80, 1234, 5, 6, 7.25, 50, 99, 1);
        Assert.Equal(row, UsageRow.Parse(row.ToLine()));
        Assert.Null(UsageRow.Parse("start_utc,program"));
        Assert.Null(UsageRow.Parse("2026-11-27T10:00,abc,1,2,3"));
        var e = new LimitEvent(T0, "abc", LimitKind.DiskWrites, 31.5 * Gb);
        Assert.Equal(e.Id, LimitEvent.Parse(e.ToLine())!.Id);
        Assert.Equal(e.Value, LimitEvent.Parse(e.ToLine())!.Value, 0);
    }

    [Fact]
    public void Ids_are_stable_short_and_ignore_letter_case()
    {
        var id = AppIds.For(@"C:\Program Files\X\x.exe", "x.exe");
        Assert.Equal(12, id.Length);
        Assert.Equal(id, AppIds.For(@"c:\program files\x\X.EXE", "x.exe"));
        Assert.NotEqual(id, AppIds.For("", "x.exe"));
        Assert.DoesNotContain(',', id);
    }

    [Fact]
    public void Tracker_records_30_gb_an_hour_once_per_hour_and_again_only_when_it_grows()
    {
        var tracker = new LimitTracker();
        var events = new List<LimitEvent>();
        // A driver-bug style writer: 0.5 GB a minute, 30 GB an hour.
        for (int m = 0; m < 120; m++)
            events.AddRange(tracker.Add(new[] { new UsageRow(T0.AddMinutes(m), "drv", 1, 1, 100, 0, (long)(0.5 * Gb), 0, 0, 0, 1) }));
        var writes = events.Where(e => e.Kind == LimitKind.DiskWrites).ToList();
        Assert.NotEmpty(writes);
        Assert.True(writes.Count <= 10, $"{writes.Count} events");
        Assert.Contains(writes, e => e.Value >= 29 * Gb);
        Assert.Equal(2, writes.Select(e => UsageAccumulator.Trim(e.Utc.AddMinutes(-1), TimeSpan.FromHours(1))).Distinct().Count());
    }

    [Fact]
    public void Tracker_averages_the_processor_over_the_chosen_minutes_and_ignores_totals()
    {
        var tracker = new LimitTracker { Limits = new ResourceLimits { CpuPercent = 50, CpuMinutes = 10 } };
        var events = new List<LimitEvent>();
        for (int m = 0; m < 9; m++)
            events.AddRange(tracker.Add(new[] { new UsageRow(T0.AddMinutes(m), "busy", 90, 90, 0, 0, 0, 0, 0, 0, 1),
                new UsageRow(T0.AddMinutes(m), AppIds.All, 90, 90, 0, 0, 0, 0, 0, 0, 1) }));
        // 9 minutes of 90% over a 10-minute window is 81%, already over the half limit (25%) it records from.
        Assert.Contains(events, e => e is { Id: "busy", Kind: LimitKind.Cpu });
        Assert.DoesNotContain(events, e => e.Id == AppIds.All);
        Assert.All(events.Where(e => e.Kind == LimitKind.Cpu), e => Assert.InRange(e.Value, 25, 90));
    }

    private static WatchedApp App(SignatureKind sig = SignatureKind.Signed, int createdDaysAgo = 400, int seenDaysAgo = 30) => new()
    {
        Id = "x", Name = "X", Signature = sig, FileCreatedUtc = T0.AddDays(-createdDaysAgo), FirstSeenUtc = T0.AddDays(-seenDaysAgo),
    };

    private static LimitEvent W(double gb, int hoursAgo) => new(T0.AddHours(-hoursAgo), "x", LimitKind.DiskWrites, gb * Gb);

    [Fact]
    public void Known_programs_need_two_different_hours_over_a_limit()
    {
        var limits = ResourceLimits.Default; // 10 GB an hour
        Assert.False(ResourceFlags.Judge(App(), new[] { W(31, 2) }, limits, false, T0).Flagged);
        Assert.Contains(ResourceFlags.Judge(App(), new[] { W(31, 2) }, limits, false, T0).Reasons, r => r.StartsWith("Not flagged yet"));
        var flag = ResourceFlags.Judge(App(), new[] { W(31, 2), W(30, 5) }, limits, false, T0);
        Assert.True(flag.Flagged);
        Assert.StartsWith("Wrote 31.0 GB in an hour", flag.Reasons[0]);
        // Below the limit, or older than 7 days, doesn't count.
        Assert.False(ResourceFlags.Judge(App(), new[] { W(8, 2), W(9, 5) }, limits, false, T0).Flagged);
        Assert.False(ResourceFlags.Judge(App(), new[] { W(31, 24 * 8), W(30, 24 * 9) }, limits, false, T0).Flagged);
    }

    [Fact]
    public void New_or_unsigned_programs_get_half_the_limits_and_are_flagged_the_first_time()
    {
        var limits = ResourceLimits.Default;
        var fresh = App(createdDaysAgo: 2, seenDaysAgo: 1);
        var flag = ResourceFlags.Judge(fresh, new[] { W(6, 1) }, limits, false, T0);
        Assert.True(flag.IsNew);
        Assert.True(flag.Flagged);
        var unsigned = ResourceFlags.Judge(App(SignatureKind.Unsigned), new[] { W(6, 1) }, limits, false, T0);
        Assert.True(unsigned.IsUnsigned && unsigned.Flagged);
        // Stricter off: the full limit, but still flagged the first time.
        Assert.False(ResourceFlags.Judge(fresh, new[] { W(6, 1) }, limits with { Stricter = false }, false, T0).Flagged);
        // Windows' own files are never new; an old file first seen lately isn't new either.
        Assert.False(ResourceFlags.IsNew(App(SignatureKind.Windows, createdDaysAgo: 1, seenDaysAgo: 1), T0));
        Assert.False(ResourceFlags.IsNew(App(createdDaysAgo: 400, seenDaysAgo: 1), T0));
    }

    [Fact]
    public void Trusted_programs_are_never_flagged_but_keep_their_reasons()
    {
        var flag = ResourceFlags.Judge(App(SignatureKind.Unsigned), new[] { W(40, 1), W(40, 3) }, ResourceLimits.Default, true, T0);
        Assert.False(flag.Flagged);
        Assert.True(flag.Trusted);
        Assert.NotEmpty(flag.Reasons);
    }

    [Fact]
    public void Limits_are_clamped_to_sensible_ranges()
    {
        var l = new ResourceLimits { WriteGbPerHour = 0, CpuPercent = 500, CpuMinutes = 0, GpuMinutes = 1000, MemoryGb = -1 }.Clamped();
        Assert.Equal(0.5, l.WriteGbPerHour);
        Assert.Equal(100, l.CpuPercent);
        Assert.Equal(1, l.CpuMinutes);
        Assert.Equal(60, l.GpuMinutes);
        Assert.Equal(0.25, l.MemoryGb);
        Assert.Equal(5 * Gb, ResourceLimits.Default.LimitFor(LimitKind.DiskWrites, strict: true));
    }

    [Fact]
    public void History_writes_reads_prunes_and_clears_its_own_files()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kc-rw-" + Guid.NewGuid().ToString("N"));
        try
        {
            var h = new ResourceHistory(dir);
            var now = T0.AddMinutes(30);
            h.AppendMinutes(new[] { new UsageRow(T0.AddMinutes(10), "a", 60, 100, 1, 2, 3, 0, 0, 0, 1), new UsageRow(T0.AddMinutes(11), "a", 30, 50, 1, 2, 3, 0, 0, 0, 1) });
            h.AppendHours(new[] { new UsageRow(T0.AddHours(-1), "a", 10, 90, 5, 6, 7, 0, 0, 0, 60) });
            h.AppendFlags(new[] { new LimitEvent(T0, "a", LimitKind.Memory, 5 * Gb) });
            h.SavePrograms(new[] { new WatchedApp { Id = "a", Name = "A", Signature = SignatureKind.Unsigned } });
            Assert.Equal(2, h.ReadMinutes(T0, now).Count);
            // Hours: the closed hour from its file, plus this hour's minutes so far as one row.
            var hours = h.ReadHours(T0.AddHours(-2), now);
            Assert.Equal(2, hours.Count);
            var open = hours.Single(r => r.Start == T0);
            Assert.Equal(1.5, open.Cpu, 3); // (60 + 30) / 60
            Assert.Equal(6, open.Writes);
            Assert.Single(h.ReadFlags(T0.AddDays(-7), now));
            Assert.Equal(SignatureKind.Unsigned, h.LoadPrograms().Single().Signature);

            // Totals over the hour: average processor, busiest hour of writes.
            var totals = ResourceHistory.Totals(h.ReadMinutes(T0, now), 60, hourRows: false).Single();
            Assert.Equal(1.5, totals.Cpu, 3);
            Assert.Equal(6, totals.WritesWorstHour);

            File.WriteAllText(Path.Combine(dir, "hours 2026-01-01.csv"), "x");
            File.WriteAllText(Path.Combine(dir, "minutes 2026-11-01.csv"), "x");
            File.WriteAllText(Path.Combine(dir, "notes.csv"), "x");
            Assert.Equal(2, h.Prune(now, keepDays: 30));
            Assert.True(File.Exists(Path.Combine(dir, "notes.csv")));
            Assert.Single(h.ReadFlags(T0.AddDays(-7), now));
            h.Clear();
            Assert.Empty(h.ReadMinutes(T0, now));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void Chart_buckets_average_percentages_and_add_up_bytes()
    {
        var rows = new[]
        {
            new UsageRow(T0, "a", 10, 10, 100, 1, 10, 0, 0, 0, 1),
            new UsageRow(T0.AddMinutes(1), "a", 20, 20, 300, 1, 20, 0, 0, 0, 1),
            new UsageRow(T0.AddMinutes(7), "a", 50, 50, 50, 1, 5, 0, 0, 0, 1),
        };
        var cpu = UsageChart.Build(rows, T0, T0.AddMinutes(10), TimeSpan.FromMinutes(5), false, UsageMetric.Processor);
        Assert.Equal(2, cpu.Count);
        Assert.Equal(6, cpu[0].Value, 3); // (10 + 20) / 5 minutes
        Assert.Equal(10, cpu[1].Value, 3);
        var writes = UsageChart.Build(rows, T0, T0.AddMinutes(10), TimeSpan.FromMinutes(5), false, UsageMetric.DiskWrites);
        Assert.Equal(30, writes[0].Value);
        var mem = UsageChart.Build(rows, T0, T0.AddMinutes(10), TimeSpan.FromMinutes(5), false, UsageMetric.Memory);
        Assert.Equal(300, mem[0].Value);
    }

    [Theory]
    [InlineData("pid_1234_luid_0x00000000_0x0000D1B5_phys_0_eng_0_engtype_3D", 1234, "3D")]
    [InlineData("pid_8_luid_0x0_0x1_phys_0_eng_3_engtype_VideoDecode", 8, "VideoDecode")]
    [InlineData("pid_77_luid_0x0_0x1_phys_0", 77, "")]
    public void Gpu_counter_names_give_the_process_and_engine(string instance, int pid, string engine)
    {
        Assert.Equal((pid, engine), GpuInstance.Parse(instance));
    }

    [Fact]
    public void Gpu_counter_names_without_a_process_are_skipped() => Assert.Null(GpuInstance.Parse("luid_0x0_0x1_phys_0"));

    [Fact]
    public void Alert_wording_names_the_program_and_its_reason()
    {
        // The app's notification text is built from FlagResult; check the parts it relies on read well.
        var flag = ResourceFlags.Judge(App(SignatureKind.Unsigned), new[] { W(12, 1) }, ResourceLimits.Default, false, T0);
        Assert.Matches(@"^Wrote 12\.0 GB in an hour \(.+\)$", flag.Reasons[0]);
    }
}
