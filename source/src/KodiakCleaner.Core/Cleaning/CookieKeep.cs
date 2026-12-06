namespace KodiakCleaner.Core.Cleaning;

/// <summary>
/// Cookies to Keep (clarity review feature, 0.9.43): sites whose cookies the Cleaner leaves alone, so you stay signed in to them.
/// With the list empty, a browser's Cookies item deletes the whole cookie file as before; with sites on it, only the other
/// sites' cookies are removed from inside the file. A site keeps its subdomains too: "google.com" keeps mail.google.com.
/// </summary>
public static class CookieKeep
{
    /// <summary>The sites to keep (Settings > Cleaning > Cookies to Keep), set by the app at start and on every change.</summary>
    public static IReadOnlyList<string> Sites { get; set; } = Array.Empty<string>();

    public static bool Active => Sites.Count > 0;

    /// <summary>
    /// "https://www.Google.com/mail" -> "google.com"; null for text that isn't a site name. A leading "www." is dropped, so
    /// typing either keeps the whole site.
    /// </summary>
    public static string? Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = text.Trim().ToLowerInvariant();
        var scheme = s.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) s = s[(scheme + 3)..];
        var end = s.IndexOfAny(new[] { '/', '?', '#', ':' });
        if (end >= 0) s = s[..end];
        s = s.Trim('.');
        if (s.StartsWith("www.", StringComparison.Ordinal)) s = s[4..];
        if (s.Length == 0 || !s.Contains('.') || s.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-'))) return null;
        return s;
    }

    /// <summary>True when a cookie for <paramref name="host"/> (".mail.google.com") belongs to a kept site.</summary>
    public static bool Keeps(string host, IEnumerable<string> sites)
    {
        var h = host.Trim().TrimStart('.').ToLowerInvariant();
        return sites.Any(s => h == s || h.EndsWith("." + s, StringComparison.Ordinal));
    }
}
