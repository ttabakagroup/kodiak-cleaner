import Foundation

// The missing-settings audit (Ted 2026-12-19, as Windows 0.9.78 and Linux 0.8.52): Your Own Folders, Keep Recent Files For and
// Keep Recent Trash Files, Keep Backups For, moving the data folder, How Often to Check, remembered tool choices and sorts,
// Task Manager's Update Speed and Large Files' Show Up To.

/// A folder the person added under Settings > Cleaning > Your Own Folders > Also Clean, with an optional file pattern.
public struct OwnFolder: Codable, Hashable {
    public var path: String
    public var pattern: String
    public init(path: String, pattern: String = "*") { self.path = path; self.pattern = pattern }
}

/// Your Own Folders: Also Clean folders are each their own Cleaner item (group "Your Own Folders", ticked when added); nothing
/// in a Never Clean folder is ever deleted by any item. AppModel and the headless runs set the lists from the settings.
public enum OwnFolders {
    public static let group = "Your Own Folders"
    public static let idPrefix = "own."
    nonisolated(unsafe) public static var alsoClean: [OwnFolder] = []
    nonisolated(unsafe) public static var neverClean: [String] = []

    public static func isAll(_ pattern: String) -> Bool {
        let p = pattern.trimmingCharacters(in: .whitespaces)
        return p.isEmpty || p == "*" || p == "*.*"
    }

    public static func normalize(_ path: String) -> String {
        let trimmed = Paths.expandTilde(path.trimmingCharacters(in: .whitespaces))
        let standard = (trimmed as NSString).standardizingPath
        return standard.count > 1 && standard.hasSuffix("/") ? String(standard.dropLast()) : standard
    }

    /// Stable for the same folder and pattern, so its tick is remembered.
    public static func id(_ folder: OwnFolder) -> String {
        let key = "\(normalize(folder.path))|\(isAll(folder.pattern) ? "*" : folder.pattern.trimmingCharacters(in: .whitespaces))"
        var hash: UInt32 = 2166136261
        for byte in key.utf8 { hash ^= UInt32(byte); hash = hash &* 16777619 }
        return idPrefix + String(format: "%08x", hash)
    }

    public static func name(_ folder: OwnFolder) -> String {
        let full = normalize(folder.path)
        let base = (full as NSString).lastPathComponent
        let shown = base.isEmpty ? full : base
        return isAll(folder.pattern) ? shown : "\(shown) (\(folder.pattern.trimmingCharacters(in: .whitespaces)))"
    }

    public static func shownPattern(_ pattern: String) -> String { isAll(pattern) ? "Every file" : pattern.trimmingCharacters(in: .whitespaces) }

    static func inside(_ path: String, _ folder: String) -> Bool {
        let f = folder.count > 1 && folder.hasSuffix("/") ? String(folder.dropLast()) : folder
        return path == f || path.hasPrefix(f == "/" ? "/" : f + "/")
    }

    /// True when path is a Never Clean folder or inside one.
    public static func isProtected(_ path: String, _ never: [String]? = nil) -> Bool {
        let list = never ?? neverClean
        guard !list.isEmpty else { return false }
        let real = Paths.real(path)
        return list.contains { keep in
            let k = normalize(keep)
            return inside(path, k) || inside(real, Paths.real(k))
        }
    }

    /// Why a folder can't be added to Also Clean, or "" when it can. It must be inside the home folder (as every Cleaner item)
    /// and never the home folder's own standard folders or Kodiak Cleaner's own files.
    public static func refusal(_ path: String) -> String {
        guard Paths.expandTilde(path.trimmingCharacters(in: .whitespaces)).hasPrefix("/") else { return "That isn't a full folder path." }
        let full = Paths.real(normalize(path)), home = Paths.real(Paths.home)
        if full == home || !inside(full, home) { return "Pick a folder inside your home folder." }
        // Already inside the home folder, so the system-folder check isn't needed (and a test home under /private would trip it).
        let why = FileShredder.refusal(full, system: false)
        return why.replacingOccurrences(of: "shredded", with: "cleaned")
            .replacingOccurrences(of: "Use Drive Wiper.", with: "").trimmingCharacters(in: .whitespaces)
    }

    public static func neverRefusal(_ path: String) -> String {
        Paths.expandTilde(path.trimmingCharacters(in: .whitespaces)).hasPrefix("/") ? "" : "That isn't a full folder path."
    }

    public static func matches(_ name: String, _ pattern: String) -> Bool {
        isAll(pattern) || Glob.matches(pattern.trimmingCharacters(in: .whitespaces).lowercased(), name.lowercased())
    }

    /// One Cleaner item per Also Clean folder, A to Z by name.
    public static func targets(_ folders: [OwnFolder]? = nil) -> [CleanTarget] {
        (folders ?? alsoClean).filter { refusal($0.path).isEmpty }.map { folder in
            let full = normalize(folder.path)
            let which = isAll(folder.pattern) ? "." : " matching \(folder.pattern.trimmingCharacters(in: .whitespaces))."
            return CleanTarget(id: id(folder), group: group, name: name(folder),
                               description: "Every file in \(Paths.display(full)) and its subfolders\(which) You added this folder under Settings > Cleaning > Your Own Folders.",
                               patterns: [full], enabledByDefault: true,
                               filePattern: isAll(folder.pattern) ? "" : folder.pattern.trimmingCharacters(in: .whitespaces))
        }.sorted { $0.name.lowercased() < $1.name.lowercased() }
    }

    /// Adds without duplicates (the same folder and pattern once).
    public static func adding(_ folder: OwnFolder, to list: [OwnFolder]) -> [OwnFolder] {
        list.contains { id($0) == id(folder) } ? list : list + [folder]
    }
}

/// Keep Recent Files For (1 Day, 1 Week or 1 Month) and Keep Recent Trash Files. The Cleaner reads `days` and `keepTrash`.
public enum KeepRecent {
    public static let choices = [1, 7, 30]
    nonisolated(unsafe) public static var days = 1
    nonisolated(unsafe) public static var keepTrash = false
    public static func normalize(_ days: Int) -> Int { choices.contains(days) ? days : 1 }
    public static func label(_ days: Int) -> String { days == 1 ? "1 Day" : days == 7 ? "1 Week" : days == 30 ? "1 Month" : "\(days) Days" }

    /// Names of the items in the Trash folder put there less than `seconds` ago (macOS notes when each item was added).
    public static func recentTrash(_ trash: String, seconds: Double, now: Double = Date().timeIntervalSince1970) -> Set<String> {
        var kept = Set<String>()
        guard let names = try? FileManager.default.contentsOfDirectory(atPath: trash) else { return kept }
        for name in names {
            let url = URL(fileURLWithPath: trash + "/" + name)
            let values = try? url.resourceValues(forKeys: [.addedToDirectoryDateKey, .attributeModificationDateKey])
            guard let added = values?.addedToDirectoryDate ?? values?.attributeModificationDate else { continue }
            if now - added.timeIntervalSince1970 < seconds { kept.insert(name) }
        }
        return kept
    }
}

/// Keep Backups For: 0 = Forever (the default), 30, 90 or 365 days.
public enum BackupRetention {
    public static let choices = [0, 30, 90, 365]
    public static let forever = 0
    public static func normalize(_ days: Int) -> Int { choices.contains(days) ? days : forever }
    public static func label(_ days: Int) -> String { days == 0 ? "Forever" : days == 365 ? "1 Year" : "\(days) Days" }

    /// Deletes files under folder last changed more than `days` days ago, except the newest file in each folder. Links are
    /// never followed. Returns how many were deleted.
    @discardableResult
    public static func prune(_ folder: String, days: Int, now: Double = Date().timeIntervalSince1970) -> Int {
        let days = normalize(days)
        guard days != forever else { return 0 }
        let cutoff = now - Double(days) * 86400
        var gone = 0
        var pending = [folder]
        while let dir = pending.popLast() {
            var denied = false
            guard let names = FS.list(dir, denied: &denied) else { continue }
            var files: [(Double, String)] = []
            for name in names {
                let path = dir + "/" + name
                guard let info = FS.info(path) else { continue }
                if info.kind == .directory { pending.append(path) } else if info.kind == .file { files.append((info.modified, path)) }
            }
            guard let newest = files.max(by: { $0.0 < $1.0 })?.1 else { continue }
            for (modified, path) in files where path != newest && modified < cutoff {
                if FS.remove(path) { gone += 1 }
            }
        }
        return gone
    }
}

/// Where They're Kept: moving Kodiak Cleaner's backups, logs and reports to another folder.
public enum DataFolder {
    public static func moveRefusal(from current: String, to target: String) -> String {
        guard target.hasPrefix("/") else { return "That isn't a full folder path." }
        let cur = Paths.real(current), new = Paths.real(target)
        if new == cur { return "That's where they're kept now." }
        if new.hasPrefix(cur + "/") { return "Pick a folder outside the one they're in now." }
        if new.split(separator: "/").count < 2 { return "Pick a folder at least two levels down." }
        let parent = (new as NSString).deletingLastPathComponent
        if !FileManager.default.isWritableFile(atPath: parent) { return "Kodiak Cleaner can't write in that folder." }
        return ""
    }

    /// Moves every file from source into target, never overwriting one already there. Only the data folders move: settings,
    /// schedules and the like stay in Application Support. Returns (moved, stayed).
    public static func moveAll(from source: String, to target: String, only: [String]? = nil) -> (moved: Int, stayed: Int) {
        let fm = FileManager.default
        try? fm.createDirectory(atPath: target, withIntermediateDirectories: true)
        var moved = 0, stayed = 0
        let tops = only ?? ((try? fm.contentsOfDirectory(atPath: source)) ?? [])
        for top in tops {
            let from = source + "/" + top
            guard fm.fileExists(atPath: from) else { continue }
            guard let walker = fm.enumerator(atPath: from) else { continue }
            var files: [String] = []
            if FS.info(from)?.kind == .file { files = [""] }
            while let rel = walker.nextObject() as? String {
                if FS.info(from + "/" + rel)?.kind == .file { files.append(rel) }
            }
            for rel in files {
                let src = rel.isEmpty ? from : from + "/" + rel
                let dst = rel.isEmpty ? target + "/" + top : target + "/" + top + "/" + rel
                if fm.fileExists(atPath: dst) { stayed += 1; continue }
                try? fm.createDirectory(atPath: (dst as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
                if (try? fm.moveItem(atPath: src, toPath: dst)) != nil { moved += 1 } else { stayed += 1 }
            }
            // Folders left empty go (bottom first).
            if let left = fm.enumerator(atPath: from)?.allObjects as? [String] {
                for rel in left.sorted(by: { $0.count > $1.count }) { _ = rmdir(from + "/" + rel) }   // only empty folders go
            }
            _ = rmdir(from)
        }
        return (moved, stayed)
    }
}

/// How Often to Check (as Windows' UpdateSchedule): seconds between automatic checks; 0 = each time Kodiak Cleaner starts.
public enum UpdateEvery {
    public static let choices: [(String, String, Double)] = [
        ("startup", "On Startup", 0), ("hour", "Every Hour", 3600), ("4hours", "Every 4 Hours", 4 * 3600), ("daily", "Daily", 86400),
        ("3days", "Every 3 Days", 3 * 86400), ("weekly", "Weekly", 7 * 86400), ("twice-monthly", "Twice a Month", 15 * 86400),
        ("monthly", "Monthly", 30 * 86400)]
    public static func normalize(_ key: String) -> String { choices.contains { $0.0 == key } ? key : "daily" }
    public static func seconds(_ key: String) -> Double { choices.first { $0.0 == normalize(key) }?.2 ?? 86400 }

    /// Due when automatic checks are on and the chosen time has passed; On Startup only at start.
    public static func isDue(enabled: Bool, every: String, lastCheck: Double, atStart: Bool, now: Double = Date().timeIntervalSince1970) -> Bool {
        guard enabled else { return false }
        let wait = seconds(every)
        return wait == 0 ? atStart : now - lastCheck >= wait
    }
}

/// Task Manager's Update Speed, the same four choices as Windows and Linux (Ted 2026-12-20): the page ticks every second and reads
/// one tick in this many (1 = every second, 2 = every 2 seconds, 6 = every 6 seconds, 0 = paused).
public enum UpdateSpeed {
    public static let choices: [(String, String, Int)] = [("fast", "Every Second", 1), ("normal", "Every 2 Seconds", 2), ("slow", "Every 6 Seconds", 6), ("paused", "Paused", 0)]
    public static func normalize(_ key: String) -> String { choices.contains { $0.0 == key } ? key : "normal" }
    public static func oneIn(_ key: String) -> Int { choices.first { $0.0 == normalize(key) }?.2 ?? 1 }
}

/// Large Files' Show Up To.
public enum LargeFileLimits {
    public static let choices = [500, 1000, 5000]
    public static func normalize(_ value: Int) -> Int { choices.contains(value) ? value : 1000 }
}
