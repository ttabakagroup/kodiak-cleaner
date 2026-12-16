using System.Text.Json;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// A task paused when Kodiak Cleaner closed (Ted, 2026-12-16: "pause the action and save its state for later restart"). Only
/// tasks that are safe to stop and run again are saved: reading, scanning, checking and hashing, never a task part way through
/// changing or removing things. <see cref="PicksUp"/> says whether it carries on from where it stopped (Hash Checker's files
/// already hashed are kept) or starts again with the same choices (a scan's partial list can't be kept).
/// </summary>
public sealed record PausedTask
{
    /// <summary>The page's short name (--page=), so the right tool opens and resumes it.</summary>
    public string Page { get; init; } = "";
    /// <summary>The task's title as the corner card showed it: "Computing Hashes".</summary>
    public string Title { get; init; } = "";
    /// <summary>True: carries on from where it stopped. False: starts again with the same choices.</summary>
    public bool PicksUp { get; init; }
    /// <summary>How far it got, in plain words: "12 of 40 files done". Empty when there's no way to tell.</summary>
    public string Progress { get; init; } = "";
    public DateTime SavedUtc { get; init; }
    /// <summary>The page's own named values (the drive, the folder, which choice).</summary>
    public Dictionary<string, string> Data { get; init; } = new();
    /// <summary>The page's own list (files still to do, folders to scan).</summary>
    public List<string> Items { get; init; } = new();

    /// <summary>"Picks up where it left off" or "Starts again with the same choices", for the close and resume questions.</summary>
    public string HowText => PicksUp ? "picks up where it left off" : "starts again with the same choices";

    /// <summary>One line for a list: "Computing Hashes (12 of 40 files done), picks up where it left off".</summary>
    public string Line => Title + (Progress.Length > 0 ? $" ({Progress})" : "") + ", " + HowText;

    public string? Get(string key) => Data.GetValueOrDefault(key);
}

/// <summary>
/// The paused tasks file, Paused Tasks.json in the data folder: written when the person picks Pause and Resume Later while
/// closing, read at the next start, and removed once every task in it is resumed or forgotten. Local only, never sent.
/// </summary>
public static class PausedTasks
{
    public const string FileName = "Paused Tasks.json";

    /// <summary>How long a paused task is kept before it's forgotten (Settings › General › When a Task Is Running).</summary>
    public static readonly int[] KeepDayChoices = [1, 7, 30, 0];
    public const int DefaultKeepDays = 7;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string PathIn(string root) => Path.Combine(root, FileName);

    public static List<PausedTask> Load(string root)
    {
        var file = PathIn(root);
        try
        {
            if (!File.Exists(file)) return new();
            return JsonSerializer.Deserialize<List<PausedTask>>(File.ReadAllText(file), Json)?
                .Where(t => t.Page.Length > 0 && t.Title.Length > 0).ToList() ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { return new(); }
    }

    /// <summary>Saves the list; an empty list removes the file. False when it couldn't be written.</summary>
    public static bool Save(string root, IReadOnlyCollection<PausedTask> tasks)
    {
        var file = PathIn(root);
        try
        {
            if (tasks.Count == 0)
            {
                if (File.Exists(file)) File.Delete(file);
                return true;
            }
            Directory.CreateDirectory(root);
            var temp = file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(tasks, Json));
            File.Move(temp, file, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Adds newly paused tasks: one per page, so a page paused again replaces its older one.
    /// </summary>
    public static List<PausedTask> Merge(IEnumerable<PausedTask> before, IEnumerable<PausedTask> added)
    {
        var list = before.ToList();
        foreach (var t in added)
        {
            list.RemoveAll(o => string.Equals(o.Page, t.Page, StringComparison.OrdinalIgnoreCase));
            list.Add(t);
        }
        return list;
    }

    /// <summary>Drops tasks older than <paramref name="keepDays"/> (0 keeps them until resumed or forgotten).</summary>
    public static List<PausedTask> Fresh(IEnumerable<PausedTask> tasks, DateTime nowUtc, int keepDays) =>
        tasks.Where(t => keepDays <= 0 || nowUtc - t.SavedUtc <= TimeSpan.FromDays(keepDays)).ToList();

    /// <summary>"1 Day", "7 Days", "30 Days", "Until Resumed".</summary>
    public static string KeepLabel(int days) => days <= 0 ? "Until Resumed" : days == 1 ? "1 Day" : $"{days} Days";
}

/// <summary>What closing during a task can do (Ted, 2026-12-16).</summary>
public enum CloseChoice
{
    /// <summary>Ask each time (the default): Pause and Resume Later, Cancel Task and Close, Keep Running.</summary>
    Ask,
    /// <summary>Pause what can be paused and close, without asking.</summary>
    Pause,
    /// <summary>Stop what's running and close, without asking.</summary>
    Cancel,
}

/// <summary>
/// The question shown when Kodiak Cleaner is closed while a task runs (Ted, 2026-12-16): which buttons it offers and what it says.
/// Pause and Resume Later is offered only when at least one running task can be paused; a task that can't (it's changing
/// things) is named, and is stopped like Cancel would. Keep Running is the default and what Esc means.
/// </summary>
public static class ClosePrompt
{
    public const string Pause = "Pause and Resume Later", Cancel = "Cancel Task and Close", CancelMany = "Cancel Tasks and Close", Keep = "Keep Running";

    /// <summary>A running task as the question sees it.</summary>
    public sealed record Running(string Title, bool CanPause);

    public sealed record Question(string Heading, string Message, string Caution, string[] Buttons, int DefaultButton, int CancelButton)
    {
        public int PauseButton => Array.IndexOf(Buttons, Pause);
        public int CancelTaskButton => Array.FindIndex(Buttons, b => b is ClosePrompt.Cancel or CancelMany || b.EndsWith(" Anyway", StringComparison.Ordinal));
        public int KeepButton => Buttons.Length - 1;
    }

    /// <param name="action">"Close", or "Restart" for Restart as Administrator and updates.</param>
    /// <param name="pending">Unfinished work that isn't a task (an archive not saved).</param>
    public static Question For(IReadOnlyList<Running> running, IReadOnlyList<string> pending, string appName, string action = "Close")
    {
        var tasks = running.GroupBy(r => r.Title).Select(g => new Running(g.Key, g.All(r => r.CanPause))).ToList();
        bool anyPause = tasks.Any(t => t.CanPause);
        var lines = tasks.Select(t => "• " + t.Title + (anyPause ? t.CanPause ? " (can be paused)" : " (can't be paused, it's changing things)" : ""))
            .Concat(pending.Select(p => "• " + p)).ToList();
        string heading = tasks.Count == 0 ? "Some Work Isn't Finished"
            : tasks.Count == 1 ? "A Task Is Still Running" : "Tasks Are Still Running";
        var message = (lines.Count == 1 ? "This isn't finished yet:\n" : "These aren't finished yet:\n") + string.Join("\n", lines)
            + $"\n\nWhat would you like to do before {appName} {(action == "Close" ? "closes" : "restarts")}?";
        if (tasks.Count == 0) message = (lines.Count == 1 ? "This isn't finished yet:\n" : "These aren't finished yet:\n") + string.Join("\n", lines) + $"\n\n{action} {appName} anyway?";

        var buttons = new List<string>();
        var caution = new List<string>();
        if (anyPause)
        {
            buttons.Add(Pause);
            caution.Add($"Pause and Resume Later saves where {(tasks.Count(t => t.CanPause) == 1 ? "it is" : "they are")} and offers to carry on the next time {appName} opens.");
        }
        if (tasks.Count > 0)
        {
            var stop = action == "Close" ? (tasks.Count == 1 ? Cancel : CancelMany) : (tasks.Count == 1 ? $"Cancel Task and {action}" : $"Cancel Tasks and {action}");
            buttons.Add(stop);
            caution.Add($"{stop} stops {(tasks.Count == 1 ? "it" : "them")} part way" + (pending.Count > 0 ? " and loses changes that aren't saved." : "."));
        }
        else
        {
            buttons.Add($"{action} Anyway");
            caution.Add($"{action} Anyway loses changes that aren't saved.");
        }
        buttons.Add(tasks.Count > 0 ? Keep : "Keep Open");
        caution.Add(tasks.Count > 0 ? $"Keep Running leaves {appName} open so {(tasks.Count == 1 ? "it" : "they")} can finish." : "Keep Open lets you finish first.");
        return new Question(heading, message, string.Join(" ", caution), buttons.ToArray(), buttons.Count - 1, buttons.Count - 1);
    }
}
