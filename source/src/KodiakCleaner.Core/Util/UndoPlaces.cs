namespace KodiakCleaner.Core.Util;

/// <summary>
/// Undo Center (clarity review feature, 0.9.43): one page that lists every way to undo what Kodiak Cleaner changed, with how many
/// backups each one holds. These are the words; the app counts the files.
/// </summary>
public static class UndoPlaces
{
    /// <summary>"3 backups, newest 2 days ago", "1 backup, newest today", or "Nothing saved yet".</summary>
    public static string Describe(int count, DateTime? newest, DateTime now, string noun = "backup")
    {
        if (count <= 0 || newest is null) return "Nothing saved yet.";
        var days = (int)(now.Date - newest.Value.Date).TotalDays;
        var when = days switch { <= 0 => "today", 1 => "yesterday", _ => $"{days} days ago" };
        return $"{count:N0} {noun}{(count == 1 ? "" : "s")}, newest {when}.";
    }
}
