using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Util;

/// <summary>Where an error came from.</summary>
public enum ErrorKind
{
    /// <summary>A mistake inside Kodiak Cleaner that a tool caught; the tool carried on or stopped that step.</summary>
    Caught,
    /// <summary>A mistake nothing caught; the error pop-up showed it and the window stayed open.</summary>
    Unhandled,
    /// <summary>A background mistake that closed Kodiak Cleaner.</summary>
    Crash,
    /// <summary>Windows' own Application log says Kodiak Cleaner closed or stopped responding.</summary>
    WindowsReported,
}

/// <summary>
/// One recorded error (Ted, 2026-12-20: "if the app or system detects an error caused by Kodiak Cleaner or one of its tools, it should
/// log the error and allow the user to copy it for submission"). Holds only what helps fix it: when, which tool, what it was doing, the
/// error's type, message and code locations (method names, never source paths), and the last few pages and tools opened. Everything
/// that could name the person (user folder, user name, PC name, file and folder names, email and network addresses) is removed by
/// <see cref="ErrorPrivacy.Clean"/> before it's saved.
/// </summary>
public sealed class ErrorRecord
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("whenUtc")] public DateTime WhenUtc { get; set; }
    [JsonPropertyName("lastUtc")] public DateTime LastUtc { get; set; }
    [JsonPropertyName("times")] public int Times { get; set; } = 1;
    [JsonPropertyName("kind")] public ErrorKind Kind { get; set; }
    [JsonPropertyName("tool")] public string Tool { get; set; } = "";
    [JsonPropertyName("doing")] public string Doing { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("message")] public string Message { get; set; } = "";
    [JsonPropertyName("where")] public List<string> Where { get; set; } = [];
    [JsonPropertyName("causes")] public List<string> Causes { get; set; } = [];
    [JsonPropertyName("steps")] public List<string> Steps { get; set; } = [];
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("system")] public string System { get; set; } = "";
    [JsonPropertyName("admin")] public bool Admin { get; set; }
    [JsonPropertyName("seen")] public bool Seen { get; set; }

    /// <summary>Same mistake in the same place: counted on one record instead of filling the list.</summary>
    [JsonIgnore] public string Signature => $"{Kind}|{Tool}|{Type}|{(Where.Count > 0 ? Where[0] : Message)}";

    [JsonIgnore] public string KindText => Kind switch
    {
        ErrorKind.Caught => "Error",
        ErrorKind.Unhandled => "Unexpected Error",
        ErrorKind.Crash => "Closed Unexpectedly",
        ErrorKind.WindowsReported => "Reported by the System",
        _ => Kind.ToString(),
    };

    /// <summary>"NullReferenceException: Object reference not set..." shortened for a table row.</summary>
    [JsonIgnore] public string Summary
    {
        get
        {
            var text = string.IsNullOrEmpty(Type) ? Message : $"{Type}: {Message}";
            text = text.Replace('\n', ' ').Replace('\r', ' ');
            return text.Length > 160 ? text[..159] + "…" : text;
        }
    }

    [JsonIgnore] public string WhenText => WhenUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
    [JsonIgnore] public string TimesText => Times.ToString("N0", CultureInfo.CurrentCulture);
    [JsonIgnore] public string ToolText => string.IsNullOrEmpty(Tool) ? "Kodiak Cleaner" : Tool;
    [JsonIgnore] public bool ClosedTheApp => Kind is ErrorKind.Crash or ErrorKind.WindowsReported;
}

/// <summary>What the person's copy is, for the top of an error report (no names, no paths).</summary>
public sealed record ErrorContext(string Version, string System, bool Admin);

/// <summary>
/// The error log (Ted, 2026-12-20). Always on, separate from the activity log (which can be turned off): one small JSON file per
/// error in Logs\Errors, the newest <see cref="MaxKept"/> kept and none older than <see cref="DaysKept"/> days. It stays on this PC;
/// nothing is sent. The person copies an error report, saves it as a ZIP or sends it after reading every word.
/// </summary>
public static class ErrorLog
{
    public const string FolderName = "Errors";
    public const int MaxKept = 100;
    public const int DaysKept = 90;
    public const int StepsKept = 12;
    public const int FramesKept = 12;
    private static readonly object Gate = new();
    private static readonly LinkedList<string> Trail = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Logs\Errors; null writes nothing. Follows the activity log's folder unless set (tests set it).</summary>
    public static string? Folder
    {
        get => _folder ?? (ActivityLog.Folder is { } logs ? Path.Combine(logs, FolderName) : null);
        set => _folder = value;
    }
    private static string? _folder;

    /// <summary>Version, system and admin for each record; set once at start.</summary>
    public static Func<ErrorContext>? Context { get; set; }

    /// <summary>The page or tool on screen, for records whose caller didn't name one.</summary>
    public static Func<string?>? CurrentTool { get; set; }

    /// <summary>Called on the thread that recorded a new error (the app shows a quiet notice). Never throws into the caller.</summary>
    public static event Action<ErrorRecord>? Recorded;

    /// <summary>Remembers a page opened or tool run ("Opened Disk Analyzer"), the newest <see cref="StepsKept"/>, in memory only.</summary>
    public static void Step(string what)
    {
        if (string.IsNullOrWhiteSpace(what)) return;
        lock (Trail)
        {
            Trail.AddLast($"{DateTime.Now:HH:mm:ss}  {what}");
            while (Trail.Count > StepsKept) Trail.RemoveFirst();
        }
    }

    public static IReadOnlyList<string> Steps()
    {
        lock (Trail) return Trail.ToList();
    }

    /// <summary>Records an exception. Never throws: a log that can't be written must never stop the work it describes.</summary>
    public static ErrorRecord? Record(Exception e, ErrorKind kind, string? tool = null, string? doing = null)
    {
        try
        {
            var r = FromException(e, kind, tool ?? SafeTool(), doing ?? "", DateTime.UtcNow, Steps(), Context?.Invoke());
            return Save(r);
        }
        catch (Exception) { return null; } // never let the error log hide the real error
    }

    /// <summary>Records something Windows (or the system) reported about Kodiak Cleaner, such as a crash in its Application log.</summary>
    public static ErrorRecord? RecordReported(DateTime whenUtc, string what, string message, IEnumerable<string>? where = null)
    {
        try
        {
            var ctx = Context?.Invoke();
            var r = new ErrorRecord
            {
                WhenUtc = whenUtc, LastUtc = whenUtc, Kind = ErrorKind.WindowsReported, Tool = "", Doing = what,
                Type = "", Message = ErrorPrivacy.Clean(message), Where = (where ?? []).Select(ErrorPrivacy.Clean).Take(FramesKept).ToList(),
                Version = ctx?.Version ?? "", System = ctx?.System ?? "", Admin = ctx?.Admin ?? false,
            };
            return Save(r);
        }
        catch (Exception) { return null; }
    }

    private static string SafeTool()
    {
        try { return CurrentTool?.Invoke() ?? ""; }
        catch (Exception) { return ""; }
    }

    /// <summary>Builds a record from an exception, cleaned of anything personal (pure, for tests).</summary>
    public static ErrorRecord FromException(Exception e, ErrorKind kind, string tool, string doing, DateTime whenUtc,
        IReadOnlyList<string> steps, ErrorContext? ctx)
    {
        var where = new List<string>();
        try
        {
            foreach (var f in new System.Diagnostics.StackTrace(e, fNeedFileInfo: false).GetFrames())
            {
                if (f.GetMethod() is not { } m) continue;
                var offset = f.GetILOffset();
                where.Add($"{m.DeclaringType?.FullName?.Replace("KodiakCleaner.", "")}.{m.Name}" +
                          (offset >= 0 ? $" +{offset:x}" : ""));
                if (where.Count >= FramesKept) break;
            }
        }
        catch (Exception) { } // some frames can't be read; the type and message still help
        var causes = new List<string>();
        for (var inner = e.InnerException; inner is not null && causes.Count < 4; inner = inner.InnerException)
            causes.Add(ErrorPrivacy.Clean($"{inner.GetType().Name}: {inner.Message}"));
        if (e is AggregateException agg)
            foreach (var x in agg.Flatten().InnerExceptions.Skip(1).Take(3))
                causes.Add(ErrorPrivacy.Clean($"{x.GetType().Name}: {x.Message}"));
        return new ErrorRecord
        {
            WhenUtc = whenUtc,
            LastUtc = whenUtc,
            Kind = kind,
            Tool = tool,
            Doing = ErrorPrivacy.Clean(doing),
            Type = e.GetType().Name,
            Message = ErrorPrivacy.Clean(e.Message),
            Where = where,
            Causes = causes,
            Steps = steps.Select(ErrorPrivacy.Clean).ToList(),
            Version = ctx?.Version ?? "",
            System = ctx?.System ?? "",
            Admin = ctx?.Admin ?? false,
        };
    }

    /// <summary>Saves <paramref name="r"/>, or counts it on the record of the same mistake from the last day.</summary>
    public static ErrorRecord? Save(ErrorRecord r)
    {
        if (Folder is not { } folder) return null;
        bool isNew;
        lock (Gate)
        {
            Directory.CreateDirectory(folder);
            var same = LoadAll(folder).FirstOrDefault(x => x.Signature == r.Signature && r.WhenUtc - x.LastUtc < TimeSpan.FromDays(1));
            isNew = same is null;
            if (same is not null)
            {
                same.Times++;
                same.LastUtc = r.WhenUtc;
                same.Steps = r.Steps;
                if (r.ClosedTheApp) same.Seen = false;
                r = same;
            }
            else
            {
                r.Id = $"{r.WhenUtc:yyyyMMdd-HHmmss-fff}-{Math.Abs(r.Signature.GetHashCode()) % 100000:00000}";
            }
            File.WriteAllText(Path.Combine(folder, r.Id + ".json"), JsonSerializer.Serialize(r, Json), Encoding.UTF8);
            if (isNew) Prune(folder, r.WhenUtc);
        }
        if (isNew)
        {
            try { Recorded?.Invoke(r); }
            catch (Exception) { } // a notice that can't be shown must never turn into another error
        }
        return r;
    }

    /// <summary>Every saved record, newest first.</summary>
    public static List<ErrorRecord> LoadAll(string? folder = null)
    {
        folder ??= Folder;
        var list = new List<ErrorRecord>();
        if (folder is null || !Directory.Exists(folder)) return list;
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
            {
                try
                {
                    if (JsonSerializer.Deserialize<ErrorRecord>(File.ReadAllText(file), Json) is { } r && !string.IsNullOrEmpty(r.Id)) list.Add(r);
                }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException or JsonException) { }
            }
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        return list.OrderByDescending(r => r.LastUtc).ToList();
    }

    /// <summary>Records that closed Kodiak Cleaner and haven't been shown yet (the next start offers a report).</summary>
    public static List<ErrorRecord> UnseenClosings() => LoadAll().Where(r => r.ClosedTheApp && !r.Seen).ToList();

    public static void MarkSeen(IEnumerable<ErrorRecord> records)
    {
        if (Folder is not { } folder) return;
        lock (Gate)
        {
            foreach (var r in records)
            {
                r.Seen = true;
                try { File.WriteAllText(Path.Combine(folder, r.Id + ".json"), JsonSerializer.Serialize(r, Json), Encoding.UTF8); }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    public static int Delete(IEnumerable<ErrorRecord> records)
    {
        if (Folder is not { } folder) return 0;
        int n = 0;
        lock (Gate)
        {
            foreach (var r in records)
            {
                try { File.Delete(Path.Combine(folder, r.Id + ".json")); n++; }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            }
        }
        return n;
    }

    /// <summary>Keeps the newest <see cref="MaxKept"/> records of the last <see cref="DaysKept"/> days.</summary>
    public static void Prune(string folder, DateTime nowUtc)
    {
        var all = LoadAll(folder);
        foreach (var old in all.Skip(MaxKept).Concat(all.Take(MaxKept).Where(r => nowUtc - r.LastUtc > TimeSpan.FromDays(DaysKept))))
        {
            try { File.Delete(Path.Combine(folder, old.Id + ".json")); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The time of the last Windows log check (Logs\Errors\checked.txt), so a crash is reported once.</summary>
    public static DateTime? LastSystemCheckUtc
    {
        get
        {
            try
            {
                var f = Folder is { } d ? Path.Combine(d, "checked.txt") : null;
                if (f is null || !File.Exists(f)) return null;
                return DateTime.TryParse(File.ReadAllText(f).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : null;
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return null; }
        }
        set
        {
            try
            {
                if (Folder is not { } d || value is not { } t) return;
                Directory.CreateDirectory(d);
                File.WriteAllText(Path.Combine(d, "checked.txt"), t.ToString("o", CultureInfo.InvariantCulture));
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        }
    }
}

/// <summary>Removes anything that could say who the person is or what's on their PC, keeping what helps fix the error.</summary>
public static partial class ErrorPrivacy
{
    /// <summary>The person's own names, set once at start (user folder, user name, PC name).</summary>
    public static string? UserProfile { get; set; }
    public static string? UserName { get; set; }
    public static string? MachineName { get; set; }

    // System folders stay readable (they say which part of Windows refused); anything else keeps only its drive and file type.
    private static readonly string[] SystemRoots =
    [
        @"\Windows\", @"\Program Files\", @"\Program Files (x86)\", @"\ProgramData\Microsoft\", @"\$Recycle.Bin",
        @"\System Volume Information", @"\Kodiak Cleaner\", "/usr/", "/opt/", "/etc/", "/proc/", "/sys/", "/dev/", "/System/", "/Library/",
        "/Applications/",
    ];

    /// <summary>
    /// Cleans one piece of text: the user folder, PC name and user name are replaced, then any other file or folder path becomes
    /// &lt;folder&gt;\&lt;file&gt;.ext (drive and file type kept), email addresses become &lt;email&gt; and IP addresses &lt;address&gt;.
    /// </summary>
    public static string Clean(string? text) => Clean(text, UserProfile, UserName, MachineName);

    public static string Clean(string? text, string? userProfile, string? userName, string? machineName)
    {
        if (string.IsNullOrEmpty(text)) return "";
        text = EmailRe().Replace(text, "<email>");
        text = Ip4Re().Replace(text, "<address>");
        text = WinPathRe().Replace(text, m => KeepPath(m.Value, userProfile, '\\'));
        text = UnixPathRe().Replace(text, m => KeepPath(m.Value, userProfile, '/'));
        text = About.ProblemReport.Scrub(text, userProfile, userName, machineName);
        return text;
    }

    private static string KeepPath(string path, string? userProfile, char sep)
    {
        foreach (var root in SystemRoots)
            if (path.Contains(root, StringComparison.OrdinalIgnoreCase)) return About.ProblemReport.Scrub(path, userProfile, null, null);
        var trimmed = path.TrimEnd(sep, '.', ',', ')', ';', ':', '\'', '"');
        var tail = path[trimmed.Length..];
        var name = trimmed.Split(sep).LastOrDefault() ?? "";
        var ext = name.Contains('.') ? name[name.LastIndexOf('.')..] : "";
        if (ext.Length > 8 || ext.Any(char.IsWhiteSpace)) ext = "";
        string start;
        if (sep == '\\')
        {
            start = trimmed.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\<network>" : trimmed[..2];
            if (!string.IsNullOrEmpty(userProfile) && trimmed.StartsWith(userProfile.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                start = "%USERPROFILE%";
        }
        else
        {
            start = !string.IsNullOrEmpty(userProfile) && trimmed.StartsWith(userProfile.TrimEnd('/'), StringComparison.Ordinal) ? "~" : "";
        }
        return ext.Length > 0 ? $"{start}{sep}<folder>{sep}<file>{ext}{tail}" : $"{start}{sep}<folder>{tail}";
    }

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailRe();

    [GeneratedRegex(@"\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b")]
    private static partial Regex Ip4Re();

    // C:\folder\file.txt, \\server\share\x (stops at a quote, a line end, or a space that isn't followed by more of the path).
    [GeneratedRegex(@"(?:[A-Za-z]:\\|\\\\[^\\\s""']+\\)(?:[^\\""'\r\n<>|*?:]+\\(?!\\))*[^\\""'\r\n<>|*?:\s]*")]
    private static partial Regex WinPathRe();

    // /home/name/file, ~/x: two or more parts, so "and/or" or a lone "/" isn't touched.
    [GeneratedRegex(@"(?<![\w.:/])(?:~|/[\w.\-]+)(?:/[^/\s""'<>]+)+/?")]
    private static partial Regex UnixPathRe();
}

/// <summary>The error report the person copies, saves as a ZIP or sends: plain text, every word readable first.</summary>
public static class ErrorReport
{
    /// <summary>The text of a report about <paramref name="records"/> (newest first), cleaned again in case of anything new.</summary>
    public static string Build(string appName, ErrorContext ctx, IReadOnlyList<ErrorRecord> records, DateTime nowLocal)
    {
        var sb = new StringBuilder();
        sb.Append(appName).Append(" Error Report\n");
        sb.Append("Made ").Append(nowLocal.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append(". It holds only what's needed to fix ")
          .Append(records.Count == 1 ? "this error" : "these errors")
          .Append(": no files, folder names, user name, PC name or anything you cleaned.\n\n");
        sb.Append("What You Were Doing (Optional, Add It Here):\n\n\n");
        sb.Append("About This Copy\n");
        sb.Append("Version: ").Append(ctx.Version).Append('\n');
        sb.Append("System: ").Append(ctx.System).Append('\n');
        sb.Append("Running as Administrator: ").Append(ctx.Admin ? "Yes" : "No").Append('\n');
        int n = 0;
        foreach (var r in records)
        {
            n++;
            sb.Append("\nError ").Append(n).Append(" of ").Append(records.Count).Append(": ").Append(r.KindText).Append('\n');
            sb.Append("When: ").Append(r.WhenUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            if (r.Times > 1) sb.Append(" (").Append(r.Times).Append(" times, last ").Append(r.LastUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(')');
            sb.Append('\n');
            sb.Append("Tool: ").Append(r.ToolText).Append('\n');
            if (r.Doing.Length > 0) sb.Append("Doing: ").Append(r.Doing).Append('\n');
            if (r.Version.Length > 0 && r.Version != ctx.Version) sb.Append("Version Then: ").Append(r.Version).Append('\n');
            sb.Append("Error: ").Append(string.IsNullOrEmpty(r.Type) ? r.Message : $"{r.Type}: {r.Message}").Append('\n');
            foreach (var c in r.Causes) sb.Append("Caused By: ").Append(c).Append('\n');
            if (r.Where.Count > 0)
            {
                sb.Append("Where in the Code:\n");
                foreach (var w in r.Where) sb.Append("  ").Append(w).Append('\n');
            }
            if (r.Steps.Count > 0)
            {
                sb.Append("Steps Before It:\n");
                foreach (var s in r.Steps) sb.Append("  ").Append(s).Append('\n');
            }
        }
        if (records.Count == 0) sb.Append("\nNo errors recorded.\n");
        return ErrorPrivacy.Clean(sb.ToString());
    }

    /// <summary>"Kodiak Cleaner Error Report 2026-12-20 0712.zip".</summary>
    public static string ZipName(string appName, DateTime nowLocal) =>
        $"{appName} Error Report {nowLocal.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture)}.zip";

    /// <summary>
    /// Writes a ZIP holding "Error Report.txt" (the same words Copy gives) and "errors.json" (the same records, for Ted's tools),
    /// so it can be attached to an email or a form. Overwrites <paramref name="zipPath"/>.
    /// </summary>
    public static void SaveZip(string zipPath, string reportText, IReadOnlyList<ErrorRecord> records)
    {
        var dir = Path.GetDirectoryName(zipPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (File.Exists(zipPath)) File.Delete(zipPath);
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        Add(zip, "Error Report.txt", reportText.Replace("\n", "\r\n"));
        var clean = records.Select(r => new
        {
            r.WhenUtc, r.LastUtc, r.Times, Kind = r.Kind.ToString(), Tool = r.ToolText, Doing = ErrorPrivacy.Clean(r.Doing), r.Type,
            Message = ErrorPrivacy.Clean(r.Message), r.Where, Causes = r.Causes.Select(ErrorPrivacy.Clean), Steps = r.Steps.Select(ErrorPrivacy.Clean),
            r.Version, r.System, r.Admin,
        });
        Add(zip, "errors.json", JsonSerializer.Serialize(clean, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void Add(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        w.Write(text);
    }
}

/// <summary>One Kodiak Cleaner crash or hang that Windows wrote in its Application log.</summary>
public sealed record SystemCrash(DateTime WhenUtc, string What, string Message, IReadOnlyList<string> Where);

/// <summary>
/// Reads wevtutil's XML for Application Error (1000), Application Hang (1002) and .NET Runtime (1026) events about Kodiak Cleaner's own
/// exe, so a crash the app itself couldn't catch (a native fault, a stack overflow) still becomes an error report (Ted, 2026-12-20).
/// </summary>
public static class SystemCrashes
{
    public static List<SystemCrash> Parse(string xml, string exeName)
    {
        var list = new List<SystemCrash>();
        if (string.IsNullOrWhiteSpace(xml)) return list;
        System.Xml.Linq.XElement root;
        try { root = System.Xml.Linq.XElement.Parse("<Events>" + xml + "</Events>"); }
        catch (System.Xml.XmlException) { return list; }
        System.Xml.Linq.XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
        foreach (var ev in root.Elements(ns + "Event"))
        {
            var sys = ev.Element(ns + "System");
            if (sys is null || !int.TryParse(sys.Element(ns + "EventID")?.Value, out int id)) continue;
            if (!DateTime.TryParse(sys.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc)) continue;
            var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var plain = new List<string>();
            foreach (var d in ev.Element(ns + "EventData")?.Elements(ns + "Data") ?? [])
            {
                if (d.Attribute("Name")?.Value is { } n) named[n] = d.Value; else plain.Add(d.Value);
            }
            string At(string name, int index) => named.TryGetValue(name, out var v) ? v : index < plain.Count ? plain[index] : "";
            switch (id)
            {
                case 1000:
                {
                    if (!At("AppName", 0).Equals(exeName, StringComparison.OrdinalIgnoreCase)) continue;
                    var module = At("ModuleName", 3);
                    var code = At("ExceptionCode", 6);
                    var offset = At("FaultingOffset", 7);
                    list.Add(new SystemCrash(utc, "Windows: Kodiak Cleaner stopped (Application Error)",
                        $"Fault in {module} {At("ModuleVersion", 4)}, exception code {code}, offset {offset}".Trim(), []));
                    break;
                }
                case 1002:
                    if (!At("AppName", 0).Equals(exeName, StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new SystemCrash(utc, "Windows: Kodiak Cleaner stopped responding and was closed (Application Hang)",
                        $"Version {At("AppVersion", 1)} hung and was closed by Windows.", []));
                    break;
                case 1026:
                {
                    var text = string.Join("\n", plain.Concat(named.Values)).Replace("\r\n", "\n");
                    if (!text.Contains("Application: " + exeName, StringComparison.OrdinalIgnoreCase)) continue;
                    var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                    var info = lines.FirstOrDefault(l => l.StartsWith("Exception Info:", StringComparison.Ordinal))?["Exception Info:".Length..].Trim()
                               ?? lines.FirstOrDefault(l => l.StartsWith("Description:", StringComparison.Ordinal)) ?? "The .NET runtime ended Kodiak Cleaner.";
                    var where = lines.Where(l => l.StartsWith("at ", StringComparison.Ordinal))
                        .Select(l => l[3..].Replace("KodiakCleaner.", "")).Take(ErrorLog.FramesKept).ToList();
                    list.Add(new SystemCrash(utc, "Windows: the .NET runtime ended Kodiak Cleaner", info, where));
                    break;
                }
            }
        }
        return list;
    }
}
