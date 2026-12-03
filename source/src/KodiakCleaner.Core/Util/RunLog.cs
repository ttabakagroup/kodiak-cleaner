using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// The log of one run without a window (Ted, 2026-12-03): a command-line run, a scheduled cleaning, Clean When Windows Starts or the
/// jump list. Every cleaning action gets its own time-stamped line in <c>Logs\Runs\&lt;date time&gt; &lt;what&gt;.log</c> (the newest
/// <see cref="Kept"/> files are kept), the same line goes to the terminal when there is one (<see cref="Echo"/>), and the run's
/// status file in <c>Logs\Status</c> says what it's doing right now, so <c>/status</c> can ask. The run log follows Settings >
/// Application > Keep an Activity Log (off writes no run log, unless <c>/log:</c> names a file); the status file is always written and
/// is deleted when the run ends. Like the activity log, lines hold item names, counts and sizes, never the contents of files.
/// </summary>
public sealed class RunLog : IDisposable
{
    public const int Kept = 100;
    public const string RunsName = "Runs", StatusName = "Status";

    private readonly object _gate = new();
    private readonly string? _statusFolder;
    /// <summary>This run's own status file: "1234-run-5f3a.json", since the open window (1234.json) can run a scheduled cleaning too.</summary>
    private readonly string? _statusFile;
    private readonly List<string> _files = new();
    private readonly CancellationTokenSource _stop = new();
    private RunStatusEntry _status;
    private bool _finished;

    /// <summary>Each line as it's written, without the time (the terminal echo, the moving tray icon's tooltip).</summary>
    public Action<string>? Echo { get; set; }

    /// <summary>Raised when the current step changes (the tray icon's tooltip).</summary>
    public event Action<RunStatusEntry>? Changed;

    /// <summary>The run log in Logs\Runs, or null when the activity log is off.</summary>
    public string? File { get; }

    public RunStatusEntry Status { get { lock (_gate) return _status; } }

    /// <summary>Stop After This Item (the moving icon's menu): the run checks it between items.</summary>
    public CancellationToken Token => _stop.Token;
    public void Stop() { Write("Stop asked for: finishing the current item, then stopping."); _stop.Cancel(); }

    private RunLog(string? logsFolder, bool keepLog, string kind, string title, string? extraFile, DateTime now, int pid, DateTime processStartUtc, bool admin)
    {
        _status = new RunStatusEntry(pid, processStartUtc, kind, title, now.ToUniversalTime(), now.ToUniversalTime(), "Starting", 0, 0, null, admin);
        if (logsFolder is not null)
        {
            _statusFolder = Path.Combine(logsFolder, StatusName);
            _statusFile = Path.Combine(_statusFolder, $"{pid}-run-{Random.Shared.Next(0x10000):x4}.json");
            if (keepLog)
            {
                var runs = Path.Combine(logsFolder, RunsName);
                File = Path.Combine(runs, FileName(now, title));
                _files.Add(File);
            }
        }
        if (!string.IsNullOrWhiteSpace(extraFile)) _files.Add(Path.GetFullPath(extraFile));
        _status = _status with { LogFile = _files.FirstOrDefault() };
        var header = $"{AppName} run log: {title} ({kind}), started {now:yyyy-MM-dd HH:mm:ss}" +
                     $" {(admin ? "as administrator" : "as a standard user")}. It stays on this PC and is never sent anywhere.";
        foreach (var f in _files)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(f)!);
                System.IO.File.AppendAllText(f, header + "\r\n\r\n", Encoding.UTF8);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        }
        if (File is not null) Prune(Path.GetDirectoryName(File)!);
        Publish();
    }

    public static string AppName { get; set; } = "Kodiak Cleaner";

    /// <summary>Starts a run. <paramref name="logsFolder"/> is Settings.Data.Logs; null writes nothing (tests, or no data folder).</summary>
    public static RunLog Start(string? logsFolder, bool keepLog, string kind, string title, string? extraFile = null, bool admin = false)
    {
        using var me = Process.GetCurrentProcess();
        DateTime started;
        try { started = me.StartTime.ToUniversalTime(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { started = DateTime.UtcNow; }
        return new RunLog(logsFolder, keepLog, kind, title, extraFile, DateTime.Now, me.Id, started, admin);
    }

    /// <summary>For tests: a run with a given process and clock.</summary>
    public static RunLog StartFor(string? logsFolder, bool keepLog, string kind, string title, DateTime now, int pid, DateTime processStartUtc, string? extraFile = null) =>
        new(logsFolder, keepLog, kind, title, extraFile, now, pid, processStartUtc, false);

    /// <summary>"2026-12-03 16-50-12 Deep Cleaning.log": sorts by time, and the name says what ran.</summary>
    public static string FileName(DateTime when, string title)
    {
        var safe = new string(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? ' ' : c).ToArray()).Trim();
        if (safe.Length > 60) safe = safe[..60].Trim();
        return $"{when:yyyy-MM-dd HH-mm-ss} {(safe.Length == 0 ? "Run" : safe)}.log";
    }

    /// <summary>Writes one line to the log (and the terminal).</summary>
    public void Write(string text) => Write(text, DateTime.Now);

    public void Write(string text, DateTime when) => Write(text, when, echo: true);

    /// <param name="echo">false: the log only (the progress bar already shows it).</param>
    public void Write(string text, DateTime when, bool echo)
    {
        var one = text.Replace("\r", "");
        foreach (var part in one.Split('\n'))
        {
            var line = $"{when:HH:mm:ss}  {part}\r\n";
            lock (_gate)
            {
                foreach (var f in _files)
                {
                    try { System.IO.File.AppendAllText(f, line, Encoding.UTF8); }
                    // A log that can't be written must never stop the cleaning it describes.
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
                }
            }
            if (echo) Echo?.Invoke(part);
        }
    }

    /// <summary>A new step: item <paramref name="done"/>+1 of <paramref name="total"/> is <paramref name="now"/>. Updates the status file.</summary>
    public void Step(int done, int total, string now) => Step(done, total, now, DateTime.UtcNow);

    public void Step(int done, int total, string now, DateTime utc)
    {
        RunStatusEntry s;
        lock (_gate)
        {
            _status = _status with { Done = done, Total = total, Now = now, UpdatedUtc = utc, ItemPercent = null, ItemStartedUtc = utc };
            _item = now;
            _lastTenth = -1;
            s = _status;
        }
        Publish();
        Changed?.Invoke(s);
    }

    private string _item = "";
    private int _lastTenth = -1;
    private DateTime _lastPublish;

    /// <summary>
    /// How the current item is getting on, from a long item such as Wipe Free Space (0.9.27): "Writing zeros: 12.4 GB of 80.0 GB".
    /// The bar and /status show it at once; the log gets a line every 10%, so a long item doesn't fill it.
    /// </summary>
    public void Detail(string text, double? percent) => Detail(text, percent, null);

    /// <param name="brief">The short form for the bar and /status (the log keeps <paramref name="text"/>), so the line fits.</param>
    public void Detail(string text, double? percent, string? brief)
    {
        RunStatusEntry s;
        bool log, publish;
        lock (_gate)
        {
            var utc = DateTime.UtcNow;
            _status = _status with { Now = $"{_item}: {brief ?? text}", UpdatedUtc = utc, ItemPercent = percent is { } p ? Math.Clamp(p, 0, 100) : null };
            s = _status;
            var tenth = percent is { } q ? (int)(Math.Clamp(q, 0, 100) / 10) : _lastTenth;
            log = tenth != _lastTenth;
            _lastTenth = tenth;
            publish = utc - _lastPublish >= TimeSpan.FromSeconds(1);
            if (publish) _lastPublish = utc;
        }
        if (log) Write("        " + text, DateTime.Now, echo: false);
        if (publish) Publish();
        Changed?.Invoke(s);
    }

    /// <summary>
    /// Progress for <see cref="Detail"/> that reports straight away on the reporting thread (Progress&lt;T&gt; would post to the thread
    /// pool from the command line, where there's no window, and lines could arrive out of order).
    /// </summary>
    public IProgress<KodiakCleaner.Core.Tools.TaskProgress> ItemProgress => new DirectProgress(this);

    private sealed class DirectProgress(RunLog log) : IProgress<KodiakCleaner.Core.Tools.TaskProgress>
    {
        public void Report(KodiakCleaner.Core.Tools.TaskProgress value) => log.Detail(value.Text, value.Percent, value.Brief);
    }

    /// <summary>The run is over: the last line, the result kept for /status, and the status file removed.</summary>
    public void Finish(string result)
    {
        lock (_gate)
        {
            if (_finished) return;
            _finished = true;
        }
        Write(result);
        Write("Finished.");
        if (_statusFolder is null) return;
        try
        {
            Directory.CreateDirectory(_statusFolder);
            var s = Status;
            var last = new RunStatusLast(s.Kind, s.Title, s.StartedUtc, DateTime.UtcNow, result, s.LogFile);
            WriteJson(Path.Combine(_statusFolder, RunStatus.LastFileName), last);
            System.IO.File.Delete(_statusFile!);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        if (!_finished) Finish(_stop.IsCancellationRequested ? "Stopped before the end." : "Ended.");
        _stop.Dispose();
    }

    private void Publish()
    {
        if (_statusFolder is null) return;
        try
        {
            Directory.CreateDirectory(_statusFolder);
            WriteJson(_statusFile!, Status);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Written to a side file and moved into place, so /status never reads half a file.</summary>
    internal static void WriteJson<T>(string path, T value)
    {
        var temp = path + ".tmp";
        System.IO.File.WriteAllText(temp, JsonSerializer.Serialize(value), Encoding.UTF8);
        System.IO.File.Move(temp, path, overwrite: true);
    }

    /// <summary>Deletes all but the newest <see cref="Kept"/> run logs.</summary>
    public static void Prune(string runsFolder)
    {
        try
        {
            foreach (var old in Directory.EnumerateFiles(runsFolder, "????-??-?? ??-??-?? *.log").OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).Skip(Kept))
            {
                try { System.IO.File.Delete(old); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>What one running copy of Kodiak Cleaner is doing, as its status file says.</summary>
/// <param name="Kind">"Command Line", "Scheduled Cleaning", "Clean When Windows Starts", "Window".</param>
/// <param name="Now">The current step, "Microsoft Edge: Cache".</param>
/// <param name="Done">Items finished; <paramref name="Total"/> 0 means it can't tell.</param>
public sealed record RunStatusEntry(int Pid, DateTime ProcessStartUtc, string Kind, string Title, DateTime StartedUtc, DateTime UpdatedUtc,
    string Now, int Done, int Total, string? LogFile, bool Admin)
{
    public const string WindowKind = "Window", Idle = "Open, nothing running";

    /// <summary>Working on something: every run, and the window while one of its tools is busy.</summary>
    public bool Busy => Kind != WindowKind || Now != Idle;

    /// <summary>How far through the current item, 0 to 100, when it can tell (Wipe Free Space); null otherwise.</summary>
    public double? ItemPercent { get; init; }

    /// <summary>When the current item started (0.9.30), so the bar and /status can say how long this one step has taken.</summary>
    public DateTime? ItemStartedUtc { get; init; }
}

/// <summary>The last run that finished, for "nothing is running" answers.</summary>
public sealed record RunStatusLast(string Kind, string Title, DateTime StartedUtc, DateTime FinishedUtc, string Result, string? LogFile);

/// <summary>
/// <c>/status</c> (Ted, 2026-12-03): reads every running copy's status file (deleting ones whose copy has gone, e.g. after a crash)
/// and says in plain words what each is doing. A copy is still running when a process with that ID started at the same time.
/// </summary>
public static class RunStatus
{
    public const string LastFileName = "last.json";

    public static string PathFor(string statusFolder, int pid) => Path.Combine(statusFolder, $"{pid}.json");

    /// <summary>True when process <paramref name="pid"/> is the one that wrote the file (not a later process given the same ID).</summary>
    public static bool IsAlive(int pid, DateTime processStartUtc)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            if (p.HasExited) return false;
            try { return Math.Abs((p.StartTime.ToUniversalTime() - processStartUtc).TotalSeconds) < 2; }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { return true; } // can't tell: trust the file
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    /// <summary>Every run still going, oldest first. Files left by copies that have gone are deleted.</summary>
    public static List<RunStatusEntry> Running(string? logsFolder, Func<int, DateTime, bool>? alive = null)
    {
        alive ??= IsAlive;
        var list = new List<RunStatusEntry>();
        if (logsFolder is null) return list;
        var folder = Path.Combine(logsFolder, RunLog.StatusName);
        if (!Directory.Exists(folder)) return list;
        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
        {
            if (Path.GetFileName(file).Equals(LastFileName, StringComparison.OrdinalIgnoreCase)) continue;
            var s = Read<RunStatusEntry>(file);
            if (s is null) continue;
            if (alive(s.Pid, s.ProcessStartUtc)) list.Add(s);
            else
            {
                try { File.Delete(file); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        return list.OrderBy(s => s.StartedUtc).ToList();
    }

    /// <summary>Writes a status file for a copy that isn't a <see cref="RunLog"/> run (the open window and what its pages are doing).</summary>
    public static void Save(string? logsFolder, RunStatusEntry entry)
    {
        if (logsFolder is null) return;
        try
        {
            var folder = Path.Combine(logsFolder, RunLog.StatusName);
            Directory.CreateDirectory(folder);
            RunLog.WriteJson(PathFor(folder, entry.Pid), entry);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Remove(string? logsFolder, int pid)
    {
        if (logsFolder is null) return;
        try { File.Delete(PathFor(Path.Combine(logsFolder, RunLog.StatusName), pid)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static RunStatusLast? Last(string? logsFolder) =>
        logsFolder is null ? null : Read<RunStatusLast>(Path.Combine(logsFolder, RunLog.StatusName, LastFileName));

    private static T? Read<T>(string file) where T : class
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try { return JsonSerializer.Deserialize<T>(File.ReadAllText(file)); }
            catch (JsonException) { return null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(50); }
        }
        return null;
    }

    /// <summary>The /status answer.</summary>
    public static string Describe(IReadOnlyList<RunStatusEntry> running, RunStatusLast? last, DateTime nowUtc)
    {
        var sb = new StringBuilder();
        foreach (var s in running)
        {
            if (sb.Length > 0) sb.Append("\r\n\r\n");
            if (s.Kind == RunStatusEntry.WindowKind)
            {
                sb.Append($"The {RunLog.AppName} window{(s.Admin ? " (as administrator)" : "")}, process {s.Pid}, open since {s.StartedUtc.ToLocalTime():HH:mm:ss}");
                sb.Append($"\r\n  Now: {s.Now}");
                continue;
            }
            sb.Append($"{s.Title} ({s.Kind}{(s.Admin ? ", as administrator" : "")}), process {s.Pid}, started {s.StartedUtc.ToLocalTime():HH:mm:ss}, {Ago(nowUtc - s.StartedUtc)} ago");
            var where = s.Total > 0 ? $"{Math.Min(s.Done + 1, s.Total)} of {s.Total}: " : "";
            sb.Append($"\r\n  Now: {where}{s.Now}");
            if (s.ItemPercent is { } ip) sb.Append($" ({ip:0}% of this item)");
            if (s.Total > 0) sb.Append($" ({100 * s.Done / s.Total}% done)");
            if (s.ItemStartedUtc is { } item && nowUtc - item >= TerminalBar.StepShownAfter) sb.Append($"\r\n  This step: {Ago(nowUtc - item)} so far");
            sb.Append($"\r\n  Last update: {Ago(nowUtc - s.UpdatedUtc)} ago");
            if (s.LogFile is not null) sb.Append($"\r\n  Log: {s.LogFile}");
        }
        if (!running.Any(r => r.Busy))
        {
            sb.Append($"{(sb.Length > 0 ? "\r\n\r\n" : "")}Nothing is running right now.");
            if (last is not null)
            {
                sb.Append($"\r\n\r\nLast run: {last.Title} ({last.Kind}), started {last.StartedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}," +
                          $" finished {last.FinishedUtc.ToLocalTime():HH:mm:ss} ({Ago(nowUtc - last.FinishedUtc)} ago).\r\n  {last.Result}");
                if (last.LogFile is not null) sb.Append($"\r\n  Log: {last.LogFile}");
            }
        }
        return sb.ToString();
    }

    /// <summary>"45 sec", "3 min", "2 h 5 min".</summary>
    public static string Ago(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        if (t.TotalSeconds < 60) return $"{(int)t.TotalSeconds} sec";
        if (t.TotalMinutes < 60) return $"{(int)t.TotalMinutes} min";
        return $"{(int)t.TotalHours} h {t.Minutes} min";
    }

    /// <summary>
    /// For <c>/status /follow</c>: the lines added to <paramref name="file"/> since <paramref name="position"/> (moved past them).
    /// Lines still being written (no line end yet) wait for the next call.
    /// </summary>
    public static List<string> ReadNew(string file, ref long position)
    {
        var lines = new List<string>();
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < position) position = 0; // a new file of the same name
            fs.Seek(position, SeekOrigin.Begin);
            var bytes = new byte[fs.Length - position];
            var read = fs.Read(bytes, 0, bytes.Length);
            var text = Encoding.UTF8.GetString(bytes, 0, read);
            var end = text.LastIndexOf('\n');
            if (end < 0) return lines;
            position += Encoding.UTF8.GetByteCount(text[..(end + 1)]);
            lines.AddRange(text[..end].Split('\n').Select(l => l.TrimEnd('\r').TrimStart('﻿')));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return lines;
    }
}
