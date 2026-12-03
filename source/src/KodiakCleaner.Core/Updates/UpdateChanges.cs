using System.Text.Json;
using KodiakCleaner.Core.About;

namespace KodiakCleaner.Core.Updates;

/// <summary>
/// What a new version brings, shown before updating (Ted, 2026-12-03): every version between the one installed and the one
/// offered, so skipping versions (0.9.25 to 0.9.28) still shows what 0.9.26 and 0.9.27 changed too. The website publishes the
/// app's CHANGELOG.md next to the update files as
/// <code>{ "channel": "beta", "changelog": "# Changelog\n\n## [0.9.28 Beta] - 2026-12-03\n..." }</code>
/// at https://www.kodiakcleaner.app/updates/changelog.json, read with the same parser as the app's own changelog.
/// </summary>
public static class UpdateChanges
{
    public static string Url => $"https://{UpdateManifest.Host}/updates/changelog.json";

    /// <summary>The releases in the website's changelog file, newest first; empty when the file has no usable changelog.</summary>
    public static List<ChangelogRelease> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("changelog", out var text) || text.ValueKind != JsonValueKind.String)
            return new();
        return Changelog.Parse(text.GetString() ?? "");
    }

    /// <summary>
    /// The versions newer than <paramref name="installed"/> up to and including <paramref name="offered"/>, newest first: every
    /// version the update brings, not just the newest. Version numbers that were never released are simply not in the list.
    /// </summary>
    public static List<ChangelogRelease> Between(IEnumerable<ChangelogRelease> releases, Version installed, Version offered) =>
        Changelog.Since(releases, installed, offered);

    /// <summary>"3 versions (0.9.26 Beta to 0.9.28 Beta)" or "1 version (0.9.28 Beta)", for the line above the list.</summary>
    public static string Summary(IReadOnlyList<ChangelogRelease> releases) => releases.Count switch
    {
        0 => "",
        1 => $"1 version ({releases[0].VersionName})",
        _ => $"{releases.Count} versions ({releases[^1].VersionName} to {releases[0].VersionName})",
    };
}
