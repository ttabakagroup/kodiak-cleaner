using System.Globalization;
using System.Text;

namespace KodiakCleaner.Core.About;

/// <summary>
/// Report a Problem (2026-12-10): one click copies a short report (the safe <see cref="ReportDetails"/> plus the recent error
/// lines from the activity log) and opens the Contact Us form, so the person only pastes and presses Send. Nothing is sent by
/// Kodiak Cleaner itself. Before it reaches the clipboard the user folder, user name and PC name are replaced, so a log line that
/// names a path never shows who the person is.
/// </summary>
public static class ProblemReport
{
    /// <summary>Most error lines in one report (newest kept).</summary>
    public const int MaxErrors = 15;

    /// <summary>How far back errors are taken from.</summary>
    public const int Days = 14;

    /// <summary>Longest report; the Contact Us form's message box takes about 5,000 characters.</summary>
    public const int MaxLength = 3500;

    /// <summary>
    /// The newest error lines from this month's and last month's activity logs in <paramref name="logFolder"/>, oldest first.
    /// A line counts when its area is Error or its message is an error (the log writes "Error: Type: message").
    /// </summary>
    public static IReadOnlyList<string> RecentErrors(string? logFolder, DateTime now)
    {
        if (string.IsNullOrEmpty(logFolder) || !Directory.Exists(logFolder)) return [];
        var lines = new List<string>();
        foreach (var month in new[] { now.AddMonths(-1), now })
        {
            var file = Path.Combine(logFolder, Util.ActivityLog.FileName(month));
            try
            {
                if (File.Exists(file)) lines.AddRange(File.ReadAllLines(file));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return ErrorLines(lines, now);
    }

    /// <summary>Picks the error lines of the last <see cref="Days"/> days from activity log lines (newest <see cref="MaxErrors"/>).</summary>
    public static IReadOnlyList<string> ErrorLines(IEnumerable<string> logLines, DateTime now)
    {
        var since = now.AddDays(-Days);
        return logLines
            .Where(l => l.Length > 19 && DateTime.TryParseExact(l[..19], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) && at >= since)
            .Where(IsError)
            .TakeLast(MaxErrors)
            .ToList();
    }

    private static bool IsError(string line)
    {
        var rest = line[19..].TrimStart();
        return rest.StartsWith("Error ", StringComparison.Ordinal) || rest.Contains("Error: ", StringComparison.Ordinal);
    }

    /// <summary>Replaces the user folder, PC name and user name (the PC name first: it often contains the user name) in <paramref name="text"/> (case-insensitive).</summary>
    public static string Scrub(string text, string? userProfile, string? userName, string? machineName)
    {
        if (!string.IsNullOrEmpty(userProfile) && userProfile.Length > 3)
            text = text.Replace(userProfile.TrimEnd('\\'), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(machineName) && machineName.Length > 1)
            text = text.Replace(machineName, "<pc>", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(userName) && userName.Length > 1)
            text = text.Replace(userName, "<user>", StringComparison.OrdinalIgnoreCase);
        return text;
    }

    /// <summary>The report text: what to fill in, the details and the recent errors, never longer than <see cref="MaxLength"/>.</summary>
    public static string Build(ReportDetails details, IReadOnlyList<string> errors)
    {
        var sb = new StringBuilder();
        sb.Append("What happened (and what you were doing):\n\n\n");
        sb.Append("--- Problem report from ").Append(details.AppName).Append(" ---\n");
        sb.Append(details).Append('\n');
        if (errors.Count == 0)
        {
            sb.Append("Recent errors: none in the last ").Append(Days).Append(" days.\n");
        }
        else
        {
            sb.Append("Recent errors (last ").Append(Days).Append(" days):\n");
            var room = MaxLength - sb.Length;
            // Newest errors matter most: drop the oldest until it fits.
            var kept = errors.ToList();
            while (kept.Count > 1 && kept.Sum(l => l.Length + 1) > room) kept.RemoveAt(0);
            foreach (var line in kept)
                sb.Append(line.Length > room ? line[..Math.Max(0, room - 1)] + "…" : line).Append('\n');
        }
        return sb.ToString();
    }
}
