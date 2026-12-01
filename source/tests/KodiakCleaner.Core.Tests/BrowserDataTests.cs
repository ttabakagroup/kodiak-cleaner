using KodiakCleaner.Core.Cleaning;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>The browser items that change a browser's own files (0.9.23): only what the item names goes; bookmarks and settings stay.</summary>
public class BrowserDataTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("kodiak-browser").FullName;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static void Sql(string db, string sql)
    {
        using var c = new SqliteConnection($"Data Source={db};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static long Count(string db, string sql)
    {
        using var c = new SqliteConnection($"Data Source={db};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return (long)cmd.ExecuteScalar()!;
    }

    [Fact]
    public void Chromium_download_history_goes_and_visited_sites_stay()
    {
        var db = Path.Combine(_dir, "History");
        Sql(db, "CREATE TABLE urls(id INTEGER PRIMARY KEY, url TEXT); CREATE TABLE downloads(id INTEGER PRIMARY KEY, target_path TEXT);" +
                "CREATE TABLE downloads_url_chains(id INTEGER, chain_index INTEGER, url TEXT);" +
                "INSERT INTO urls(url) VALUES ('https://a'); INSERT INTO downloads(target_path) VALUES ('C:\\x.zip'), ('C:\\y.zip');" +
                "INSERT INTO downloads_url_chains VALUES (1, 0, 'https://a/x.zip');");
        var edit = new BrowserEdit(BrowserEditKind.ChromiumDownloads, new[] { _dir });
        Assert.Equal("2 downloads", BrowserData.Analyze(edit).Note);
        Assert.Equal("Removed 2 downloads from the list", BrowserData.Run(edit, default).Status);
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM downloads"));
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM downloads_url_chains"));
        Assert.Equal(1, Count(db, "SELECT COUNT(*) FROM urls"));
    }

    private string FirefoxPlaces()
    {
        var db = Path.Combine(_dir, "places.sqlite");
        Sql(db, "CREATE TABLE moz_places(id INTEGER PRIMARY KEY, url TEXT, visit_count INTEGER, last_visit_date INTEGER, frecency INTEGER, foreign_count INTEGER, origin_id INTEGER);" +
                "CREATE TABLE moz_historyvisits(id INTEGER PRIMARY KEY, place_id INTEGER, visit_type INTEGER);" +
                "CREATE TABLE moz_bookmarks(id INTEGER PRIMARY KEY, fk INTEGER, title TEXT);" +
                "CREATE TABLE moz_anno_attributes(id INTEGER PRIMARY KEY, name TEXT);" +
                "CREATE TABLE moz_annos(id INTEGER PRIMARY KEY, place_id INTEGER, anno_attribute_id INTEGER);" +
                "CREATE TABLE moz_origins(id INTEGER PRIMARY KEY, host TEXT);" +
                "INSERT INTO moz_origins VALUES (1, 'bookmarked.example'), (2, 'visited.example'), (3, 'download.example');" +
                "INSERT INTO moz_places VALUES (1, 'https://bookmarked.example', 3, 1, 100, 1, 1), (2, 'https://visited.example', 2, 1, 50, 0, 2), (3, 'https://download.example/f.zip', 1, 1, 10, 0, 3);" +
                "INSERT INTO moz_bookmarks VALUES (1, 1, 'Kept');" +
                "INSERT INTO moz_historyvisits(place_id, visit_type) VALUES (1, 1), (2, 1), (2, 1), (3, 7);" +
                "INSERT INTO moz_anno_attributes VALUES (1, 'downloads/destinationFileURI');" +
                "INSERT INTO moz_annos(place_id, anno_attribute_id) VALUES (3, 1);");
        return db;
    }

    [Fact]
    public void Firefox_history_goes_and_bookmarks_stay()
    {
        var db = FirefoxPlaces();
        var edit = new BrowserEdit(BrowserEditKind.FirefoxHistory, new[] { _dir });
        Assert.Equal("4 visits", BrowserData.Analyze(edit).Note);
        BrowserData.Run(edit, default);
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM moz_historyvisits"));
        Assert.Equal(1, Count(db, "SELECT COUNT(*) FROM moz_places"));
        Assert.Equal(1, Count(db, "SELECT COUNT(*) FROM moz_places WHERE url = 'https://bookmarked.example' AND visit_count = 0"));
        Assert.Equal(1, Count(db, "SELECT COUNT(*) FROM moz_bookmarks"));
        Assert.Equal(1, Count(db, "SELECT COUNT(*) FROM moz_origins"));
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM moz_annos"));
    }

    [Fact]
    public void Firefox_download_history_goes_and_other_history_stays()
    {
        var db = FirefoxPlaces();
        var edit = new BrowserEdit(BrowserEditKind.FirefoxDownloads, new[] { _dir });
        Assert.Equal("1 download", BrowserData.Analyze(edit).Note);
        BrowserData.Run(edit, default);
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM moz_historyvisits WHERE visit_type = 7"));
        Assert.Equal(3, Count(db, "SELECT COUNT(*) FROM moz_historyvisits"));
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM moz_annos"));
        Assert.Equal(2, Count(db, "SELECT COUNT(*) FROM moz_places"));
    }

    [Fact]
    public void Firefox_items_work_when_a_table_is_missing()
    {
        var db = Path.Combine(_dir, "places.sqlite");
        Sql(db, "CREATE TABLE moz_places(id INTEGER PRIMARY KEY, url TEXT, visit_count INTEGER, last_visit_date INTEGER, frecency INTEGER, foreign_count INTEGER, origin_id INTEGER);" +
                "CREATE TABLE moz_historyvisits(id INTEGER PRIMARY KEY, place_id INTEGER, visit_type INTEGER);" +
                "INSERT INTO moz_places VALUES (1, 'https://x', 1, 1, 1, 0, NULL); INSERT INTO moz_historyvisits(place_id, visit_type) VALUES (1, 1), (1, 7);");
        Assert.Equal("Removed 1 download from the list", BrowserData.Run(new BrowserEdit(BrowserEditKind.FirefoxDownloads, new[] { _dir }), default).Status);
        Assert.Equal("Removed 1 visit; bookmarks kept", BrowserData.Run(new BrowserEdit(BrowserEditKind.FirefoxHistory, new[] { _dir }), default).Status);
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM moz_places"));
    }

    [Fact]
    public void Chromium_last_download_folder_goes_and_the_download_folder_setting_stays()
    {
        var prefs = Path.Combine(_dir, "Preferences");
        File.WriteAllText(prefs, """{"download":{"default_directory":"D:\\Mine"},"savefile":{"default_directory":"C:\\Last","type":1},"selectfile":{"last_directory":"C:\\Pick"},"other":1}""");
        var edit = new BrowserEdit(BrowserEditKind.ChromiumLastDownload, new[] { _dir });
        Assert.Equal("Ready", BrowserData.Analyze(edit).Note);
        Assert.Equal("Last download folder forgotten", BrowserData.Run(edit, default).Status);
        var after = File.ReadAllText(prefs);
        Assert.Contains("D:\\\\Mine", after);
        Assert.DoesNotContain("C:\\\\Last", after);
        Assert.DoesNotContain("C:\\\\Pick", after);
        Assert.Contains("\"type\":1", after);
        Assert.Equal("Nothing saved", BrowserData.Analyze(edit).Note);
    }

    [Fact]
    public void Firefox_last_download_folder_goes_and_other_settings_stay()
    {
        var prefs = Path.Combine(_dir, "prefs.js");
        File.WriteAllLines(prefs, new[]
        {
            "// Mozilla User Preferences",
            "user_pref(\"browser.download.dir\", \"D:\\\\Mine\");",
            "user_pref(\"browser.download.lastDir\", \"C:\\\\Last\");",
            "user_pref(\"browser.startup.page\", 3);",
        });
        var content = Path.Combine(_dir, "content-prefs.sqlite");
        Sql(content, "CREATE TABLE settings(id INTEGER PRIMARY KEY, name TEXT); CREATE TABLE prefs(id INTEGER PRIMARY KEY, groupID INTEGER, settingID INTEGER, value BLOB);" +
                     "INSERT INTO settings VALUES (1, 'browser.content.full-zoom'), (2, 'browser.download.lastDir');" +
                     "INSERT INTO prefs(groupID, settingID, value) VALUES (1, 1, 1.5), (1, 2, 'C:\\Last');");
        var edit = new BrowserEdit(BrowserEditKind.FirefoxLastDownload, new[] { _dir });
        BrowserData.Run(edit, default);
        var lines = File.ReadAllLines(prefs);
        Assert.Equal(3, lines.Length);
        Assert.DoesNotContain(lines, l => l.Contains("lastDir"));
        Assert.Equal(1, Count(content, "SELECT COUNT(*) FROM prefs"));
    }

    [Fact]
    public void Compacting_shrinks_a_database_and_keeps_its_rows()
    {
        var db = Path.Combine(_dir, "Web Data");
        Sql(db, "CREATE TABLE t(x BLOB); WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 300) INSERT INTO t SELECT randomblob(4000) FROM n;");
        Sql(db, "DELETE FROM t WHERE rowid > 10;");
        File.WriteAllText(Path.Combine(_dir, "notes.txt"), "not a database");
        var before = new FileInfo(db).Length;
        var edit = new BrowserEdit(BrowserEditKind.CompactDatabases, new[] { _dir });
        Assert.Single(BrowserData.Databases(edit.Profiles));
        Assert.True(BrowserData.Analyze(edit).Bytes > 0);
        var (freed, status) = BrowserData.Run(edit, default);
        Assert.Equal("Compacted 1 database", status);
        Assert.True(freed > 0 && new FileInfo(db).Length < before);
        Assert.Equal(10, Count(db, "SELECT COUNT(*) FROM t"));
    }
}
