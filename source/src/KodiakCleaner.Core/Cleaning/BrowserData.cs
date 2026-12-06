using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace KodiakCleaner.Core.Cleaning;

/// <summary>Browser items that change a browser's own files instead of deleting whole files (0.9.23, Ted's screenshots).</summary>
public enum BrowserEditKind
{
    /// <summary>Chromium: the downloads list in History. Visited sites are kept.</summary>
    ChromiumDownloads,
    /// <summary>Chromium: the folder Save As last used (Preferences). The download folder setting is kept.</summary>
    ChromiumLastDownload,
    /// <summary>Firefox: visited sites in places.sqlite. Bookmarks are kept.</summary>
    FirefoxHistory,
    /// <summary>Firefox: the downloads list in places.sqlite. Bookmarks are kept.</summary>
    FirefoxDownloads,
    /// <summary>Firefox: the folder downloads were last saved to (prefs.js and content-prefs.sqlite).</summary>
    FirefoxLastDownload,
    /// <summary>Any browser: shrinks its SQLite databases (VACUUM). Nothing is removed.</summary>
    CompactDatabases,
    /// <summary>Chromium: cookies of every site not on Cookies to Keep, removed from Network\Cookies (only while the list has sites).</summary>
    ChromiumCookies,
    /// <summary>Firefox: cookies of every site not on Cookies to Keep, removed from cookies.sqlite (only while the list has sites).</summary>
    FirefoxCookies,
}

/// <summary>What a <see cref="CleanTargetKind.BrowserEdit"/> item changes, and in which profile folders.</summary>
public sealed record BrowserEdit(BrowserEditKind Kind, IReadOnlyList<string> Profiles);

/// <summary>
/// Runs <see cref="BrowserEdit"/> items. The browser must be closed (the item's BlockingProcesses see to that). Each database is
/// changed in one transaction, so a failure leaves it as it was.
/// </summary>
public static class BrowserData
{
    private static readonly byte[] SqliteHeader = Encoding.ASCII.GetBytes("SQLite format 3\0");

    /// <summary>Bytes the item would free where that can be known (only Compact Databases), and a short note.</summary>
    public static (long Bytes, string Note) Analyze(BrowserEdit edit)
    {
        try
        {
            switch (edit.Kind)
            {
                case BrowserEditKind.CompactDatabases:
                    var free = Databases(edit.Profiles).Sum(FreePages);
                    return (free, free > 0 ? "Ready" : "Already compact");
                case BrowserEditKind.ChromiumDownloads:
                    return Note(Sum(edit.Profiles, "History", c => Count(c, "downloads")), "download");
                case BrowserEditKind.FirefoxDownloads:
                    return Note(Sum(edit.Profiles, "places.sqlite", FirefoxDownloadCount), "download");
                case BrowserEditKind.FirefoxHistory:
                    return Note(Sum(edit.Profiles, "places.sqlite", c => Count(c, "moz_historyvisits")), "visit");
                case BrowserEditKind.ChromiumLastDownload:
                    return (0, edit.Profiles.Any(p => ChromiumLastFolder(Path.Combine(p, "Preferences"), remove: false)) ? "Ready" : "Nothing saved");
                case BrowserEditKind.FirefoxLastDownload:
                    return (0, edit.Profiles.Any(p => FirefoxPrefLines(p).Any()) ? "Ready" : "Nothing saved");
                case BrowserEditKind.ChromiumCookies or BrowserEditKind.FirefoxCookies:
                    var (gone, kept) = CookieCounts(edit, remove: false);
                    return (0, gone == 0 ? $"Nothing to clear ({kept:N0} kept)" : $"{gone:N0} cookie{(gone == 1 ? "" : "s")} ({kept:N0} kept)");
            }
        }
        catch (Exception e) when (IsExpected(e)) { return (0, "Couldn't read it (is the browser open?)"); }
        return (0, "Ready");
    }

    /// <returns>Bytes freed (only Compact Databases frees any) and a status line.</returns>
    public static (long Freed, string Status) Run(BrowserEdit edit, CancellationToken ct)
    {
        try
        {
            switch (edit.Kind)
            {
                case BrowserEditKind.CompactDatabases:
                    long freed = 0;
                    var done = 0;
                    foreach (var db in Databases(edit.Profiles))
                    {
                        ct.ThrowIfCancellationRequested();
                        var before = SizeWithJournal(db);
                        using (var c = Open(db)) Exec(c, "VACUUM;");
                        freed += Math.Max(0, before - SizeWithJournal(db));
                        done++;
                    }
                    return (freed, $"Compacted {done:N0} database{(done == 1 ? "" : "s")}");
                case BrowserEditKind.ChromiumDownloads:
                    var n = Sum(edit.Profiles, "History", c => InTransaction(c, () =>
                    {
                        var count = Count(c, "downloads");
                        foreach (var table in new[] { "downloads_url_chains", "downloads_slices", "downloads_reroute_info", "downloads" })
                            if (HasTable(c, table)) Exec(c, $"DELETE FROM {table};");
                        return count;
                    }));
                    return (0, $"Removed {n:N0} download{(n == 1 ? "" : "s")} from the list");
                case BrowserEditKind.FirefoxDownloads:
                    var d = Sum(edit.Profiles, "places.sqlite", c => InTransaction(c, () =>
                    {
                        var count = FirefoxDownloadCount(c);
                        if (HasTable(c, "moz_annos") && HasTable(c, "moz_anno_attributes"))
                            Exec(c, "DELETE FROM moz_annos WHERE anno_attribute_id IN (SELECT id FROM moz_anno_attributes WHERE name LIKE 'downloads/%');");
                        // Visit type 7 is a download.
                        if (HasTable(c, "moz_historyvisits")) Exec(c, "DELETE FROM moz_historyvisits WHERE visit_type = 7;");
                        RemoveUnusedPlaces(c);
                        return count;
                    }));
                    return (0, $"Removed {d:N0} download{(d == 1 ? "" : "s")} from the list");
                case BrowserEditKind.FirefoxHistory:
                    var v = Sum(edit.Profiles, "places.sqlite", c => InTransaction(c, () =>
                    {
                        var count = Count(c, "moz_historyvisits");
                        foreach (var table in new[] { "moz_historyvisits", "moz_inputhistory", "moz_places_metadata", "moz_places_metadata_search_queries",
                                     "moz_historyvisits_extra" })
                            if (HasTable(c, table)) Exec(c, $"DELETE FROM {table};");
                        RemoveUnusedPlaces(c);
                        // Bookmarked pages stay, without their visit counts.
                        if (HasTable(c, "moz_places"))
                            Exec(c, "UPDATE moz_places SET visit_count = 0, last_visit_date = NULL, frecency = -1;");
                        return count;
                    }));
                    return (0, $"Removed {v:N0} visit{(v == 1 ? "" : "s")}; bookmarks kept");
                case BrowserEditKind.ChromiumLastDownload:
                    var cleared = edit.Profiles.Count(p => ChromiumLastFolder(Path.Combine(p, "Preferences"), remove: true));
                    return (0, cleared > 0 ? "Last download folder forgotten" : "Nothing saved");
                case BrowserEditKind.FirefoxLastDownload:
                    var forgot = 0;
                    foreach (var p in edit.Profiles)
                    {
                        if (RemoveFirefoxPrefLines(p)) forgot++;
                        var contentPrefs = Path.Combine(p, "content-prefs.sqlite");
                        if (File.Exists(contentPrefs))
                            using (var c = Open(contentPrefs))
                                if (HasTable(c, "prefs") && HasTable(c, "settings"))
                                    forgot += Exec(c, "DELETE FROM prefs WHERE settingID IN (SELECT id FROM settings WHERE name = 'browser.download.lastDir');") > 0 ? 1 : 0;
                    }
                    return (0, forgot > 0 ? "Last download folder forgotten" : "Nothing saved");
                case BrowserEditKind.ChromiumCookies or BrowserEditKind.FirefoxCookies:
                    var (removed, keptNow) = CookieCounts(edit, remove: true);
                    return (0, $"Removed {removed:N0} cookie{(removed == 1 ? "" : "s")}; kept {keptNow:N0} for the sites you keep");
            }
        }
        catch (OperationCanceledException) { return (0, "Stopped"); }
        catch (Exception e) when (IsExpected(e)) { return (0, "Couldn't change it (is the browser open?)"); }
        return (0, "Unknown item");
    }

    /// <summary>
    /// Cookies to Keep: counts, and with <paramref name="remove"/> deletes, the cookies of sites not on <see cref="CookieKeep.Sites"/>.
    /// Each file is changed in one transaction. Chromium keeps them in Network\Cookies (older versions in the profile folder).
    /// </summary>
    private static (long Gone, long Kept) CookieCounts(BrowserEdit edit, bool remove)
    {
        var chromium = edit.Kind == BrowserEditKind.ChromiumCookies;
        var (table, column) = chromium ? ("cookies", "host_key") : ("moz_cookies", "host");
        long gone = 0, kept = 0;
        var files = edit.Profiles.SelectMany(p => chromium
            ? new[] { Path.Combine(p, "Network", "Cookies"), Path.Combine(p, "Cookies") }
            : new[] { Path.Combine(p, "cookies.sqlite") }).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            using var c = Open(file);
            if (!HasTable(c, table)) continue;
            var drop = new List<long>();
            using (var cmd = c.CreateCommand())
            {
                cmd.CommandText = $"SELECT rowid, {column} FROM {table};";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    if (CookieKeep.Keeps(r.IsDBNull(1) ? "" : r.GetString(1), CookieKeep.Sites)) kept++;
                    else drop.Add(r.GetInt64(0));
                }
            }
            gone += drop.Count;
            if (!remove || drop.Count == 0) continue;
            InTransaction(c, () =>
            {
                foreach (var chunk in drop.Chunk(500))
                    Exec(c, $"DELETE FROM {table} WHERE rowid IN ({string.Join(",", chunk)});");
                return 0L;
            });
        }
        return (gone, kept);
    }

    private static bool IsExpected(Exception e) => e is SqliteException or IOException or UnauthorizedAccessException or JsonException;

    private static (long, string) Note(long n, string noun) => (0, n > 0 ? $"{n:N0} {noun}{(n == 1 ? "" : "s")}" : "Nothing to clear");

    private static SqliteConnection Open(string path)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, Mode = SqliteOpenMode.ReadWrite }.ToString());
        c.Open();
        Exec(c, "PRAGMA busy_timeout = 2000;");
        return c;
    }

    private static int Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteNonQuery();
    }

    private static long Scalar(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar() is long n ? n : 0;
    }

    private static bool HasTable(SqliteConnection c, string table)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $n;";
        cmd.Parameters.AddWithValue("$n", table);
        return cmd.ExecuteScalar() is long n && n > 0;
    }

    private static long Count(SqliteConnection c, string table) => HasTable(c, table) ? Scalar(c, $"SELECT COUNT(*) FROM {table};") : 0;

    private static long FirefoxDownloadCount(SqliteConnection c) =>
        HasTable(c, "moz_historyvisits") ? Scalar(c, "SELECT COUNT(*) FROM moz_historyvisits WHERE visit_type = 7;") : 0;

    /// <summary>Pages nothing points to any more: no visit, no bookmark or keyword (foreign_count), so Firefox would drop them too.</summary>
    private static void RemoveUnusedPlaces(SqliteConnection c)
    {
        if (!HasTable(c, "moz_places") || !HasTable(c, "moz_historyvisits")) return;
        var unused = "SELECT id FROM moz_places WHERE foreign_count = 0 AND id NOT IN (SELECT place_id FROM moz_historyvisits)";
        if (HasTable(c, "moz_annos")) Exec(c, $"DELETE FROM moz_annos WHERE place_id IN ({unused});");
        if (HasTable(c, "moz_places_extra")) Exec(c, $"DELETE FROM moz_places_extra WHERE place_id IN ({unused});");
        Exec(c, $"DELETE FROM moz_places WHERE id IN ({unused});");
        if (HasTable(c, "moz_origins"))
            Exec(c, "DELETE FROM moz_origins WHERE id NOT IN (SELECT origin_id FROM moz_places WHERE origin_id IS NOT NULL);");
    }

    private static long InTransaction(SqliteConnection c, Func<long> work)
    {
        using var t = c.BeginTransaction();
        var n = work();
        t.Commit();
        return n;
    }

    private static long Sum(IEnumerable<string> profiles, string file, Func<SqliteConnection, long> work)
    {
        long total = 0;
        foreach (var p in profiles)
        {
            var path = Path.Combine(p, file);
            if (!File.Exists(path)) continue;
            using var c = Open(path);
            total += work(c);
        }
        return total;
    }

    /// <summary>The SQLite databases in each profile folder and its Network folder (Chromium keeps Cookies there).</summary>
    public static IEnumerable<string> Databases(IEnumerable<string> profiles)
    {
        foreach (var p in profiles)
            foreach (var dir in new[] { p, Path.Combine(p, "Network") })
            {
                if (!Directory.Exists(dir)) continue;
                string[] files;
                try { files = Directory.GetFiles(dir); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                foreach (var f in files.Order(StringComparer.OrdinalIgnoreCase))
                    if (!f.EndsWith("-journal", StringComparison.OrdinalIgnoreCase) && !f.EndsWith("-wal", StringComparison.OrdinalIgnoreCase)
                        && !f.EndsWith("-shm", StringComparison.OrdinalIgnoreCase) && IsSqlite(f))
                        yield return f;
            }
    }

    private static bool IsSqlite(string path)
    {
        try
        {
            using var s = File.OpenRead(path);
            var head = new byte[SqliteHeader.Length];
            return s.Read(head, 0, head.Length) == head.Length && head.AsSpan().SequenceEqual(SqliteHeader);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static long SizeWithJournal(string db) =>
        new[] { db, db + "-wal", db + "-journal" }.Where(File.Exists).Sum(f => new FileInfo(f).Length);

    private static long FreePages(string db)
    {
        try
        {
            using var c = Open(db);
            return Scalar(c, "PRAGMA freelist_count;") * Scalar(c, "PRAGMA page_size;");
        }
        catch (Exception e) when (IsExpected(e)) { return 0; }
    }

    /// <summary>
    /// Chromium remembers the last Save As folder in savefile.default_directory and the last file picker folder in
    /// selectfile.last_directory. download.default_directory is the person's own download folder setting and is never touched.
    /// </summary>
    public static bool ChromiumLastFolder(string preferences, bool remove)
    {
        if (!File.Exists(preferences)) return false;
        if (JsonNode.Parse(File.ReadAllText(preferences)) is not JsonObject root) return false;
        var found = false;
        foreach (var (section, key) in new[] { ("savefile", "default_directory"), ("selectfile", "last_directory") })
            if (root[section] is JsonObject o && o.ContainsKey(key))
            {
                found = true;
                if (remove) o.Remove(key);
            }
        if (found && remove) File.WriteAllText(preferences, root.ToJsonString());
        return found;
    }

    private const string FirefoxLastDirPref = "user_pref(\"browser.download.lastDir\"";

    private static IEnumerable<string> FirefoxPrefLines(string profile)
    {
        var prefs = Path.Combine(profile, "prefs.js");
        return File.Exists(prefs) ? File.ReadAllLines(prefs).Where(l => l.StartsWith(FirefoxLastDirPref, StringComparison.Ordinal)) : Array.Empty<string>();
    }

    /// <summary>Removes Firefox's browser.download.lastDir lines from prefs.js. Every other setting is kept as it was.</summary>
    public static bool RemoveFirefoxPrefLines(string profile)
    {
        var prefs = Path.Combine(profile, "prefs.js");
        if (!File.Exists(prefs)) return false;
        var lines = File.ReadAllLines(prefs);
        var kept = lines.Where(l => !l.StartsWith(FirefoxLastDirPref, StringComparison.Ordinal)).ToArray();
        if (kept.Length == lines.Length) return false;
        File.WriteAllLines(prefs, kept);
        return true;
    }
}
