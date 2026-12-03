using System.Globalization;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// How far a running Windows task has got: a line in plain words, 0 to 100 when that can be told (null otherwise), and a shorter
/// line for a narrow place such as the Cleaner's Result column (null = use <see cref="Text"/>).
/// </summary>
public sealed record TaskProgress(string Text, double? Percent, string? Brief = null);

/// <summary>
/// Turns a free-space wipe's progress into plain words (Ted, 2026-12-03: "I'm not sure what the free-space option does... some progress
/// indicator to know whether it's actually zeroing the space"): what is being written, how much of how much, which pass, the
/// writing speed and the time left. "Writing zeros: 12.4 GB of 80.0 GB (pass 1 of 1) · 95 MB/s · about 14 min left".
/// </summary>
public sealed class WipeMeter
{
    /// <summary>No speed is shown until a pass has run this long, so the first burst into the drive's cache doesn't mislead.</summary>
    public static readonly TimeSpan MinTime = TimeSpan.FromSeconds(3);

    private readonly Func<DateTime> _now;
    private int _pass;
    private DateTime _passStart;
    private long _passStartBytes;

    public WipeMeter(Func<DateTime>? now = null) => _now = now ?? (() => DateTime.UtcNow);

    /// <summary>Bytes per second in the current pass so far; null until there's enough to go on.</summary>
    public double? Speed { get; private set; }

    /// <summary>The time left for every pass still to run, at the current speed; null while the speed isn't known.</summary>
    public TimeSpan? Remaining { get; private set; }

    public const string Starting = "Checking how much free space there is…";

    /// <summary>"Zeros" → "Writing zeros"; what each pass writes, in plain words.</summary>
    public static string Doing(WipePass pass) => pass.Fill switch
    {
        null => "Writing random data",
        0x00 => "Writing zeros",
        0xFF => "Writing ones",
        var b => $"Writing 0x{b:X2}",
    };

    /// <summary>0 to 100 over every pass; removing the filler files at the end of the last pass counts as done.</summary>
    public static double Percent(WipeProgress p) =>
        p.Passes < 1 ? 0
        : Math.Clamp(100.0 * ((p.Pass - 1) + (p.BytesTotal > 0 ? Math.Min(1, (double)p.BytesWritten / p.BytesTotal) : 0)) / p.Passes, 0, 100);

    /// <summary>Records <paramref name="p"/> and describes it.</summary>
    /// <param name="timeLeft">Add the time left (the Drive Wiper card shows it on its own line already).</param>
    public string Describe(WipeProgress p, bool timeLeft = true)
    {
        var now = _now();
        if (p.Pass != _pass || p.BytesWritten < _passStartBytes)
        {
            _pass = p.Pass;
            _passStart = now;
            _passStartBytes = p.BytesWritten;
            Speed = null;
            Remaining = null;
        }

        if (p.Stage == WipeStage.Removing)
            return p.Pass < p.Passes
                ? $"Pass {p.Pass} of {p.Passes} done ({ByteSize.Format(p.BytesWritten)} written). Removing the filler files before the next pass…"
                : $"{ByteSize.Format(p.BytesWritten)} written. Removing the filler files and giving the space back…";

        var spent = now - _passStart;
        var gained = p.BytesWritten - _passStartBytes;
        if (spent >= MinTime && gained > 0)
        {
            Speed = gained / spent.TotalSeconds;
            // This pass's rest, then every later pass (about the same size: the free space comes back between passes).
            var left = Math.Max(0, p.BytesTotal - p.BytesWritten) + (long)(p.Passes - p.Pass) * p.BytesTotal;
            Remaining = TimeSpan.FromSeconds(left / Speed.Value);
        }

        var patterns = WipeMethods.ForCount(p.Passes);
        var doing = p.Pass >= 1 && p.Pass <= patterns.Count ? Doing(patterns[p.Pass - 1]) : "Writing";
        var text = $"{doing}: {ByteSize.Format(p.BytesWritten)} of {ByteSize.Format(p.BytesTotal)} (pass {p.Pass} of {p.Passes})";
        if (Speed is { } speed) text += " · " + FormatSpeed(speed);
        if (timeLeft && Remaining is { } r) text += " · " + ProgressClock.FormatRemaining(r);
        return text;
    }

    /// <summary>The short form for a narrow column: "Writing zeros: 12.4 GB of 80.0 GB", or "Removing the filler files…".</summary>
    public static string Brief(WipeProgress p)
    {
        if (p.Stage == WipeStage.Removing) return "Removing the filler files…";
        var patterns = WipeMethods.ForCount(p.Passes);
        var doing = p.Pass >= 1 && p.Pass <= patterns.Count ? Doing(patterns[p.Pass - 1]) : "Writing";
        return $"{doing}: {ByteSize.Format(p.BytesWritten)} of {ByteSize.Format(p.BytesTotal)}";
    }

    /// <summary>"95 MB/s", "1.2 GB/s", "820 KB/s".</summary>
    public static string FormatSpeed(double bytesPerSecond) => bytesPerSecond switch
    {
        >= 1024d * 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytesPerSecond / (1024d * 1024 * 1024):0.0} GB/s"),
        >= 1024d * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytesPerSecond / (1024d * 1024):0} MB/s"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{Math.Max(0, bytesPerSecond) / 1024:0} KB/s"),
    };
}
