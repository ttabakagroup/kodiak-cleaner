import Foundation

/// Cleaning Reports (Ted, 2026-12-05 on Windows; Mac and Linux 2026-12-15): a window of the Cleaner listing every cleaning,
/// from the Cleaner page, Scheduled Cleaning, Clean When You Sign In and the command line, newest first: when it ran, where it
/// was started, what it freed, how that compares with usual and the result; below, what the chosen cleaning removed item by
/// item, or how two cleanings differ. Read from Cleaning Records/records.jsonl (`BigCleaning`). No UI here.
public enum CleaningReports {
    public struct Row: Identifiable, Equatable, Sendable {
        public var record: BigCleaning.Record
        public var label: String
        public var muchMore: Bool
        public var id: String { record.started }
    }

    public struct Change: Equatable, Sendable {
        public var group, name: String
        public var earlier, now: Int64
    }

    static let input: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd'T'HH:mm:ss"
        return f
    }()

    public static func whenText(_ started: String) -> String {
        guard let date = input.date(from: String(started.prefix(19))) else { return started }
        let f = DateFormatter()
        f.dateFormat = "MMM d, yyyy, h:mm a"
        return f.string(from: date)
    }

    public static func sourceText(_ r: BigCleaning.Record) -> String { (r.source ?? "").isEmpty ? "Cleaner Page" : r.source! }
    public static func failed(_ i: BigCleaning.Item) -> Bool { !(i.result ?? "").isEmpty && i.result != "Cleaned" }
    public static func hasProblems(_ r: BigCleaning.Record) -> Bool { r.items.contains(where: failed) }
    public static func resultText(_ r: BigCleaning.Record) -> String {
        hasProblems(r) ? "Finished With Problems" : r.bytes == 0 ? "Nothing to Remove" : "Cleaned"
    }
    public static func freedText(_ r: BigCleaning.Record) -> String { r.bytes == 0 ? "Nothing" : Bytes.format(r.bytes) }
    public static func itemResult(_ i: BigCleaning.Item) -> String { (i.result ?? "").isEmpty ? "Cleaned" : i.result! }

    /// Newest first; each compared with the median of the cleanings before it.
    public static func rows(_ records: [BigCleaning.Record]) -> [Row] {
        records.map { r in
            let usual = BigCleaning.usual(records, before: r.started)
            let counts = r.bytes > 0
            return Row(record: r, label: counts ? BigCleaning.label(r.bytes, usual) : "",
                       muchMore: counts && BigCleaning.level(r.bytes, usual) == .muchMore)
        }.sorted { $0.record.started > $1.record.started }
    }

    public static func items(_ r: BigCleaning.Record) -> [BigCleaning.Item] {
        r.items.sorted { $0.bytes != $1.bytes ? $0.bytes > $1.bytes : ($0.group + " " + $0.name).lowercased() < ($1.group + " " + $1.name).lowercased() }
    }

    /// Item by item changes between two cleanings, biggest change first; unchanged items left out.
    public static func changes(_ earlier: BigCleaning.Record, _ now: BigCleaning.Record) -> [Change] {
        func totals(_ r: BigCleaning.Record) -> [String: (String, String, Int64)] {
            var out: [String: (String, String, Int64)] = [:]
            for i in r.items { let k = i.group + "\u{1}" + i.name; out[k] = (i.group, i.name, (out[k]?.2 ?? 0) + i.bytes) }
            return out
        }
        let a = totals(earlier), b = totals(now)
        return Set(a.keys).union(b.keys).compactMap { k -> Change? in
            let (g, n, _) = a[k] ?? b[k]!
            let c = Change(group: g, name: n, earlier: a[k]?.2 ?? 0, now: b[k]?.2 ?? 0)
            return c.earlier == c.now ? nil : c
        }.sorted { abs($0.now - $0.earlier) != abs($1.now - $1.earlier) ? abs($0.now - $0.earlier) > abs($1.now - $1.earlier) : $0.name.lowercased() < $1.name.lowercased() }
    }

    /// (earlier, changes): the other highlighted cleaning, or the one before this one.
    public static func compare(_ records: [BigCleaning.Record], _ chosen: BigCleaning.Record, other: BigCleaning.Record? = nil) -> (BigCleaning.Record?, [Change]) {
        var later = chosen
        var before = other ?? records.filter { $0.started < chosen.started }.max { $0.started < $1.started }
        if let e = before, e.started > later.started { before = later; later = e }
        guard let first = before else { return (nil, []) }
        return (first, changes(first, later))
    }

    public static func changeText(_ earlier: Int64, _ now: Int64) -> String { (now > earlier ? "+" : "-") + Bytes.format(abs(now - earlier)) }

    public static func summary(_ records: [BigCleaning.Record]) -> String {
        records.isEmpty ? "" : "\(records.count) cleaning\(records.count == 1 ? "" : "s"), \(Bytes.format(records.reduce(0) { $0 + $1.bytes })) freed in all."
    }
}
