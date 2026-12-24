using System.Text;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// Reads and writes KodiakCleaner.ini so two copies of Kodiak Cleaner starting at once never see each other's half-written file
/// (Ted, 2026-12-05: right after an update three copies started within 30 seconds; one read the file mid-write, took every
/// setting as its default and removed the Recycle Bin menu, which came back at the next start).
/// <list type="bullet">
/// <item><see cref="Write"/> keeps the file locked (no sharing) while it replaces the contents in place, so a reader gets a
/// sharing error and tries again instead of an empty or cut-off file. In place, not a temporary file renamed over it: users
/// may write the installed copy's ini but may not create files in Program Files.</item>
/// <item><see cref="Read"/> tries again while the file is locked or empty (an older version's writer empties it first), and
/// says when it gave up, so the caller can keep its hands off Windows and the file rather than act on defaults.</item>
/// </list>
/// </summary>
public static class SettingsFile
{
    public const int Attempts = 20;
    public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>How a read went: <see cref="Text"/> is the file's contents ("" when there is no file yet).</summary>
    public sealed record Result(string Text, bool Ok, string? Problem, bool Recovered = false);

    /// <summary>
    /// Crash-safe saves (audit 2026-12-24): every write first keeps the new text, whole, in a "last good" copy (written to a
    /// temporary file and swapped in, so it is never half-written). The settings file itself is still replaced in place (see above).
    /// If the PC loses power mid-write, the settings file can be left with zeros in it, or with the start of the new text and the
    /// end of the old; <see cref="Read"/> then takes the last good copy instead.
    /// </summary>
    public static bool LooksCutOff(string text, string? lastGood) =>
        text.Contains('\0') ||
        (lastGood is { Length: > 0 } && text.Length > lastGood.Length && text.StartsWith(lastGood, StringComparison.Ordinal));

    /// <summary>
    /// The file's text. A missing file is fine (no settings yet). While the file can't be opened or reads as empty, waits
    /// <paramref name="pause"/> and tries again, up to <paramref name="attempts"/> times; a file still empty after that is taken
    /// as truly empty (defaults), one still locked or not allowed is a failure (<see cref="Result.Ok"/> false).
    /// </summary>
    public static Result Read(string path, int attempts = Attempts, TimeSpan? pause = null, Action<TimeSpan>? sleep = null, string? lastGood = null)
    {
        var read = ReadOnce(path, attempts, pause, sleep);
        if (!read.Ok || lastGood is null) return read;
        string? good = null;
        try { if (File.Exists(lastGood)) good = File.ReadAllText(lastGood, Utf8); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return LooksCutOff(read.Text, good) ? new Result(good!.Length > 0 ? good : "", true, null, Recovered: !string.IsNullOrEmpty(good)) : read;
    }

    private static Result ReadOnce(string path, int attempts, TimeSpan? pause, Action<TimeSpan>? sleep)
    {
        sleep ??= Thread.Sleep;
        var wait = pause ?? Pause;
        string? problem = null;
        for (int i = 1; i <= attempts; i++)
        {
            try
            {
                if (!File.Exists(path)) return new Result("", true, null);
                var text = File.ReadAllText(path, Utf8);
                if (text.Length > 0 || i == attempts) return new Result(text, true, null);
                problem = null; // empty: perhaps being written; look again
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                problem = e.Message;
            }
            if (i < attempts) sleep(wait);
        }
        return new Result("", false, problem ?? "The settings file couldn't be read.");
    }

    /// <summary>
    /// Replaces the file's contents while holding it locked, trying again while another copy has it open. Throws the last
    /// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when it never got the file.
    /// </summary>
    public static void Write(string path, string text, int attempts = Attempts, TimeSpan? pause = null, Action<TimeSpan>? sleep = null, string? lastGood = null)
    {
        sleep ??= Thread.Sleep;
        var wait = pause ?? Pause;
        var bytes = Utf8.GetBytes(text);
        if (lastGood is not null) KeepLastGood(lastGood, bytes);
        for (int i = 1; ; i++)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
                stream.Write(bytes, 0, bytes.Length);
                stream.SetLength(bytes.Length);
                stream.Flush(flushToDisk: true);
                return;
            }
            catch (IOException) when (i < attempts && !(File.Exists(path) && IsReadOnly(path)))
            {
                sleep(wait); // another copy is reading or writing it
            }
        }
    }

    // Never stops a save: the last good copy is a safety net, not the settings.
    private static void KeepLastGood(string lastGood, byte[] bytes)
    {
        var temp = lastGood + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lastGood)!);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, lastGood, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException) { }
        }
    }

    private static bool IsReadOnly(string path)
    {
        try { return new FileInfo(path).IsReadOnly; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
