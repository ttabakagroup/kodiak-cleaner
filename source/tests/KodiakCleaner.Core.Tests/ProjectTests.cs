using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Supporter;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>Finds files in the repository (the folder holding version.json).</summary>
internal static class Repo
{
    public static string Root { get; } = Find();

    public static string File(params string[] parts) => Path.Combine(new[] { Root }.Concat(parts).ToArray());

    public static string Read(params string[] parts) => System.IO.File.ReadAllText(File(parts));

    private static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (System.IO.File.Exists(Path.Combine(dir.FullName, "version.json"))) return dir.FullName;
        throw new InvalidOperationException("Repository root (version.json) not found.");
    }
}

public class ReleaseChannelTests
{
    [Fact]
    public void Version_names_follow_the_channel()
    {
        Assert.Equal("0.8.3 Dev", ReleaseChannels.VersionName(new Version(0, 8, 3), ReleaseChannel.Dev, new Version(1, 0, 0)));
        Assert.Equal("0.9.4 Beta", ReleaseChannels.VersionName(new Version(0, 9, 4), ReleaseChannel.Beta, null));
        Assert.Equal("1.0.2", ReleaseChannels.VersionName(new Version(1, 0, 2), ReleaseChannel.Stable, new Version(1, 2, 0)));
        Assert.Equal("0.9.10.7 Beta", ReleaseChannels.VersionName(new Version(0, 9, 10), ReleaseChannel.Beta, null, 7)); // review builds (Ted 2026-11-27)
        // Once a stable release exists, dev and beta say which release they lead to.
        Assert.Equal("0.9.12 Beta (for 1.2.0)", ReleaseChannels.VersionName(new Version(0, 9, 12), ReleaseChannel.Beta, new Version(1, 2, 0)));
    }

    [Fact]
    public void Names_and_tags_include_the_channel()
    {
        Assert.Equal("Kodiak Cleaner Dev", ReleaseChannels.AppName("Kodiak Cleaner", ReleaseChannel.Dev));
        Assert.Equal("Kodiak Cleaner", ReleaseChannels.AppName("Kodiak Cleaner", ReleaseChannel.Stable));
        Assert.Equal("v0.8.4-dev", ReleaseChannels.Tag(new Version(0, 8, 4), ReleaseChannel.Dev));
        Assert.Equal("v1.0.2", ReleaseChannels.Tag(new Version(1, 0, 2), ReleaseChannel.Stable));
        Assert.Equal(ReleaseChannel.Beta, ReleaseChannels.FromTag("v0.9.0-beta"));
        Assert.Null(ReleaseChannels.FromTag("v1.0.0-rc1"));
    }

    [Fact]
    public void Version_json_is_in_its_channel_range_and_has_a_changelog_entry()
    {
        var json = Repo.Read("version.json");
        string Field(string name) => Regex.Match(json, $"\"{name}\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
        var version = Version.Parse(Field("version"));
        var channel = ReleaseChannels.Parse(Field("channel"));
        Assert.Equal(Field("channel"), channel.ToString().ToLowerInvariant());
        switch (channel)
        {
            case ReleaseChannel.Dev: Assert.Equal((0, 8), (version.Major, version.Minor)); break;
            case ReleaseChannel.Beta: Assert.Equal((0, 9), (version.Major, version.Minor)); break;
            default: Assert.True(version.Major >= 1); break;
        }
        var name = ReleaseChannels.VersionName(version, channel, Version.Parse(Field("targetStable")));
        Assert.Contains(Changelog.Parse(Repo.Read("CHANGELOG.md")), r => r.VersionName == name);
    }
}

public class BetaChangelogTests
{
    [Fact]
    public void The_beta_changelog_starts_fresh_and_keeps_the_dev_history_aside()
    {
        // Ted (0.9.0 Beta): the changelog starts fresh like a 1.0; the Dev history is kept in docs/history and shown only by
        // About > All Changes Since the Start.
        var beta = Changelog.Parse(Repo.Read("CHANGELOG.md"));
        Assert.Equal(new Version(0, 9, 0), beta.Min(r => r.Version));
        Assert.All(beta, r => Assert.True(r.Version >= new Version(0, 9, 0)));
        Assert.Contains(beta, r => r.VersionName == "0.9.0 Beta");
        // After updating from 0.8.121 Dev, What's New shows only the Beta's entry.
        Assert.Equal(["0.9.0 Beta"], Changelog.Since(beta, new Version(0, 8, 121), new Version(0, 9, 0)).Select(r => r.VersionName));
        var history = Changelog.Parse(Repo.Read("docs", "history", "dev-changelog.md"));
        Assert.Equal(new Version(0, 8, 0), history.Min(r => r.Version));
        Assert.Equal(new Version(0, 8, 121), history.Max(r => r.Version));
        Assert.All(history, r => Assert.EndsWith("Dev", r.VersionName));
        var app = Repo.Read("src", "KodiakCleaner.App", "KodiakCleaner.App.csproj");
        Assert.Contains(@"docs\history\dev-changelog.md"" LogicalName=""dev-changelog.md""", app);
        Assert.Contains("ReadResource(\"dev-changelog.md\")", Repo.Read("src", "KodiakCleaner.App", "AppInfo.cs"));
    }

    [Fact]
    public void The_beta_changelog_reads_like_release_notes()
    {
        // Pre-Beta review item 9: What's New and About show this text, so no "(Ted)" tags and no donate wording.
        var text = Repo.Read("CHANGELOG.md");
        Assert.DoesNotMatch(@"\(Ted\b|\bdonat|\btips?\b", text);
        Assert.DoesNotContain("Developer", text);
    }
}

public class SupporterCodeTests
{
    private static (string Private, string Public) NewKey()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (key.ExportPkcs8PrivateKeyPem(), key.ExportSubjectPublicKeyInfoPem());
    }

    private static readonly SupporterLicense Jane = new("abc123", "Jane Doe", new DateOnly(2026, 10, 4));

    [Fact]
    public void Valid_code_round_trips()
    {
        var (priv, pub) = NewKey();
        var (status, license) = SupporterCode.Verify(SupporterCode.Create(Jane, priv), pub);
        Assert.Equal(CodeStatus.Valid, status);
        Assert.Equal(Jane, license);
    }

    [Fact]
    public void Codes_from_another_key_tampered_or_garbled_codes_are_rejected()
    {
        var (priv, pub) = NewKey();
        var (otherPriv, _) = NewKey();
        var code = SupporterCode.Create(Jane, priv);

        Assert.Equal(CodeStatus.BadSignature, SupporterCode.Verify(SupporterCode.Create(Jane, otherPriv), pub).Status);
        var forged = SupporterCode.Create(Jane with { Name = "Mallory" }, otherPriv).Split('.')[0] + "." + code.Split('.')[1];
        Assert.Equal(CodeStatus.BadSignature, SupporterCode.Verify(forged, pub).Status);
        Assert.Equal(CodeStatus.Malformed, SupporterCode.Verify("not a code", pub).Status);
        Assert.Equal(CodeStatus.Malformed, SupporterCode.Verify("a.b.c", pub).Status);
        Assert.Equal(CodeStatus.Empty, SupporterCode.Verify("  ", pub).Status);
        // Line breaks from email are ignored.
        Assert.Equal(CodeStatus.Valid, SupporterCode.Verify(code[..10] + "\r\n " + code[10..], pub).Status);
    }

    [Fact]
    public void Withdrawn_codes_stop_working()
    {
        var (priv, pub) = NewKey();
        var withdrawn = SupporterCode.ParseWithdrawnList("# comment\n\nabc123\n");
        Assert.Equal(CodeStatus.Withdrawn, SupporterCode.Verify(SupporterCode.Create(Jane, priv), pub, withdrawn).Status);
    }

    [Fact]
    public void Test_key_pair_in_the_repo_matches_and_the_private_key_is_ignored_by_git()
    {
        var code = SupporterCode.Create(Jane, Repo.Read("tools", "SupporterCodes", "supporter-test-private.pem"));
        Assert.Equal(CodeStatus.Valid, SupporterCode.Verify(code, Repo.Read("keys", "supporter-test-public.pem")).Status);
        Assert.Contains("keys/supporter-private.pem", Repo.Read(".gitignore"));
    }
}

/// <summary>Page names, card titles, section headings and field labels use Title Case; buttons and help text don't.</summary>
public class TitleCaseTests
{
    private static readonly HashSet<string> Minor = new(StringComparer.Ordinal)
    {
        "a", "an", "and", "as", "at", "but", "by", "for", "from", "if", "in", "nor", "of", "on", "or", "so", "the", "to", "up", "vs", "via", "with", "yet",
    };

    /// <summary>
    /// Short words that stay lowercase inside a label (audit, Ted 2026-12-21: "Starts with Windows" and "Starts With Windows" both
    /// showed). "in", "on", "up" and "off" are left out: they're often part of the verb ("Sign In", "Turn On", "Back Up").
    /// </summary>
    private static readonly HashSet<string> AlwaysLower = new(StringComparer.Ordinal)
    {
        "a", "an", "and", "as", "at", "but", "by", "for", "from", "nor", "of", "or", "the", "to", "vs", "via", "with",
    };

    /// <summary>Names that keep their own capitals.</summary>
    private static readonly string[] ProperNames = ["Windows To Go", "Microsoft To Do", "Save As", "Open As"];

    public static bool IsTitleCase(string text)
    {
        foreach (var name in ProperNames) text = text.Replace(name, "Name");
        var words = Regex.Split(text.Trim(), @"\s+").Where(w => w.Length > 0).ToArray();
        for (int i = 0; i < words.Length; i++)
        {
            var w = words[i].Trim('"', '(', ')', ':', ',', '.', '…', '&');
            if (w.Length == 0 || !char.IsLetter(w[0])) continue; // numbers, symbols, ".reg"
            bool edge = i == 0 || i == words.Length - 1;
            if (!edge && Minor.Contains(w)) continue;
            // A short word right after a colon or a comma starts a new part, so it's capitalized there.
            bool afterBreak = i > 0 && words[i - 1].EndsWith(':');
            if (!edge && !afterBreak && AlwaysLower.Contains(w.ToLowerInvariant())) return false;
            if (!char.IsUpper(w[0])) return false;
        }
        return true;
    }

    [Theory]
    [InlineData("Legal First Name", true)]
    [InlineData("Place of Birth", true)]
    [InlineData("Driver's License Number", true)]
    [InlineData("Keep Temp Files from the Last 24 Hours", true)]
    [InlineData("Keep Temp Files From the Last 24 Hours", false)]
    [InlineData("Starts With Windows", false)]
    [InlineData("Windows To Go and Factory Defaults", true)]
    [InlineData("Clean when Windows starts", false)]
    [InlineData("Search in", false)]
    public void Checker_works(string text, bool expected) => Assert.Equal(expected, IsTitleCase(text));

    [Fact]
    public void Progress_bars_bind_their_value_one_way()
    {
        // A ProgressBar's Value binds two-way by default, which throws on a read-only property (File Shredder and Deleted File
        // Recovery in review 0.9.75.2 opened with "A TwoWay or OneWayToSource binding cannot work on the read-only property 'Percent'").
        var problems = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App"), "*.xaml", SearchOption.AllDirectories))
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(file), @"<ProgressBar\b[^>]*\bValue=""\{Binding [^}]*\}"""))
                if (!m.Value.Contains("Mode=OneWay")) problems.Add($"{Path.GetFileName(file)}: {m.Value}");
        Assert.Empty(problems);
    }

    [Fact]
    public void Headings_and_labels_in_every_view_are_title_case()
    {
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var styles = new[] { "PageTitle", "SectionTitle", "SettingTitle", "SubSettingTitle" };
        var problems = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App"), "*.xaml", SearchOption.AllDirectories))
        {
            var doc = XDocument.Load(file);
            foreach (var e in doc.Descendants())
            {
                var text = (string?)e.Attribute("Text");
                var style = (string?)e.Attribute("Style") ?? "";
                if (e.Name == ns + "TextBlock" && text is not null && !text.StartsWith('{') && styles.Any(s => style.Contains("{StaticResource " + s + "}")))
                    Check(file, text);
                // Table column headers and window titles are headings too.
                if (e.Attribute("Header") is { } header && !header.Value.StartsWith('{')) Check(file, header.Value);
                if (e.Name == ns + "Window" && e.Attribute("Title") is { } title && !title.Value.StartsWith('{')) Check(file, title.Value);
                // Ted wants Title Case on every button, switch and option label too (not on sentences or hints).
                if (e.Name.LocalName is "Button" or "CheckBox" or "RadioButton" or "ToggleButton")
                {
                    if (e.Attribute("Content") is { } content && !content.Value.StartsWith('{')) Check(file, content.Value);
                    foreach (var label in e.Descendants(ns + "TextBlock"))
                        if ((string?)label.Attribute("Text") is { } t && !t.StartsWith('{') && !t.Contains('.') &&
                            !((string?)label.Attribute("Style") ?? "").Contains("Icon") && t.Any(char.IsLetter))
                            Check(file, t);
                }
            }
        }

        // Settings page names and nav titles are set in code.
        foreach (var file in new[] { Repo.File("src", "KodiakCleaner.App", "ViewModels", "SettingsViewModel.cs"), Repo.File("src", "KodiakCleaner.App", "ViewModels", "MainViewModel.cs") })
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"(?:Add\(""[a-z]+"", |new NavPage\()""([^""]+)"""))
                Check(file, m.Groups[1].Value);

        // Labels and window titles built in code (0.8.24): prompts, folder pickers, Sort By, table values that read as labels.
        var codeLabels = new[]
        {
            @"TextPrompt\.Ask\(""([^""]+)""", @"FolderDialog \{ Title = ""([^""]+)""", @"new SortOption\(this, [^,]+, ""([^""]+)""\)",
            @"PerUser \? ""([^""]+)"" : ""[^""]+""", @"PerUser \? ""[^""]+"" : ""([^""]+)""", @"StartupSource\.\w+Folder => ""([^""]+)""",
        };
        foreach (var file in Directory.EnumerateFiles(Repo.File("src"), "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
        {
            var code = File.ReadAllText(file);
            foreach (var pattern in codeLabels)
                foreach (Match m in Regex.Matches(code, pattern))
                    Check(file, m.Groups[1].Value);
        }

        Assert.True(problems.Count == 0, "Not Title Case:\n" + string.Join("\n", problems));

        void Check(string file, string text)
        {
            if (!IsTitleCase(text)) problems.Add($"{Path.GetFileName(file)}: \"{text}\"");
        }
    }
}

public class DocumentTests
{
    /// <summary>Ted's email address appears nowhere (Ted, 0.8.56): people use the website's Contact Us form.</summary>
    [Fact]
    public void No_file_shows_the_developer_email_address()
    {
        var root = Repo.Root;
        var hits = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(d => d is ".git" or "bin" or "obj" or "publish" or "dist-out"))
            .Where(f => Path.GetExtension(f) is ".cs" or ".xaml" or ".md" or ".txt" or ".html" or ".wxs" or ".json" or ".ps1" or ".sh" or ".xml" or ".props" or ".csproj")
            .Where(f => File.ReadAllText(f).Contains("ttabakagroup@", StringComparison.OrdinalIgnoreCase)
                        && !f.EndsWith("ProjectTests.cs"))
            .Select(f => Path.GetRelativePath(root, f))
            .ToList();
        Assert.Empty(hits);
    }

    [Fact]
    public void Hosted_privacy_policy_matches_the_built_in_one()
    {
        var md = SimpleMarkdown.Parse(Repo.Read("PRIVACY.md"));
        var html = Repo.Read("store-assets", "privacy-policy.html");
        foreach (var heading in md.Where(b => b.Kind is MarkdownBlockKind.Heading1 or MarkdownBlockKind.Heading2))
            Assert.Contains(System.Net.WebUtility.HtmlEncode(heading.Text), html);
        Assert.Contains("www.kodiakcleaner.app/updates", html);
        Assert.Contains("www.kodiakcleaner.app/contact", html);
        Assert.DoesNotMatch(@"<(script|link)\b|https?://fonts\.", html); // nothing loaded from elsewhere
    }

    [Fact]
    public void Terms_of_use_name_the_developer_contact_and_license()
    {
        var terms = Repo.Read("terms-of-use.md");
        Assert.Contains("Ted Tabaka", terms);
        Assert.Contains("www.kodiakcleaner.app/contact", terms);
        Assert.Contains("MIT License", terms);
        Assert.Matches(@"\*\*Effective date:\*\* \w+ \d{1,2}, \d{4}", terms);
        Assert.Contains("Ted Tabaka", Repo.Read("LICENSE"));
    }

    [Fact]
    public void Simple_markdown_reads_headings_paragraphs_and_bullets()
    {
        var blocks = SimpleMarkdown.Parse("# Title\n\nSome **bold**\ntext.\n\n- One\n  continued\n- [Two](https://x.y)\n## Next");
        Assert.Equal(new[] { MarkdownBlockKind.Heading1, MarkdownBlockKind.Paragraph, MarkdownBlockKind.Bullet, MarkdownBlockKind.Bullet, MarkdownBlockKind.Heading2 },
            blocks.Select(b => b.Kind));
        Assert.Equal("Some bold text.", blocks[1].Text);
        Assert.Equal("One continued", blocks[2].Text);
        Assert.Equal("Two (https://x.y)", blocks[3].Text);
    }

    [Fact]
    public void Packages_ship_the_docs_folder_and_nothing_private()
    {
        // The Portable ZIP carries KodiakCleaner.exe plus a Docs folder made by tools/MakeDocs (build.ps1, and package-linux.sh
        // on Linux); the MSI installs the same seven files to Program Files\Kodiak Cleaner\Docs (Ted's standard).
        var build = Repo.Read("build.ps1");
        var linux = Repo.Read("installer", "package-linux.sh");
        Assert.Contains(@"$files = @(""publish\KodiakCleaner.exe"", ""publish\Docs"")", build);
        Assert.Contains("dotnet run --project tools/MakeDocs -- publish\\Docs", build);
        Assert.Contains(@"dotnet run --project tools/MakeDocs -- ""$STAGE/portable/Docs""", linux);
        Assert.Contains(@"cp ""$PUBLISH/KodiakCleaner.exe"" ""$STAGE/portable/""", linux);
        var msi = XDocument.Load(Repo.File("installer", "Package.wxs")).Descendants()
            .Where(e => e.Name.LocalName == "File").Select(e => (string?)e.Attribute("Source") ?? "").ToList();
        Assert.Equal(DocsFolder.Files.Select(f => "$(var.DocsDir)" + f), msi.Where(f => f.StartsWith("$(var.DocsDir)")));
        foreach (var never in new[] { "tests", "tools", "keys", "store-assets", "CLAUDE.md", ".pem", ".md" })
            Assert.DoesNotContain(msi, f => f.Contains(never));
    }

    [Fact]
    public void The_docs_are_plain_text_and_link_to_the_right_places()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kc-docs-" + Guid.NewGuid().ToString("N"));
        try
        {
            DocsFolder.Write(Repo.Root, dir, ReleaseChannels.Parse(Regex.Match(Repo.Read("version.json"), "\"channel\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value));
            Assert.Equal(DocsFolder.Files, Directory.GetFiles(dir).Select(Path.GetFileName).Order(StringComparer.Ordinal));
            foreach (var file in DocsFolder.Files.Where(f => f.EndsWith(".txt")))
            {
                var text = File.ReadAllText(Path.Combine(dir, file));
                Assert.DoesNotMatch(@"(?m)^#|\*\*|\]\(|<!--", text);
                Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
            }
            Assert.Contains("URL=https://www.kodiakcleaner.app/\r\n", File.ReadAllText(Path.Combine(dir, "Homepage.url")));
            // Dev and Beta (and every channel while the repository is private) link the website's download page.
            Assert.Contains("URL=https://www.kodiakcleaner.app/download/\r\n", File.ReadAllText(Path.Combine(dir, "Download.url")));
        }
        finally { Directory.Delete(dir, true); }
        foreach (var channel in Enum.GetValues<ReleaseChannel>())
            Assert.Equal("https://www.kodiakcleaner.app/download/", DocsFolder.DownloadUrl(channel, repositoryPublic: false));
        Assert.Equal("https://www.kodiakcleaner.app/download/", DocsFolder.DownloadUrl(ReleaseChannel.Dev, repositoryPublic: true));
        Assert.Equal("https://github.com/ttabakagroup/kodiak-cleaner/releases/latest/download/KodiakCleaner-Stable-Setup.msi",
            DocsFolder.DownloadUrl(ReleaseChannel.Stable, repositoryPublic: true));
        Assert.Equal("https://www.kodiakcleaner.app/download/", DocsFolder.DownloadUrl(ReleaseChannel.Beta, repositoryPublic: true));
    }

    [Fact]
    public void The_portable_zip_carries_shortcuts_and_a_version_file_with_every_change()
    {
        // Ted, 2026-11-27: the Portable ZIP has the homepage, a direct download (KodiakCleanerPortable.zip) and a file named after
        // the exact version (0.9.13.txt) with every Beta change and nothing about the Dev builds.
        Assert.Contains(@"""$STAGE/portable/Docs"" ""$CHANNEL"" ""$STAGE/portable""", Repo.Read("installer", "package-linux.sh"));
        var build = Repo.Read("build.ps1");
        Assert.Contains(@"tools/MakeDocs -- publish\Docs $channel publish\Portable", build);
        Assert.Contains(@"(Get-ChildItem publish\Portable | ForEach-Object FullName)", build);
        var dir = Path.Combine(Path.GetTempPath(), "kc-portable-" + Guid.NewGuid().ToString("N"));
        try
        {
            var json = Repo.Read("version.json");
            var channel = ReleaseChannels.Parse(Regex.Match(json, "\"channel\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value);
            var version = Regex.Match(json, "\"version\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
            DocsFolder.WritePortable(Repo.Root, dir, channel);
            Assert.Equal(DocsFolder.PortableFiles(json), Directory.GetFiles(dir).Select(Path.GetFileName).Order(StringComparer.Ordinal));
            Assert.Contains($"{version}.txt", DocsFolder.PortableFiles(json));
            Assert.Equal("[InternetShortcut]\r\nURL=https://www.kodiakcleaner.app/download/KodiakCleanerPortable.zip\r\n",
                File.ReadAllText(Path.Combine(dir, "Download Kodiak Cleaner.url")));
            Assert.Equal("[InternetShortcut]\r\nURL=https://www.kodiakcleaner.app/\r\n", File.ReadAllText(Path.Combine(dir, "Kodiak Cleaner Homepage.url")));
            var text = File.ReadAllText(Path.Combine(dir, $"{version}.txt"));
            Assert.StartsWith($"Kodiak Cleaner {version} {channel}\r\n", text);
            Assert.Contains($"- Version: {version} {channel}\r\n", text);
            Assert.Contains("0.9.0 Beta - ", text);
            Assert.DoesNotMatch(@"\bDev\b|dev-changelog|Since the Start", text);
            Assert.DoesNotMatch(@"(?m)^#|\*\*|\]\(|<!--", text);
            Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
        }
        finally { Directory.Delete(dir, true); }

        var review = """{ "channel": "beta", "version": "0.9.11.3" }""";
        Assert.Equal("0.9.11.3.txt", DocsFolder.VersionFileName(review));
        Assert.Equal("0.9.11.txt", DocsFolder.VersionFileName("""{ "channel": "beta", "version": "0.9.11" }"""));
        var text2 = DocsFolder.VersionText(review, ReleaseChannel.Beta,
            "# Changelog\n\nIntro about Dev builds.\n\n## [0.9.11 Beta] - 2026-11-27\n\n### Cleaner\n- New\n");
        Assert.StartsWith("Kodiak Cleaner 0.9.11.3 Beta\n", text2);
        Assert.Contains("- Released: 2026-11-27\n", text2);
        Assert.Contains("0.9.11 Beta - 2026-11-27", text2);
        Assert.DoesNotContain("Intro", text2);
    }

    [Fact]
    public void The_repository_flag_comes_from_version_json_and_defaults_to_private()
    {
        // Ted keeps the repository private past the first Beta (2026-10-25), so the flag, not the channel, decides.
        Assert.False(DocsFolder.RepositoryIsPublic("""{ "channel": "beta", "version": "0.9.0" }"""));
        Assert.False(DocsFolder.RepositoryIsPublic("""{ "channel": "stable", "version": "1.0.0", "repositoryPublic": false }"""));
        Assert.True(DocsFolder.RepositoryIsPublic("""{ "channel": "beta", "version": "0.9.1", "repositoryPublic": true }"""));
        Assert.Contains("\"repositoryPublic\"", Repo.Read("version.json"));
        Assert.Contains("RepositoryPublic", Repo.Read("Directory.Build.props"));
        Assert.Contains("Metadata(\"RepositoryPublic\")", Repo.Read("src", "KodiakCleaner.App", "AppInfo.cs"));
        Assert.DoesNotContain("RepositoryIsPublic(Channel)", Repo.Read("src", "KodiakCleaner.App", "AppInfo.cs"));
    }

    [Fact]
    public void Markdown_becomes_clean_text()
    {
        var text = DocsFolder.FromMarkdown("# Changelog\n\nIntro **here**.\n\n## [Unreleased]\n\n## [0.8.31 Dev] - 2026-10-05\n\n### Settings\n- One\n- [Two](https://x.y)\n");
        Assert.Equal("Changelog\n=========\n\nIntro here.\n\n0.8.31 Dev - 2026-10-05\n-----------------------\n\nSettings\n\n- One\n- Two (https://x.y)\n", text);
    }

    [Fact]
    public void Releases_ship_the_bare_msi_and_portable_zip_with_fixed_names()
    {
        // Ted: GitHub releases carry the bare MSI (Download.url links it; 0.8.31) and the Portable ZIP, and no Setup ZIP
        // (0.8.37). Names stay the same every release (standard).
        var build = Repo.Read("build.ps1");
        foreach (var name in new[] { @"""dist\$product-$branch-Setup.msi""", @"""dist\$product-$branch-Portable.zip""" })
            Assert.Contains(name, build);
        Assert.DoesNotContain("Compress-Archive -Path \"$stage", build);
        var linux = Repo.Read("installer", "package-linux.sh");
        foreach (var name in new[] { @"""$OUTDIR/$PRODUCT-$BRANCH-Setup.msi""", @"""$OUTDIR/$PRODUCT-$BRANCH-Portable.zip""" })
            Assert.Contains(name, linux);
        Assert.DoesNotContain("Setup.zip", linux);
        // The channel comes from version.json in both scripts, never a hard-coded Dev (pre-Beta review item 3).
        Assert.DoesNotContain("-Dev-", linux);
        Assert.Contains(@"""$STAGE/portable/Docs"" ""$CHANNEL""", linux);
        Assert.Contains("$branch = $label", build);
        Assert.DoesNotContain("\"Dev\"", build);
    }

    [Fact]
    public void Control_styles_never_share_a_key_with_a_theme_color()
    {
        // A DynamicResource finds the Controls.xaml entry first, so a style named like a brush (FocusRing in 0.8.31) breaks every use.
        static IEnumerable<string> Keys(string file) => Regex.Matches(Repo.Read("src", "KodiakCleaner.App", "Themes", file), @"x:Key=""([^""]+)""").Select(m => m.Groups[1].Value);
        var colors = Keys("HoneyLight.xaml").ToHashSet();
        Assert.DoesNotContain(Keys("Controls.xaml"), colors.Contains);
    }

    [Fact]
    public void Uninstall_cleanup_knows_the_installers_upgrade_code_and_the_update_reopens_to_the_front()
    {
        // UninstallCleanup skips everything while two products with this code are installed (an update in progress).
        var wix = Regex.Match(Repo.Read("installer", "KodiakCleaner.Installer.wixproj"), "<UpgradeCode>([^<]+)</UpgradeCode>").Groups[1].Value;
        Assert.Contains($"UpgradeCode = \"{{{wix}}}\"", Repo.Read("src", "KodiakCleaner.App", "UninstallCleanup.cs"));
        var update = Repo.Read("src", "KodiakCleaner.App", "UpdateService.cs");
        Assert.Contains("UpdateCommand.InstallThenReopen(run, reopen, ReopenArgs,", update);
        Assert.Contains("var reopen = ReopenAfterInstall ? exe : null;", update);
        Assert.Contains("UpdateService.UpdatedArg", Repo.Read("src", "KodiakCleaner.App", "App.xaml.cs"));
    }

    [Fact]
    public void Theme_dictionaries_use_only_the_listed_colors()
    {
        // Every color in the theme files must come from the standard's theme table (tools/design/theme.css, which
        // ThemeStandardTests also checks the themes against) or the accent swatches. Glacier's FocusGlow is clear.
        var css = Repo.Read("tools", "design", "theme.css");
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "#00000000" };
        foreach (Match m in Regex.Matches(css, @"#[0-9A-Fa-f]{6}\b")) allowed.Add(m.Value);
        foreach (Match m in Regex.Matches(css, @"rgba\((\d+),\s*(\d+),\s*(\d+),\s*([\d.]+)\)"))
        {
            double V(int i) => double.Parse(m.Groups[i].Value, System.Globalization.CultureInfo.InvariantCulture);
            allowed.Add($"#{(int)Math.Round(V(4) * 255, MidpointRounding.AwayFromZero):X2}{(int)V(1):X2}{(int)V(2):X2}{(int)V(3):X2}");
        }
        foreach (var (_, hex) in KodiakCleaner.Core.Appearance.AccentShades.Swatches) allowed.Add(hex);
        var themes = Repo.File("src", "KodiakCleaner.App", "Themes");
        foreach (var file in Directory.EnumerateFiles(themes, "*.xaml"))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"#[0-9A-Fa-f]{6,8}\b"))
                Assert.True(allowed.Contains(m.Value), $"{Path.GetFileName(file)} uses off-palette color {m.Value}");

        // Nothing outside the theme files holds a color.
        foreach (var file in Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App"), "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".xaml") || f.EndsWith(".cs")) && !f.StartsWith(themes) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
            Assert.DoesNotMatch(@"[""']#[0-9A-Fa-f]{6,8}[""']|Color\.FromRgb|\bColors\.[A-Z]", File.ReadAllText(file));
    }
}

public class IdleTests
{
    /// <summary>
    /// Windows' own busy bar animation never stops once started, so a hidden bar kept the window redrawing 60 times a second
    /// while Kodiak Cleaner sat idle (0.8.62). The bar's own template must stop sliding when it is hidden or done.
    /// </summary>
    [Fact]
    public void Busy_bars_stop_sliding_when_hidden()
    {
        var xaml = Repo.Read("src", "KodiakCleaner.App", "Themes", "Controls.xaml");
        Assert.Contains("<Condition Property=\"IsVisible\" Value=\"True\" />", xaml);
        Assert.Contains("<RemoveStoryboard BeginStoryboardName=\"Slide\" />", xaml);
    }
}

public class SettingsOrderTests
{
    /// <summary>
    /// Ted (0.8.63): every Settings card is in A to Z order, and so is every setting inside a card. Reset to Default stays the
    /// last card in Advanced (Ted, 0.8.59).
    /// </summary>
    [Fact]
    public void Settings_cards_and_their_settings_are_A_to_Z()
    {
        var xaml = Repo.Read("src", "KodiakCleaner.App", "Views", "SettingsView.xaml");
        var pages = System.Text.RegularExpressions.Regex.Matches(xaml, @"<DataTemplate x:Key=""(\w+Page)"">(.*?)</DataTemplate>\s*\n\s*\n",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.True(pages.Count >= 6);
        foreach (System.Text.RegularExpressions.Match page in pages)
        {
            var cards = page.Groups[2].Value.Split("Style=\"{StaticResource Card}\"").Skip(1).ToList();
            var titles = cards.Select(c => System.Text.RegularExpressions.Regex.Match(c, @"Text=""([^""{]+)"" Style=""\{StaticResource SectionTitle\}""").Groups[1].Value)
                .Where(t => t.Length > 0 && t != "Reset to Default").ToList();
            // Sidebar is the Tools page's last card on purpose (Ted, 2026-12-16): its long list of tools would bury the cards after it.
            if (page.Groups[1].Value == "toolsPage") { Assert.Equal("Sidebar", titles[^1]); titles.RemoveAt(titles.Count - 1); }
            Assert.Equal(titles.OrderBy(t => t, StringComparer.OrdinalIgnoreCase), titles);
            foreach (var card in cards)
            {
                var rows = System.Text.RegularExpressions.Regex.Matches(card, @"Text=""([^""{]+)"" Style=""\{StaticResource SettingTitle\}""")
                    .Select(m => m.Groups[1].Value).ToList();
                Assert.Equal(rows.OrderBy(t => t, StringComparer.OrdinalIgnoreCase), rows);
            }
        }
        Assert.Matches(@"Text=""Reset to Default"" Style=""\{StaticResource SectionTitle\}""(?:(?!StaticResource Card).)*</DataTemplate>",
            System.Text.RegularExpressions.Regex.Replace(xaml, @"\s+", " "));
    }

    [Fact]
    public void Hover_details_skip_empty_values()
    {
        Assert.Equal("Name: App\nCommand: app.exe", KodiakCleaner.Core.Util.DetailText.Lines(("Name", "App"), ("Publisher", ""), ("Command", "app.exe")));
    }
}

public class LaunchCounterTests
{
    /// <summary>Ted (0.8.64): the first start counts as 1, each start a person makes counts once, and copies Kodiak Cleaner reopens itself don't count.</summary>
    [Fact]
    public void Each_real_start_counts_once_from_one()
    {
        int count = 0;
        foreach (var args in new[] { Array.Empty<string>(), new[] { "--page=startup" }, new[] { "/elevated" } })
            if (KodiakCleaner.Core.Util.LaunchCounter.CountsAsStart(args)) count = KodiakCleaner.Core.Util.LaunchCounter.Next(count);
        Assert.Equal(3, count);
        Assert.False(KodiakCleaner.Core.Util.LaunchCounter.CountsAsStart(new[] { "--restarted" }));
        Assert.False(KodiakCleaner.Core.Util.LaunchCounter.CountsAsStart(new[] { "--updated", "/elevated" }));
        Assert.Equal(1, KodiakCleaner.Core.Util.LaunchCounter.Next(0));
        Assert.Equal(int.MaxValue, KodiakCleaner.Core.Util.LaunchCounter.Next(int.MaxValue));
    }

    [Fact]
    public void Starts_are_counted_in_one_place_only()
    {
        var src = Directory.GetFiles(Repo.File("src", "KodiakCleaner.App"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Sum(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"Donation\.CountLaunch\(|LaunchCount\s*(\+\+|\+=|=\s*LaunchCounter)").Count);
        Assert.Equal(2, src); // App's single Donation.CountLaunch call, and the one assignment inside it.
    }
}

public class BackgroundTaskTests
{
    /// <summary>
    /// Ted (2026-10-23): work running on a page shows in the corner pop-up when another page is open, and closing Kodiak Cleaner
    /// asks first. Every busy page must therefore report its work, so a new tool can't forget to.
    /// </summary>
    [Fact]
    public void Every_busy_page_reports_its_work()
    {
        var folder = Repo.File("src", "KodiakCleaner.App", "ViewModels");
        foreach (var file in Directory.GetFiles(folder, "*.cs"))
        {
            var src = File.ReadAllText(file);
            // Each method that marks its page busy starts a task within the next few lines.
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(src,
                         @"(?:IsBusy|IsScanning|IsMeasuring|_summaryBusy|_advancedBusy) = true;"))
            {
                // Mass Rename's reload sets IsBusy back after reading the folder again (a task of its own).
                if (src.Substring(Math.Max(0, m.Index - 80), Math.Min(80, m.Index)).Contains("await LoadAsync();")) continue;
                var after = src.Substring(m.Index, Math.Min(400, src.Length - m.Index));
                Assert.True(after.Contains("BackgroundTasks.Start("),
                    $"{Path.GetFileName(file)} line {src[..m.Index].Count(c => c == '\n') + 1}: a busy page must call BackgroundTasks.Start");
            }
        }
    }

    [Fact]
    public void Closing_asks_while_work_is_running_and_keep_open_is_the_default()
    {
        var window = Repo.Read("src", "KodiakCleaner.App", "MainWindow.xaml.cs");
        Assert.Contains("BackgroundTasks.ConfirmStop()", window);
        var tasks = Repo.Read("src", "KodiakCleaner.App", "BackgroundTasks.cs");
        // Keep Running is the default and what Esc means (Ted, 2026-12-16; ClosePrompt makes the buttons).
        Assert.Contains("ClosePrompt.For(", tasks);
        Assert.Contains("question.DefaultButton, question.CancelButton", tasks);
        Assert.Contains("MainWindow.ConfirmExit()", Repo.Read("src", "KodiakCleaner.App", "TrayIcon.cs"));
        Assert.Contains("MainWindow.ConfirmExit(\"Restart\")", Repo.Read("src", "KodiakCleaner.App", "Elevation.cs"));
    }

    /// <summary>
    /// Cancel Task and Close stops tasks cleanly (Ted, 2026-12-16): every page that makes a CancellationTokenSource for a task
    /// hands it to the task as its Stopper, so closing can ask it to stop and wait for it to tidy up.
    /// </summary>
    [Fact]
    public void Every_task_with_a_cancel_hands_it_to_close()
    {
        var dir = Path.Combine(Repo.Root, "src", "KodiakCleaner.App", "ViewModels");
        foreach (var file in Directory.GetFiles(dir, "*.cs"))
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                var m = System.Text.RegularExpressions.Regex.Match(lines[i], @"using var (\w+) = (?:\w+ = )?BackgroundTasks\.Start\(");
                if (!m.Success) continue;
                var near = string.Join("\n", lines.Skip(Math.Max(0, i - 8)).Take(18));
                if (!System.Text.RegularExpressions.Regex.IsMatch(near, @"_cts = new CancellationTokenSource\(\)")) continue;
                Assert.True(near.Contains(m.Groups[1].Value + ".Stopper = "), $"{Path.GetFileName(file)} line {i + 1}: set the task's Stopper to its CancellationTokenSource");
            }
        }
    }

    /// <summary>Only tasks that read, scan or check are paused; a page that removes or changes things never saves those.</summary>
    [Fact]
    public void Only_reading_tasks_can_be_paused()
    {
        var allowed = new Dictionary<string, string[]>
        {
            ["CleanerViewModel.cs"] = ["Analyzing Files"],
            ["DiskAnalyzerViewModel.cs"] = ["Scanning for Files"],
            ["DriveHealthViewModel.cs"] = ["Deep Scan"],
            ["DuplicatesViewModel.cs"] = ["Scanning for Files"],
            ["HashCheckerViewModel.cs"] = ["Computing Hashes"],
            ["MoreToolsViewModels.cs"] = ["Searching for Empty Folders"],
            ["NewToolsViewModels.cs"] = ["Searching for Large Files"],
        };
        var dir = Path.Combine(Repo.Root, "src", "KodiakCleaner.App", "ViewModels");
        var pausable = Directory.GetFiles(dir, "*.cs").Where(f => File.ReadAllText(f).Contains("IPausableTask")).Select(Path.GetFileName).ToList();
        Assert.Equal(allowed.Keys.OrderBy(k => k), pausable.OrderBy(k => k));
        foreach (var (file, titles) in allowed)
        {
            var src = File.ReadAllText(Path.Combine(dir, file));
            var save = src[src.IndexOf("public PausedTask? SaveForLater", StringComparison.Ordinal)..];
            save = save[..save.IndexOf("ResumeAsync", StringComparison.Ordinal)];
            foreach (var t in titles) Assert.Contains($"task.Title != \"{t}\"", save);
        }
    }
}

/// <summary>
/// Lists that describe the whole app (Getting Started, Settings > Application, the privacy policy, the Settings sidebar) fall
/// behind when a tool is added. These checks make a new tool or backup folder fail the build until every list knows about it.
/// </summary>
public class StaysCurrentTests
{
    [Fact]
    public void Settings_pages_start_with_general_and_open_on_it()
    {
        var src = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "SettingsViewModel.cs");
        var pages = Regex.Matches(src, @"Add\(""(\w+)"", ""([^""]+)"", ""[^""]*"", ""([^""]*)""")
            .Select(m => (Key: m.Groups[1].Value, Title: m.Groups[2].Value, Group: m.Groups[3].Value)).ToList();
        Assert.Contains(pages, p => p.Key == "faq" && p.Group == "Help");
        // Ted removed the Developer Tools page (0.9.0 Beta): no Developer heading, page or plan preview in any channel.
        Assert.DoesNotContain(pages, p => p.Key == "developer" || p.Group == "Developer");
        Assert.False(Directory.Exists(Path.Combine(Repo.Root, "src", "KodiakCleaner.App", "Developer")));
        Assert.DoesNotContain("PlanPreview", Repo.Read("src", "KodiakCleaner.App", "Supporter.cs"));
        // Default order (Ted, 2026-10-23): General first, each heading's pages together; Sort By › A to Z sorts them at run time.
        Assert.Equal("general", pages[0].Key);
        var groups = pages.Select(p => p.Group).ToList();
        Assert.Equal(groups.Distinct().Count(), groups.Where((g, i) => i == 0 || groups[i - 1] != g).Count());
        Assert.Contains("SortSections();", src);
        Assert.Contains("Sections.First(s => s.Key == \"general\").IsSelected = true;", src);
    }

    [Fact]
    public void Getting_started_lists_every_page_in_the_sidebar()
    {
        var nav = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "MainViewModel.cs");
        var welcome = Repo.Read("src", "KodiakCleaner.App", "WelcomeWindow.xaml.cs");
        var features = Regex.Matches(welcome, @"new\(""([^""]+)"", "": ").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(features.OrderBy(f => f, StringComparer.OrdinalIgnoreCase), features);
        foreach (Match page in Regex.Matches(nav, @"Pinnable\.Add\(new NavPage\(""([^""]+)"""))
            Assert.Contains(page.Groups[1].Value, features);
    }

    [Fact]
    public void Every_backup_folder_is_named_and_in_the_privacy_policy()
    {
        Assert.Equal(DataFolders.BackupKinds.OrderBy(k => k, StringComparer.OrdinalIgnoreCase), DataFolders.BackupKinds);
        // New backups use a named folder from DataFolders, never Path.Combine(Settings.Data.Backups, "..."), so the lists stay whole.
        foreach (var file in Directory.GetFiles(Repo.File("src"), "*.cs", SearchOption.AllDirectories))
            Assert.DoesNotContain("Path.Combine(Settings.Data.Backups,", File.ReadAllText(file));
        var privacy = Repo.Read("PRIVACY.md");
        var hosted = Repo.Read("store-assets", "privacy-policy.html");
        foreach (var kind in DataFolders.BackupKinds)
        {
            Assert.Contains($"{kind} (", privacy);
            Assert.Contains($"{kind} (", hosted);
        }
    }

    [Fact]
    public void Faq_is_built_in_and_its_questions_are_A_to_Z()
    {
        Assert.Contains(@"Include=""..\..\faq.md"" LogicalName=""faq.md""", Repo.Read("src", "KodiakCleaner.App", "KodiakCleaner.App.csproj"));
        var questions = SimpleMarkdown.Parse(Repo.Read("faq.md")).Where(b => b.Kind == MarkdownBlockKind.Heading2).Select(b => b.Text).ToList();
        Assert.True(questions.Count >= 6);
        Assert.Equal(questions.OrderBy(q => q, StringComparer.OrdinalIgnoreCase), questions);
    }

    /// <summary>
    /// Switching pages was slow because each visit built the page again and About built the whole changelog while hidden
    /// (Ted, 2026-10-23). Visited pages are kept (PageHost), the changelog is built only when opened, and Startup and
    /// Programs read their first list in the background.
    /// </summary>
    [Fact]
    public void Pages_open_without_a_pause()
    {
        var window = Repo.Read("src", "KodiakCleaner.App", "MainWindow.xaml");
        Assert.Contains("<views:PageHost Page=\"{Binding CurrentContent}\"", window);
        Assert.DoesNotContain("<ContentControl Content=\"{Binding CurrentContent}\"", window);
        var about = Repo.Read("src", "KodiakCleaner.App", "Views", "AboutPage.xaml");
        Assert.Contains("ItemsSource=\"{Binding ShownReleases}\"", about);
        Assert.DoesNotContain("ItemsSource=\"{Binding Releases}\"", about);
        foreach (var vm in new[] { "StartupViewModel.cs", "ProgramsViewModel.cs" })
            Assert.Contains("await Task.Run(", Repo.Read("src", "KodiakCleaner.App", "ViewModels", vm));
    }
}

public sealed class AppInfoStartupTests
{
    /// <summary>
    /// 0.9.0 Beta crashed at start: a static property read the assembly field before it was set (static fields initialize in
    /// textual order). The assembly field must come before every static initializer that reads build metadata.
    /// </summary>
    [Fact]
    public void The_assembly_field_comes_before_anything_that_reads_metadata()
    {
        var source = Repo.Read("src", "KodiakCleaner.App", "AppInfo.cs");
        int me = source.IndexOf("private static readonly Assembly Me", StringComparison.Ordinal);
        Assert.True(me > 0);
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(source, @"\{ get; \} = [^\n]*(Metadata\(|Me\.)"))
            Assert.True(m.Index > me, $"Static initializer at {m.Index} runs before Me is set: {m.Value}");
    }
}
