using System.Globalization;
using System.Text.RegularExpressions;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// Reads how far a Windows tool has got from what it prints while it works (Ted, 2026-12-03: "can we have progress bars for each step
/// or action?"), so a long Advanced Cleaning step shows real progress instead of only a clock. Each method takes one piece of the
/// tool's output (a line, or the text between two carriage returns, since DISM redraws its bar in place) and returns the progress to
/// show, or null when that piece says nothing new.
/// </summary>
public static class ToolProgress
{
    // DISM: "[==========================60.0%                          ]" (the percent sits inside the bar).
    private static readonly Regex DismBar = new(@"\[[=\s]*(\d{1,3}(?:[.,]\d+)?)%[=\s]*\]", RegexOptions.Compiled);

    /// <summary>DISM's own progress bar: "Cleaning up the component store: 60%".</summary>
    public static TaskProgress? Dism(string piece, string doing = "Cleaning up the component store")
    {
        var m = DismBar.Match(piece);
        if (!m.Success || !double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
            return null;
        pct = Math.Clamp(pct, 0, 100);
        var text = string.Create(CultureInfo.InvariantCulture, $"{doing}: {pct:0}%");
        return new TaskProgress(text, pct, string.Create(CultureInfo.InvariantCulture, $"{pct:0}% done"));
    }

    /// <summary>
    /// compact.exe doesn't print a percentage. It names each folder ("Compressing files in C:\Windows\System32\") and then lists
    /// each file it compressed with its ratio ("kernel32.dll   1052672 :    544768 = 1.9 to 1 [OK]"), so this counts the files and
    /// names the folder it's in.
    /// </summary>
    public sealed class CompactCounter
    {
        private static readonly Regex Folder = new(@"^\s*(?:Compressing|Compacting) files in (.+?)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex File = new(@"=\s*[\d.,]+\s+to\s+1\b|\[OK\]\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public int Files { get; private set; }
        public string? Where { get; private set; }

        public TaskProgress? Read(string piece)
        {
            var folder = Folder.Match(piece);
            if (folder.Success) Where = folder.Groups[1].Value.TrimEnd('\\');
            else if (File.IsMatch(piece)) Files++;
            else return null;
            var count = Files == 1 ? "1 file" : Files.ToString("N0", CultureInfo.InvariantCulture) + " files";
            var text = Where is null ? $"Compressing Windows: {count} done" : $"Compressing Windows: {count} done, now in {Where}";
            return new TaskProgress(text, null, $"{count} compressed");
        }
    }

    /// <summary>A Disk Cleanup item freeing space: "Freed 1.2 GB of 3.4 GB" with the percent, when Windows says how much there is.</summary>
    public static TaskProgress? Freed(ulong freed, ulong toFree)
    {
        if (toFree == 0) return null;
        var pct = Math.Clamp(100d * freed / toFree, 0, 100);
        var text = $"Freed {ByteSize.Format((long)Math.Min(freed, toFree))} of {ByteSize.Format((long)toFree)}";
        return new TaskProgress(text, pct, text);
    }

    /// <summary>
    /// Splits a tool's output as it arrives into pieces at every line end and carriage return (DISM's bar redraws itself with a
    /// carriage return and never ends the line). Feed it chunks; it calls <paramref name="piece"/> for each complete piece.
    /// </summary>
    public sealed class Splitter(Action<string> piece)
    {
        private readonly System.Text.StringBuilder _buffer = new();

        public void Add(ReadOnlySpan<char> chunk)
        {
            foreach (var c in chunk)
            {
                if (c is '\r' or '\n')
                {
                    if (_buffer.Length > 0) piece(_buffer.ToString());
                    _buffer.Clear();
                }
                else _buffer.Append(c);
            }
            // DISM also redraws its bar without a carriage return until the next one, so a bar that's complete so far counts too.
            if (_buffer.Length > 0 && _buffer[^1] == ']') { piece(_buffer.ToString()); _buffer.Clear(); }
        }

        public void End()
        {
            if (_buffer.Length > 0) piece(_buffer.ToString());
            _buffer.Clear();
        }
    }
}
