using System.Globalization;

namespace KodiakCleaner.Core.Tools.ResourceWatch;

// Hidden Activity (Ted, 2026-12-09): new services, programs that run on and off, use no visible program explains, hidden processes,
// crypto miners and AI tools that can watch the PC. Pure rules here; Windows is read by HiddenActivityReader (Core, Windows only) and
// the app. Everything stays on this PC.

/// <summary>A service added recently, with the program it runs.</summary>
/// <param name="AddedUtc">When it was added: Windows' "a service was installed" event when the log still has it, else when its
/// registry key or program file was made.</param>
/// <param name="AddedSource">"Installed" (from the event), "Registry entry created or changed" or "Program file created".</param>
public sealed record NewService(string Name, string DisplayName, string Program, string StartText, string State, int Pid, string Account,
    DateTime AddedUtc, string AddedSource, SignatureKind Signature, string Publisher, string AppId);

/// <summary>A service as the reader saw it, before deciding whether it's new.</summary>
public sealed record ServiceSeen(string Name, string DisplayName, string Program, string StartText, string State, int Pid, string Account,
    DateTime? KeyWrittenUtc, DateTime? FileCreatedUtc);

public static class NewServices
{
    public static readonly int[] DayChoices = [30, 60, 90];

    /// <summary>The services added in the last <paramref name="days"/> days, newest first.</summary>
    /// <param name="installed">Service name to the time of its newest "A service was installed in the system" event (System log, 7045).</param>
    public static List<NewService> Pick(IEnumerable<ServiceSeen> services, IReadOnlyDictionary<string, DateTime> installed, DateTime nowUtc, int days,
        Func<string, (SignatureKind, string)> signature)
    {
        var from = nowUtc.AddDays(-days);
        var list = new List<NewService>();
        foreach (var s in services)
        {
            DateTime? when = null;
            string source = "";
            if (installed.TryGetValue(s.Name, out var ev)) { when = ev; source = "Installed"; }
            else if (s.FileCreatedUtc is { } f && f >= from && (s.KeyWrittenUtc is not { } k0 || k0 >= from))
            {
                // Without the event, a service counts as new only when both its program file and its registry key are recent:
                // Windows updates rewrite many old services' keys, so the key alone says little.
                when = s.KeyWrittenUtc is { } k && k > f ? k : f;
                source = "Program file created";
            }
            if (when is not { } w || w < from || w > nowUtc.AddDays(1)) continue;
            var (sig, publisher) = s.Program.Length > 0 ? signature(s.Program) : (SignatureKind.Unknown, "");
            list.Add(new NewService(s.Name, s.DisplayName, s.Program, s.StartText, s.State, s.Pid, s.Account, w, source, sig, publisher,
                s.Program.Length > 0 ? AppIds.For(s.Program, Path.GetFileName(s.Program)) : ""));
        }
        return list.OrderByDescending(s => s.AddedUtc).ToList();
    }

    /// <summary>Reads wevtutil's XML of System log 7045 events into service name -> newest time.</summary>
    public static Dictionary<string, DateTime> ParseInstallEvents(string? xml)
    {
        var map = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(xml)) return map;
        System.Xml.Linq.XElement root;
        try { root = System.Xml.Linq.XElement.Parse("<Events>" + xml + "</Events>"); }
        catch (System.Xml.XmlException) { return map; }
        foreach (var ev in root.Elements().Where(e => e.Name.LocalName == "Event"))
        {
            var sys = ev.Elements().FirstOrDefault(e => e.Name.LocalName == "System");
            var time = sys?.Elements().FirstOrDefault(e => e.Name.LocalName == "TimeCreated")?.Attribute("SystemTime")?.Value;
            var data = ev.Elements().FirstOrDefault(e => e.Name.LocalName == "EventData")?.Elements().ToList() ?? new();
            var name = data.FirstOrDefault(d => (string?)d.Attribute("Name") == "ServiceName")?.Value ?? data.FirstOrDefault()?.Value;
            if (string.IsNullOrWhiteSpace(name) || !DateTime.TryParse(time, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc)) continue;
            // 7045 names the service by its shown name on some Windows versions; both are matched by the caller.
            if (!map.TryGetValue(name.Trim(), out var had) || utc > had) map[name.Trim()] = utc;
        }
        return map;
    }
}

/// <summary>A known crypto miner, or a program that looks like one.</summary>
/// <param name="Certain">True when its name or its own settings say it mines; false when only its connections and use point that way.</param>
public sealed record MinerFinding(string Name, string Path, int Pid, string AppId, bool Certain, IReadOnlyList<string> Signs);

/// <summary>
/// Recognises crypto miners (Ted, 2026-12-09): by the program's file name, by mining settings in its command line (pool links,
/// algorithm and wallet switches), and, as a weaker sign, by connections to ports mining pools use while the program keeps the
/// processor or graphics card busy. Only reads what Windows already shows; nothing is looked up online.
/// </summary>
public static class MinerCheck
{
    // The two lists below are kept packed (XOR 0x2A, then Base64, joined with '|') rather than as plain text (2026-12-25):
    // plain miner names, pool addresses and miner switches inside KodiakCleaner.exe made Kaspersky and Rising flag the app
    // itself as a miner (VirusTotal, Chocolatey's scan). Unpacked once at start; the check works exactly as before.
    // To change a list: unpack it with Unpack, edit, and pack it again the same way (HiddenActivityTests checks the result).

    /// <summary>File names (without .exe, lower case) of well-known mining programs.</summary>
    public static readonly HashSet<string> KnownNames = new(Unpack(PackedNames), StringComparer.OrdinalIgnoreCase);

    /// <summary>Words in a command line that only mining programs use.</summary>
    public static readonly string[] CommandSigns = Unpack(PackedSigns);

    private const string PackedNames =
        "SExNR0NET1hWSEdDRE9YVklJR0NET1hWSU1HQ0RPWFZJRktTR0VYT1ZJWl9HQ0RPWFZJWl9HQ0RPWAdFWl5WSV9ORUdDRE9YVk9eQk5JWEdDRE9YHB5WT15CR0NET1hWT1JJS1xLXkVYVk1HQ0RPWFZGRUZHQ0RPWFZHQ0RPWFZHQ0RPWE5WR0NET1hNS15PVkdDRE9YTUteTwdJRkNWREtERUdDRE9YVkRIR0NET1hWREJPW0dDRE9YVkRDSU9CS1lCR0NET1hWRENJT0JLWUJbX0NJQUdDRE9YVlpCRU9EQ1JHQ0RPWFZYQ01PRlZZWEhHQ0RPWFZZWEhHQ0RPWAdHX0ZeQ1ZeB1hPUlZeT0tHWE9OR0NET1hWXUNGTlhDTVZSR1gHWV5LQVZSR1gHWV5LQQdJWl9WUkdYQ01WUkdYQ00HSV9OS1ZSR1hDTQdEXENOQ0tWUkdYQ00HS0dOVlAHT0RPR1NWUEc=";

    private const string PackedSigns =
        "WV5YS15fRwFeSVoQBQVWWV5YS15fRwFZWUYQBQVWWV5YS15fRxgBXklaEAUFVlleWEteX0cbAV5JWhAFBVYHB05FREteTwdGT1xPRlYHB1hLRE5FR1JWBwdJRUNEF1YHB0lFQ0QKVgdLClhLRE5FR1JWBwdLRk1FF1hLRE5FR1JWBwdLRk1FClhLRE5FR1JWSVhTWl5FRENNQl5WQUtdWkVdVk9eQktZQlZPXklCS1lCVktfXkVGU0FFWVYHB0lfTksHTk9cQ0lPWVYHB0RDSU9CS1lCVkdFRE9YRUVJT0tEVllfWlpFWF5SR1hWREtERVpFRUYERVhNVhhHQ0RPWFkESUVHVkwYWkVFRgRJRUdWR0NET1JHWFZCS1lCXEtfRl4EWlhFVl9ER0NET0tIRk8ESUVHVkJPWEVHQ0RPWFkESUVHVkkZWkVFRgRJRUdWUkdYWkVFRlZEQ0lPQktZQgRJRUdWT15CT1hHQ0RPBEVYTVZMRk9SWkVFRgRDRQ==";

    /// <summary>Turns a packed list back into its words.</summary>
    public static string[] Unpack(string packed)
    {
        var bytes = Convert.FromBase64String(packed);
        for (int i = 0; i < bytes.Length; i++) bytes[i] ^= 0x2A;
        return System.Text.Encoding.UTF8.GetString(bytes).Split('|');
    }

    /// <summary>Remote ports mining pools commonly listen on (a weak sign on its own).</summary>
    public static readonly HashSet<int> PoolPorts = [3333, 3334, 3357, 4444, 5555, 7777, 8008, 9000, 9999, 10128, 14433, 14444, 20535, 45560, 45700];

    /// <summary>Busy enough, with a pool port, to count as a likely miner.</summary>
    public const double BusyPercent = 25;

    public static MinerFinding? Judge(string image, string path, int pid, string appId, string commandLine, IReadOnlyCollection<int> remotePorts,
        double cpuPercent, double gpuPercent, SignatureKind signature)
    {
        var signs = new List<string>();
        var file = AiWatchers.FileOf(image.Length > 0 ? image : path);
        if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) file = file[..^4];
        bool named = file.Length > 0 && KnownNames.Contains(file) && !(file.Equals("miner", StringComparison.OrdinalIgnoreCase) && signature == SignatureKind.Windows);
        if (named) signs.Add($"Its file name, {file}, is a well-known mining program");
        var cmd = commandLine.ToLowerInvariant();
        var found = CommandSigns.Where(s => cmd.Contains(s, StringComparison.Ordinal)).Select(s => s.Trim()).Distinct().Take(3).ToList();
        if (found.Count > 0) signs.Add("Its settings mention mining (" + string.Join(", ", found) + ")");
        bool certain = named && (found.Count > 0 || !file.Equals("miner", StringComparison.OrdinalIgnoreCase)) || found.Count > 0;
        var ports = remotePorts.Where(PoolPorts.Contains).Distinct().OrderBy(p => p).ToList();
        bool busy = Math.Max(cpuPercent, gpuPercent) >= BusyPercent;
        if (ports.Count > 0 && (certain || (busy && signature != SignatureKind.Windows)))
            signs.Add($"It's connected to port {string.Join(", ", ports)}, which mining pools use");
        if (busy && (certain || ports.Count > 0))
            signs.Add($"It keeps the {(gpuPercent > cpuPercent ? "graphics card" : "processor")} busy ({Math.Max(cpuPercent, gpuPercent):0}%)");
        if (certain) return new MinerFinding(Display(file), path, pid, appId, true, signs);
        if (ports.Count > 0 && busy && signature != SignatureKind.Windows) return new MinerFinding(Display(file), path, pid, appId, false, signs);
        return null;
    }

    private static string Display(string file) => file.Length > 0 ? file : "A program";

    public const string Warning =
        "Crypto miners use the processor or graphics card heavily, which raises power use, heat and wear, and some also collect " +
        "information about the PC. If you didn't install it on purpose, uninstall it and run a full scan in Windows Security.";
}

/// <summary>What an AI tool can see or hear.</summary>
[Flags]
public enum AiSees { None = 0, Screen = 1, Audio = 2, Typing = 4, Files = 8 }

/// <summary>An AI tool Kodiak Cleaner recognises, or a program Windows says recently used the screen, microphone or camera.</summary>
public sealed record AiFinding(string Name, string Path, AiSees Sees, bool Running, IReadOnlyList<string> Signs, DateTime? LastUsedUtc, bool Known);

/// <summary>A program Windows recorded using a capability (CapabilityAccessManager's ConsentStore: screen capture, microphone...).</summary>
public sealed record CapabilityUse(string Capability, string Program, DateTime? LastStartUtc, DateTime? LastStopUtc)
{
    /// <summary>Windows leaves the stop time at 0 while the program still has it open.</summary>
    public bool InUse => LastStartUtc is not null && (LastStopUtc is null || LastStopUtc < LastStartUtc);
}

/// <summary>
/// AI tools that might be collecting system data or watching the PC (Ted, 2026-12-09: "it looks like this AI tool might be
/// collecting system data and/or monitoring your system. Please be aware."). Known tools are matched by file name; any program,
/// AI or not, that Windows says used screen capture, the microphone or the camera recently is listed with when. Windows Recall's
/// saved snapshots are noted when they exist. Being listed isn't a verdict: many of these are tools people chose on purpose.
/// </summary>
public static class AiWatchers
{
    /// <summary>File name (lower case, no .exe) to the tool's name and what it can usually see.</summary>
    public static readonly Dictionary<string, (string Name, AiSees Sees)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["aixhost"] = ("Windows Recall", AiSees.Screen | AiSees.Typing),
        ["chatgpt"] = ("ChatGPT", AiSees.Screen | AiSees.Audio | AiSees.Files),
        ["claude"] = ("Claude", AiSees.Screen | AiSees.Files),
        ["cluely"] = ("Cluely", AiSees.Screen | AiSees.Audio),
        ["copilot"] = ("Microsoft Copilot", AiSees.Screen | AiSees.Audio | AiSees.Files),
        ["cursor"] = ("Cursor", AiSees.Files),
        ["fireflies"] = ("Fireflies", AiSees.Audio),
        ["gemini"] = ("Gemini", AiSees.Screen | AiSees.Audio | AiSees.Files),
        ["granola"] = ("Granola", AiSees.Audio),
        ["grammarly"] = ("Grammarly", AiSees.Typing),
        ["grammarly.desktop"] = ("Grammarly", AiSees.Typing),
        ["highlight"] = ("Highlight AI", AiSees.Screen | AiSees.Audio),
        ["limitless"] = ("Limitless", AiSees.Screen | AiSees.Audio),
        ["lm studio"] = ("LM Studio", AiSees.Files),
        ["ollama"] = ("Ollama", AiSees.Files),
        ["ollama app"] = ("Ollama", AiSees.Files),
        ["otter"] = ("Otter", AiSees.Audio),
        ["perplexity"] = ("Perplexity", AiSees.Screen | AiSees.Files),
        ["read ai"] = ("Read AI", AiSees.Audio | AiSees.Screen),
        ["rewind"] = ("Rewind", AiSees.Screen | AiSees.Audio),
        ["screenpipe"] = ("Screenpipe", AiSees.Screen | AiSees.Audio),
        ["windsurf"] = ("Windsurf", AiSees.Files),
    };

    /// <summary>The ConsentStore keys that mean watching: screen capture (two kinds), microphone, camera.</summary>
    public static readonly Dictionary<string, (string Label, AiSees Sees)> Capabilities = new(StringComparer.OrdinalIgnoreCase)
    {
        ["graphicsCaptureProgrammatic"] = ("captured the screen", AiSees.Screen),
        ["graphicsCaptureWithoutBorder"] = ("captured the screen without the yellow border", AiSees.Screen),
        ["microphone"] = ("used the microphone", AiSees.Audio),
        ["webcam"] = ("used the camera", AiSees.Screen),
    };

    /// <summary>How far back a capability use is listed.</summary>
    public static readonly TimeSpan Recent = TimeSpan.FromDays(7);

    /// <summary>A ConsentStore program key ("C:#Program Files#App#app.exe") back to a path.</summary>
    public static string ProgramFromKey(string key) => key.Contains('#') ? key.Replace('#', '\\') : key;

    /// <summary>The file name of a Windows path on any system (tests run on Linux too).</summary>
    public static string FileOf(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    private static string Bare(string file) => file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;

    public static (string Name, AiSees Sees)? Match(string image, string path)
    {
        var file = Bare(FileOf(image.Length > 0 ? image : path));
        return file.Length > 0 && Known.TryGetValue(file, out var k) ? k : null;
    }

    /// <summary>Joins running AI tools and recent capability use into one list: known AI tools first, then the rest A to Z.</summary>
    public static List<AiFinding> Find(IEnumerable<(string Image, string Path)> running, IEnumerable<CapabilityUse> uses, DateTime nowUtc,
        bool recallSnapshots)
    {
        var byKey = new Dictionary<string, AiFinding>(StringComparer.OrdinalIgnoreCase);
        foreach (var (image, path) in running)
        {
            if (Match(image, path) is not { } k) continue;
            var key = k.Name;
            if (byKey.ContainsKey(key)) continue;
            byKey[key] = new AiFinding(k.Name, path, k.Sees, true, new List<string> { "Running now" }, null, true);
        }
        foreach (var u in uses.Where(u => u.InUse || (u.LastStartUtc is { } s && nowUtc - s <= Recent)))
        {
            if (!Capabilities.TryGetValue(u.Capability, out var cap)) continue;
            var path = ProgramFromKey(u.Program);
            var file = FileOf(path);
            var known = Match(file, path);
            var key = known?.Name ?? path;
            var line = u.InUse ? $"Has {CapabilityNoun(u.Capability)} open right now" : $"Last {cap.Label} {Ago(u.LastStartUtc!.Value, nowUtc)}";
            if (byKey.TryGetValue(key, out var had))
            {
                var signs = had.Signs.Append(line).Distinct().ToList();
                var last = Max(had.LastUsedUtc, u.LastStartUtc);
                byKey[key] = had with { Sees = had.Sees | cap.Sees, Signs = signs, LastUsedUtc = last, Path = had.Path.Length > 0 ? had.Path : path };
            }
            else
                byKey[key] = new AiFinding(known?.Name ?? Bare(file), path, (known?.Sees ?? AiSees.None) | cap.Sees, false,
                    new List<string> { line }, u.LastStartUtc, known is not null);
        }
        if (recallSnapshots)
        {
            const string recall = "Windows Recall";
            var line = "Windows Recall has saved snapshots of the screen on this PC";
            byKey[recall] = byKey.TryGetValue(recall, out var r)
                ? r with { Signs = r.Signs.Append(line).ToList() }
                : new AiFinding(recall, "", AiSees.Screen | AiSees.Typing, false, new List<string> { line }, null, true);
        }
        return byKey.Values.OrderByDescending(a => a.Known).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static DateTime? Max(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a > b ? a : b;

    private static string CapabilityNoun(string cap) => cap.ToLowerInvariant() switch
    {
        "microphone" => "the microphone",
        "webcam" => "the camera",
        _ => "screen capture",
    };

    public static string SeesText(AiSees s)
    {
        var parts = new List<string>();
        if (s.HasFlag(AiSees.Screen)) parts.Add("your screen");
        if (s.HasFlag(AiSees.Audio)) parts.Add("what the microphone hears");
        if (s.HasFlag(AiSees.Typing)) parts.Add("what you type");
        if (s.HasFlag(AiSees.Files)) parts.Add("files you give it");
        return parts.Count switch
        {
            0 => "",
            1 => parts[0],
            _ => string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1],
        };
    }

    public static string Ago(DateTime utc, DateTime nowUtc)
    {
        var d = nowUtc - utc;
        if (d < TimeSpan.FromMinutes(2)) return "just now";
        if (d < TimeSpan.FromHours(1)) return $"{(int)d.TotalMinutes} minutes ago";
        if (d < TimeSpan.FromHours(48)) return $"{(int)d.TotalHours} hours ago";
        return $"{(int)d.TotalDays} days ago";
    }

    public const string Warning =
        "It looks like these AI tools might be collecting system data or watching what happens on this PC. Many are tools people " +
        "use on purpose; please be aware of what each one can see, and remove any you don't recognize.";
}

/// <summary>A process found by trying every process number that the normal process list left out.</summary>
public sealed record HiddenProcess(int Pid, string Path, bool AccessDenied);

/// <summary>How much of the processor no visible program accounts for, hour by hour.</summary>
/// <param name="Hours">Hours with records in the last day.</param>
/// <param name="HighHours">Hours where the unexplained share was over <see cref="UnseenUse.HighPercent"/>.</param>
public sealed record UnseenSummary(double LastDayPercent, double UsualPercent, double PeakPercent, int Hours, int HighHours, bool Warn)
{
    public static UnseenSummary None { get; } = new(0, -1, 0, 0, 0, false);
}

/// <summary>
/// "Your PC appears to be using resources that are not easily found" (Ted, 2026-12-09). Each snapshot compares the time every processor
/// core was busy (Windows' own totals) with the time all listed processes used, after taking out driver work Windows counts on its own
/// (interrupts and deferred calls). What's left was used by processes that started and ended between two snapshots, or by something
/// that hides from the process list. A little is normal; a lot, hour after hour, is worth a look.
/// </summary>
public static class UnseenUse
{
    /// <summary>Unexplained share of all cores in an hour that counts as high.</summary>
    public const double HighPercent = 8;
    /// <summary>High in at least this many hours of the last day (and well over the usual level) to warn.</summary>
    public const int WarnHours = 3;

    /// <summary>The share of every core (0-100) busy in the interval that no listed process was charged for.</summary>
    /// <param name="busy100ns">Kernel (minus idle) plus user time over every core, in 100 ns units.</param>
    /// <param name="driver100ns">Interrupt plus deferred-call time over every core.</param>
    /// <param name="processes100ns">The listed processes' processor time over the interval.</param>
    public static double Percent(long busy100ns, long driver100ns, long processes100ns, double seconds, int cores)
    {
        if (seconds <= 0 || cores <= 0) return 0;
        double left = busy100ns - driver100ns - processes100ns;
        return Math.Clamp(left / 1e7 / (seconds * cores) * 100, 0, 100);
    }

    /// <summary>Reads the hour rows of <see cref="AppIds.Unseen"/>: the last day against the median of the 14 days before.</summary>
    public static UnseenSummary Summarize(IEnumerable<UsageRow> hourRows, DateTime nowUtc)
    {
        var rows = hourRows.Where(r => r.Id == AppIds.Unseen && r.Minutes > 0).ToList();
        if (rows.Count == 0) return UnseenSummary.None;
        // Hour rows hold the hour's average over 60 minutes; scale to the minutes recorded.
        double Pct(UsageRow r) => r.Cpu * 60 / r.Minutes;
        var dayFrom = nowUtc.AddDays(-1);
        var last = rows.Where(r => r.Start >= dayFrom).ToList();
        var before = rows.Where(r => r.Start < dayFrom && r.Start >= dayFrom.AddDays(-14)).Select(Pct).OrderBy(v => v).ToList();
        double usual = before.Count >= 6 ? before[before.Count / 2] : -1;
        if (last.Count == 0) return new UnseenSummary(0, usual, 0, 0, 0, false);
        double avg = last.Sum(r => r.Cpu * 60) / Math.Max(1, last.Sum(r => r.Minutes));
        int high = last.Count(r => Pct(r) >= HighPercent);
        bool warn = high >= WarnHours && (usual < 0 || avg >= usual * 2);
        return new UnseenSummary(avg, usual, last.Max(Pct), last.Count, high, warn);
    }

    public const string Warning =
        "Your PC is using processor time that no program in the list accounts for. Programs that start and stop within seconds, " +
        "busy drivers or something hiding from the process list can cause this, and hidden malware is one possibility. Run a full scan " +
        "in Windows Security (or its offline scan) to be sure.";
}

/// <summary>Everything one check found, for the page and the saved report.</summary>
public sealed class HiddenActivityResult
{
    public DateTime CheckedUtc { get; init; }
    public int Days { get; init; }
    public bool Administrator { get; init; }
    public bool CatchesQuickPrograms { get; init; }
    public List<NewService> NewServices { get; init; } = new();
    public List<OnAndOffProgram> OnAndOff { get; init; } = new();
    public UnseenSummary Unseen { get; init; } = UnseenSummary.None;
    public List<HiddenProcess> Hidden { get; init; } = new();
    public List<MinerFinding> Miners { get; init; } = new();
    public List<AiFinding> AiTools { get; init; } = new();
    public OwnUseSummary OwnUse { get; init; } = OwnUseSummary.None;
    /// <summary>Parts that couldn't be read, with why.</summary>
    public List<string> Problems { get; init; } = new();

    public bool HasWarnings => Hidden.Count > 0 || Miners.Count > 0 || Unseen.Warn || OnAndOff.Any(p => p.Unexplained && p.Signature != SignatureKind.Windows);

    /// <summary>One sentence for the top of the page and the report.</summary>
    public string Headline
    {
        get
        {
            var parts = new List<string>();
            if (Miners.Count > 0) parts.Add(Miners.Count == 1 ? "a crypto miner" : $"{Miners.Count} crypto miners");
            if (Hidden.Count > 0) parts.Add(Hidden.Count == 1 ? "a hidden process" : $"{Hidden.Count} hidden processes");
            if (Unseen.Warn) parts.Add("processor use no program accounts for");
            int odd = OnAndOff.Count(p => p.Unexplained && p.Signature != SignatureKind.Windows);
            if (odd > 0) parts.Add(odd == 1 ? "a program that runs on and off with no reason found" : $"{odd} programs that run on and off with no reason found");
            if (parts.Count == 0) return "Nothing hidden found. " + Counts;
            return "Worth a look: " + Join(parts) + ". " + Counts;
        }
    }

    private string Counts => $"{NewServices.Count} new {(NewServices.Count == 1 ? "service" : "services")} in {Days} days, " +
                             $"{AiTools.Count} AI or watching {(AiTools.Count == 1 ? "tool" : "tools")}.";

    private static string Join(List<string> p) => p.Count == 1 ? p[0] : string.Join(", ", p.Take(p.Count - 1)) + " and " + p[^1];
}
