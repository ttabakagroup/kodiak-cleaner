import Foundation
#if canImport(SQLite3)
import SQLite3
#endif

/// Cookies to Keep (Ted, 2026-12-06; the Windows edition's CookieKeep, 0.9.43): sites whose cookies the Cleaner leaves alone, so
/// you stay signed in to them. With the list empty, a browser's Cookies item deletes the cookie files as before; with sites on
/// it, only the other sites' cookies are removed from inside Chromium's and Firefox's cookie databases. A site keeps its
/// subdomains too: "google.com" keeps mail.google.com. Safari's cookie file can't be edited a site at a time, so Safari's
/// Cookies item is skipped while the list has sites.
public enum CookieKeep {
    /// The sites in Settings > Cleaning > Cookies to Keep, set by the app at start and on every change.
    nonisolated(unsafe) public static var sites: [String] = []

    /// (table, host column) in Chromium's Cookies file and Firefox's cookies.sqlite.
    static let tables: [String: [String]] = ["Cookies": ["cookies", "host_key"], "cookies.sqlite": ["moz_cookies", "host"]]

    /// "https://www.Google.com/mail" -> "google.com"; nil for text that isn't a site name. A leading "www." is dropped.
    public static func normalize(_ text: String) -> String? {
        var s = text.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if s.isEmpty { return nil }
        if let range = s.range(of: "://") { s = String(s[range.upperBound...]) }
        if let end = s.firstIndex(where: { "/?#:".contains($0) }) { s = String(s[..<end]) }
        s = s.trimmingCharacters(in: CharacterSet(charactersIn: "."))
        if s.hasPrefix("www.") { s = String(s.dropFirst(4)) }
        let ok = s.unicodeScalars.allSatisfy { ($0.isASCII && CharacterSet.alphanumerics.contains($0)) || $0 == "." || $0 == "-" }
        return s.isEmpty || !s.contains(".") || !ok ? nil : s
    }

    /// True when a cookie for host (".mail.google.com") belongs to a kept site.
    public static func keeps(_ host: String, _ sites: [String]) -> Bool {
        var h = host.trimmingCharacters(in: .whitespaces).lowercased()
        while h.hasPrefix(".") { h.removeFirst() }
        return sites.contains { h == $0 || h.hasSuffix("." + $0) }
    }

    /// The saved list cleaned up: valid sites only, each once, A to Z.
    public static func clean(_ list: [String]) -> [String] {
        Array(Set(list.compactMap(normalize))).sorted()
    }

    public static func isCookieFile(_ path: String) -> Bool { tables[(path as NSString).lastPathComponent] != nil }

    /// (gone, kept) cookies in the given files; with remove, deletes the gone ones in one transaction per file. nil when a file
    /// can't be read or changed (the browser is open).
    public static func counts(_ files: [String], keep: [String], remove: Bool = false) -> (gone: Int, kept: Int)? {
        #if canImport(SQLite3)
        var gone = 0, kept = 0
        for path in files {
            guard let names = tables[(path as NSString).lastPathComponent] else { continue }
            let table = names[0], column = names[1]
            var db: OpaquePointer?
            guard sqlite3_open_v2(path, &db, SQLITE_OPEN_READWRITE, nil) == SQLITE_OK, let db else { sqlite3_close(db); return nil }
            defer { sqlite3_close(db) }
            sqlite3_busy_timeout(db, 2000)
            var statement: OpaquePointer?
            guard sqlite3_prepare_v2(db, "SELECT rowid, \(column) FROM \(table)", -1, &statement, nil) == SQLITE_OK else {
                sqlite3_finalize(statement)
                continue   // no cookie table in this file
            }
            var drop: [Int64] = []
            var result = sqlite3_step(statement)
            while result == SQLITE_ROW {
                let host = sqlite3_column_text(statement, 1).map { String(cString: $0) } ?? ""
                if keeps(host, keep) { kept += 1 } else { drop.append(sqlite3_column_int64(statement, 0)) }
                result = sqlite3_step(statement)
            }
            sqlite3_finalize(statement)
            if result != SQLITE_DONE { return nil }
            gone += drop.count
            guard remove, !drop.isEmpty else { continue }
            guard sqlite3_exec(db, "BEGIN IMMEDIATE", nil, nil, nil) == SQLITE_OK else { return nil }
            var ok = true
            var start = 0
            while ok && start < drop.count {
                let chunk = drop[start..<min(start + 500, drop.count)].map(String.init).joined(separator: ",")
                ok = sqlite3_exec(db, "DELETE FROM \(table) WHERE rowid IN (\(chunk))", nil, nil, nil) == SQLITE_OK
                start += 500
            }
            if !ok || sqlite3_exec(db, "COMMIT", nil, nil, nil) != SQLITE_OK {
                sqlite3_exec(db, "ROLLBACK", nil, nil, nil)
                return nil
            }
        }
        return (gone, kept)
        #else
        return nil
        #endif
    }
}
