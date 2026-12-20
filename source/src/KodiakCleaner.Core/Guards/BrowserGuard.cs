using System.Text.Json;
using System.Text.RegularExpressions;
using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.Core.Guards;

/// <summary>A page a browser opens by itself: its home page, start pages or search engine, as its own settings file says.</summary>
public sealed record BrowserPage(string Browser, string Profile, string What, string Value)
{
    public string Key => $"{Browser}|{Profile}|{What}";
}

/// <summary>What Browser Guard found since it last looked.</summary>
public sealed record BrowserChange(IReadOnlyList<BrowserExtension> NewExtensions, IReadOnlyList<(BrowserPage Now, string Before)> ChangedPages)
{
    public bool Any => NewExtensions.Count > 0 || ChangedPages.Count > 0;

    /// <summary>One line per change, for the pop-up and the activity log.</summary>
    public IReadOnlyList<string> Lines() =>
        NewExtensions.Select(e => $"New extension in {e.Browser} ({e.Profile}): {e.Name}")
            .Concat(ChangedPages.Select(p => $"{p.Now.Browser} ({p.Now.Profile}) {p.Now.What.ToLowerInvariant()} changed from {Shown(p.Before)} to {Shown(p.Now.Value)}"))
            .ToList();

    private static string Shown(string v) => v.Length == 0 ? "none" : v;
}

/// <summary>
/// Browser Guard: compares each browser's extensions and the pages it opens by itself with what was there the last time Kodiak Cleaner
/// looked, so an extension or home page a program slipped in is noticed. It only reads the browsers' own files; changes are made on the
/// Browser Extensions page or in the browser.
/// </summary>
public static class BrowserGuard
{
    public const string HomePage = "Home Page", StartPages = "Start Pages", SearchEngine = "Search Engine";

    public static string ExtensionKey(BrowserExtension e) => $"{e.Browser}|{e.Profile}|{e.Id}";

    /// <summary>
    /// New extensions and changed pages. A profile or browser seen for the first time only records what it has, so installing a browser
    /// never raises a question about everything in it.
    /// </summary>
    public static BrowserChange Compare(IReadOnlyCollection<string> seenExtensions, IReadOnlyDictionary<string, string> seenPages,
        IEnumerable<BrowserExtension> extensions, IEnumerable<BrowserPage> pages)
    {
        var seen = seenExtensions.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var knownProfiles = seen.Select(ProfileOf).Concat(seenPages.Keys.Select(ProfileOf)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fresh = extensions.Where(e => !seen.Contains(ExtensionKey(e)) && knownProfiles.Contains($"{e.Browser}|{e.Profile}"))
            .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var changed = pages.Where(p => seenPages.TryGetValue(p.Key, out var was) && !string.Equals(was, p.Value, StringComparison.OrdinalIgnoreCase))
            .Select(p => (p, seenPages[p.Key])).ToList();
        return new BrowserChange(fresh, changed);
    }

    private static string ProfileOf(string key)
    {
        var parts = key.Split('|');
        return parts.Length >= 2 ? parts[0] + "|" + parts[1] : key;
    }

    /// <summary>Chromium browsers (Chrome, Edge, Brave, Vivaldi...): each profile's Preferences file.</summary>
    public static IEnumerable<BrowserPage> ReadChromium(string browser, string userData)
    {
        if (!Directory.Exists(userData)) yield break;
        string[] profiles;
        try { profiles = Directory.GetDirectories(userData); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { yield break; }
        foreach (var profile in profiles.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(profile);
            if (name != "Default" && !name.StartsWith("Profile ", StringComparison.Ordinal)) continue;
            foreach (var page in ChromiumPages(browser, BrowserExtensions.ProfileName(name), Path.Combine(profile, "Preferences")))
                yield return page;
        }
    }

    /// <summary>The pages one Chromium Preferences file names (testable without a browser).</summary>
    public static IEnumerable<BrowserPage> ChromiumPages(string browser, string profile, string preferencesFile)
    {
        string text;
        try { text = File.ReadAllText(preferencesFile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
        return ChromiumPagesFrom(browser, profile, text);
    }

    public static IReadOnlyList<BrowserPage> ChromiumPagesFrom(string browser, string profile, string json)
    {
        var list = new List<BrowserPage>();
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return list; }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return list;
            if (root.TryGetProperty("homepage", out var home) && home.ValueKind == JsonValueKind.String && home.GetString() is { Length: > 0 } h)
                list.Add(new BrowserPage(browser, profile, HomePage, h));
            if (root.TryGetProperty("session", out var session) && session.ValueKind == JsonValueKind.Object)
            {
                // restore_on_startup 4 = "Open a specific page or set of pages".
                var opensPages = session.TryGetProperty("restore_on_startup", out var r) && r.ValueKind == JsonValueKind.Number && r.GetInt32() == 4;
                if (opensPages && session.TryGetProperty("startup_urls", out var urls) && urls.ValueKind == JsonValueKind.Array)
                {
                    var all = urls.EnumerateArray().Where(u => u.ValueKind == JsonValueKind.String).Select(u => u.GetString()!).Where(u => u.Length > 0).ToList();
                    if (all.Count > 0) list.Add(new BrowserPage(browser, profile, StartPages, string.Join(", ", all)));
                }
            }
            if (root.TryGetProperty("default_search_provider_data", out var search) && search.ValueKind == JsonValueKind.Object
                && search.TryGetProperty("template_url_data", out var t) && t.ValueKind == JsonValueKind.Object)
            {
                var shortName = t.TryGetProperty("short_name", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() ?? "" : "";
                var url = t.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() ?? "" : "";
                var host = Uri.TryCreate(url.Replace("{searchTerms}", "x"), UriKind.Absolute, out var uri) ? uri.Host : "";
                var value = shortName.Length > 0 && host.Length > 0 ? $"{shortName} ({host})" : shortName.Length > 0 ? shortName : host;
                if (value.Length > 0) list.Add(new BrowserPage(browser, profile, SearchEngine, value));
            }
        }
        return list;
    }

    private static readonly Regex HomePref = new(@"user_pref\(\s*""browser\.startup\.homepage""\s*,\s*""(?<v>(?:[^""\\]|\\.)*)""\s*\)", RegexOptions.Compiled);

    /// <summary>Firefox and its relatives: each profile's prefs.js home page.</summary>
    public static IEnumerable<BrowserPage> ReadFirefox(string browser, string profilesFolder)
    {
        if (!Directory.Exists(profilesFolder)) yield break;
        string[] profiles;
        try { profiles = Directory.GetDirectories(profilesFolder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { yield break; }
        foreach (var profile in profiles.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            string text;
            try { text = File.ReadAllText(Path.Combine(profile, "prefs.js")); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            if (FirefoxHomePage(text) is { } home) yield return new BrowserPage(browser, FirefoxProfile(Path.GetFileName(profile)), HomePage, home);
        }
    }

    /// <summary>"default-release" for the folder "abcd1234.default-release", as Browser Extensions shows it.</summary>
    public static string FirefoxProfile(string folder) => folder.Contains('.') ? folder[(folder.IndexOf('.') + 1)..] : folder;

    public static string? FirefoxHomePage(string prefsJs)
    {
        var m = HomePref.Match(prefsJs);
        return m.Success ? Regex.Unescape(m.Groups["v"].Value).Replace("|", ", ") : null;
    }

    /// <summary>Every page in the browsers <see cref="BrowserExtensions.FindAll"/> reads, on Windows.</summary>
    public static List<BrowserPage> FindAll(string localAppData, string roamingAppData)
    {
        var list = new List<BrowserPage>();
        list.AddRange(ReadChromium("Google Chrome", Path.Combine(localAppData, @"Google\Chrome\User Data")));
        list.AddRange(ReadChromium("Microsoft Edge", Path.Combine(localAppData, @"Microsoft\Edge\User Data")));
        list.AddRange(ReadChromium("Brave", Path.Combine(localAppData, @"BraveSoftware\Brave-Browser\User Data")));
        list.AddRange(ReadChromium("Vivaldi", Path.Combine(localAppData, @"Vivaldi\User Data")));
        list.AddRange(ReadChromium("Helium", Path.Combine(localAppData, @"imput\Helium\User Data")));
        list.AddRange(ReadFirefox("Mozilla Firefox", Path.Combine(roamingAppData, @"Mozilla\Firefox\Profiles")));
        list.AddRange(ReadFirefox("Ablaze Floorp", Path.Combine(roamingAppData, @"Floorp\Profiles")));
        list.AddRange(ReadFirefox("Mullvad Browser", Path.Combine(roamingAppData, @"Mullvad\MullvadBrowser\Profiles")));
        return list;
    }
}
