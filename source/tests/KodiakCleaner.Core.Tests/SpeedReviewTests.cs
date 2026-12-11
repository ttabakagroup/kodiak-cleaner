using System.Collections.Concurrent;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Speed review (Ted, 2026-12-11): faster Analyze, Large Files and long lists must find exactly what they found before.</summary>
public sealed class SpeedReviewTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kc-speed-" + Guid.NewGuid().ToString("N"));

    public SpeedReviewTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private string Write(string relative, int bytes)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    [Fact]
    public void Analyze_reads_sizes_from_the_listing_and_still_matches_the_pattern()
    {
        Write("a.log", 10);
        Write("sub/b.log", 20);
        Write("sub/deeper/c.log", 30);
        Write("keep.txt", 1000);
        Write("thumbcache_1.db", 40);
        Write("other.db", 50);

        var logs = FileCleaner.Analyze(new[] { new CleanRule(_root, "*.log") });
        Assert.Equal(3, logs.Files.Count);
        Assert.Equal(60, logs.TotalBytes);

        var thumbs = FileCleaner.Analyze(new[] { new CleanRule(_root, "thumbcache_*.db", Recursive: false) });
        Assert.Equal(40, Assert.Single(thumbs.Files).Size);

        var everything = FileCleaner.Analyze(new[] { new CleanRule(_root) });
        Assert.Equal(6, everything.Files.Count);
        Assert.Equal(1150, everything.TotalBytes);
        Assert.All(everything.Files, f => Assert.True(File.Exists(f.Path)));
    }

    [Fact]
    public void Analyze_still_keeps_recent_files_by_their_newest_date()
    {
        var now = DateTime.UtcNow;
        var old = Write("old.tmp", 5);
        File.SetCreationTimeUtc(old, now.AddDays(-5));
        File.SetLastWriteTimeUtc(old, now.AddDays(-5));
        var fresh = Write("fresh.tmp", 7);
        File.SetLastWriteTimeUtc(fresh, now.AddMinutes(-5));

        var result = FileCleaner.Analyze(new[] { new CleanRule(_root, MinAge: TimeSpan.FromDays(1)) }, nowUtc: now);

        Assert.Equal(old, Assert.Single(result.Files).Path);
    }

    [Fact]
    public async Task Read_ahead_gives_results_in_order_and_reads_only_items_that_may_run_alongside()
    {
        // Items 0-9; odd ones may run alongside, even ones only in their turn.
        var items = Enumerable.Range(0, 10).ToList();
        var ran = new ConcurrentDictionary<int, int>();
        int running = 0, most = 0;
        void Work(int i)
        {
            var now = Interlocked.Increment(ref running);
            lock (ran) most = Math.Max(most, now);
            Thread.Sleep(20);
            ran.AddOrUpdate(i, 1, (_, n) => n + 1);
            Interlocked.Decrement(ref running);
        }

        var order = new List<int>();
        using (var ahead = new ReadAhead<int>(items, i => i % 2 == 1, Work, width: 4))
        {
            for (int i = 0; i < items.Count; i++)
            {
                var early = ahead.Take(i);
                if (i % 2 == 0) Assert.Null(early); // never read early
                else Assert.NotNull(early);          // already started when its turn came
                if (early is null) Work(items[i]);
                else await early;
                order.Add(i);
            }
            Assert.Equal(0, ahead.Waiting);
        }

        Assert.Equal(items, order);
        Assert.All(items, i => Assert.Equal(1, ran[i])); // each item done exactly once
        Assert.True(most <= 4, $"at most four at once, saw {most}");
    }

    [Fact]
    public void Read_ahead_stopped_early_leaves_no_unseen_errors()
    {
        var items = Enumerable.Range(0, 6).ToList();
        using (var ahead = new ReadAhead<int>(items, _ => true, _ => throw new IOException("gone")))
        {
            var first = ahead.Take(0);
            Assert.NotNull(ahead.Take(1));
            Assert.Null(first); // item 0 was never read early: the caller runs it
            Assert.True(ahead.Waiting > 0);
        }
        // Disposing looked at every early item's error; the test runner would report an unobserved task exception otherwise.
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    [Fact]
    public void Large_files_walk_reads_every_folder_once()
    {
        for (int d = 0; d < 12; d++)
            for (int f = 0; f < 5; f++) Write(Path.Combine($"d{d}", $"s{f}", $"f{f}.bin"), 1000 + d * 10 + f);
        Write("top.bin", 9999);
        Write("tiny.bin", 3);

        var found = LargeFileFinder.Find(_root, 1000, 100, Array.Empty<string>(), (_, _, _) => null, CancellationToken.None);

        Assert.Equal(61, found.Count);
        Assert.Equal(61, found.Select(f => f.Path).Distinct().Count());
        Assert.Equal("top.bin", Path.GetFileName(found[0].Path));
        Assert.Equal(found.OrderByDescending(f => f.Size).Select(f => f.Size), found.Select(f => f.Size));
    }

    [Fact]
    public void Large_files_uses_the_file_table_with_the_same_rules_as_the_walk()
    {
        var guarded = Path.Combine(_root, "Windows");
        var big = Path.Combine(_root, "big.iso");
        var hidden = Path.Combine(_root, "secret.bin");
        var small = Path.Combine(_root, "small.txt");
        var guardedTold = false;
        var when = new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        var found = LargeFileFinder.Find(_root, 1000, 10, new[] { guarded }, (root, keep, _) =>
        {
            guardedTold = !keep(guarded, FileAttributes.Directory) && !keep(Path.Combine(_root, "Hidden"), FileAttributes.Hidden | FileAttributes.Directory)
                          && keep(Path.Combine(_root, "Movies"), FileAttributes.Directory);
            return new List<NtfsFileTable.TableFile>
            {
                new(big, 50_000, when, FileAttributes.Archive),
                new(hidden, 90_000, when, FileAttributes.Hidden),
                new(small, 10, when, FileAttributes.Normal),
            };
        }, CancellationToken.None);

        Assert.True(guardedTold);
        var file = Assert.Single(found);
        Assert.Equal(big, file.Path);
        Assert.Equal(when.ToLocalTime(), file.Modified);
    }
}
