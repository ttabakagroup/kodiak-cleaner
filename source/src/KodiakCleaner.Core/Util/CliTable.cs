using System.Text;
using System.Text.Json;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// How the tool commands print a list (Ted, 2026-12-06): columns lined up under their names for people, or with /json one JSON array of
/// objects (keys are the column names in camelCase) for scripts. Long values are cut with "..." in columns only; JSON always has them whole.
/// </summary>
public static class CliTable
{
    /// <summary>The widest a column other than the last gets before its values are cut.</summary>
    public const int MaxColumn = 48;

    public static string Text(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        int n = headers.Count;
        var widths = new int[n];
        for (int c = 0; c < n; c++)
            widths[c] = Math.Min(MaxColumn, Math.Max(headers[c].Length, rows.Count == 0 ? 0 : rows.Max(r => Cell(r, c).Length)));
        var sb = new StringBuilder();
        void Line(IReadOnlyList<string> cells)
        {
            var parts = new List<string>();
            for (int c = 0; c < n; c++)
            {
                var v = Cell(cells, c).Replace('\r', ' ').Replace('\n', ' ');
                if (c < n - 1)
                {
                    if (v.Length > widths[c]) v = v[..(widths[c] - 3)] + "...";
                    parts.Add(v.PadRight(widths[c]));
                }
                else parts.Add(v);
            }
            sb.AppendLine(string.Join("  ", parts).TrimEnd());
        }
        Line(headers);
        Line(headers.Select((h, c) => new string('-', c == n - 1 ? h.Length : widths[c])).ToList());
        foreach (var r in rows) Line(r);
        return sb.ToString().TrimEnd();
    }

    public static string Json(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var keys = headers.Select(Key).ToList();
        var list = rows.Select(r =>
        {
            var o = new Dictionary<string, string>();
            for (int c = 0; c < keys.Count; c++) o[keys[c]] = Cell(r, c);
            return o;
        }).ToList();
        return JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>"Start Type" gives "startType", "CPU %" gives "cpuPercent".</summary>
    public static string Key(string header)
    {
        var words = header.Replace("%", " Percent").Split(new[] { ' ', '-', '/', '(', ')', '.' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return "value";
        return string.Concat(words.Select((w, i) => i == 0 ? w.ToLowerInvariant() : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));
    }

    /// <summary>A title as a command-line ID: lower case, letters and digits, hyphens between words ("Stop Activity History" gives "stop-activity-history").</summary>
    public static string Slug(string title)
    {
        var sb = new StringBuilder();
        foreach (var ch in title.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        return sb.ToString().Trim('-');
    }

    private static string Cell(IReadOnlyList<string> row, int c) => c < row.Count ? row[c] ?? "" : "";
}
