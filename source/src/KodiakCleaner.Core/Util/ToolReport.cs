using System.Globalization;
using System.Text;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// Tool reports (Ted, 2026-12-15: "saving a report for network repair and any other missing tool"): each check, repair or
/// change a tool runs leaves one plain-text report in Reports\&lt;Tool&gt;\, named "yyyy-MM-dd HH-mm-ss &lt;What&gt;.txt", so a result
/// that disappears from the page can still be read later. Reports hold what the page showed (names, counts, sizes, Windows'
/// answers), never file contents, passwords or product keys. Reports older than Keep Reports and Logs For are deleted when
/// the next one is saved. Linux core/tool_report.py and Mac ToolReport.swift write the same layout.
/// </summary>
public static class ToolReport
{
    /// <summary>Reports\&lt;tool&gt;.</summary>
    public static string Folder(string reportsFolder, string tool) => Path.Combine(reportsFolder, tool);

    /// <summary>The report's text: the heading, the date, then the lines.</summary>
    public static string Text(string tool, string what, DateTime when, IEnumerable<string> lines)
    {
        var text = new StringBuilder()
            .AppendLine($"{tool}: {what}")
            .AppendLine(when.ToString("F", CultureInfo.CurrentCulture))
            .AppendLine();
        foreach (var line in lines) text.AppendLine(line);
        return text.ToString();
    }

    /// <summary>A file name safe on every system: letters, digits, spaces and a few marks.</summary>
    public static string FileName(string what, DateTime when)
    {
        var safe = new string(what.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '(' or ')' ? c : ' ').ToArray());
        safe = string.Join(' ', safe.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (safe.Length > 60) safe = safe[..60].TrimEnd();
        return $"{when:yyyy-MM-dd HH-mm-ss} {(safe.Length > 0 ? safe : "Report")}.txt";
    }

    /// <summary>Saves the report and deletes this tool's reports older than the period. Returns the file's path; throws IOException
    /// or UnauthorizedAccessException when it can't be written.</summary>
    public static string Save(string reportsFolder, string tool, string what, DateTime when, IEnumerable<string> lines, int keepDays)
    {
        var folder = Folder(reportsFolder, tool);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, FileName(what, when));
        File.WriteAllText(file, Text(tool, what, when, lines));
        try { ReportRetention.Prune(folder, "*.txt", when, keepDays); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return file;
    }

    /// <summary>Prunes every tool's folder in Reports (only "yyyy-MM-dd HH-mm-ss *.txt" names, the ones <see cref="Save"/> writes), so a
    /// tool not used for a while still keeps no more than the period (Ted, 2026-12-16). Returns how many went.</summary>
    public static int PruneAll(string reportsFolder, DateTime now, int keepDays)
    {
        var gone = 0;
        try
        {
            if (!Directory.Exists(reportsFolder)) return 0;
            foreach (var folder in Directory.EnumerateDirectories(reportsFolder))
                gone += ReportRetention.Prune(folder, "????-??-?? ??-??-?? *.txt", now, keepDays);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return gone;
    }

    /// <summary>"Label: value" for each pair, with empty values left out.</summary>
    public static IEnumerable<string> Pairs(params (string Label, string? Value)[] pairs) =>
        pairs.Where(p => !string.IsNullOrWhiteSpace(p.Value)).Select(p => $"{p.Label}: {p.Value}");
}
