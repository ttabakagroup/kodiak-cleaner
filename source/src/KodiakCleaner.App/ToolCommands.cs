using System.IO;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// A command for every tool (Ted, 2026-12-06): <c>KodiakCleaner.exe /KEY [what to do] [targets] [/options]</c>, KEY being the tool's
/// --page= key. With no action a tool only lists or reports; every change is a word typed after the key and follows the page's own rules
/// (backups first, Windows' own entries refused, the Recycle Bin for files, administrator rights where the page needs them). The help text
/// is <see cref="CommandLineHelp.Tools"/>; the handlers are in the ToolCommands.*.cs files by kind of tool.
/// </summary>
public static partial class Cli
{
    /// <summary>The moving icon of the run going on now, ended in <see cref="Run"/>'s finally.</summary>
    private static WorkingIcon? _toolIcon;

    private static readonly HashSet<string> ToolKeys = CommandLineHelp.Tools.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The tool a command names, or null. Only "/key" and "-key" count: a "--" switch is never a tool (--startup is Kodiak Cleaner starting
    /// with Windows, --page=startup opens the page).
    /// </summary>
    internal static string? ToolKey(string[] args)
    {
        foreach (var a in args)
        {
            if (!IsToolSwitch(a)) continue;
            var name = Switch(a).Name;
            if (ToolKeys.Contains(name)) return name.ToLowerInvariant();
        }
        return null;
    }

    private static bool IsToolSwitch(string a) => a.Length >= 2 && (a[0] == '/' || a[0] == '-') && !a.StartsWith("--", StringComparison.Ordinal);

    /// <summary>What a tool command was given: the words after the key (action, then targets) and the switches.</summary>
    private sealed class ToolArgs
    {
        public required string Key { get; init; }
        public required List<string> Words { get; init; }
        public required List<(string Name, string Value)> Switches { get; init; }
        public required bool Silent { get; init; }
        public bool Has(string name) => Switches.Any(s => s.Name == name);
        public string? Value(string name) => Switches.FirstOrDefault(s => s.Name == name) is { Name.Length: > 0 } s ? s.Value : null;
        public bool Json => Has("json");
        /// <summary>The first word when it's one of <paramref name="actions"/>, else <paramref name="fallback"/> (the word stays a target).</summary>
        public string Action(string fallback, params string[] actions)
        {
            if (Words.Count > 0 && actions.Contains(Words[0], StringComparer.OrdinalIgnoreCase)) return Words[0].ToLowerInvariant();
            return fallback;
        }
        /// <summary>The words after the action (or every word when there was no action word).</summary>
        public List<string> Targets(string action) =>
            Words.Count > 0 && Words[0].Equals(action, StringComparison.OrdinalIgnoreCase) ? Words.Skip(1).ToList() : Words.ToList();
        public int? Int(string name, int fallback, int min, int max) =>
            Value(name) is { } v ? (int.TryParse(v, out var n) && n >= min && n <= max ? n : null) : fallback;
    }

    private static int RunTool(string key, string[] args, List<(string Name, string Value)> switches, bool silent)
    {
        // The words after the key that aren't switches: what to do, then what to do it to.
        int at = Array.FindIndex(args, a => IsToolSwitch(a) && Switch(a).Name.Equals(key, StringComparison.OrdinalIgnoreCase));
        var words = args.Skip(at + 1).Where(a => !IsToolSwitch(a) && !a.StartsWith("--", StringComparison.Ordinal)).ToList();
        var t = new ToolArgs { Key = key, Words = words, Switches = switches, Silent = silent };
        // Kodiak Lock (Ted, 2026-12-20): a locked tool only lists from the command line; anything that changes something is refused.
        if (words.Count > 0 && LockedCommand(key) is { } locked)
            return Fail(BadArgs, $"{locked} is locked with Kodiak Lock, so it can only list from the command line. Open it in Kodiak Cleaner's window and type your PIN.");
        // No window here: async work must not try to come back to the (blocked) main thread, so it runs without its context.
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try { return Dispatch(key, t); }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
    }

    /// <summary>The locked tool's name when the command's tool (or the page it's a tab of) is locked, else null.</summary>
    private static string? LockedCommand(string key)
    {
        var page = key switch { "builtinapps" or "programupdates" => "apps", "hosts" => "privacyswitches", _ => key };
        return LockGate.Covers(page) ? LockGate.TitleOf(page) : null;
    }

    private static int Dispatch(string key, ToolArgs t)
    {
        return key switch
        {
            "apps" => Apps(t),
            "archives" => Archives(t),
            "boottimer" => BootTimerReport(t),
            "builtinapps" => Apps(t, "store"),
            "burner" => Burner(t),
            "checkup" => Checkup(t),
            "crashwake" => CrashWake(t),
            "disk" => DiskAnalyzerReport(t),
            "driverbackup" => DriverBackupCommand(t),
            "drivers" => Drivers(t),
            "duplicates" => Duplicates(t),
            "emptyfolders" => EmptyFolders(t),
            "extensions" => Extensions(t),
            "fonts" => Fonts(t),
            "hash" => Hash(t),
            "hosts" => Hosts(t),
            "integrity" => Integrity(t),
            "largefiles" => LargeFiles(t),
            "movepc" => MovePcCommand(t),
            "network" => Network(t),
            "optimize" => Optimize(t),
            "privacyswitches" => PrivacySwitchCommand(t),
            "programupdates" => Apps(t, "updates"),
            "recovery" => Recovery(t),
            "rename" => Rename(t),
            "resources" => Resources(t),
            "restore" => RestorePointCommand(t),
            "rightclick" => RightClick(t),
            "sectors" => Sectors(t),
            "services" => Services(t),
            "shredder" => Shredder(t),
            "startup" => Startup(t),
            "sysinfo" => SysInfo(t),
            "taskmanager" => TaskManagerCommand(t),
            "troubleshoot" => TroubleshootCommand(t),
            "tasks" => Tasks(t),
            "usbwriter" => UsbWriterList(t),
            "virtualdrives" => VirtualDrivesCommand(t),
            "windowsimage" => WindowsImageCommand(t),
            "windowsupdate" => WindowsUpdateCommand(t),
            "wiper" => Wiper(t),
            _ => Fail(BadArgs, $"/{key} has no command. Run KodiakCleaner.exe /help."),
        };
    }

    // ---------- Shared helpers ----------

    /// <summary>Prints a list as columns, or as JSON with /json. An empty list prints <paramref name="empty"/> instead (JSON: []).</summary>
    private static int Table(ToolArgs t, string[] headers, IEnumerable<IReadOnlyList<string>> rows, string empty, string? footer = null)
    {
        var list = rows.ToList();
        if (t.Json) { Output.Line(CliTable.Json(headers, list)); return Ok; }
        if (list.Count == 0) { Output.Line(empty); return Ok; }
        Output.Line(CliTable.Text(headers, list));
        if (footer is not null) { Output.Line(""); Output.Line(footer); }
        return Ok;
    }

    private static string[] Row(params string[] cells) => cells;

    private static string OnOff(bool on) => on ? "On" : "Off";

    private static int NeedsAdmin(string what) =>
        Fail(BadArgs, $"{what} needs administrator rights. Run the command from a terminal opened as administrator.");

    private static int Unknown(ToolArgs t, string word, params string[] actions) =>
        Fail(BadArgs, $"/{t.Key} doesn't know '{word}'. Use {string.Join(", ", actions)}, or run KodiakCleaner.exe /help.");

    /// <summary>
    /// Finds one entry by a name the person typed: exact (case ignored) first, then the only one that starts with it, then the only one
    /// containing it. Several matches or none is an error naming them, so a command never changes the wrong entry.
    /// </summary>
    private static (T? Found, int Code) FindOne<T>(IEnumerable<T> items, string typed, Func<T, IEnumerable<string>> names, Func<T, string> shown, string noun)
        where T : class
    {
        var all = items.ToList();
        typed = typed.Trim();
        foreach (var test in new Func<string, bool>[]
                 {
                     n => n.Equals(typed, StringComparison.OrdinalIgnoreCase),
                     n => n.StartsWith(typed, StringComparison.OrdinalIgnoreCase),
                     n => n.Contains(typed, StringComparison.OrdinalIgnoreCase),
                 })
        {
            var hits = all.Where(i => names(i).Any(n => n.Length > 0 && test(n))).ToList();
            if (hits.Count == 1) return (hits[0], Ok);
            if (hits.Count > 1)
                return (null, Fail(BadArgs, $"{hits.Count} {noun}s match '{typed}'. Use the full name:\n" + string.Join("\n", hits.Take(20).Select(h => "  " + shown(h)))));
        }
        return (null, Fail(BadArgs, $"No {noun} matches '{typed}'. Run the command without an action to see the list."));
    }

    /// <summary>A file or folder path from the command line made full (relative to where the command was typed).</summary>
    private static string FullPath(string path)
    {
        var p = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        if (p.Length == 2 && p[1] == ':') p += "\\";
        return Path.GetFullPath(p);
    }

    /// <summary>Sends a file or folder to the Recycle Bin, never asking (the command was the go-ahead). False with the reason when it couldn't.</summary>
    private static string? Recycle(string path, bool folder)
    {
        try
        {
            if (folder)
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                    Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin, Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
            else
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                    Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin, Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or System.Security.SecurityException)
        {
            return e.Message;
        }
    }

    /// <summary>Waits for a task, letting Stop After This Item (the moving icon) cancel it.</summary>
    private static T Wait<T>(Task<T> task) => task.GetAwaiter().GetResult();
    private static void Wait(Task task) => task.GetAwaiter().GetResult();

    /// <summary>The token of the run going on now (Stop from the moving icon), or none.</summary>
    private static CancellationToken RunToken => _run?.Token ?? CancellationToken.None;

    /// <summary>A short progress line for the run log and the bar.</summary>
    private static IProgress<int> PercentStep(string now) => new Reporter<int>(p => _run?.Step(p, 100, now));

    /// <summary>Progress reported straight away on the calling thread (Progress&lt;T&gt; would post it elsewhere, out of order).</summary>
    private sealed class Reporter<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
