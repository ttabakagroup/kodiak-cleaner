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
    public sealed record Result(string Text, bool Ok, string? Problem);

    /// <summary>
    /// The file's text. A missing file is fine (no settings yet). While the file can't be opened or reads as empty, waits
    /// <paramref name="pause"/> and tries again, up to <paramref name="attempts"/> times; a file still empty after that is taken
    /// as truly empty (defaults), one still locked or not allowed is a failure (<see cref="Result.Ok"/> false).
    /// </summary>
    public static Result Read(string path, int attempts = Attempts, TimeSpan? pause = null, Action<TimeSpan>? sleep = null)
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
    public static void Write(string path, string text, int attempts = Attempts, TimeSpan? pause = null, Action<TimeSpan>? sleep = null)
    {
        sleep ??= Thread.Sleep;
        var wait = pause ?? Pause;
        var bytes = Utf8.GetBytes(text);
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

    private static bool IsReadOnly(string path)
    {
        try { return new FileInfo(path).IsReadOnly; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
