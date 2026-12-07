using KodiakCleaner.Core.Tools.ResourceWatch;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>"Is This Normal?" (Ted, 2026-12-07): programs using more than they usually do.</summary>
public class ResourceTrendsTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
    private const long GB = 1L << 30;

    private static WatchedApp App(string id, string name = "Driver Helper", bool isNew = false, SignatureKind sig = SignatureKind.Signed) => new()
    {
        Id = id, Name = name, Path = @"C:\Program Files\Vendor\" + name + ".exe", Signature = sig,
        FirstSeenUtc = isNew ? Now.AddDays(-2) : Now.AddDays(-60), FileCreatedUtc = isNew ? Now.AddDays(-2) : Now.AddDays(-400),
    };

    /// <summary>One hour row per hour, <paramref name="hours"/> back from <paramref name="end"/>, all with the same numbers.</summary>
    private static IEnumerable<UsageRow> Hours(string id, DateTime end, int hours, double cpu = 1, long writes = 0, long memory = 100L << 20, double gpu = 0, int minutes = 60)
    {
        for (int h = 1; h <= hours; h++)
            yield return new UsageRow(end.AddHours(-h), id, cpu, cpu, memory, 0, writes, gpu, gpu, 0, minutes);
    }

    private static List<AppTrend> Find(IEnumerable<UsageRow> rows, params WatchedApp[] apps) =>
        ResourceTrends.Find(rows, apps, TrendAccepted.Parse([]), new HashSet<string>(), Now);

    [Fact]
    public void Writes_jumping_from_hundreds_of_megabytes_to_thirty_gigabytes_an_hour_are_listed()
    {
        var rows = Hours("a1", Now.AddDays(-1), 24 * 10, writes: 200L << 20).Concat(Hours("a1", Now, 20, writes: 30 * GB));
        var t = Assert.Single(Find(rows, App("a1")));
        var c = Assert.Single(t.Changes);
        Assert.Equal(TrendMetric.DiskWrites, c.Metric);
        Assert.False(c.Steady);
        Assert.Equal("Using more than it usually does", t.Headline);
        Assert.Contains("usually", c.Describe());
    }

    [Fact]
    public void Use_about_the_same_as_usual_is_not_listed()
    {
        var rows = Hours("a1", Now.AddDays(-1), 24 * 10, cpu: 4).Concat(Hours("a1", Now, 20, cpu: 5));
        Assert.Empty(Find(rows, App("a1")));
    }

    [Fact]
    public void A_big_jump_that_stays_under_the_floor_is_not_listed()
    {
        // 0.5% to 6% processor is twelve times as much, but still small.
        var rows = Hours("a1", Now.AddDays(-1), 24 * 10, cpu: 0.5).Concat(Hours("a1", Now, 20, cpu: 6));
        Assert.Empty(Find(rows, App("a1")));
    }

    [Fact]
    public void Hours_are_scaled_to_the_minutes_the_program_ran()
    {
        // 5% of the hour over 6 minutes = 50% while it ran.
        var r = new UsageRow(Now, "a1", 5, 50, 0, 0, GB / 10, 0, 0, 0, 6);
        Assert.Equal(50, ResourceTrends.Value(r, TrendMetric.Cpu), 3);
        Assert.InRange(ResourceTrends.Value(r, TrendMetric.DiskWrites), GB - 100, GB + 100);
    }

    [Fact]
    public void A_new_program_with_no_history_is_listed_when_already_busy()
    {
        var rows = Hours("n1", Now, 10, cpu: 40);
        var t = Assert.Single(Find(rows, App("n1", "Unknown Miner", isNew: true, sig: SignatureKind.Unsigned)));
        Assert.True(t.IsNew);
        Assert.True(t.IsUnsigned);
        Assert.Equal("A new program that's already busy", t.Headline);
    }

    [Fact]
    public void An_older_program_with_too_little_history_is_not_judged()
    {
        Assert.Empty(Find(Hours("a1", Now, 10, cpu: 40), App("a1")));
    }

    [Fact]
    public void A_program_busy_almost_every_hour_for_days_is_listed_as_steady()
    {
        var rows = Hours("s1", Now.AddDays(-1), 24 * 5, cpu: 55).Concat(Hours("s1", Now, 20, cpu: 56));
        var t = Assert.Single(Find(rows, App("s1", "Always Busy")));
        Assert.True(Assert.Single(t.Changes).Steady);
        Assert.Equal("Busy most of the time it runs", t.Headline);
    }

    [Fact]
    public void A_program_steadily_under_its_limit_is_not_listed()
    {
        // A photo editor at 13% processor and 2.7 GB memory every hour is normal work, not a worry.
        var rows = Hours("p1", Now.AddDays(-1), 24 * 10, cpu: 13, memory: 2700L << 20).Concat(Hours("p1", Now, 20, cpu: 14, memory: 2800L << 20));
        Assert.Empty(Find(rows, App("p1", "Photo Studio")));
    }

    [Fact]
    public void Thats_normal_stops_the_listing_until_use_climbs_well_past_it()
    {
        var app = App("s1", "Always Busy");
        var rows = Hours("s1", Now.AddDays(-1), 24 * 5, cpu: 55).Concat(Hours("s1", Now, 20, cpu: 56)).ToList();
        var accepted = TrendAccepted.Parse([]);
        accepted.Accept(Find(rows, app)[0]);
        var again = TrendAccepted.Parse(accepted.ToEntries()); // survives Settings
        Assert.Empty(ResourceTrends.Find(rows, [app], again, new HashSet<string>(), Now));
        // Three times the accepted level lists it again.
        var higher = Hours("s1", Now.AddDays(-1), 24 * 5, cpu: 55).Concat(Hours("s1", Now, 20, cpu: 100 * 1.9));
        Assert.Single(ResourceTrends.Find(higher, [app], again, new HashSet<string>(), Now));
    }

    [Fact]
    public void Trusted_programs_and_special_rows_are_never_listed()
    {
        var rows = Hours("a1", Now.AddDays(-1), 24 * 10, writes: 1L << 20).Concat(Hours("a1", Now, 20, writes: 30 * GB))
            .Concat(Hours(AppIds.All, Now, 20, cpu: 90)).ToList();
        Assert.Empty(ResourceTrends.Find(rows, [App("a1")], TrendAccepted.Parse([]), new HashSet<string> { "a1" }, Now));
    }

    [Fact]
    public void Memory_needs_twice_its_usual_level()
    {
        var rows = Hours("m1", Now.AddDays(-1), 24 * 10, memory: 2 * GB).Concat(Hours("m1", Now, 10, memory: 5 * GB));
        Assert.Equal(TrendMetric.Memory, Assert.Single(Assert.Single(Find(rows, App("m1"))).Changes).Metric);
    }

    [Fact]
    public void Accepted_entries_skip_bad_text()
    {
        var a = TrendAccepted.Parse(["a1:Cpu=12.5", "junk", "b2:Nope=3", "c3:Gpu=-1", "d4:DiskWrites=1073741824"]);
        Assert.Equal(12.5, a.Level("a1", TrendMetric.Cpu));
        Assert.Equal(0, a.Level("c3", TrendMetric.Gpu));
        Assert.Equal(["a1:Cpu=12.5", "d4:DiskWrites=1073741824"], a.ToEntries());
    }

    [Fact]
    public void Median_of_an_even_list_is_the_middle_pair()
    {
        Assert.Equal(2.5, ResourceTrends.Median([4, 1, 3, 2]));
        Assert.Equal(0, ResourceTrends.Median([]));
    }
}
