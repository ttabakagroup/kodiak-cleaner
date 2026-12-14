using System.Globalization;
using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// What a start may pass on to the copy that Task Scheduler starts as administrator (Ted, 2026-12-14: Kodiak Cleaner still asked
/// for administrator rights at every sign-in). Task Scheduler can't pass arguments to a task it runs, so the start that runs the
/// no-prompt task leaves them in a small file for the elevated copy, which reads and deletes it. Before this, any start with an
/// argument (the sign-in entry's --startup, a jump-list --page=) skipped the task and Windows asked instead.
/// <para>Only starts that open the window go this way: the open switches, --startup, --activate, --updated, --restarted and
/// --page= with a plain page key. Anything that changes the PC (cleaning, wiping, a file) still asks Windows first, so another
/// program can't use the no-prompt task to run Kodiak Cleaner's jobs as administrator.</para>
/// </summary>
public static partial class ElevatedStartArgs
{
    /// <summary>How long the elevated copy accepts the file after it was written.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(60);

    [GeneratedRegex("^[a-z0-9-]{1,40}$")]
    private static partial Regex PageKey();

    /// <summary>True for an argument that only says how the window opens.</summary>
    public static bool IsSafe(string arg)
    {
        if (OpenSwitches.Parse(arg) is not null) return true;
        if (arg.Equals(StartHandOff.StartupArg, StringComparison.OrdinalIgnoreCase) ||
            arg.Equals(StartHandOff.ActivateArg, StringComparison.OrdinalIgnoreCase) ||
            arg.Equals(LaunchCounter.UpdatedArg, StringComparison.OrdinalIgnoreCase) ||
            arg.Equals(LaunchCounter.RestartedArg, StringComparison.OrdinalIgnoreCase)) return true;
        return arg.StartsWith(StartHandOff.PageArgPrefix, StringComparison.OrdinalIgnoreCase) &&
               PageKey().IsMatch(arg[StartHandOff.PageArgPrefix.Length..]);
    }

    /// <summary>True when every argument may go through the no-prompt task.</summary>
    public static bool AllSafe(IEnumerable<string> args) => args.All(IsSafe);

    /// <summary>The file's text: when it was written (UTC ticks), then one argument per line.</summary>
    public static string Format(IEnumerable<string> args, DateTime utcNow) =>
        string.Join("\n", args.Where(IsSafe).Prepend(utcNow.Ticks.ToString(CultureInfo.InvariantCulture)));

    /// <summary>The arguments in <paramref name="text"/>: none when it is old, from the future, damaged, or holds anything unsafe.</summary>
    public static string[] Parse(string? text, DateTime utcNow)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        if (lines.Length == 0 || !long.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)) return [];
        if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks) return [];
        var age = utcNow - new DateTime(ticks, DateTimeKind.Utc);
        if (age < TimeSpan.FromSeconds(-5) || age > MaxAge) return [];
        var args = lines.Skip(1).ToArray();
        return AllSafe(args) ? args : [];
    }

    /// <summary>Writes the file for the elevated copy (an empty start deletes any left over).</summary>
    public static void Write(string file, IReadOnlyCollection<string> args, DateTime utcNow)
    {
        if (args.Count == 0) { Delete(file); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, Format(args, utcNow));
    }

    /// <summary>Reads and deletes the file; no arguments when there is none or it can't be trusted.</summary>
    public static string[] Take(string file, DateTime utcNow)
    {
        try
        {
            if (!File.Exists(file)) return [];
            var text = File.ReadAllText(file);
            Delete(file);
            return Parse(text, utcNow);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public static void Delete(string file)
    {
        try { File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
