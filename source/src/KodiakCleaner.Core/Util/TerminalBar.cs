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
    public static string Render(int done, int total, string now, TimeSpan elapsed, int frame, int width, bool unicode, bool blocks = true,
        double? itemPercent = null)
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
        var time = elapsed.TotalHours >= 1 ? $"{(int)elapsed.TotalHours}:{elapsed:mm\\:ss}" : $"{(int)elapsed.TotalMinutes}:{elapsed:ss}";
        var text = $"  {spin} [{bar}]  {(count.Length > 0 ? count + "  " : "")}{time}  {now}";
        var max = Math.Max(10, width - 1);
        return text.Length <= max ? text : text[..(max - 1)] + (unicode ? "…" : "~");
    }

    /// <summary>The escape for Windows Terminal's own progress (tab and taskbar): <paramref name="percent"/> null clears it.</summary>
    public static string TaskbarProgress(int? percent, bool indeterminate = false) =>
        percent is null && !indeterminate ? "\u001b]9;4;0;0\u0007"
        : indeterminate ? "\u001b]9;4;3;0\u0007"
        : $"\u001b]9;4;1;{Math.Clamp(percent!.Value, 0, 100)}\u0007";
}
