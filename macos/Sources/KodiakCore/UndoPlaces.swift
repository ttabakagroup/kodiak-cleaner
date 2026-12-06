import Foundation

/// Undo Center (Ted, 2026-12-06; the Windows edition's UndoPlaces, 0.9.43): one page that lists every way to undo what Kodiak
/// Cleaner changed, with how many backups each holds. These are the words; the app counts the files.
public enum UndoPlaces {
    /// "3 backups, newest 2 days ago.", "1 backup, newest today." or "Nothing saved yet."
    public static func describe(count: Int, newest: Date?, now: Date = Date(), noun: String = "backup") -> String {
        guard count > 0, let newest else { return "Nothing saved yet." }
        let calendar = Calendar.current
        let days = calendar.dateComponents([.day], from: calendar.startOfDay(for: newest), to: calendar.startOfDay(for: now)).day ?? 0
        let when = days <= 0 ? "today" : days == 1 ? "yesterday" : "\(days) days ago"
        let number = NumberFormatter.localizedString(from: NSNumber(value: count), number: .decimal)
        return "\(number) \(noun)\(count == 1 ? "" : "s"), newest \(when)."
    }

    /// (files, newest modified) under folder.
    public static func scan(_ folder: String) -> (Int, Date?) {
        var count = 0
        var newest: Double?
        if let walker = FileManager.default.enumerator(atPath: folder) {
            for case let name as String in walker {
                guard let info = FS.info(folder + "/" + name), info.kind == .file, !name.hasSuffix(".DS_Store") else { continue }
                count += 1
                newest = max(newest ?? 0, info.modified)
            }
        }
        return (count, newest.map { Date(timeIntervalSince1970: $0) })
    }

    public static func status(_ folder: String, noun: String = "backup") -> String {
        let (count, newest) = scan(folder)
        return describe(count: count, newest: newest, noun: noun)
    }
}
