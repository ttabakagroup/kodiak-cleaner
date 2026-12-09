using System.Globalization;
using System.Net;
using System.Text;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>
/// The saved Hidden Activity report (Ted, 2026-12-09: "included in a saved report so the user can look it up later"): one web page per
/// day in Reports\Resource Watch, "yyyy-MM-dd Hidden Activity.html", replaced by later checks the same day so checking often never
/// piles up files; kept for Settings > Application > Keep Reports and Logs For. Names, paths and numbers only.
/// </summary>
public static class HiddenActivityReport
{
    public const string FolderName = "Resource Watch";

    public static string FileName(DateTime local) => $"{local:yyyy-MM-dd} Hidden Activity.html";

    /// <summary>Writes the report beside any earlier ones (replacing today's) and returns its path.</summary>
    public static string Save(string reportsFolder, HiddenActivityResult r, ReportStyle style)
    {
        var folder = Path.Combine(reportsFolder, FolderName);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName(r.CheckedUtc.ToLocalTime()));
        var temp = path + ".part";
        File.WriteAllText(temp, ToHtml(r, style), new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
        ReportRetention.Prune(folder, "* Hidden Activity.html", DateTime.Now, ReportRetention.Days);
        return path;
    }

    private static string T(DateTime utc) => utc.ToLocalTime().ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture);

    /// <summary>The report's sections as (heading, intro, rows of cells), shared by the web page and the text copy.</summary>
    public static List<(string Heading, string Intro, string[] Columns, List<string[]> Rows)> Sections(HiddenActivityResult r)
    {
        var s = new List<(string, string, string[], List<string[]>)>();
        s.Add(("Crypto Miners", r.Miners.Count > 0 ? MinerCheck.Warning : "No known crypto miner or sign of mining was found.",
            ["Program", "Certain", "Signs", "File"],
            r.Miners.Select(m => new[] { m.Name, m.Certain ? "Yes" : "Likely", string.Join("; ", m.Signs), m.Path }).ToList()));
        s.Add(("Hidden Processes", r.Hidden.Count > 0
                ? "These processes are running but left out of Windows' process list. Programs rarely do that; malware often does. Run a full scan in Windows Security."
                : "Every running process number was checked against the process list; nothing was missing.",
            ["Process Number", "File", "Note"],
            r.Hidden.Select(h => new[] { h.Pid.ToString(CultureInfo.InvariantCulture), h.Path.Length > 0 ? h.Path : "(Windows wouldn't say)",
                h.AccessDenied ? "Refused to be opened" : "" }).ToList()));
        var u = r.Unseen;
        s.Add(("Use No Program Accounts For", u.Hours == 0
                ? "Not measured yet: Resource Watch needs to record for an hour first."
                : (u.Warn ? UnseenUse.Warning : "Within the usual range: a little is normal (programs that start and end between two snapshots)."),
            ["Measure", "Value"],
            u.Hours == 0 ? new() : new()
            {
                new[] { "Last day, average share of the processor", $"{u.LastDayPercent:0.0}%" },
                new[] { "Usual (two weeks before)", u.UsualPercent < 0 ? "Not enough history yet" : $"{u.UsualPercent:0.0}%" },
                new[] { "Highest hour", $"{u.PeakPercent:0.0}%" },
                new[] { $"Hours over {UnseenUse.HighPercent}%", $"{u.HighHours} of {u.Hours}" },
            }));
        s.Add(("Programs That Run On and Off", r.OnAndOff.Count == 0
                ? (r.CatchesQuickPrograms ? "No program started and stopped again in a pattern over several days."
                    : "No program started and stopped again in a pattern over several days. Programs that run for under 5 seconds are only caught while Kodiak Cleaner runs as administrator.")
                : "Programs that started and ended again within 10 minutes, in at least 3 different hours on 2 or more days. \"No reason found\" means no scheduled task, service or startup entry starts it.",
            ["Program", "Why It Runs", "Short Runs", "Under 5 Seconds", "Days", "Shortest", "Started By", "Signature", "File"],
            r.OnAndOff.Select(p => new[]
            {
                p.Name, p.Unexplained ? "No reason found" : p.Explained, p.Runs.ToString(CultureInfo.CurrentCulture), p.Blinks.ToString(CultureInfo.CurrentCulture),
                p.Days.ToString(CultureInfo.CurrentCulture), p.ShortestSeconds > 0 ? $"{p.ShortestSeconds} s" : "", string.Join(", ", p.Parents),
                Signature(p.Signature, ""), p.Path,
            }).ToList()));
        s.Add(($"Services Added in the Last {r.Days} Days", r.NewServices.Count == 0 ? "No service was added in this period." :
                "Each new service, the program it runs and its process right now. Services start with Windows and often run with full rights, so a service you don't recognise is worth a look.",
            ["Service", "Added", "How Known", "Start Type", "State", "Process", "Account", "Signature", "Program"],
            r.NewServices.Select(n => new[]
            {
                n.DisplayName == n.Name ? n.Name : $"{n.DisplayName} ({n.Name})", T(n.AddedUtc), n.AddedSource, n.StartText, n.State,
                n.Pid > 0 ? n.Pid.ToString(CultureInfo.InvariantCulture) : "", n.Account, Signature(n.Signature, n.Publisher), n.Program,
            }).ToList()));
        s.Add(("AI Tools and Programs That Watch", r.AiTools.Count == 0 ? "No AI tool was running and no program used screen capture, the microphone or the camera in the last 7 days." : AiWatchers.Warning,
            ["Program", "Can See", "Signs", "File"],
            r.AiTools.Select(a => new[] { a.Name, AiWatchers.SeesText(a.Sees), string.Join("; ", a.Signs), a.Path }).ToList()));
        var o = r.OwnUse;
        s.Add(("Kodiak Cleaner's Own Use", o.ModeText,
            ["Measure", "Value"],
            new List<string[]>
            {
                new[] { "Processor, last 10 minutes", $"{o.CpuPercent:0.00}% (budget {OwnUseGuard.CpuBudget}%)" },
                new[] { "Memory", $"{ByteSize.Format(o.Memory)} now, {ByteSize.Format(o.PeakMemory)} at most (budget {ByteSize.Format(OwnUseGuard.MemoryBudget)})" },
                new[] { "Memory Climbing Steadily", o.MemoryGrowing ? "Yes, for 6 hours" : "No" },
                new[] { "Handles and Threads", $"{o.Handles:N0} handles, {o.Threads:N0} threads" },
                new[] { "History Written Today", $"{ByteSize.Format(o.WrittenToday)} (budget {ByteSize.Format(OwnUseGuard.DailyWriteBudget)}){(o.MinuteRowsPaused ? ", minute rows paused" : "")}" },
            }.Concat(o.Events.Select(e => new[] { "Note", e })).ToList()));
        if (r.Problems.Count > 0)
            s.Add(("Couldn't Read", "These parts couldn't be checked this time.", ["Part"], r.Problems.Select(p => new[] { p }).ToList()));
        return s;
    }

    public static string Signature(SignatureKind kind, string publisher) => kind switch
    {
        SignatureKind.Windows => "Part of Windows",
        SignatureKind.Signed => publisher.Length > 0 ? $"Signed by {publisher}" : "Signed",
        SignatureKind.Unsigned => "Not signed",
        _ => "Not checked",
    };

    public static string ToText(HiddenActivityResult r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Kodiak Cleaner Hidden Activity Report");
        sb.AppendLine($"Checked {T(r.CheckedUtc)}{(r.Administrator ? " as administrator" : "")}");
        sb.AppendLine(r.Headline);
        foreach (var (heading, intro, cols, rows) in Sections(r))
        {
            sb.AppendLine().AppendLine(heading).AppendLine(intro);
            foreach (var row in rows)
                sb.AppendLine("  " + string.Join(" | ", cols.Zip(row, (c, v) => v.Length == 0 ? null : $"{c}: {v}").Where(x => x is not null)));
        }
        return sb.ToString();
    }

    public static string ToHtml(HiddenActivityResult r, ReportStyle st)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        string C(string v, string fallback) => v.Length > 0 ? v : fallback;
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Hidden Activity Report</title><style>");
        sb.Append($"body{{background:{C(st.Background, "#faf7f2")};color:{C(st.Text, "#222")};font-family:{C(st.Font, "Segoe UI")},sans-serif;margin:32px;}}");
        sb.Append($"section{{background:{C(st.Surface, "#fff")};border:1px solid {C(st.Line, "#ddd")};border-radius:10px;padding:16px 20px;margin:16px 0;}}");
        sb.Append($"h1{{margin:0 0 4px}}h2{{margin:0 0 6px;font-size:18px}}.muted{{color:{C(st.Muted, "#666")}}}");
        sb.Append($"table{{border-collapse:collapse;width:100%;margin-top:10px;font-size:13px}}th,td{{text-align:left;padding:6px 8px;border-bottom:1px solid {C(st.Line, "#ddd")};vertical-align:top}}");
        sb.Append($".warn{{border-left:4px solid {C(st.Accent, "#c77700")}}}td{{word-break:break-word}}");
        sb.Append("</style></head><body>");
        sb.Append($"<h1>Hidden Activity Report</h1><p class=\"muted\">Kodiak Cleaner · checked {E(T(r.CheckedUtc))}{(r.Administrator ? " as administrator" : "")}</p>");
        sb.Append($"<p><strong>{E(r.Headline)}</strong></p>");
        foreach (var (heading, intro, cols, rows) in Sections(r))
        {
            bool warn = rows.Count > 0 && heading is "Crypto Miners" or "Hidden Processes" || (heading.StartsWith("Use No", StringComparison.Ordinal) && r.Unseen.Warn);
            sb.Append(warn ? "<section class=\"warn\">" : "<section>");
            sb.Append($"<h2>{E(heading)}</h2><p class=\"muted\">{E(intro)}</p>");
            if (rows.Count > 0)
            {
                sb.Append("<table><thead><tr>");
                foreach (var c in cols) sb.Append($"<th>{E(c)}</th>");
                sb.Append("</tr></thead><tbody>");
                foreach (var row in rows)
                {
                    sb.Append("<tr>");
                    foreach (var v in row) sb.Append($"<td>{E(v)}</td>");
                    sb.Append("</tr>");
                }
                sb.Append("</tbody></table>");
            }
            sb.Append("</section>");
        }
        sb.Append("<p class=\"muted\">Everything in this report was read on this PC and stays here. Being listed isn't proof of a problem; it's a list of things worth knowing about.</p>");
        sb.Append("</body></html>");
        return sb.ToString();
    }
}
