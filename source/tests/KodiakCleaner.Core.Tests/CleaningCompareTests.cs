using System.IO.Compression;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Compare cleanings and Big Cleaning Safeguard (Ted, 2026-12-06).</summary>
public class CleaningCompareTests
{
    private const long MB = 1024 * 1024, GB = 1024 * MB;

    private static CleaningRecord Rec(int day, long bytes, bool scan = false, params (string Name, long Bytes)[] items) => new()
    {
        Title = "Cleaning", Started = new DateTime(2026, 12, day, 9, 0, 0), Bytes = bytes, ScanOnly = scan,
        Items = items.Select(i => new CleaningRecordItem("Windows", i.Name, "", i.Bytes, 1, false, false)).ToList(),
    };

    [Fact]
    public void Usual_is_the_median_of_earlier_real_cleanings()
    {
        var all = new[] { Rec(1, 100 * MB), Rec(2, 300 * MB), Rec(3, 200 * MB), Rec(4, 9 * GB, scan: true), Rec(5, 0), Rec(6, 5 * GB) };
        Assert.Equal(200 * MB, CleaningCompare.Usual(all, new DateTime(2026, 12, 6)));
        Assert.Null(CleaningCompare.Usual(all, new DateTime(2026, 12, 3))); // only two before it
    }

    [Theory]
    [InlineData(5L * 1024 * 1024 * 1024, CleaningLevel.MuchMore)]
    [InlineData(400L * 1024 * 1024, CleaningLevel.More)]       // 2x but under the 500 MB jump
    [InlineData(200L * 1024 * 1024, CleaningLevel.Usual)]
    [InlineData(50L * 1024 * 1024, CleaningLevel.Less)]
    public void Levels(long bytes, CleaningLevel level) => Assert.Equal(level, CleaningCompare.Level(bytes, 200 * MB));

    [Fact]
    public void No_history_means_no_label() => Assert.Equal("", CleaningCompare.Label(5 * GB, null));

    [Fact]
    public void Item_changes_biggest_first_and_new_items_count()
    {
        var a = Rec(1, 300 * MB, false, ("Temp", 100 * MB), ("Logs", 200 * MB));
        var b = Rec(2, 3 * GB, false, ("Temp", 100 * MB), ("Logs", 100 * MB), ("Update Cleanup", 2 * GB));
        var changes = CleaningCompare.ItemChanges(a, b);
        Assert.Equal(["Update Cleanup", "Logs"], changes.Select(c => c.Name));
        Assert.Equal(2 * GB, changes[0].Change);
        Assert.Equal(-100 * MB, changes[1].Change);
        Assert.Contains("more", CleaningCompare.Contrast(a, b));
        Assert.Same(a, CleaningCompare.Previous(new[] { a, b }, b));
    }

    [Fact]
    public void Big_when_over_the_limit_or_much_more_than_usual()
    {
        Assert.Null(BigCleaning.Why(1 * GB, 800 * MB, 5));
        Assert.Contains("5 GB limit", BigCleaning.Why(6 * GB, null, 5));
        Assert.Contains("the usual", BigCleaning.Why(2 * GB, 100 * MB, 5));
        Assert.Equal(BigCleaning.DefaultSizeGb, BigCleaning.NormalizeSize(7));
    }

    [Fact]
    public void Backup_zips_files_under_their_full_path_and_skips_missing_ones()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kc-big-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "a.tmp");
            File.WriteAllText(file, "hello");
            var (zip, saved, missed) = BigCleaning.BackUp(new[] { new FoundFile(file, 5), new FoundFile(Path.Combine(dir, "gone.tmp"), 9) },
                Path.Combine(dir, "Backups"), new DateTime(2026, 12, 6, 7, 15, 0));
            Assert.Equal((1, 1), (saved, missed));
            Assert.EndsWith("2026-12-06 071500 Cleaning.zip", zip);
            using var archive = ZipFile.OpenRead(zip);
            Assert.Equal(BigCleaning.EntryName(file), archive.Entries.Single().FullName);
            Assert.DoesNotContain(":", archive.Entries.Single().FullName);
        }
        finally { Directory.Delete(dir, true); }
    }
}
