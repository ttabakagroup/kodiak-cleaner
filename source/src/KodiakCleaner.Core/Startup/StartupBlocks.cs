using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Startup;

/// <summary>The State value Windows keeps for a Store app's startup task (Settings > Apps > Startup).</summary>
public static class StoreAppState
{
    public const int Disabled = 0;
    /// <summary>Turned off by the person: the app itself can't turn it back on, only the person can.</summary>
    public const int DisabledByUser = 1;
    public const int Enabled = 2;
    public const int DisabledByPolicy = 3;
    public const int EnabledByPolicy = 4;

    public static bool IsOn(int state) => state is Enabled or EnabledByPolicy;

    /// <summary>
    /// A readable name from a package family name: "Microsoft.WindowsTerminal_8wekyb3d8bbwe" gives "Windows Terminal",
    /// "SpotifyAB.SpotifyMusic_zpdnekdrzrea0" gives "Spotify Music". The publisher part before the first dot is dropped.
    /// </summary>
    public static string FriendlyName(string package)
    {
        var name = package.Split('_')[0];
        var parts = name.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 1) parts = parts[1..];
        var text = string.Join(" ", parts.Select(SplitWords)).Trim();
        return text.Length > 0 ? text : package;
    }

    private static string SplitWords(string word)
    {
        var b = new StringBuilder();
        for (var i = 0; i < word.Length; i++)
        {
            var c = word[i];
            // A capital starts a new word ("WindowsTerminal"), except inside a run of capitals ("HPAudio" -> "HP Audio").
            if (i > 0 && char.IsUpper(c) && (char.IsLower(word[i - 1]) || (i + 1 < word.Length && char.IsLower(word[i + 1]) && char.IsUpper(word[i - 1]))))
                b.Append(' ');
            b.Append(c);
        }
        return b.ToString();
    }
}

/// <summary>One startup entry as Keeps Coming Back sees it: on now, or seen in the past (from Startup History).</summary>
public sealed record StartupPlace(string Key, string Name, string Location, string Command, bool Present, bool On, DateTime? RemovedOn, int TimesReturned)
{
    /// <summary>The program it runs (full path when known), for matching a block by file name.</summary>
    public string Program { get; init; } = "";
    [JsonIgnore] public object? Handle { get; init; }
}

/// <summary>
/// Everything that starts one program with Windows, now and in the past, grouped (Ted, 2026-12-18: "detect multiple entries that
/// started up in the past"). OneDrive, for example, has a Run entry and a "OneDrive Startup Task", and may have come back three times.
/// </summary>
public sealed class StartupProgram
{
    public required string GroupKey { get; init; }
    public required string Name { get; set; }
    /// <summary>The program's file name ("OneDrive.exe"), or "" when the entries don't say (a Store app).</summary>
    public string Exe { get; init; } = "";
    /// <summary>The program's full path, from one of its entries, or "".</summary>
    public string Program { get; set; } = "";
    public List<StartupPlace> Places { get; } = new();

    public IEnumerable<StartupPlace> Now => Places.Where(p => p.Present);
    public IEnumerable<StartupPlace> Past => Places.Where(p => !p.Present);
    public int TimesReturned => Places.Sum(p => p.TimesReturned);
    public bool StartsNow => Places.Any(p => p.Present && p.On);

    /// <summary>
    /// Worth a look: it came back after being removed, it starts from more than one place, or it was in startup before under
    /// another entry (removed, renamed or moved) and is there again.
    /// </summary>
    public bool KeepsComingBack => TimesReturned > 0 || Now.Count() > 1 || (Now.Any() && Past.Any());

    /// <summary>"Run entry + Scheduled Task (2 now, 1 in the past)" for the table.</summary>
    public string PlacesText
    {
        get
        {
            var now = Now.Select(p => p.Location).Distinct().ToList();
            var past = Past.Count();
            var text = now.Count > 0 ? string.Join(" + ", now) : "Not in startup now";
            if (past > 0) text += $" ({past} more in the past)";
            return text;
        }
    }

    /// <summary>
    /// Startup Guard is offered only for a program that keeps trying to start (Ted, 2026-12-19: "only be enabled for an app that it
    /// knows has been attempting to start up consistently"): it came back after being turned off or removed, or is back under a
    /// new entry after an old one was removed.
    /// </summary>
    public bool CameBackBefore => TimesReturned > 0 || (Now.Any() && Past.Any());

    /// <summary>
    /// Startup Guard's question (Ted, 2026-12-19): "Hey, it looks like this has already been turned off once before. Would you like
    /// us to enable Startup Guard to prevent it from happening again?"
    /// </summary>
    public static string GuardQuestion(IReadOnlyList<StartupProgram> programs, string system) => programs.Count == 1
        ? $"It looks like {programs[0].Name} was turned off or removed before and came back{(programs[0].TimesReturned > 1 ? $" {programs[0].CameBackText.ToLowerInvariant()}" : "")}. " +
          $"Would you like to turn on Startup Guard to keep it from starting with {system} again?"
        : $"It looks like these {programs.Count} programs were turned off or removed before and came back. Would you like to turn on Startup Guard to keep them from starting with {system} again?";

    public string CameBackText => TimesReturned switch { 0 => "", 1 => "Once", 2 => "Twice", var n => $"{n} times" };
}

/// <summary>How Stop It Coming Back stops a program (Ted, 2026-12-18: "two ways to disable something that keeps popping up").</summary>
public enum BlockWay
{
    /// <summary>Both: turn it off now with Windows' own switch, and Startup Guard turns it off again at every sign-in. The default.</summary>
    Both,
    /// <summary>Keep It Turned Off: Windows' own switch on every entry, plus its startup tasks off. Nothing watches afterwards.</summary>
    TurnOff,
    /// <summary>Startup Guard only: Kodiak Cleaner's sign-in task finds it wherever it put itself back and turns it off again.</summary>
    Guard,
}

/// <summary>A program Stop It Coming Back is keeping out of startup.</summary>
public sealed class BlockedProgram
{
    public string GroupKey { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The program's file name; any startup entry that runs it is caught, wherever it is. "" matches by the entries only.</summary>
    public string Exe { get; set; } = "";
    public string Program { get; set; } = "";
    /// <summary>Every startup entry (history key) seen for it when it was blocked or since.</summary>
    public List<string> Keys { get; set; } = new();
    public BlockWay Way { get; set; } = BlockWay.Both;
    /// <summary>Remove its entries (backed up first) instead of turning them off. Store apps' tasks are always turned off.</summary>
    public bool Remove { get; set; }
    /// <summary>Startup Guard also closes the program when it started anyway (before the guard ran).</summary>
    public bool CloseIfRunning { get; set; }
    public DateTime Blocked { get; set; }
    /// <summary>How many times Startup Guard (or a later look) found it back and stopped it again.</summary>
    public int TimesStopped { get; set; }
    public DateTime? LastStopped { get; set; }
    public string? LastStoppedWhat { get; set; }

    [JsonIgnore] public bool Guarded => Way != BlockWay.TurnOff;

    [JsonIgnore] public string WayText => Way switch
    {
        BlockWay.TurnOff => "Kept Turned Off",
        BlockWay.Guard => "Startup Guard",
        _ => "Both Ways",
    };

    [JsonIgnore] public string StoppedText => TimesStopped == 0 ? "Hasn't tried to come back"
        : $"Stopped again {(TimesStopped == 1 ? "once" : TimesStopped == 2 ? "twice" : $"{TimesStopped} times")}, last {LastStopped:MMM d, h:mm tt}";
}

/// <summary>What Startup Guard (or Stop It Coming Back) does to one entry.</summary>
public enum GuardAction { TurnOff, Remove }

public sealed record GuardStep(BlockedProgram Program, StartupPlace Place, GuardAction Action);

/// <summary>
/// The programs kept out of startup, in Backups\Startup History\blocked.json (with the rest of Startup History, so Move to a New PC
/// and a portable copy carry it). Startup Guard reads this at every sign-in.
/// </summary>
public sealed class StartupBlocks
{
    public const string FileName = "blocked.json";
    /// <summary>Startup Guard's sign-in task argument.</summary>
    public const string GuardArg = "/startupguard";

    /// <summary>Programs whose name says nothing about what they start: matched by their entries only, never by file name.</summary>
    public static readonly string[] SharedHosts =
    {
        "cmd.exe", "powershell.exe", "pwsh.exe", "wscript.exe", "cscript.exe", "rundll32.exe", "msiexec.exe", "explorer.exe",
        "conhost.exe", "mshta.exe", "regsvr32.exe", "javaw.exe", "java.exe", "python.exe", "pythonw.exe", "node.exe", "start.exe",
        "schtasks.exe", "reg.exe", "taskhostw.exe", "svchost.exe", "dllhost.exe", "sc.exe", "net.exe",
    };

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public List<BlockedProgram> Programs { get; set; } = new();
    /// <summary>A tray notice when Startup Guard stops something (on by default).</summary>
    public bool Tell { get; set; } = true;
    /// <summary>Advanced choices for the next Stop It Coming Back (remembered).</summary>
    public BlockWay NextWay { get; set; } = BlockWay.Both;
    public bool NextRemove { get; set; }
    public bool NextClose { get; set; }
    /// <summary>Keeps Coming Back shows only programs that came back or start more than one way (on by default).</summary>
    public bool OnlyComingBack { get; set; } = true;
    public DateTime? GuardLastRan { get; set; }
    public string? GuardLastResult { get; set; }

    [JsonIgnore] public bool NeedsGuard => Programs.Any(p => p.Guarded);

    public static StartupBlocks Load(string folder)
    {
        try
        {
            var path = Path.Combine(folder, FileName);
            if (!File.Exists(path)) return new StartupBlocks();
            return JsonSerializer.Deserialize<StartupBlocks>(File.ReadAllText(path), Json) ?? new StartupBlocks();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new StartupBlocks();
        }
    }

    public void Save(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>The file name to match a program by, or "" for shared hosts (cmd.exe, rundll32.exe...) and unknown programs.</summary>
    public static string MatchName(string program)
    {
        if (string.IsNullOrWhiteSpace(program)) return "";
        var text = program.Trim().Trim('"');
        var name = text[(text.LastIndexOfAny(new[] { '\\', '/' }) + 1)..]; // both separators, whatever the OS
        if (name.Length == 0 || SharedHosts.Contains(name, StringComparer.OrdinalIgnoreCase)) return "";
        return name;
    }

    public BlockedProgram? Find(string groupKey) =>
        Programs.FirstOrDefault(p => p.GroupKey.Equals(groupKey, StringComparison.OrdinalIgnoreCase));

    /// <summary>The block that covers an entry: the same entry seen before, or one that runs the same program file.</summary>
    public BlockedProgram? Match(string key, string program)
    {
        var name = MatchName(program);
        return Programs.FirstOrDefault(p => p.Keys.Contains(key, StringComparer.OrdinalIgnoreCase)) ??
               (name.Length > 0 ? Programs.FirstOrDefault(p => p.Exe.Equals(name, StringComparison.OrdinalIgnoreCase)) : null);
    }

    /// <summary>Adds (or updates) the block for a program, remembering all its entries now and in the past.</summary>
    public BlockedProgram Block(StartupProgram program, BlockWay way, bool remove, bool closeIfRunning, DateTime now)
    {
        var b = Find(program.GroupKey);
        if (b is null)
        {
            b = new BlockedProgram { GroupKey = program.GroupKey, Blocked = now };
            Programs.Add(b);
        }
        b.Name = program.Name;
        b.Exe = MatchName(program.Exe);
        b.Program = program.Program;
        foreach (var k in program.Places.Select(p => p.Key))
            if (!b.Keys.Contains(k, StringComparer.OrdinalIgnoreCase)) b.Keys.Add(k);
        b.Way = way;
        b.Remove = remove;
        b.CloseIfRunning = closeIfRunning;
        Programs.Sort((x, y) => string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase));
        return b;
    }

    public bool Unblock(string groupKey) => Programs.RemoveAll(p => p.GroupKey.Equals(groupKey, StringComparison.OrdinalIgnoreCase)) > 0;

    /// <summary>
    /// What to do now: every entry of a blocked program that would start it. <paramref name="guardOnly"/> (the sign-in run) skips
    /// programs kept off by Windows' switch alone. An entry that's already off is left alone unless the block removes entries.
    /// Entries with no switch (RunOnce, policy) are always removed; a Store app's task is always turned off.
    /// </summary>
    public List<GuardStep> Plan(IEnumerable<StartupPlace> current, bool guardOnly)
    {
        var steps = new List<GuardStep>();
        foreach (var place in current.Where(p => p.Present))
        {
            if (Match(place.Key, place.Program) is not { } b) continue;
            if (guardOnly && !b.Guarded) continue;
            var canTurnOff = place.Handle is not StartupItem item || item.CanTurnOff;
            var canRemove = place.Handle is not StartupItem i2 || i2.CanRemove;
            var action = (b.Remove && canRemove) || !canTurnOff ? GuardAction.Remove : GuardAction.TurnOff;
            if (action == GuardAction.TurnOff && !place.On) continue;
            steps.Add(new GuardStep(b, place, action));
        }
        return steps;
    }

    /// <summary>Notes that the guard (or a later look) stopped a program again.</summary>
    public static void NoteStopped(BlockedProgram b, string what, DateTime now)
    {
        b.TimesStopped++;
        b.LastStopped = now;
        b.LastStoppedWhat = what;
    }

    /// <summary>The program a startup command runs ("C:\x\OneDrive.exe" from "\"C:\x\OneDrive.exe\" /background"), unexpanded paths expanded.</summary>
    public static string ProgramFromCommand(string command)
    {
        var (exe, _) = CommandLine.Split(Environment.ExpandEnvironmentVariables(command ?? ""));
        return exe.Trim().Trim('"');
    }

    /// <summary>The tray notice after a sign-in run that stopped something, or null when nothing came back.</summary>
    public static string? Notice(IReadOnlyList<GuardStep> done)
    {
        if (done.Count == 0) return null;
        var names = done.Select(s => s.Program.Name).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        var who = names.Count == 1 ? names[0] : names.Count == 2 ? $"{names[0]} and {names[1]}" : $"{names[0]} and {names.Count - 1} more";
        return $"Startup Guard stopped {who} from starting with Windows again. {(names.Count == 1 ? "It" : "They")} had put {(names.Count == 1 ? "itself" : "themselves")} back.";
    }
}

/// <summary>Groups startup entries, now and in the past, by the program they start.</summary>
public static class StartupGroups
{
    /// <param name="current">Startup entries and scheduled tasks that start with Windows now, with the program each runs ("" when unknown).</param>
    /// <param name="history">Startup History's records, for entries that were in startup before.</param>
    /// <param name="programOf">Finds the program a past entry's command runs (file name is enough).</param>
    public static List<StartupProgram> Group(IEnumerable<(StartupItem Item, string Program, object? Handle)> current, IEnumerable<StartupRecord> history,
        Func<string, string>? programOf = null)
    {
        programOf ??= StartupBlocks.ProgramFromCommand;
        var groups = new Dictionary<string, StartupProgram>(StringComparer.OrdinalIgnoreCase);
        var records = history.ToList();
        var presentKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        StartupProgram GroupFor(string program, string name, string key, StartupItem? item)
        {
            var exe = StartupBlocks.MatchName(program);
            var groupKey = item?.Source == StartupSource.StoreApp ? "store:" + item.Package?.Split('_')[0]
                : exe.Length > 0 ? "exe:" + exe : "entry:" + key;
            if (!groups.TryGetValue(groupKey, out var g))
            {
                g = new StartupProgram { GroupKey = groupKey, Name = name, Exe = exe, Program = program };
                groups[groupKey] = g;
            }
            if (g.Program.Length == 0 && program.Length > 0) g.Program = program;
            return g;
        }

        foreach (var (item, program, handle) in current)
        {
            var key = StartupRecord.KeyOf(item);
            presentKeys.Add(key);
            var record = records.FirstOrDefault(r => r.Key == key && !r.IsRemoved);
            var g = GroupFor(program, item.Name, key, item);
            g.Places.Add(new StartupPlace(key, item.Name, ShortLocation(item.Source), item.Command, true, item.Enabled, null, record?.TimesReturned ?? 0) { Handle = handle ?? item, Program = program });
        }
        // Past entries: removed (by Kodiak Cleaner or something else) and not back under the same entry.
        foreach (var r in records.Where(r => r.IsRemoved && !presentKeys.Contains(r.Key)).GroupBy(r => r.Key).Select(x => x.OrderByDescending(r => r.LastSeen).First()))
        {
            var program = r.Source == StartupSource.StoreApp ? "" : programOf(r.Command);
            var item = r.Source == StartupSource.StoreApp && r.FileName is { } f
                ? new StartupItem { Name = r.Name, Command = r.Command, Source = r.Source, Package = f.Split('\\')[0], TaskId = f.Split('\\').ElementAtOrDefault(1) }
                : null;
            var g = GroupFor(program, r.Name, r.Key, item);
            g.Places.Add(new StartupPlace(r.Key, r.Name, ShortLocation(r.Source), r.Command, false, false, r.RemovedOn, r.TimesReturned) { Handle = r, Program = program });
        }
        foreach (var g in groups.Values)
        {
            // The name people know: a present entry's name first ("OneDrive" rather than "OneDrive Startup Task-S-1-5...").
            var best = g.Places.Where(p => p.Present).OrderBy(p => p.Location == "Scheduled Task" ? 1 : 0).ThenBy(p => p.Name.Length).FirstOrDefault()
                       ?? g.Places.OrderBy(p => p.Name.Length).First();
            g.Name = best.Name;
            g.Places.Sort((a, b) => a.Present != b.Present ? (a.Present ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        }
        return groups.Values.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static string ShortLocation(StartupSource s) => s switch
    {
        StartupSource.UserRunKey or StartupSource.MachineRunKey or StartupSource.MachineRunKey32 => "Run Entry",
        StartupSource.UserStartupFolder or StartupSource.CommonStartupFolder => "Startup Folder",
        StartupSource.ScheduledTask => "Scheduled Task",
        StartupSource.UserRunOnce or StartupSource.MachineRunOnce => "Run Once",
        StartupSource.UserPolicyRun or StartupSource.MachinePolicyRun => "Policy",
        StartupSource.StoreApp => "Store App",
        _ => s.ToString(),
    };
}
