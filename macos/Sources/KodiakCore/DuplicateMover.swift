import Foundation

/// Duplicate Finder's Remove To A Folder (missing-settings audit, Ted 2026-12-19, as Windows and Linux): the extra copies move
/// into a folder the person picks instead of the Trash. Each removal gets its own folder "Duplicates YYYY-MM-DD HHMMSS" with
/// the files under their old folders (so nothing clashes), "Duplicate Report.csv" (the copy that stayed, where each copy was
/// and where it is now) and moves.json, which Restore reads to put files back.
public enum DuplicateMover {
    public static let listName = "moves.json"
    public static let reportName = "Duplicate Report.csv"
    public static let batchPrefix = "Duplicates "

    public struct Move: Codable, Equatable, Sendable {
        public var source: String      // where the duplicate was
        public var target: String      // where it is now
        public var kept: String        // the identical copy that stayed
        public var size: Int64
        public var hash: String
        public var restored = ""       // when it was put back, empty while it's still in the folder
    }

    public struct Batch: Codable, Equatable, Sendable {
        public var moved: String
        public var moves: [Move]
        public var folder = ""         // wherever the list was read from (not saved)
        enum CodingKeys: String, CodingKey { case moved, moves }
    }

    static func stamp(_ date: Date, _ format: String) -> String {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = format
        return formatter.string(from: date)
    }

    /// Where a file goes inside a batch: /Users/ted/a.txt becomes <batch>/Users/ted/a.txt.
    public static func place(_ batch: String, _ path: String) -> String { batch + "/" + String(path.drop { $0 == "/" }) }

    /// The copy that stayed in each group, for the report: the first one not being moved.
    public static func keptCopies(_ groups: [DuplicateGroup], moving: Set<String>) -> [String: (kept: String, hash: String)] {
        var found: [String: (kept: String, hash: String)] = [:]
        for group in groups {
            let kept = group.files.first { !moving.contains($0.path) }?.path ?? ""
            for file in group.files where moving.contains(file.path) { found[file.path] = (kept, group.digest) }
        }
        return found
    }

    /// Moves each file into a new batch in target and writes the report and list, even when some can't be moved.
    public static func move(_ files: [FoundFile], to target: String, kept: [String: (kept: String, hash: String)],
                            now: Date = Date()) -> (batch: Batch, failed: [String: String]) {
        let fm = FileManager.default
        var folder = target + "/" + batchPrefix + stamp(now, "yyyy-MM-dd HHmmss")
        let base = folder
        var number = 2
        while fm.fileExists(atPath: folder) { folder = "\(base) (\(number))"; number += 1 }
        try? fm.createDirectory(atPath: folder, withIntermediateDirectories: true)
        var batch = Batch(moved: stamp(now, "yyyy-MM-dd HH:mm:ss"), moves: [], folder: folder)
        var failed: [String: String] = [:]
        for file in files {
            guard let info = FS.info(file.path), info.kind == .file else { failed[file.path] = "It's no longer there."; continue }
            if info.size != file.size { failed[file.path] = "It changed since the search."; continue }
            let to = place(folder, file.path)
            do {
                try fm.createDirectory(atPath: (to as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
                try fm.moveItem(atPath: file.path, toPath: to)
            } catch {
                failed[file.path] = error.localizedDescription
                continue
            }
            let k = kept[file.path]
            batch.moves.append(Move(source: file.path, target: to, kept: k?.kept ?? "", size: file.size, hash: k?.hash ?? ""))
        }
        save(batch)
        return (batch, failed)
    }

    /// Every batch in target, newest first. Folders without a readable list are left out.
    public static func batches(in target: String) -> [Batch] {
        let names = ((try? FileManager.default.contentsOfDirectory(atPath: target)) ?? []).filter { $0.hasPrefix(batchPrefix) }
        var found: [Batch] = []
        for name in names {
            let folder = target + "/" + name
            guard let data = FileManager.default.contents(atPath: folder + "/" + listName),
                  var batch = try? JSONDecoder().decode(Batch.self, from: data) else { continue }
            batch.folder = folder
            found.append(batch)
        }
        return found.sorted { $0.moved > $1.moved }
    }

    /// Puts every copy in a batch back where it was. Returns (restored, why each other one couldn't be).
    public static func restore(_ batch: Batch, now: Date = Date()) -> (restored: Int, failed: [String: String]) {
        let fm = FileManager.default
        var batch = batch
        var count = 0
        var failed: [String: String] = [:]
        for index in batch.moves.indices where batch.moves[index].restored.isEmpty {
            let m = batch.moves[index]
            if !fm.fileExists(atPath: m.target) { failed[m.source] = "It's no longer in the duplicates folder."; continue }
            if fm.fileExists(atPath: m.source) { failed[m.source] = "Another file is already at its old place."; continue }
            do {
                try fm.createDirectory(atPath: (m.source as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
                try fm.moveItem(atPath: m.target, toPath: m.source)
            } catch {
                failed[m.source] = error.localizedDescription
                continue
            }
            batch.moves[index].restored = stamp(now, "yyyy-MM-dd HH:mm:ss")
            count += 1
        }
        save(batch)
        return (count, failed)
    }

    public static func save(_ batch: Batch) {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        if let data = try? encoder.encode(batch) {
            try? data.write(to: URL(fileURLWithPath: batch.folder + "/" + listName), options: .atomic)
        }
        try? report(batch).write(toFile: batch.folder + "/" + reportName, atomically: true, encoding: .utf8)
    }

    /// One row per moved copy: the copy that was kept, where it was and where it is now.
    public static func report(_ batch: Batch) -> String {
        func cell(_ text: String) -> String {
            text.contains(",") || text.contains("\"") || text.contains("\n") ? "\"" + text.replacingOccurrences(of: "\"", with: "\"\"") + "\"" : text
        }
        var lines = ["Status,Kept Copy (Original),Duplicate Was At,Duplicate Is Now At,Size (Bytes),SHA-256,Moved,Restored"]
        for m in batch.moves.sorted(by: { ($0.kept.lowercased(), $0.source.lowercased()) < ($1.kept.lowercased(), $1.source.lowercased()) }) {
            lines.append([m.restored.isEmpty ? "Moved" : "Restored", m.kept, m.source, m.restored.isEmpty ? m.target : m.source,
                          String(m.size), m.hash, batch.moved, m.restored].map(cell).joined(separator: ","))
        }
        return lines.joined(separator: "\n") + "\n"
    }
}
