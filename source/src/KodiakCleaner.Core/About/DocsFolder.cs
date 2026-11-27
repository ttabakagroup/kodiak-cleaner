using System.Text;
using System.Text.RegularExpressions;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.About;

/// <summary>
/// The seven Docs files Ted's standard puts in the project's Docs folder, in Program Files\Kodiak Cleaner\Docs and in a
/// Docs folder inside every ZIP. People read them in Notepad, so they are plain text made from the repository's Markdown.
/// </summary>
public static class DocsFolder
{
    public const string Homepage = "https://www.kodiakcleaner.app/";
    public const string Repository = "https://github.com/ttabakagroup/kodiak-cleaner";

    /// <summary>The file names, A to Z.</summary>
    public static readonly string[] Files =
        ["Changelog.txt", "Download.url", "Homepage.url", "License.txt", "Privacy.txt", "ReadMe.txt", "TermsOfUse.txt"];

    /// <summary>The website's download page, which always has the newest installer.</summary>
    public const string DownloadPage = Homepage + "download/";

    /// <summary>
    /// Where Download.url points. While the GitHub repository is private (<paramref name="repositoryPublic"/> false, version.json's
    /// "repositoryPublic"), every channel links the website's download page, since GitHub shows visitors a 404. Once Ted makes it
    /// public, Stable links the direct download of the newest installer (the bare MSI every release carries, Ted 0.8.31). Dev and
    /// Beta keep the website's download page: GitHub releases can't be made from the build sessions, so a latest-beta release
    /// isn't kept up to date (0.9.0).
    /// </summary>
    public static string DownloadUrl(ReleaseChannel channel, bool repositoryPublic) => (channel, repositoryPublic) switch
    {
        (_, false) or (ReleaseChannel.Dev, _) or (ReleaseChannel.Beta, _) => DownloadPage,
        _ => $"{Repository}/releases/latest/download/KodiakCleaner-{channel}-Setup.msi",
    };

    /// <summary>
    /// version.json's "repositoryPublic" flag: false while the GitHub repository is private, and when the field is missing.
    /// Ted made the repository public at the first Beta (0.9.0, 2026-10-25); while it is false
    /// links to it (Project Page, Star on GitHub, Download.url) point at the website or are hidden.
    /// </summary>
    public static bool RepositoryIsPublic(string versionJson) =>
        Regex.IsMatch(versionJson, "\"repositoryPublic\"\\s*:\\s*true");

    /// <summary>KodiakCleaner-Dev-Setup.msi, KodiakCleaner-Stable-Portable.zip: the same name every release, so links keep working.</summary>
    public static string PackageName(ReleaseChannel channel, string kind) => $"KodiakCleaner-{channel}-{kind}.zip";

    /// <summary>Writes the seven files from the repository's sources into <paramref name="outDir"/>.</summary>
    public static void Write(string repo, string outDir, ReleaseChannel channel)
    {
        var repositoryPublic = RepositoryIsPublic(File.ReadAllText(Path.Combine(repo, "version.json")));
        Directory.CreateDirectory(outDir);
        string Read(params string[] parts) => File.ReadAllText(Path.Combine([repo, .. parts]));
        void Save(string name, string text) => File.WriteAllText(Path.Combine(outDir, name), text.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(false));

        Save("Changelog.txt", FromMarkdown(Read("CHANGELOG.md")));
        Save("Download.url", Shortcut(DownloadUrl(channel, repositoryPublic)));
        Save("Homepage.url", Shortcut(Homepage));
        // The libraries' own MIT notices travel with every copy, after Kodiak Cleaner's licence.
        Save("License.txt", Read("LICENSE").TrimEnd() + "\n\n\n" + Read("THIRD-PARTY-NOTICES.txt").TrimEnd() + "\n");
        Save("Privacy.txt", FromMarkdown(Read("PRIVACY.md")));
        Save("ReadMe.txt", FromMarkdown(Read("dist-files", "ReadMe.md")));
        Save("TermsOfUse.txt", FromMarkdown(Read("terms-of-use.md")));
    }

    /// <summary>
    /// The shortcuts the Portable ZIP carries beside KodiakCleaner.exe (Ted, 2026-11-27), A to Z: one that downloads the newest
    /// Portable ZIP directly and one to the homepage. The version file (<see cref="VersionFileName"/>) goes beside them.
    /// </summary>
    public static readonly string[] PortableShortcuts = ["Download Kodiak Cleaner.url", "Kodiak Cleaner Homepage.url"];

    /// <summary>The website's direct download of the newest Windows Portable ZIP (Ted's name, 2026-11-27; the old KodiakCleaner-Portable.zip redirects to it).</summary>
    public const string PortableDownload = Homepage + "download/KodiakCleanerPortable.zip";

    /// <summary>version.json's exact version (a review build's fourth number included).</summary>
    public static string ExactVersion(string versionJson) => Version.Parse(JsonField(versionJson, "version")).ToString();

    /// <summary>The version file's name is the exact version itself (Ted, 2026-11-27): 0.9.13.txt, or 0.9.13.1.txt for a review build.</summary>
    public static string VersionFileName(string versionJson) => ExactVersion(versionJson) + ".txt";

    /// <summary>Every file <see cref="WritePortable"/> writes, A to Z.</summary>
    public static string[] PortableFiles(string versionJson) =>
        [.. PortableShortcuts.Append(VersionFileName(versionJson)).Order(StringComparer.Ordinal)];

    static string JsonField(string json, string key) => Regex.Match(json, $"\"{key}\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;

    /// <summary>Writes the shortcuts and the version file into <paramref name="outDir"/> (the Portable ZIP's top folder).</summary>
    public static void WritePortable(string repo, string outDir, ReleaseChannel channel)
    {
        Directory.CreateDirectory(outDir);
        string Read(params string[] parts) => File.ReadAllText(Path.Combine([repo, .. parts]));
        void Save(string name, string text) => File.WriteAllText(Path.Combine(outDir, name), text.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(false));
        var json = Read("version.json");
        Save("Download Kodiak Cleaner.url", Shortcut(PortableDownload));
        Save("Kodiak Cleaner Homepage.url", Shortcut(Homepage));
        Save(VersionFileName(json), VersionText(json, channel, Read("CHANGELOG.md")));
    }

    /// <summary>
    /// The version file: the exact version (with a review build's fourth number), its date, the links, then every change in
    /// CHANGELOG.md, newest first. Only the changelog's own entries: no intro and nothing about the builds before the Beta (Ted, 2026-11-27).
    /// </summary>
    public static string VersionText(string versionJson, ReleaseChannel channel, string changelog)
    {
        var version = Version.Parse(JsonField(versionJson, "version"));
        Version.TryParse(JsonField(versionJson, "targetStable"), out var target);
        var name = ReleaseChannels.VersionName(version, channel, target, Math.Max(0, version.Revision));
        var date = Regex.Match(changelog, $@"(?m)^## \[{Regex.Escape(ReleaseChannels.VersionName(version, channel, target))}\] - (\d{{4}}-\d{{2}}-\d{{2}})").Groups[1].Value;
        var first = Regex.Match(changelog, "(?m)^## ").Index;
        var md = $"# Kodiak Cleaner {name}\n\n" +
                 $"- Version: {name}\n" + (date.Length > 0 ? $"- Released: {date}\n" : "") +
                 $"- Homepage: {Homepage}\n- Download: {PortableDownload}\n\n" +
                 "# All Changes\n\nNewest first.\n\n" + (first > 0 ? changelog[first..] : changelog).TrimEnd() + "\n";
        return FromMarkdown(md);
    }

    /// <summary>A Windows Internet shortcut.</summary>
    public static string Shortcut(string url) => $"[InternetShortcut]\nURL={url}\n";

    /// <summary>Markdown to clean text: underlined headings, "- " bullets, no # or ** marks. Empty sections (Unreleased) are dropped.</summary>
    public static string FromMarkdown(string markdown)
    {
        var blocks = SimpleMarkdown.Parse(Regex.Replace(markdown, "<!--.*?-->", "", RegexOptions.Singleline));
        var sb = new StringBuilder();
        MarkdownBlockKind? previous = null;
        for (int i = 0; i < blocks.Count; i++)
        {
            var kind = blocks[i].Kind;
            var text = Regex.Replace(blocks[i].Text, @"^\[([^\]]+)\]", "$1"); // "[0.8.30 Dev] - date" headings
            // Skip a heading with nothing under it before the next heading of the same or a higher level.
            if (kind < MarkdownBlockKind.Paragraph && (i + 1 == blocks.Count || blocks[i + 1].Kind <= kind)) continue;
            // A blank line between blocks; bullets in a row stay together.
            if (previous is not null && !(kind == MarkdownBlockKind.Bullet && previous == MarkdownBlockKind.Bullet)) sb.Append('\n');
            sb.Append(kind == MarkdownBlockKind.Bullet ? "- " : "").Append(text).Append('\n');
            if (kind == MarkdownBlockKind.Heading1) sb.Append('=', text.Length).Append('\n');
            if (kind == MarkdownBlockKind.Heading2) sb.Append('-', text.Length).Append('\n');
            previous = kind;
        }
        return sb.ToString().TrimEnd() + "\n";
    }
}
