using System.IO;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Big Cleaning Safeguard (Ted, 2026-12-06) for every cleaning: the Cleaner page and Clean Everything ask (or back up, or stop) through
/// <see cref="ViewModels.CleanerViewModel"/>; cleanings without a window (schedules, tray, Windows startup, command line) use
/// <see cref="AllowUnattended"/>, which can't ask, so Ask Me First stops them and says why.
/// </summary>
public static class BigCleaningGuard
{
    /// <summary>The usual amount a cleaning frees, from the Cleaning Reports records (null until there are 3).</summary>
    public static long? Usual() => CleaningCompare.Usual(CleaningRecords.Load(CleanReports.RecordsFolder), DateTime.Now);

    /// <summary>Why <paramref name="planned"/> bytes count as a big cleaning, or null (also null while the safeguard is off).</summary>
    public static string? Why(long planned) =>
        Settings.Current.BigCleaningGb <= 0 ? null : BigCleaning.Why(planned, Usual(), Settings.Current.BigCleaningGb);

    /// <summary>The five biggest items, one "•  Group: Name, 1.2 GB" line each.</summary>
    public static string Biggest(IEnumerable<TargetRun> runs) =>
        string.Join("\n", runs.Where(r => r.Bytes > 0).OrderByDescending(r => r.Bytes).Take(5)
            .Select(r => $"•  {r.Target.Group}: {r.Target.Name}, {ByteSize.Format(r.Bytes)}"));

    /// <summary>Saves every file the analyses found in one ZIP in Backups\Big Cleanings and returns a line saying so. Throws IOException
    /// when there isn't room. Windows tasks, the Recycle Bin and browser edits have no files to save.</summary>
    public static string BackUp(IEnumerable<TargetRun> runs, CancellationToken ct = default)
    {
        var folder = Settings.Data.BigCleanings;
        BigCleaning.Prune(folder, DateTime.Now);
        var files = runs.SelectMany(r => r.Files?.Files ?? Enumerable.Empty<FoundFile>()).ToList();
        var (zip, saved, missed) = BigCleaning.BackUp(files, folder, DateTime.Now, ct);
        var line = $"Backed up {TargetRun.Plural(saved, "file")} to {zip} before cleaning" +
                   (missed > 0 ? $" ({missed:N0} in use or gone couldn't be copied)." : ".");
        ActivityLog.Write("Cleaner", line);
        return line;
    }

    /// <summary>
    /// For a cleaning with no window, once every item is analyzed: true to go on. A big cleaning is backed up first (Back Up the Files
    /// First), or stopped with a notification and a line in its report (Ask Me First and Don't Clean, Just Tell Me).
    /// </summary>
    public static bool AllowUnattended(IReadOnlyList<TargetRun> runs, Action<string> say, CleanReport? report)
    {
        var why = Why(runs.Sum(r => r.Bytes));
        if (why is null) return true;
        string message;
        if (Settings.Current.BigCleaningAction == BigCleaningAction.BackUp)
        {
            try
            {
                say($"This is a big cleaning ({why}), so its files are backed up first.");
                say(BackUp(runs));
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                message = $"Nothing was cleaned: this cleaning is big ({why}) and the backup couldn't be made. {e.Message}";
            }
        }
        else
            message = $"Nothing was cleaned: this cleaning is big ({why}). Open the Cleaner to check it, or change Settings > Cleaning > Big Cleaning Safeguard.";
        say(message);
        report?.Problems.Add(message);
        ActivityLog.Write("Cleaner", message);
        if (System.Windows.Application.Current is { } app)
            app.Dispatcher.BeginInvoke(() => (app as App)?.Notify(message, "cleaner", KodiakCleaner.Core.Util.NoticeTopic.CleaningSafety, KodiakCleaner.Core.Util.NoticeKind.Warning));
        return false;
    }
}
