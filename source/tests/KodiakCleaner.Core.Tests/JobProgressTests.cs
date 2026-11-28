using KodiakCleaner.Core.Tools.Discs;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>One overall percentage for a whole USB Writer job (Ted, 2026-11-28).</summary>
public class JobProgressTests
{
    private sealed class Last : IProgress<UsbProgress>
    {
        public UsbProgress? Value;
        public void Report(UsbProgress value) => Value = value;
    }

    [Fact]
    public void Steps_add_up_by_weight_and_say_which_step()
    {
        var seen = new Last();
        var job = new JobProgress(seen).Add("a", 1).Add("b", 3);
        job.Begin("a");
        job.Report(new UsbProgress("A", 0.5));
        Assert.Equal(0.125, seen.Value!.Fraction!.Value, 6);
        Assert.Equal("Step 1 of 2 · A", seen.Value.Step);
        job.Begin("b");
        job.Report(new UsbProgress("B", 0.5));
        Assert.Equal(0.625, seen.Value.Fraction!.Value, 6);
        Assert.StartsWith("Step 2 of 2", seen.Value.Step);
    }

    [Fact]
    public void A_step_without_a_percentage_holds_the_bar_and_it_never_goes_back()
    {
        var seen = new Last();
        var job = new JobProgress(seen).Add("a", 1).Add("b", 1);
        job.Begin("a");
        job.Report(new UsbProgress("A", 0.8));
        job.Report(new UsbProgress("A again", 0.1)); // a sub-step starting over
        Assert.Equal(0.4, seen.Value!.Fraction!.Value, 6);
        job.Begin("b");
        job.Report(new UsbProgress("B", null));
        Assert.Equal(0.5, seen.Value.Fraction!.Value, 6);
        job.Begin("a"); // already passed: nothing changes
        Assert.Equal(2, job.Current);
    }

    [Fact]
    public void The_writer_replaces_the_placeholder_with_its_own_steps()
    {
        var seen = new Last();
        var job = new JobProgress(seen).Add("wipe", 1).Add(JobProgress.Placeholder, 9);
        job.Begin("wipe");
        job.Report(new UsbProgress("Wiping", 1));
        Assert.Equal(0.1, seen.Value!.Fraction!.Value, 6);
        job.Begin(JobProgress.Placeholder);
        job.Plan([("partition", 1), ("copy", 8), ("skipped", 0)]);
        Assert.Equal(3, job.Count);
        job.Begin("copy");
        job.Report(new UsbProgress("Copying", 0.5));
        Assert.Equal(0.6, seen.Value.Fraction!.Value, 6);
        Assert.StartsWith("Step 3 of 3", seen.Value.Step);
    }

    [Fact]
    public void For_reuses_a_job_and_wraps_anything_else()
    {
        var job = new JobProgress(null);
        Assert.Same(job, JobProgress.For(job));
        Assert.NotNull(JobProgress.For(null));
    }

    [Fact]
    public void Convert_estimate_is_a_rounded_range_and_fast_is_quicker()
    {
        var (lo, hi) = UsbPlans.ConvertMinutes(4_500_000_000, fast: false);
        var (flo, fhi) = UsbPlans.ConvertMinutes(4_500_000_000, fast: true);
        Assert.Equal((15, 30), (lo, hi));
        Assert.True(flo < lo && fhi < hi);
        Assert.Equal(0, lo % 5);
        Assert.Equal((5, 10), UsbPlans.ConvertMinutes(100_000_000, true));
    }

    [Fact]
    public void The_first_edition_carries_most_of_the_conversion()
    {
        Assert.Equal((0.0, 1.0), UsbPlans.EditionShare(0, 1));
        var (f0, w0) = UsbPlans.EditionShare(0, 10);
        var (f9, w9) = UsbPlans.EditionShare(9, 10);
        Assert.Equal(0, f0);
        Assert.True(w0 > 0.5);
        Assert.Equal(1.0, f9 + w9, 6);
    }

    [Theory]
    [InlineData("Windows 11 Home", true)]
    [InlineData("Windows 11 Home Single Language", true)]
    [InlineData("Windows 11 Pro", true)]
    [InlineData("Windows 11 Enterprise", true)]
    [InlineData("Windows 11 Home N", false)]
    [InlineData("Windows 11 Pro N for Workstations", false)]
    [InlineData("Windows 11 Education", false)]
    [InlineData("Windows 11 Pro Education N", false)]
    [InlineData("Windows 10 Pro KN", false)]
    public void Editions_most_people_need_are_ticked(string name, bool ticked)
    {
        var (about, def) = UsbPlans.EditionInfo(name);
        Assert.Equal(ticked, def);
        Assert.False(string.IsNullOrWhiteSpace(about));
        if (name.EndsWith(" N") || name.Contains(" N ")) Assert.Contains("media apps", about);
    }

    [Fact]
    public void Each_step_is_timed_with_its_bytes()
    {
        var job = new JobProgress(null).Add("copy", 1000).Add("verify", 500);
        job.Begin("copy");
        job.Begin("verify");
        var steps = job.Finish();
        Assert.Equal(["Copy Files", "Check the Drive"], steps.Select(s => s.Name));
        Assert.Equal(1000, steps[0].Bytes);
        Assert.Equal(1000, steps[1].Bytes); // read back: the weight is half the bytes
    }

    [Fact]
    public void History_learns_this_PCs_conversion_speed_and_exports_csv()
    {
        var done = new JobRecord { Outcome = "Done", ConvertBytes = 4_000_000_000, FastConvert = true, Image = "Win \"11\".iso",
            Steps = [new JobStep { Key = "convert", Name = "Convert to Install.wim", Seconds = 400 }] };
        var failed = new JobRecord { Outcome = "Failed", ConvertBytes = 4_000_000_000, FastConvert = true, Steps = [new JobStep { Key = "convert", Seconds = 9999 }] };
        Assert.Equal(100, JobHistory.ConvertSecondsPerGb([done, failed], fast: true));
        Assert.Null(JobHistory.ConvertSecondsPerGb([done], fast: false));
        var csv = JobHistory.ToCsv([done]);
        Assert.StartsWith("When,Job,Image", csv);
        Assert.Contains("\"Win \"\"11\"\".iso\"", csv);
    }

    [Fact]
    public void Steps_are_weighed_by_this_PCs_own_speed()
    {
        var past = new JobRecord { Outcome = "Done", Steps =
        [
            new JobStep { Key = "copy", Seconds = 100, Weight = 1000 },   // 0.1 s per unit
            new JobStep { Key = "convert", Seconds = 900, Weight = 1000 }, // 0.9 s per unit
        ] };
        var rates = JobHistory.Rates([past]);
        var seen = new Last();
        var job = new JobProgress(seen) { Rates = rates }.Add("copy", 1000).Add("convert", 1000);
        job.Begin("copy");
        job.Report(new UsbProgress("Copying", 1));
        Assert.Equal(0.1, seen.Value!.Fraction!.Value, 6); // same weights, but copying is a tenth of the time
    }
}
