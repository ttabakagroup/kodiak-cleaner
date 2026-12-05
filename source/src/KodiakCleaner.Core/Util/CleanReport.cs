using System.Net;
using System.Text;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Cleaning;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// The detailed report of a command-line run (Ted, 2026-12-05): Off, or a file in one of these formats. HTML is the one to open
/// and read; Text and Log hold the same lines as plain text (.txt for Notepad, .log for log viewers and scripts).
/// </summary>
public enum DetailedReportFormat { Off, Html, Text, Log }

/// <summary>One Cleaner item in a report: what it found (a scan) or removed (a clean), with the files it found.</summary>
public sealed class CleanReportItem
{
    public required string Group { get; init; }
    public required string Name { get; init; }
    public string Id { get; init; } = "";
    /// <summary>The result line, as the terminal shows it ("Would remove 1,204 files", "Removed 1,204 files; 3 in use or protected").</summary>
    public string Result { get; set; } = "";
    public long Bytes { get; set; }
    public long FileCount { get; set; }
    /// <summary>Skipped (needs administrator, a program is open, a caution) or nothing to do: listed, not counted as found.</summary>
    public bool Skipped { get; set; }
    public bool Failed { get; set; }
    /// <summary>The files it found, biggest first, at most <see cref="CleanReport.FilesShown"/>.</summary>
    public List<FoundFile> Files { get; } = new();
    /// <summary>Files found beyond the ones listed, and their size.</summary>
    public long MoreFiles { get; set; }
    public long MoreBytes { get; set; }

    /// <summary>Keeps the <see cref="CleanReport.FilesShown"/> biggest files and counts the rest.</summary>
    public void SetFiles(IEnumerable<FoundFile> files)
    {
        Files.Clear();
        MoreFiles = 0;
        MoreBytes = 0;
        foreach (var f in files.OrderByDescending(f => f.Size).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase))
        {
            if (Files.Count < CleanReport.FilesShown) Files.Add(f);
            else { MoreFiles++; MoreBytes += f.Size; }
        }
    }
}

/// <summary>One registry issue in a report.</summary>
public sealed record CleanReportRegistryIssue(string Category, string Description, string Key);

/// <summary>
/// Everything a command-line run did, or would do with /scan, for the basic report at the end of the run log and the detailed
/// report file (Ted, 2026-12-05). Paths and sizes only, never file contents; it stays on this PC.
/// </summary>
public sealed class CleanReport
{
    /// <summary>Files listed per item; the rest are counted ("and 3,204 more files, 1.2 GB").</summary>
    public const int FilesShown = 2000;
    /// <summary>Detailed reports kept in Reports\Cleaning Reports.</summary>
    public const int Kept = 100;
    public const string FolderName = "Cleaning Reports";

    public required string AppName { get; init; }
    public required string Version { get; init; }
    /// <summary>"Deep Cleaning Scan", "Clean", "Registry Scan".</summary>
    public required string Title { get; init; }
    /// <summary>The command as typed, switches only ("/deepcleaning /scan /report").</summary>
    public string Command { get; init; } = "";
    /// <summary>True for /scan: nothing was changed.</summary>
    public bool ScanOnly { get; init; }
    public bool Administrator { get; init; }
    public DateTime Started { get; init; } = DateTime.Now;
    public DateTime Finished { get; set; } = DateTime.Now;
    public int ExitCode { get; set; }
    public string? RunLog { get; set; }
    public List<CleanReportItem> Items { get; } = new();
    /// <summary>The registry checks run (empty when the registry was left alone).</summary>
    public List<string> RegistryChecks { get; } = new();
    public List<CleanReportRegistryIssue> RegistryIssues { get; } = new();
    public int RegistryFixed { get; set; }
    public string? RegistryBackup { get; set; }
    public List<string> Problems { get; } = new();

    public IEnumerable<CleanReportItem> Found => Items.Where(i => !i.Skipped && !i.Failed && (i.Bytes > 0 || i.FileCount > 0));
    public long TotalBytes => Items.Where(i => !i.Skipped).Sum(i => i.Bytes);
    public long TotalFiles => Items.Where(i => !i.Skipped).Sum(i => i.FileCount);

    private static string Plural(long n, string noun) => $"{n:N0} {noun}{(n == 1 ? "" : "s")}";

    /// <summary>
    /// The basic report: a few lines for the end of the run log and the terminal. What would be (or was) freed, the biggest items,
    /// the registry, and whether anything changed.
    /// </summary>
    public IReadOnlyList<string> Summary()
    {
        var lines = new List<string> { ScanOnly ? "Scan report (nothing was changed):" : "Cleaning report:" };
        var found = Found.ToList();
        if (Items.Count > 0)
        {
            var verb = ScanOnly ? "Would free" : "Freed";
            lines.Add($"  {verb} {ByteSize.Format(TotalBytes)} from {Plural(TotalFiles, "file")} in {found.Count:N0} of {Plural(Items.Count, "item")}.");
            foreach (var i in found.OrderByDescending(i => i.Bytes).Take(5).Where(i => i.Bytes > 0))
                lines.Add($"    {ByteSize.Format(i.Bytes),10}  {i.Group}: {i.Name}");
            var skipped = Items.Count(i => i.Skipped);
            if (skipped > 0) lines.Add($"  Skipped {Plural(skipped, "item")} (see the run log for why).");
        }
        if (RegistryChecks.Count > 0)
        {
            var byCheck = RegistryIssues.GroupBy(r => r.Category).Select(g => $"{g.Key} {g.Count():N0}").ToList();
            lines.Add(RegistryIssues.Count == 0
                ? $"  Registry: no issues in {Plural(RegistryChecks.Count, "check")}."
                : $"  Registry: {Plural(RegistryIssues.Count, "issue")} ({string.Join(", ", byCheck)})" +
                  (ScanOnly ? ", none fixed." : $", {RegistryFixed:N0} fixed{(RegistryBackup is null ? "" : ", backed up first")}."));
        }
        if (Problems.Count > 0) lines.Add($"  {Plural(Problems.Count, "problem")} (listed above).");
        return lines;
    }
}

/// <summary>Writes a <see cref="CleanReport"/> as an HTML page (no scripts, nothing from the internet), or as plain text.</summary>
public static class CleanReportWriter
{
    public static readonly IReadOnlyList<(DetailedReportFormat Format, string Label)> Formats = new[]
    {
        (DetailedReportFormat.Off, "Off"),
        (DetailedReportFormat.Html, "HTML Web Page (.html)"),
        (DetailedReportFormat.Log, "Log File (.log)"),
        (DetailedReportFormat.Text, "Text Document (.txt)"),
    };

    public static string Extension(DetailedReportFormat format) => format switch
    {
        DetailedReportFormat.Html => ".html",
        DetailedReportFormat.Log => ".log",
        _ => ".txt",
    };

    /// <summary>"2026-12-05 163012 Deep Cleaning Scan.html": sorts by date; characters Windows won't take in a name are left out.</summary>
    public static string FileName(DateTime when, string title, DetailedReportFormat format)
    {
        var bad = Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }).ToHashSet();
        var safe = new string(title.Where(c => !bad.Contains(c) && !char.IsControl(c)).ToArray()).Trim();
        if (safe.Length > 60) safe = safe[..60].Trim();
        return $"{when:yyyy-MM-dd HHmmss} {(safe.Length > 0 ? safe : "Report")}{Extension(format)}";
    }

    /// <summary>
    /// What /report: asks for. Empty means the setting's format (HTML when the setting is Off); html, htm, text, txt or log a format;
    /// anything else is a file path, its format from its extension (.htm/.html, .log, otherwise text).
    /// </summary>
    public static (DetailedReportFormat Format, string? Path) Parse(string? value, DetailedReportFormat setting)
    {
        var v = (value ?? "").Trim().Trim('"');
        var fallback = setting == DetailedReportFormat.Off ? DetailedReportFormat.Html : setting;
        switch (v.ToLowerInvariant())
        {
            case "": return (fallback, null);
            case "html": case "htm": return (DetailedReportFormat.Html, null);
            case "text": case "txt": return (DetailedReportFormat.Text, null);
            case "log": return (DetailedReportFormat.Log, null);
        }
        var ext = System.IO.Path.GetExtension(v).ToLowerInvariant();
        var format = ext is ".html" or ".htm" ? DetailedReportFormat.Html : ext == ".log" ? DetailedReportFormat.Log : DetailedReportFormat.Text;
        return (format, v);
    }

    /// <summary>Whether a run saves a detailed report: /noreport wins, then /report, then the setting.</summary>
    public static bool Wanted(DetailedReportFormat setting, bool report, bool noReport) =>
        !noReport && (report || setting != DetailedReportFormat.Off);

    /// <summary>Writes the report and returns its path. <paramref name="path"/> null puts it in <paramref name="folder"/> (keeping the newest <see cref="CleanReport.Kept"/>).</summary>
    public static string Save(CleanReport report, DetailedReportFormat format, string folder, string? path, ReportStyle style)
    {
        var target = path ?? System.IO.Path.Combine(folder, FileName(report.Started, report.Title, format));
        target = System.IO.Path.GetFullPath(target);
        if (System.IO.Path.GetDirectoryName(target) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        var text = format == DetailedReportFormat.Html ? ToHtml(report, style) : ToText(report);
        File.WriteAllText(target, text, new UTF8Encoding(format == DetailedReportFormat.Html));
        if (path is null) Prune(folder);
        return target;
    }

    /// <summary>Keeps the newest <see cref="CleanReport.Kept"/> reports in the folder (only ones this writer names).</summary>
    public static void Prune(string folder, int keep = CleanReport.Kept)
    {
        try
        {
            var old = new DirectoryInfo(folder).GetFiles()
                .Where(f => f.Extension is ".html" or ".txt" or ".log" && System.Text.RegularExpressions.Regex.IsMatch(f.Name, @"^\d{4}-\d{2}-\d{2} \d{6} "))
                .OrderByDescending(f => f.Name, StringComparer.Ordinal).Skip(keep);
            foreach (var f in old) f.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static string Plural(long n, string noun) => $"{n:N0} {noun}{(n == 1 ? "" : "s")}";

    private static string Duration(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min"
        : t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes} min {t.Seconds} s" : $"{Math.Max(0, t.TotalSeconds):0} s";

    private static IEnumerable<(string Name, string Value)> Facts(CleanReport r)
    {
        yield return ("Kind", r.ScanOnly ? "Scan only: nothing was changed" : "Cleaning");
        yield return ("Started", r.Started.ToString("dddd, d MMMM yyyy, HH:mm:ss"));
        yield return ("Took", Duration(r.Finished - r.Started));
        if (r.Command.Length > 0) yield return ("Command", r.Command);
        yield return ("Administrator", r.Administrator ? "Yes" : "No: items that need it were skipped");
        yield return ("Exit code", r.ExitCode.ToString());
        if (r.RunLog is { } log) yield return ("Run log", log);
        if (r.RegistryBackup is { } b) yield return ("Registry backup", b);
    }

    /// <summary>The Text and Log report: the same facts, item table and file lists as the HTML page, in plain lines.</summary>
    public static string ToText(CleanReport r)
    {
        var sb = new StringBuilder();
        void Line(string s = "") => sb.Append(s).Append("\r\n");
        Line($"{r.AppName} {r.Version}: {r.Title}");
        Line(new string('=', Math.Min(78, r.AppName.Length + r.Version.Length + r.Title.Length + 3)));
        foreach (var (name, value) in Facts(r)) Line($"{name + ":",-17}{value}");
        Line();
        foreach (var s in r.Summary()) Line(s);

        if (r.Problems.Count > 0)
        {
            Line();
            Line("Problems");
            foreach (var p in r.Problems) Line("  - " + p);
        }
        if (r.Items.Count > 0)
        {
            Line();
            Line("Items");
            foreach (var i in r.Items)
                Line($"  {(i.Skipped ? "" : ByteSize.Format(i.Bytes)),10}  {i.FileCount,9:N0} files  {i.Group}: {i.Name}  ({i.Result})");
            foreach (var i in r.Items.Where(i => i.Files.Count > 0))
            {
                Line();
                Line($"{i.Group}: {i.Name} ({Plural(i.FileCount, "file")}, {ByteSize.Format(i.Bytes)})");
                foreach (var f in i.Files) Line($"  {ByteSize.Format(f.Size),10}  {f.Path}");
                if (i.MoreFiles > 0) Line($"  ... and {Plural(i.MoreFiles, "more file")}, {ByteSize.Format(i.MoreBytes)} (only the {CleanReport.FilesShown:N0} biggest are listed)");
            }
        }
        if (r.RegistryChecks.Count > 0)
        {
            Line();
            Line($"Registry ({string.Join(", ", r.RegistryChecks)})");
            if (r.RegistryIssues.Count == 0) Line("  No issues found.");
            foreach (var g in r.RegistryIssues.GroupBy(x => x.Category))
            {
                Line($"  {g.Key} ({g.Count():N0})");
                foreach (var x in g) Line($"    {x.Description}  [{x.Key}]");
            }
        }
        Line();
        Line("Made on this PC by Kodiak Cleaner. It lists file and registry names from this PC, so share it only with people you trust.");
        return sb.ToString();
    }

    /// <summary>A single self-contained page in Kodiak Cleaner's colors, each item's file list folded away until clicked.</summary>
    public static string ToHtml(CleanReport r, ReportStyle style)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        static string Color(string c) => System.Text.RegularExpressions.Regex.IsMatch(c, "^#[0-9A-Fa-f]{6}$") ? c : "inherit";
        var font = new string(style.Font.Where(ch => char.IsLetterOrDigit(ch) || ch is ' ' or ',' or '-').ToArray());
        var found = r.Found.ToList();

        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n")
          .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
          .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">\n")
          .Append("<title>").Append(E($"{r.Title} {r.Started:yyyy-MM-dd HH:mm}")).Append("</title>\n<style>\n")
          .Append(":root{--bg:").Append(Color(style.Background)).Append(";--surface:").Append(Color(style.Surface))
          .Append(";--text:").Append(Color(style.Text)).Append(";--muted:").Append(Color(style.Muted))
          .Append(";--line:").Append(Color(style.Line)).Append(";--accent:").Append(Color(style.Accent))
          .Append(";--accent-text:").Append(Color(style.AccentText)).Append("}\n")
          .Append("*{box-sizing:border-box}\n")
          .Append("body{margin:0;background:var(--bg);color:var(--text);font:15px/1.5 ").Append(font).Append(",'Segoe UI',system-ui,sans-serif}\n")
          .Append("main{max-width:1100px;margin:0 auto;padding:32px 20px 48px}\n")
          .Append("header{border-bottom:3px solid var(--accent);padding-bottom:16px;margin-bottom:20px}\n")
          .Append("h1{font-size:28px;margin:0 0 4px}\n")
          .Append(".meta{color:var(--muted);margin:0}\n")
          .Append(".tiles{display:grid;grid-template-columns:repeat(auto-fit,minmax(180px,1fr));gap:12px;margin:0 0 18px}\n")
          .Append(".tile{background:var(--surface);border:1px solid var(--line);border-radius:10px;padding:14px 16px}\n")
          .Append(".tile b{display:block;font-size:24px;color:var(--accent-text)}\n")
          .Append(".tile span{color:var(--muted);font-size:13px}\n")
          .Append("section{background:var(--surface);border:1px solid var(--line);border-radius:10px;padding:18px 20px;margin:0 0 18px}\n")
          .Append("h2{font-size:19px;margin:0 0 10px;color:var(--accent-text)}\n")
          .Append("table{width:100%;border-collapse:collapse}\n")
          .Append("th,td{text-align:left;vertical-align:top;padding:6px 8px 6px 0;border-top:1px solid var(--line)}\n")
          .Append("thead th{color:var(--muted);font-weight:normal;border-top:0}\n")
          .Append(".facts th{font-weight:normal;color:var(--muted);width:24%}\n")
          .Append(".num{text-align:right;white-space:nowrap;font-variant-numeric:tabular-nums}\n")
          .Append(".muted{color:var(--muted)}\n")
          .Append("td{word-break:break-word}\n")
          .Append("details{border-top:1px solid var(--line);padding:8px 0}\n")
          .Append("summary{cursor:pointer;font-weight:600}\n")
          .Append("summary span{font-weight:normal;color:var(--muted)}\n")
          .Append("details table{margin-top:6px;font-size:13px}\n")
          .Append("ul{margin:0;padding-left:20px}\n")
          .Append("footer{color:var(--muted);font-size:13px;margin-top:28px}\n")
          .Append("@media print{details{display:block}}\n")
          .Append("</style>\n</head>\n<body>\n<main>\n<header>\n<h1>").Append(E(r.Title)).Append("</h1>\n")
          .Append("<p class=\"meta\">").Append(E($"{r.AppName} {r.Version} · {r.Started:dddd, d MMMM yyyy, HH:mm}"))
          .Append(r.ScanOnly ? " · Scan only: nothing was changed" : "").Append("</p>\n</header>\n");

        // The numbers that matter, as tiles.
        sb.Append("<div class=\"tiles\">\n");
        void Tile(string value, string label) => sb.Append("<div class=\"tile\"><b>").Append(E(value)).Append("</b><span>").Append(E(label)).Append("</span></div>\n");
        if (r.Items.Count > 0)
        {
            Tile(ByteSize.Format(r.TotalBytes), r.ScanOnly ? "would be freed" : "freed");
            Tile(r.TotalFiles.ToString("N0"), r.ScanOnly ? "files found" : "files removed or tried");
            Tile($"{found.Count:N0} of {r.Items.Count:N0}", "items with something to clean");
        }
        if (r.RegistryChecks.Count > 0) Tile(r.RegistryIssues.Count.ToString("N0"), r.ScanOnly ? "registry issues found" : $"registry issues ({r.RegistryFixed:N0} fixed)");
        Tile(r.Problems.Count.ToString("N0"), r.Problems.Count == 1 ? "problem" : "problems");
        sb.Append("</div>\n");

        sb.Append("<section>\n<h2>About This Run</h2>\n<table class=\"facts\">\n");
        foreach (var (name, value) in Facts(r))
            sb.Append("<tr><th scope=\"row\">").Append(E(name)).Append("</th><td>").Append(E(value)).Append("</td></tr>\n");
        sb.Append("</table>\n</section>\n");

        if (r.Problems.Count > 0)
        {
            sb.Append("<section>\n<h2>Problems</h2>\n<ul>\n");
            foreach (var p in r.Problems) sb.Append("<li>").Append(E(p)).Append("</li>\n");
            sb.Append("</ul>\n</section>\n");
        }

        if (r.Items.Count > 0)
        {
            sb.Append("<section>\n<h2>Items</h2>\n<table>\n<thead><tr><th>Item</th><th>Result</th><th class=\"num\">Files</th><th class=\"num\">Size</th></tr></thead>\n<tbody>\n");
            foreach (var i in r.Items.OrderByDescending(i => i.Skipped ? -1 : i.Bytes).ThenBy(i => i.Group).ThenBy(i => i.Name))
                sb.Append("<tr><td>").Append(E($"{i.Group}: {i.Name}")).Append("</td><td").Append(i.Skipped ? " class=\"muted\"" : "").Append('>')
                  .Append(E(i.Result)).Append("</td><td class=\"num\">").Append(i.Skipped ? "" : i.FileCount.ToString("N0"))
                  .Append("</td><td class=\"num\">").Append(i.Skipped ? "" : E(ByteSize.Format(i.Bytes))).Append("</td></tr>\n");
            sb.Append("</tbody>\n</table>\n</section>\n");

            var withFiles = r.Items.Where(i => i.Files.Count > 0).OrderByDescending(i => i.Bytes).ToList();
            if (withFiles.Count > 0)
            {
                sb.Append("<section>\n<h2>Files</h2>\n<p class=\"meta\">Click an item to see its files, biggest first.</p>\n");
                foreach (var i in withFiles)
                {
                    sb.Append("<details><summary>").Append(E($"{i.Group}: {i.Name}")).Append(" <span>")
                      .Append(E($"{Plural(i.FileCount, "file")}, {ByteSize.Format(i.Bytes)}")).Append("</span></summary>\n<table>\n");
                    foreach (var f in i.Files)
                        sb.Append("<tr><td>").Append(E(f.Path)).Append("</td><td class=\"num\">").Append(E(ByteSize.Format(f.Size))).Append("</td></tr>\n");
                    if (i.MoreFiles > 0)
                        sb.Append("<tr><td class=\"muted\">").Append(E($"... and {Plural(i.MoreFiles, "more file")} (only the {CleanReport.FilesShown:N0} biggest are listed)"))
                          .Append("</td><td class=\"num muted\">").Append(E(ByteSize.Format(i.MoreBytes))).Append("</td></tr>\n");
                    sb.Append("</table>\n</details>\n");
                }
                sb.Append("</section>\n");
            }
        }

        if (r.RegistryChecks.Count > 0)
        {
            sb.Append("<section>\n<h2>Registry</h2>\n<p class=\"meta\">").Append(E("Checks: " + string.Join(", ", r.RegistryChecks) + "."));
            if (!r.ScanOnly && r.RegistryBackup is { } backup) sb.Append(' ').Append(E($"Every fix was backed up first to {backup}."));
            sb.Append("</p>\n");
            if (r.RegistryIssues.Count == 0) sb.Append("<p>No issues found.</p>\n");
            foreach (var g in r.RegistryIssues.GroupBy(x => x.Category))
            {
                sb.Append("<details><summary>").Append(E(g.Key)).Append(" <span>").Append(E(Plural(g.Count(), "issue"))).Append("</span></summary>\n<table>\n");
                foreach (var x in g)
                    sb.Append("<tr><td>").Append(E(x.Description)).Append("</td><td class=\"muted\">").Append(E(x.Key)).Append("</td></tr>\n");
                sb.Append("</table>\n</details>\n");
            }
            sb.Append("</section>\n");
        }

        sb.Append("<footer>Made on this PC by Kodiak Cleaner. It lists file and registry names from this PC, so share it only with people you trust.</footer>\n")
          .Append("</main>\n</body>\n</html>\n");
        return sb.ToString();
    }
}
