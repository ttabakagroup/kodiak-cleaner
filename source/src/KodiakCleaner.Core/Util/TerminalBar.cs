namespace KodiakCleaner.Core.Util;

/// <summary>
/// The moving progress bar at the bottom of the terminal while a command-line job runs (Ted, 2026-12-03: "cute and tidy"):
/// <c>  ⠋ [██████████░░░░░░░░░░]  12/48  25%  1:05  Microsoft Edge: Cache</c>. Each step's line prints above it and the bar is
/// drawn again underneath, so the output stays a clean list. Only drawn on a real terminal (never when the output goes to a file),
/// in plain characters when the terminal can't show the block ones.
/// </summary>
public static class TerminalBar
{
    public const int BarWidth = 20;

    /// <summary>The bar for the step on its own (0.9.30, Ted: "progress bars for each step or action").</summary>
    public const int StepWidth = 10;

    /// <summary>A step gets its own bar and clock once it has run this long, so quick items don't flicker one in.</summary>
    public static readonly TimeSpan StepShownAfter = TimeSpan.FromSeconds(2);

    /// <summary>The spinner when the terminal shows Unicode, and the plain one when it doesn't.</summary>
    public static readonly string[] Spinner = { "⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏" };
    public static readonly string[] PlainSpinner = { "|", "/", "-", "\\" };

    /// <summary>
    /// One frame of the bar, at most <paramref name="width"/> - 1 characters (so it never wraps onto a new line).
    /// <paramref name="total"/> 0 means it can't tell how far along it is: the bar then shows a block sliding back and forth.
    /// </summary>
    /// <param name="unicode">The terminal's font has every character (Windows Terminal): the dotted spinner and "…".</param>
    /// <param name="blocks">It can show the block characters (every Windows console font can, with UTF-8 output).</param>
    /// <param name="itemPercent">How far through the current item (a long one such as Wipe Free Space): it moves the bar between items.</param>
    /// <param name="stepElapsed">How long the current item has run. From <see cref="StepShownAfter"/> on, the step gets its own small bar
    /// (filled by <paramref name="itemPercent"/>, or a block going back and forth when the tool can't say) and its own clock, so a long
    /// step such as compressing Windows plainly keeps moving.</param>
    public static string Render(int done, int total, string now, TimeSpan elapsed, int frame, int width, bool unicode, bool blocks = true,
        double? itemPercent = null, TimeSpan? stepElapsed = null)
    {
        blocks |= unicode;
        char full = blocks ? '█' : '#', empty = blocks ? '░' : '.';
        var spinner = unicode ? Spinner : PlainSpinner;
        var spin = spinner[((frame % spinner.Length) + spinner.Length) % spinner.Length];
        string bar;
        string count;
        if (total > 0)
        {
            var d = Math.Clamp(done, 0, total);
            var part = d < total && itemPercent is { } ip ? Math.Clamp(ip, 0, 100) / 100 : 0;
            var fraction = (d + part) / total;
            var filled = Math.Min(BarWidth, (int)Math.Round(BarWidth * fraction));
            bar = new string(full, filled) + new string(empty, BarWidth - filled);
            count = $"{Math.Min(d + 1, total)}/{total}  {(int)(100 * fraction),3}%";
        }
        else
        {
            // No count: a short block slides back and forth.
            const int block = 4;
            var span = BarWidth - block;
            var pos = frame % (2 * span);
            if (pos > span) pos = 2 * span - pos;
            bar = new string(empty, pos) + new string(full, block) + new string(empty, span - pos);
            count = "";
        }
        var time = Clock(elapsed);
        var step = "";
        if (stepElapsed is { } se && (se >= StepShownAfter || itemPercent is not null))
        {
            string stepBar, stepPct;
            if (itemPercent is { } p)
            {
                var f = (int)Math.Round(StepWidth * Math.Clamp(p, 0, 100) / 100);
                stepBar = new string(full, f) + new string(empty, StepWidth - f);
                stepPct = $"{(int)Math.Clamp(p, 0, 100),3}%  ";
            }
            else
            {
                const int block = 3;
                var span = StepWidth - block;
                var pos = frame % (2 * span);
                if (pos > span) pos = 2 * span - pos;
                stepBar = new string(empty, pos) + new string(full, block) + new string(empty, span - pos);
                stepPct = "";
            }
            step = $"| step [{stepBar}] {stepPct}{Clock(se)}  ";
        }
        var head = $"  {spin} [{bar}]  {(count.Length > 0 ? count + "  " : "")}{time}  {step}";
        var max = Math.Max(10, width - 1);
        var text = head + Fit(now, max - head.Length, unicode);
        return text.Length <= max ? text : text[..(max - 1)] + (unicode ? "…" : "~");
    }

    /// <summary>
    /// Fits "Advanced Cleaning: Compress System Installation: 42,310 files compressed" into <paramref name="room"/> characters while
    /// keeping the live part at the end readable: it drops the group name first, then shortens the step's name, and only cuts the end
    /// when even that isn't enough.
    /// </summary>
    internal static string Fit(string now, int room, bool unicode)
    {
        if (now.Length <= room || room <= 0) return now;
        var parts = now.Split(": ");
        if (parts.Length >= 3)
        {
            now = string.Join(": ", parts[1..]);
            if (now.Length <= room) return now;
            parts = parts[1..];
        }
        if (parts.Length < 2) return now;
        var detail = parts[^1];
        var name = string.Join(": ", parts[..^1]);
        var dots = unicode ? "…" : "~";
        var keep = room - detail.Length - 2 - dots.Length;
        return keep >= 6 ? name[..Math.Min(name.Length, keep)].TrimEnd() + dots + ": " + detail : now;
    }

    /// <summary>
    /// The start of every machine-readable progress line (Ted, 0.9.32, for his Fresh Start launcher): printed automatically when another
    /// program captures the output, or on request with /progress.
    /// </summary>
    public const string ProgressPrefix = "@progress ";

    /// <summary>An @progress line comes at least this often while nothing changes, so a reader can tell Kodiak Cleaner is still working.</summary>
    public static readonly TimeSpan ProgressEvery = TimeSpan.FromSeconds(5);

    /// <summary>
    /// One /progress line: <c>@progress {"state":"running","done":29,"total":98,"percent":29.6,"step":"Compress System Installation",
    /// "stepPercent":null,"stepSeconds":210,"detail":"42,310 files compressed","elapsedSeconds":250}</c>. "percent" is the whole run
    /// (finished steps plus the share of the current one); "stepPercent" is null when the tool can't tell how far along it is, which
    /// means show a moving bar. "state" is "running", then "done" (or "stopped") on the last line, which also carries "exitCode"
    /// and "problems" (a list of what went wrong, empty when nothing did; both null before). Always one line, ASCII-safe JSON.
    /// </summary>
    public static string ProgressLine(string state, int done, int total, string step, string? detail, double? stepPercent,
        TimeSpan? stepElapsed, TimeSpan elapsed, int? exitCode = null, IReadOnlyList<string>? problems = null,
        string? report = null)
    {
        double? sp = stepPercent is { } p ? Math.Round(Math.Clamp(p, 0, 100), 1) : null;
        var d = total > 0 ? Math.Clamp(done, 0, total) : done;
        double? percent = total > 0
            ? Math.Round(100.0 * (d + (d < total ? (sp ?? 0) / 100 : 0)) / total, 1)
            : null;
        if (state == "done" && total > 0) percent = 100; // finished, even when some steps were skipped
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            state,
            done = d,
            total,
            percent,
            step,
            stepPercent = sp,
            stepSeconds = stepElapsed is { } se ? (int)se.TotalSeconds : (int?)null,
            detail = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim(),
            elapsedSeconds = (int)elapsed.TotalSeconds,
            exitCode,
            problems, // the last line only: what went wrong, one line each (0.9.33), so exit code 1 comes with its reasons
            report, // the last line only: the detailed report's full path when one was saved (2026-12-05), else null
        });
        return ProgressPrefix + json;
    }

    /// <summary>"3:05", or "1:02:03" from an hour on.</summary>
    public static string Clock(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{(int)t.TotalMinutes}:{t:ss}";

    /// <summary>The escape for Windows Terminal's own progress (tab and taskbar): <paramref name="percent"/> null clears it.</summary>
    public static string TaskbarProgress(int? percent, bool indeterminate = false) =>
        percent is null && !indeterminate ? "\u001b]9;4;0;0\u0007"
        : indeterminate ? "\u001b]9;4;3;0\u0007"
        : $"\u001b]9;4;1;{Math.Clamp(percent!.Value, 0, 100)}\u0007";
}
