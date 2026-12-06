import Foundation

/// Programs (Ted, 2026-12-06; the Windows and Linux editions' Programs page): the apps in /Applications and ~/Applications, with
/// Uninstall (the app goes to the Trash), the files it left in your Library (also to the Trash, after you see them) and a
/// History that can put an uninstalled app back from the Trash. Apple's own apps and anything in /System are never removed.
public struct MacApp: Identifiable, Hashable, Sendable {
    public var name: String
    public var path: String
    public var bundleID: String
    public var version: String
    public var installed: Double          // the app's modified time
    public var fromAppStore: Bool
    public var id: String { path }

    /// Apple's own apps (Safari, Mail and the rest) come with macOS and stay.
    public var isApple: Bool { path.hasPrefix("/System/") || bundleID.hasPrefix("com.apple.") }
    public var canRemove: Bool { !isApple }
    public var source: String { isApple ? "Apple" : fromAppStore ? "App Store" : "Downloaded" }
}

public struct Leftover: Identifiable, Hashable, Sendable {
    public var path: String
    public var size: Int64
    public var app: String
    public var id: String { path }
}

public enum Programs {
    /// Where apps live: the Applications folders, and Utilities inside them.
    public static func appFolders() -> [String] {
        ["/Applications", "/Applications/Utilities", Paths.home + "/Applications"]
    }

    /// One app's details from its Info.plist; nil when it isn't an app bundle.
    public static func read(_ path: String) -> MacApp? {
        guard path.hasSuffix(".app"), FS.info(path)?.kind == .directory else { return nil }
        let plist = path + "/Contents/Info.plist"
        var info: [String: Any] = [:]
        if let data = FileManager.default.contents(atPath: plist),
           let parsed = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any] {
            info = parsed
        }
        // Finder shows the bundle's file name, so that's the name (CFBundleName is often cut short).
        let name = ((path as NSString).lastPathComponent as NSString).deletingPathExtension
        let version = (info["CFBundleShortVersionString"] as? String) ?? (info["CFBundleVersion"] as? String) ?? ""
        let receipt = FileManager.default.fileExists(atPath: path + "/Contents/_MASReceipt/receipt")
        return MacApp(name: name, path: path, bundleID: info["CFBundleIdentifier"] as? String ?? "",
                      version: version, installed: FS.info(path)?.modified ?? 0, fromAppStore: receipt)
    }

    /// Every app in the Applications folders, A to Z.
    public static func scan(folders: [String]? = nil) -> [MacApp] {
        var apps: [MacApp] = []
        var seen = Set<String>()
        for folder in folders ?? appFolders() {
            guard let names = try? FileManager.default.contentsOfDirectory(atPath: folder) else { continue }
            for name in names where name.hasSuffix(".app") {
                let path = folder + "/" + name
                if seen.insert(Paths.real(path)).inserted, let app = read(path) { apps.append(app) }
            }
        }
        return apps.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }

    /// Bytes in a folder (links not followed).
    public static func size(_ path: String) -> Int64 {
        guard let info = FS.info(path) else { return 0 }
        if info.kind != .directory { return info.size }
        var total: Int64 = 0
        if let walker = FileManager.default.enumerator(atPath: path) {
            for case let name as String in walker {
                if let item = FS.info(path + "/" + name), item.kind == .file { total += item.size }
            }
        }
        return total
    }

    /// The places in ~/Library an app keeps its files, named by its bundle ID or its name.
    static func candidates(_ app: MacApp) -> [String] {
        let lib = Paths.home + "/Library"
        var list: [String] = []
        let id = app.bundleID
        if !id.isEmpty {
            list += ["Application Support/\(id)", "Caches/\(id)", "Preferences/\(id).plist", "Containers/\(id)",
                     "Saved Application State/\(id).savedState", "Logs/\(id)", "HTTPStorages/\(id)", "HTTPStorages/\(id).binarycookies",
                     "WebKit/\(id)", "Cookies/\(id).binarycookies", "Application Scripts/\(id)"].map { lib + "/" + $0 }
        }
        let name = app.name.trimmingCharacters(in: .whitespaces)
        if name.count >= 3 && !name.contains("/") {
            list += ["Application Support/\(name)", "Caches/\(name)", "Logs/\(name)"].map { lib + "/" + $0 }
        }
        return list
    }

    /// What the removed apps left in your Library, skipping anything an app that's still here uses too.
    public static func leftovers(removed: [MacApp], remaining: [MacApp]) -> [Leftover] {
        let kept = Set(remaining.flatMap(candidates))
        var found: [Leftover] = []
        var seen = Set<String>()
        for app in removed where !app.isApple {
            for path in candidates(app) where !kept.contains(path) && seen.insert(path).inserted {
                guard let info = FS.info(path), info.kind != .link else { continue }
                found.append(Leftover(path: path, size: size(path), app: app.name))
            }
        }
        return found.sorted { $0.path.lowercased() < $1.path.lowercased() }
    }

    // MARK: Trash and History

    /// Moves a path to the Trash; returns where it went in the Trash, or an error.
    public static func trash(_ path: String) -> Result<String, TrashError> {
        #if canImport(Darwin)
        var resulting: NSURL?
        do {
            try FileManager.default.trashItem(at: URL(fileURLWithPath: path), resultingItemURL: &resulting)
            return .success(resulting?.path ?? "")
        } catch {
            let owner = FS.info(path)?.owner
            return .failure(TrashError(owner != nil && owner != FS.userID
                ? "It belongs to the system or another user. Drag it to the Trash in Finder, which asks for your password."
                : "macOS wouldn't move it to the Trash."))
        }
        #else
        return .failure(TrashError("The Trash needs a Mac."))
        #endif
    }

    public struct TrashError: Error, Sendable {
        public var message: String
        public init(_ message: String) { self.message = message }
    }

    public struct HistoryEntry: Codable, Identifiable, Equatable, Sendable {
        public var id: String
        public var name: String
        public var bundleID: String
        public var version: String
        public var date: Double
        public var path: String           // where the app was
        public var trashedAt: String      // where it went in the Trash
        public var restored = false
    }

    public static var historyFile: String { Paths.backups + "/Programs History/history.json" }

    public static func history() -> [HistoryEntry] {
        guard let data = FileManager.default.contents(atPath: historyFile),
              let entries = try? JSONDecoder().decode([HistoryEntry].self, from: data) else { return [] }
        return entries.sorted { $0.date > $1.date }
    }

    static func save(_ entries: [HistoryEntry]) {
        try? FileManager.default.createDirectory(atPath: (historyFile as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        if let data = try? JSONEncoder().encode(entries) { FileManager.default.createFile(atPath: historyFile, contents: data) }
    }

    public static func record(_ app: MacApp, trashedAt: String, now: Date = Date()) {
        var entries = history()
        entries.append(HistoryEntry(id: UUID().uuidString, name: app.name, bundleID: app.bundleID, version: app.version,
                                    date: now.timeIntervalSince1970, path: app.path, trashedAt: trashedAt))
        save(entries)
    }

    /// Uninstalls apps: each goes to the Trash and into History. Returns {path: reason} for the ones that stayed.
    public static func uninstall(_ apps: [MacApp]) -> [String: String] {
        var failed: [String: String] = [:]
        for app in apps {
            guard app.canRemove else { failed[app.path] = "Apple's own apps come with macOS and stay."; continue }
            switch trash(app.path) {
            case .success(let where_): record(app, trashedAt: where_)
            case .failure(let error): failed[app.path] = error.message
            }
        }
        return failed
    }

    /// Puts an uninstalled app back where it was, if it's still in the Trash. nil when it worked, else why not.
    public static func putBack(_ entry: HistoryEntry) -> String? {
        let fm = FileManager.default
        if fm.fileExists(atPath: entry.path) { return "There's already an app at \(Paths.display(entry.path))." }
        guard !entry.trashedAt.isEmpty, fm.fileExists(atPath: entry.trashedAt) else {
            return "It isn't in the Trash any more. Download \(entry.name) again from its maker or the App Store."
        }
        do {
            try fm.moveItem(atPath: entry.trashedAt, toPath: entry.path)
        } catch {
            return "macOS wouldn't move it back. Open the Trash, right-click \(entry.name) and choose Put Back."
        }
        var entries = history()
        if let index = entries.firstIndex(where: { $0.id == entry.id }) { entries[index].restored = true }
        save(entries)
        return nil
    }
}
