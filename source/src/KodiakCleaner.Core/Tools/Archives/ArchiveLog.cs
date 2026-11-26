using System.Runtime.InteropServices;

namespace KodiakCleaner.Core.Tools.Archives;

/// <summary>
/// A step-by-step log of one save or extraction in Archives and Discs (Ted, 2026-11-26: logs to see why a save fails). Each run gets
/// its own file in Reports\Archives and Discs; the newest <see cref="Kept"/> are kept. Nothing is written when <see cref="Folder"/> is null.
/// </summary>
public sealed class ArchiveLog : IDisposable
{
    public const int Kept = 30;
    private readonly object _gate = new();
    private StreamWriter? _writer;
    private Exception? _logged;

    /// <summary>Reports\Archives and Discs; the app sets it at startup.</summary>
    public static string? Folder { get; set; }

    /// <summary>The log file, or null when logging is off or the file couldn't be made.</summary>
    public string? FilePath { get; }

    private ArchiveLog(string? path, StreamWriter? writer) { FilePath = path; _writer = writer; }

    /// <summary>A log that writes nowhere (tests, or no Reports folder).</summary>
    public static ArchiveLog None => new(null, null);

    /// <summary>Starts a new log named after what's being done ("Save Windows11.iso").</summary>
    public static ArchiveLog Start(string what)
    {
        if (Folder is not { } folder) return None;
        try
        {
            Directory.CreateDirectory(folder);
            Prune(folder);
            var safe = new string(what.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
            if (safe.Length > 80) safe = safe[..80];
            var path = Path.Combine(folder, $"{DateTime.Now:yyyy-MM-dd HHmmss} {safe}.log");
            var writer = new StreamWriter(path, append: false) { AutoFlush = true };
            var log = new ArchiveLog(path, writer);
            log.Line($"Kodiak Cleaner {typeof(ArchiveLog).Assembly.GetName().Version} - Archives and Discs - {what}");
            log.Line($"Windows {Environment.OSVersion.Version}, {RuntimeInformation.OSArchitecture}, administrator: {IsAdmin()}");
            return log;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return None; }
    }

    private static bool IsAdmin()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try { return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    private static void Prune(string folder)
    {
        foreach (var old in new DirectoryInfo(folder).GetFiles("*.log").OrderByDescending(f => f.Name, StringComparer.Ordinal).Skip(Kept - 1))
            try { old.Delete(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Line(string text)
    {
        lock (_gate)
        {
            if (_writer is null) return;
            try { _writer.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  {text}"); }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { _writer = null; }
        }
    }

    /// <summary>Writes the whole error: its kind, Windows error code, message, where it came from, and any inner error.</summary>
    public void Error(Exception ex)
    {
        if (ReferenceEquals(ex, _logged)) return; // already written lower down
        _logged = ex;
        Line("FAILED");
        for (var e = ex; e is not null; e = e.InnerException)
        {
            Line($"  {e.GetType().FullName} 0x{e.HResult:X8}{(ErrorName((uint)e.HResult) is { } n ? " " + n : "")}: {e.Message}");
            if (e.StackTrace is { } trace) foreach (var l in trace.Split('\n')) Line("    " + l.TrimEnd());
        }
    }

    /// <summary>The name of a Windows image builder (IMAPI2FS) error, for the log.</summary>
    public static string? ErrorName(uint hr) => hr switch
    {
        0xC0AAB101 => "IMAPI_E_INVALID_PARAM",
        0xC0AAB104 => "IMAPI_E_INVALID_VOLUME_NAME",
        0xC0AAB110 => "IMAPI_E_INVALID_PATH",
        0xC0AAB111 => "IMAPI_E_RESTRICTED_NAME_VIOLATION",
        0xC0AAB112 => "IMAPI_E_DUP_NAME",
        0xC0AAB120 => "IMAPI_E_IMAGE_SIZE_LIMIT",
        0xC0AAB121 => "IMAPI_E_IMAGE_TOO_BIG",
        0xC0AAB128 => "IMAPI_E_DATA_STREAM_INCONSISTENCY",
        0xC0AAB129 => "IMAPI_E_DATA_STREAM_READ_FAILURE",
        0xC0AAB12A => "IMAPI_E_DATA_STREAM_CREATE_FAILURE",
        0xC0AAB130 => "IMAPI_E_TOO_MANY_DIRS",
        0xC0AAB131 => "IMAPI_E_ISO9660_LEVELS",
        0xC0AAB132 => "IMAPI_E_DATA_TOO_BIG",
        _ => null,
    };

    public void Dispose()
    {
        lock (_gate) { _writer?.Dispose(); _writer = null; }
    }
}
