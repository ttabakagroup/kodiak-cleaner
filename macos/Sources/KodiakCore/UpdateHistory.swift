import Foundation

/// Update History (the Windows edition's, same idea as Linux's core/update_history.py): every macOS update, App Store app
/// and installer package this Mac installed, newest first, from macOS's own record (/Library/Receipts/InstallHistory.plist).
/// Read-only; it needs no administrator.
public struct UpdateEntry: Identifiable, Hashable, Sendable {
    public var date: Date
    public var name: String
    public var version: String
    public var source: String          // "macOS Update", "App Store" or "Installer"
    public var packages: [String]
    public var id: String { "\(date.timeIntervalSince1970)|\(name)|\(version)" }
}

public enum UpdateHistory {
    public static let path = "/Library/Receipts/InstallHistory.plist"
    public static let sources = ["App Store", "Installer", "macOS Update"]   // A to Z

    static func source(_ process: String) -> String {
        switch process.lowercased() {
        case "softwareupdated", "software update", "macos installer": return "macOS Update"
        case "appstoreagent", "storedownloadd", "app store", "appstored": return "App Store"
        default: return "Installer"
        }
    }

    public static func parse(_ data: Data) -> [UpdateEntry] {
        guard let list = (try? PropertyListSerialization.propertyList(from: data, format: nil)) as? [[String: Any]] else { return [] }
        return list.compactMap { item in
            guard let date = item["date"] as? Date, let name = item["displayName"] as? String, !name.isEmpty else { return nil }
            return UpdateEntry(date: date, name: name, version: item["displayVersion"] as? String ?? "",
                               source: source(item["processName"] as? String ?? ""), packages: item["packageIdentifiers"] as? [String] ?? [])
        }
        .sorted { $0.date != $1.date ? $0.date > $1.date : $0.name < $1.name }
    }

    public static func read(_ file: String = path) -> [UpdateEntry] {
        FileManager.default.contents(atPath: file).map(parse) ?? []
    }

    public static func matches(_ e: UpdateEntry, query: String, source: String? = nil, since: Date? = nil) -> Bool {
        if let source, e.source != source { return false }
        if let since, e.date < since { return false }
        let q = query.trimmingCharacters(in: .whitespaces).lowercased()
        return q.isEmpty || "\(e.name) \(e.version) \(e.source) \(e.packages.joined(separator: " "))".lowercased().contains(q)
    }

    /// A CSV with a header; cells that start like a formula get a leading apostrophe (spreadsheets would run them).
    public static func csv(_ entries: [UpdateEntry]) -> String {
        func cell(_ text: String) -> String {
            var t = text
            if let first = t.first, "=+-@\t\r".contains(first) { t = "'" + t }
            return t.contains(where: { $0 == "," || $0 == "\"" || $0 == "\n" }) ? "\"" + t.replacingOccurrences(of: "\"", with: "\"\"") + "\"" : t
        }
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = "yyyy-MM-dd HH:mm"
        let lines = entries.map { [formatter.string(from: $0.date), cell($0.name), cell($0.version), $0.source].joined(separator: ",") }
        return (["When,Name,Version,Source"] + lines).joined(separator: "\n") + "\n"
    }
}
