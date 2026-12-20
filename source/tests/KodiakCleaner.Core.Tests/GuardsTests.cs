using KodiakCleaner.Core.Guards;
using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Guard My Choices and Kodiak Lock (Ted, 2026-12-20).</summary>
public class GuardsTests
{
    [Fact]
    public void Guards_are_a_to_z_and_their_keys_round_trip()
    {
        var titles = ChoiceGuards.All.Select(g => g.Title).ToList();
        Assert.Equal(titles.OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase), titles);
        var off = new[] { GuardKind.HostsFile, GuardKind.Privacy };
        Assert.Equal(off.ToHashSet(), ChoiceGuards.ReadOff(ChoiceGuards.SaveOff(off)));
        Assert.Empty(ChoiceGuards.ReadOff("nonsense, ,"));
    }

    [Fact]
    public void Hosts_guard_counts_only_lines_that_do_something()
    {
        const string before = "# comment\r\n127.0.0.1   localhost\r\n0.0.0.0 ads.example.com # blocked\r\n";
        Assert.False(HostsGuard.Compare(before, "127.0.0.1 localhost\n\n#another\n0.0.0.0\tads.example.com\n").Any);
        var change = HostsGuard.Compare(before, "127.0.0.1 localhost\n203.0.113.9 bank.example.com\n");
        Assert.Equal(["203.0.113.9 bank.example.com"], change.Added);
        Assert.Equal(["0.0.0.0 ads.example.com"], change.Removed);
        Assert.Contains("Added:", change.Describe());
        Assert.Contains("Removed:", change.Describe());
    }

    [Fact]
    public void Browser_guard_reads_chromium_pages_and_notices_changes()
    {
        const string prefs = """
            {"homepage":"https://start.example.com/","session":{"restore_on_startup":4,"startup_urls":["https://a.example/","https://b.example/"]},
             "default_search_provider_data":{"template_url_data":{"short_name":"Finder","url":"https://find.example.net/?q={searchTerms}"}}}
            """;
        var pages = BrowserGuard.ChromiumPagesFrom("Google Chrome", "Default profile", prefs);
        Assert.Equal(3, pages.Count);
        Assert.Equal("Finder (find.example.net)", pages.Single(p => p.What == BrowserGuard.SearchEngine).Value);
        Assert.Empty(BrowserGuard.ChromiumPagesFrom("Google Chrome", "Default profile", "not json"));

        var seenPages = new Dictionary<string, string> { [pages[0].Key] = "https://old.example.com/" };
        var known = new BrowserExtension("Google Chrome", "Default profile", "aaa", "Old One", "1", true, "");
        var fresh = new BrowserExtension("Google Chrome", "Default profile", "bbb", "New One", "1", true, "");
        var otherBrowser = new BrowserExtension("Brave", "Default profile", "ccc", "First Look", "1", true, "");
        var change = BrowserGuard.Compare([BrowserGuard.ExtensionKey(known)], seenPages, [known, fresh, otherBrowser], pages);
        Assert.Equal(["New One"], change.NewExtensions.Select(e => e.Name));
        Assert.Single(change.ChangedPages);
        Assert.Contains(change.Lines(), l => l.Contains("home page changed from https://old.example.com/", StringComparison.Ordinal));
    }

    [Fact]
    public void Firefox_home_page_is_read_from_prefs()
    {
        Assert.Equal("https://home.example.org/", BrowserGuard.FirefoxHomePage("user_pref(\"browser.startup.homepage\", \"https://home.example.org/\");"));
        Assert.Null(BrowserGuard.FirefoxHomePage("user_pref(\"other\", 1);"));
        Assert.Equal("default-release", BrowserGuard.FirefoxProfile("ab12cd.default-release"));
    }

    [Fact]
    public void Privacy_guard_finds_switches_turned_back()
    {
        var sw = PrivacySwitches.All[0];
        var values = new Dictionary<PrivacyValue, object?>();
        object? Read(PrivacyValue v) => values.TryGetValue(v, out var x) ? x : v.Default;
        Assert.Single(GuardChecks.TurnedBack([sw.Id], Read));
        foreach (var v in sw.Values) values[v] = v.Private;
        Assert.Empty(GuardChecks.TurnedBack([sw.Id], Read));
        Assert.Contains(sw.Id, GuardChecks.OnNow(Read));
    }

    [Fact]
    public void Apps_guard_finds_apps_that_came_back()
    {
        var back = GuardChecks.CameBack(["Microsoft.BingNews_8wekyb3d8bbwe"], ["microsoft.bingnews_8wekyb3d8bbwe", "Other_x"], a => a);
        Assert.Single(back);
    }

    [Fact]
    public void Guard_state_saves_and_loads()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kc-guards-" + Guid.NewGuid().ToString("N"));
        try
        {
            var s = new GuardState { Hosts = "x", Extensions = ["a|b|c"], Pages = new() { ["k"] = "v" } };
            s.ChosePrivacy("stop-x", true);
            s.ChosePrivacy("stop-y", true);
            s.ChosePrivacy("stop-x", false);
            s.Save(dir);
            var back = GuardState.Load(dir);
            Assert.Equal(["stop-y"], back.Privacy);
            Assert.Equal("x", back.Hosts);
            Assert.Equal("v", back.Pages!["k"]);
            Assert.Null(GuardState.Load(Path.Combine(dir, "missing")).Hosts);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void Lock_hash_verifies_only_the_right_pin()
    {
        var stored = KodiakLock.Hash("4821");
        Assert.True(KodiakLock.Verify("4821", stored));
        Assert.False(KodiakLock.Verify("4822", stored));
        Assert.False(KodiakLock.Verify("4821", null));
        Assert.False(KodiakLock.Verify("4821", "pbkdf2-sha256$5$AAAA$AAAA")); // too few rounds is refused
        Assert.DoesNotContain("4821", stored);
        Assert.NotEqual(stored, KodiakLock.Hash("4821")); // salted
    }

    [Fact]
    public void Hand_made_pbkdf2_matches_the_system_one()
    {
        var salt = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var pw = System.Text.Encoding.UTF8.GetBytes("password");
        Assert.Equal(System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(pw, salt, 1000, System.Security.Cryptography.HashAlgorithmName.SHA256, 32),
            KodiakLock.DeriveByHand(pw, salt, 1000, 32));
        Assert.Equal(System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(pw, salt, 3, System.Security.Cryptography.HashAlgorithmName.SHA256, 48),
            KodiakLock.DeriveByHand(pw, salt, 3, 48));
    }

    [Fact]
    public void Lock_rules()
    {
        Assert.NotNull(KodiakLock.Problem("12", "12"));
        Assert.NotNull(KodiakLock.Problem("1234", "1235"));
        Assert.Null(KodiakLock.Problem("1234", "1234"));
        Assert.True(KodiakLock.Covers(true, "h", ["wiper"], "wiper"));
        Assert.False(KodiakLock.Covers(true, null, ["wiper"], "wiper"));
        Assert.False(KodiakLock.Covers(false, "h", ["wiper"], "wiper"));
        var now = DateTime.Now;
        Assert.True(KodiakLock.StillOpen(now.AddMinutes(-4), 5, now));
        Assert.False(KodiakLock.StillOpen(now.AddMinutes(-6), 5, now));
        Assert.True(KodiakLock.StillOpen(now.AddDays(-1), -1, now));
        Assert.False(KodiakLock.StillOpen(null, -1, now));
        Assert.Equal(TimeSpan.Zero, KodiakLock.WaitAfter(4));
        Assert.Equal(TimeSpan.FromSeconds(30), KodiakLock.WaitAfter(5));
        Assert.Equal(TimeSpan.FromMinutes(5), KodiakLock.WaitAfter(20));
        Assert.Equal(KodiakLock.DefaultTools, KodiakLock.Read(null));
        Assert.Equal(["registry", "wiper"], KodiakLock.Read(KodiakLock.Save(["WIPER", "registry", "bogus"])).OrderBy(k => k));
        var titles = KodiakLock.Tools.Select(t => t.Title).ToList();
        Assert.Equal(titles.OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase), titles);
    }

    [Fact]
    public void WinRt_generic_ids_match_windows()
    {
        // IAsyncOperation<bool>, a well-known id, checks the algorithm.
        Assert.Equal(new Guid("cdb5efb3-5788-509d-9be1-71ccb8a3362a"),
            WinRtIid.Parameterized("pinterface({9fc2b0bb-e446-44e2-aa61-9cab8f636af2};b1)"));
    }
}
