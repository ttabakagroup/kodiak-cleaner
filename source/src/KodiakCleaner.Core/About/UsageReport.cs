using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.About;

/// <summary>
/// Usage counts (Ted, 2026-12-11): how many times each page was opened and each tool ran, and on how many days Kodiak Cleaner
/// was used, since <see cref="SinceUtc"/>. Kept in KodiakCleaner.ini under [Usage] and never sent on their own: they only leave
/// the PC inside a Usage Report the person reads and sends (<see cref="UsageReport"/>). Clear Usage Counts starts them again.
/// </summary>
public sealed class UsageCounts
{
    public const string Section = "Usage";

    public DateTime? SinceUtc { get; set; }
    public Dictionary<string, int> Pages { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int> Tools { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int DaysUsed { get; set; }
    /// <summary>The last local day counted in <see cref="DaysUsed"/> (yyyy-MM-dd).</summary>
    public string LastDay { get; set; } = "";

    public void CountPage(string key, DateTime nowUtc) => Count(Pages, key, nowUtc);
    public void CountTool(string key, DateTime nowUtc) => Count(Tools, key, nowUtc);

    /// <summary>Counts today once. Returns true when it was a new day (so the caller saves).</summary>
    public bool CountDay(DateTime localNow, DateTime nowUtc)
    {
        SinceUtc ??= nowUtc;
        var day = localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (day == LastDay) return false;
        LastDay = day;
        DaysUsed++;
        return true;
    }

    private void Count(Dictionary<string, int> into, string key, DateTime nowUtc)
    {
        key = Key(key);
        if (key.Length == 0) return;
        SinceUtc ??= nowUtc;
        into[key] = into.GetValueOrDefault(key) + 1;
    }

    /// <summary>Clear Usage Counts: everything back to zero, counting again from now.</summary>
    public void Clear(DateTime nowUtc)
    {
        Pages.Clear();
        Tools.Clear();
        DaysUsed = 0;
        LastDay = "";
        SinceUtc = nowUtc;
    }

    public int TotalPages => Pages.Values.Sum();

    /// <summary>Keys are the app's own page and tool keys: letters, digits, '-' and '_' only (anything else is dropped).</summary>
    public static string Key(string? key) =>
        new((key ?? "").Trim().ToLowerInvariant().Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_').Take(40).ToArray());

    public static UsageCounts Read(IniFile ini)
    {
        var u = new UsageCounts();
        if (DateTime.TryParse(ini.Get(Section, "Since"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var since))
            u.SinceUtc = since;
        Parse(ini.Get(Section, "Pages"), u.Pages);
        Parse(ini.Get(Section, "Tools"), u.Tools);
        u.DaysUsed = Math.Max(0, ini.GetInt(Section, "DaysUsed", 0));
        u.LastDay = ini.Get(Section, "LastDay") ?? "";
        return u;
    }

    public void Write(IniFile ini)
    {
        ini.Set(Section, "Since", SinceUtc?.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) ?? "");
        ini.Set(Section, "Pages", Format(Pages));
        ini.Set(Section, "Tools", Format(Tools));
        ini.Set(Section, "DaysUsed", DaysUsed);
        ini.Set(Section, "LastDay", LastDay);
    }

    public UsageCounts Copy()
    {
        var c = new UsageCounts { SinceUtc = SinceUtc, DaysUsed = DaysUsed, LastDay = LastDay };
        foreach (var (k, v) in Pages) c.Pages[k] = v;
        foreach (var (k, v) in Tools) c.Tools[k] = v;
        return c;
    }

    /// <summary>"cleaner:40,startup:12" (A to Z).</summary>
    public static string Format(Dictionary<string, int> counts) =>
        string.Join(",", counts.Where(p => p.Value > 0).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}:{p.Value.ToString(CultureInfo.InvariantCulture)}"));

    public static void Parse(string? text, Dictionary<string, int> into)
    {
        foreach (var part in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var i = part.LastIndexOf(':');
            if (i <= 0) continue;
            var key = Key(part[..i]);
            if (key.Length > 0 && int.TryParse(part[(i + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0)
                into[key] = n;
        }
    }
}

/// <summary>What goes into a Usage Report, gathered by the app.</summary>
public sealed record UsageInput(
    ReportDetails Details,
    UsageCounts Counts,
    int Starts,
    IReadOnlyList<(string Name, string Value)> Settings,
    Func<string, string> TitleOf,
    IReadOnlyDictionary<string, int> CleaningsBySource,
    int CleaningDays,
    DateTime NowUtc,
    string System = "Windows");

/// <summary>
/// Send Usage Report (Ted, 2026-12-11: "learn which tools people are using, how often they use them"). The text the person reads
/// in full before pressing Send, and exactly what is sent: version, system, a few settings and the counts. Never file or folder
/// names, the user's name or the PC's name.
/// </summary>
public static class UsageReport
{
    public static string Build(UsageInput u)
    {
        var sb = new StringBuilder();
        var c = u.Counts;
        sb.Append(u.Details.AppName).Append(" Usage Report\n");
        sb.Append("Made ").Append(Day(u.NowUtc));
        if (c.SinceUtc is { } since)
        {
            var days = Math.Max(1, (int)Math.Ceiling((u.NowUtc - since).TotalDays));
            sb.Append(", counting since ").Append(Day(since)).Append(" (").Append(Plural(days, "day")).Append(')');
        }
        sb.Append("\n\nAbout This Copy\n").Append(u.Details).Append('\n');

        sb.Append("\nUse\n");
        sb.Append("Started: ").Append(Plural(u.Starts, "time")).Append('\n');
        sb.Append("Days used: ").Append(c.DaysUsed.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("Pages opened: ").Append(c.TotalPages.ToString(CultureInfo.InvariantCulture)).Append('\n');
        var cleanings = u.CleaningsBySource.Values.Sum();
        sb.Append("Cleanings in the last ").Append(u.CleaningDays).Append(" days: ").Append(cleanings.ToString(CultureInfo.InvariantCulture));
        if (cleanings > 0)
            sb.Append(" (").Append(string.Join(", ", u.CleaningsBySource.Where(p => p.Value > 0).OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => $"{p.Key} {p.Value.ToString(CultureInfo.InvariantCulture)}"))).Append(')');
        sb.Append('\n');

        List("Pages Opened (Most First)", c.Pages, u.TitleOf, sb);
        List("Tools Run (Most First)", c.Tools, u.TitleOf, sb);

        if (u.Settings.Count > 0)
        {
            sb.Append("\nSettings\n");
            foreach (var (name, value) in u.Settings) sb.Append(name).Append(": ").Append(value).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>One line for the top of the email: starts, days and the five most opened pages.</summary>
    public static string Summary(UsageInput u)
    {
        var top = u.Counts.Pages.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Take(5)
            .Select(p => $"{u.TitleOf(p.Key)} {p.Value.ToString(CultureInfo.InvariantCulture)}");
        var most = string.Join(", ", top);
        return $"Started {Plural(u.Starts, "time")}, used on {Plural(u.Counts.DaysUsed, "day")}. Most opened: {(most.Length > 0 ? most : "nothing yet")}.";
    }

    private static void List(string title, Dictionary<string, int> counts, Func<string, string> titleOf, StringBuilder sb)
    {
        sb.Append('\n').Append(title).Append('\n');
        if (counts.Count == 0) { sb.Append("None yet\n"); return; }
        foreach (var (key, n) in counts.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal))
        {
            var name = titleOf(key);
            sb.Append(name);
            if (!string.Equals(name, key, StringComparison.OrdinalIgnoreCase)) sb.Append(" (").Append(key).Append(')');
            sb.Append(": ").Append(n.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }
    }

    private static string Day(DateTime utc) => utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    internal static string Plural(int n, string word) => $"{n.ToString("N0", CultureInfo.InvariantCulture)} {word}{(n == 1 ? "" : "s")}";
}

/// <summary>
/// Send Log Report (Ted, 2026-12-11: "when generating a log file or debugging, that information could be sent as well"). The same
/// safe details plus the recent error lines; under Advanced, this month's whole activity log and the newest run log. Scrubbed of the
/// user folder, user name and PC name by the caller (<see cref="ProblemReport.Scrub"/>) before it's shown.
/// </summary>
public static class LogReport
{
    /// <summary>Longest report; the website takes 200,000 characters. Long logs keep their newest lines.</summary>
    public const int MaxLength = 190_000;

    public static string Build(ReportDetails details, IReadOnlyList<string> errors, string? monthLog = null, (string Name, string Text)? runLog = null)
    {
        var sb = new StringBuilder();
        sb.Append(details.AppName).Append(" Log Report\n\nAbout This Copy\n").Append(details).Append('\n');
        sb.Append("\nRecent Errors (Last ").Append(ProblemReport.Days).Append(" Days)\n");
        if (errors.Count == 0) sb.Append("None\n");
        foreach (var line in errors) sb.Append(line).Append('\n');
        var room = MaxLength - sb.Length;
        if (runLog is { } run)
        {
            var part = Tail(run.Text, room / (monthLog is null ? 1 : 2));
            sb.Append("\nNewest Run Log: ").Append(run.Name).Append('\n').Append(part);
            if (!part.EndsWith('\n')) sb.Append('\n');
            room = MaxLength - sb.Length;
        }
        if (monthLog is not null)
        {
            var part = Tail(monthLog, room - 40);
            sb.Append("\nThis Month's Activity Log\n").Append(part);
            if (!part.EndsWith('\n')) sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>The end of <paramref name="text"/> that fits in <paramref name="room"/> characters, starting on a whole line.</summary>
    public static string Tail(string text, int room)
    {
        text = text.Replace("\r\n", "\n");
        if (room <= 0) return "(left out: too long)\n";
        if (text.Length <= room) return text;
        var cut = text.Length - room + 40;
        var nl = text.IndexOf('\n', Math.Min(text.Length - 1, cut));
        var start = nl < 0 ? cut : nl + 1;
        return "(older lines left out)\n" + text[start..];
    }
}

/// <summary>One report as sent to the website's /api/report (see website/functions/api/report.js).</summary>
public sealed record ReportPayload(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("app")] string App,
    [property: JsonPropertyName("platform")] string Platform,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("os")] string Os,
    [property: JsonPropertyName("summary")] string Summary,
    [property: JsonPropertyName("note")] string Note,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("report")] string Report)
{
    public const string Usage = "usage", Log = "log", Error = "error";
}

/// <summary>The answer: sent, or why not (in words to show).</summary>
public sealed record ReportResult(bool Ok, string Message);

/// <summary>
/// Sends a report the person pressed Send on, over HTTPS to www.kodiakcleaner.app, which emails it to Ted and keeps nothing. This is
/// the only place Kodiak Cleaner sends anything about the PC itself, and it never runs on its own.
/// </summary>
public static class ReportSender
{
    public const string Endpoint = "https://www.kodiakcleaner.app/api/report";
    public const int MaxNote = 2000;

    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string ToJson(ReportPayload p) => JsonSerializer.Serialize(p, Json);

    /// <summary>A blank or plausible reply address; anything else is refused before sending.</summary>
    public static bool EmailLooksRight(string? email)
    {
        email = (email ?? "").Trim();
        if (email.Length == 0) return true;
        var at = email.IndexOf('@');
        return email.Length <= 254 && at > 0 && at == email.LastIndexOf('@') && email.IndexOf('.', at) > at + 1 && !email.EndsWith('.') &&
               !email.Any(ch => char.IsWhiteSpace(ch) || ch is '<' or '>' or '(' or ')' or ',' or ';' or ':' or '"');
    }

    public static async Task<ReportResult> SendAsync(HttpClient http, ReportPayload payload, CancellationToken ct = default)
    {
        if (!EmailLooksRight(payload.Email)) return new(false, "That email address doesn't look right. Fix it or leave it empty.");
        try
        {
            using var content = new StringContent(ToJson(payload), Encoding.UTF8, "application/json");
            using var res = await http.PostAsync(Endpoint, content, ct).ConfigureAwait(false);
            var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return Read(res.IsSuccessStatusCode, (int)res.StatusCode, body);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(false, "The website didn't answer in time. Check your internet connection and try again.");
        }
        catch (HttpRequestException e)
        {
            return new(false, $"The report couldn't reach www.kodiakcleaner.app ({e.Message}). Check your internet connection and try again.");
        }
    }

    /// <summary>Turns the website's answer into a result.</summary>
    public static ReportResult Read(bool success, int status, string body)
    {
        bool ok = false;
        string? error = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("ok", out var o)) ok = o.ValueKind == JsonValueKind.True;
            if (doc.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String) error = e.GetString();
        }
        catch (JsonException) { }
        if (success && ok) return new(true, "Sent. Thank you, it really helps.");
        return new(false, error is { Length: > 0 } ? error : $"The website couldn't take the report right now (error {status}). Please try again later.");
    }
}
