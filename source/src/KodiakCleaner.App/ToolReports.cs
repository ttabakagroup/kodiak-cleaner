using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Saves a tool's report (Core <see cref="ToolReport"/>) in Settings.Data.Reports\&lt;Tool&gt; and opens that folder for each page's
/// Open Reports button (Ted, 2026-12-15). A report that can't be written never stops the tool: the problem goes in the
/// activity log and the caller gets null.
/// </summary>
public static class ToolReports
{
    public static string Folder(string tool) => ToolReport.Folder(Settings.Data.Reports, tool);

    public static string? Save(string tool, string what, IEnumerable<string> lines)
    {
        try { return ToolReport.Save(Settings.Data.Reports, tool, what, DateTime.Now, lines.ToList(), ReportRetention.Days); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ActivityLog.Write(tool, "Couldn't save the report: " + e.Message);
            return null;
        }
    }

    /// <summary>Opens Reports\&lt;tool&gt; (made first, so the button always opens something).</summary>
    public static void Open(string tool)
    {
        var folder = Folder(tool);
        try { Directory.CreateDirectory(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Elevation.OpenFolder(folder);
    }
}
