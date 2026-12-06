using KodiakCleaner.Core.Cleaning;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Cookies to Keep (0.9.43).</summary>
[Collection("CookieKeep")] // CookieKeep.Sites is static
public class CookieKeepTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kc-cookies-" + Guid.NewGuid().ToString("N"));

    public CookieKeepTests() => Directory.CreateDirectory(Path.Combine(_dir, "Network"));

    public void Dispose()
    {
        CookieKeep.Sites = Array.Empty<string>();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Theory]
    [InlineData("google.com", "google.com")]
    [InlineData("https://www.Google.com/mail?x=1", "google.com")]
    [InlineData("  github.com:443 ", "github.com")]
    [InlineData("localhost", null)]
    [InlineData("not a site", null)]
    [InlineData("", null)]
    public void Normalize(string text, string? expected) => Assert.Equal(expected, CookieKeep.Normalize(text));

    [Fact]
    public void KeepsTheSiteAndItsSubdomainsOnly()
    {
        var sites = new[] { "google.com" };
        Assert.True(CookieKeep.Keeps(".google.com", sites));
        Assert.True(CookieKeep.Keeps("mail.google.com", sites));
        Assert.False(CookieKeep.Keeps("notgoogle.com", sites));
        Assert.False(CookieKeep.Keeps(".example.com", sites));
    }

    [Fact]
    public void ChromiumCookiesOfOtherSitesAreRemovedFromInsideTheFile()
    {
        var db = Path.Combine(_dir, "Network", "Cookies");
        using (var c = new SqliteConnection($"Data Source={db}"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TABLE cookies (host_key TEXT, name TEXT); " +
                              "INSERT INTO cookies VALUES ('.google.com','a'),('mail.google.com','b'),('.example.com','c'),('ads.tracker.net','d');";
            cmd.ExecuteNonQuery();
        }
        CookieKeep.Sites = new[] { "google.com" };
        var edit = new BrowserEdit(BrowserEditKind.ChromiumCookies, new[] { _dir });
        Assert.Equal("2 cookies (2 kept)", BrowserData.Analyze(edit).Note);
        Assert.StartsWith("Removed 2 cookies; kept 2", BrowserData.Run(edit, CancellationToken.None).Status);
        using var check = new SqliteConnection($"Data Source={db}");
        check.Open();
        using var q = check.CreateCommand();
        q.CommandText = "SELECT group_concat(host_key, ' ') FROM (SELECT host_key FROM cookies ORDER BY host_key);";
        Assert.Equal(".google.com mail.google.com", q.ExecuteScalar());
    }
}
