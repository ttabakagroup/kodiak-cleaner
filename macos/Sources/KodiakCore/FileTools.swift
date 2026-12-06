import Foundation
#if canImport(CryptoKit)
import CryptoKit
#endif

/// The file tools (Ted, 2026-12-06, ported from the Linux edition's core/files.py, which follows the Windows tools): Disk
/// Analyzer, Duplicate Finder, Empty Folders and Large Files. Every scan stays on the chosen folder's drive, never follows
/// links, never goes inside app bundles and other packages for Empty Folders, and stops when `cancel` says so. Removals always
/// go to the Trash, never a permanent delete.
public struct FoundFile: Identifiable, Hashable, Sendable {
    public var path: String
    public var size: Int64
    public var modified: Double
    public var id: String { path }
    public var name: String { (path as NSString).lastPathComponent }
    public var folder: String { (path as NSString).deletingLastPathComponent }
    public init(path: String, size: Int64, modified: Double) {
        self.path = path
        self.size = size
        self.modified = modified
    }
}

public struct DiskEntry: Identifiable, Hashable, Sendable {
    public var name: String
    public var path: String
    public var isFolder: Bool
    public var size: Int64 = 0
    public var files = 0
    public var id: String { (isFolder ? "d:" : "f:") + path }
}

public struct DiskReport: Sendable {
    public var root: String
    public var total: Int64 = 0
    public var files = 0
    public var entries: [DiskEntry] = []      // largest first
    public var largest: [FoundFile] = []      // largest first
    public var unreadable = 0
}

public struct DuplicateGroup: Identifiable, Hashable, Sendable {
    public var size: Int64
    public var digest: String
    public var files: [FoundFile]             // newest first
    public var id: String { digest + ":" + (files.first?.path ?? "") }
    public var wasted: Int64 { size * Int64(max(0, files.count - 1)) }
}

public struct EmptyFolder: Identifiable, Hashable, Sendable {
    public var path: String
    public var nested = 0                     // empty folders inside it, which go with it
    public var id: String { path }
}

/// Anything with a flag the scan checks between files (the page's Stop button).
public final class ScanCancel: @unchecked Sendable {
    private let lock = NSLock()
    private var stopped = false
    public init() {}
    public var isSet: Bool { lock.lock(); defer { lock.unlock() }; return stopped }
    public func set() { lock.lock(); stopped = true; lock.unlock() }
}

public enum FileTools {
    public static let mb: Int64 = 1 << 20
    public static let gb: Int64 = 1 << 30
    public static let diskTopFiles = 100
    static let quickHashBytes = 64 * 1024
    static let chunk = 1 << 20

    /// Folders a scan never walks into.
    public static let skipRoots: Set<String> = ["/dev", "/System/Volumes", "/private/var/vm", "/.Spotlight-V100", "/.fseventsd",
                                                "/.DocumentRevisions-V100", "/.MobileBackups"]
    /// System folders Empty Folders never searches or offers (an empty folder there may be one a program needs).
    public static let systemDirs = ["/System", "/Library", "/Applications", "/bin", "/sbin", "/usr", "/private", "/etc", "/var",
                                    "/tmp", "/opt", "/cores", "/dev", "/Network"]
    /// Folders that look like files in Finder (apps, bundles, libraries): Empty Folders treats them as content.
    public static let packageExtensions: Set<String> = ["app", "appex", "bundle", "framework", "kext", "plugin", "photoslibrary",
                                                        "musiclibrary", "tvlibrary", "photolibrary", "xcodeproj", "xcworkspace",
                                                        "pkg", "mpkg", "lproj", "dSYM", "fcpbundle", "logicx", "band", "rtfd",
                                                        "pages", "numbers", "key", "sparsebundle", "playground", "xcarchive"]
    public static let userFolderNames = ["Applications", "Desktop", "Documents", "Downloads", "Library", "Movies", "Music",
                                         "Pictures", "Public", "Sites"]

    // MARK: Paths

    public static var home: String { Paths.home }

    static func within(_ path: String, _ parent: String) -> Bool {
        path == parent || path.hasPrefix(parent.trimmingSlash + "/")
    }

    /// The path without a trailing slash or "." and ".." parts (unlike standardizingPath, /private is kept).
    static func clean(_ path: String) -> String {
        var parts: [Substring] = []
        for part in path.split(separator: "/") where part != "." {
            if part == ".." { _ = parts.popLast() } else { parts.append(part) }
        }
        return "/" + parts.joined(separator: "/")
    }

    public static func isHidden(_ name: String) -> Bool { name.hasPrefix(".") }

    public static func isPackage(_ name: String) -> Bool {
        let ext = (name as NSString).pathExtension
        return !ext.isEmpty && packageExtensions.contains(ext)
    }

    /// Home and the person's own folders (Desktop, Documents, Downloads and so on): never offered as empty.
    public static func userDirs() -> Set<String> {
        Set([home] + userFolderNames.map { home + "/" + $0 })
    }

    /// True for system folders (and anything inside them) other than the home folder and other drives (/Volumes).
    public static func isSystemPath(_ path: String) -> Bool {
        let absolute = clean(path)
        for candidate in Set([absolute, Paths.real(absolute)]) {
            if within(candidate, home) || within(candidate, Paths.real(home)) || within(candidate, "/Volumes") { continue }
            if systemDirs.contains(where: { within(candidate, $0) }) { return true }
        }
        return false
    }

    /// True if the path, below home or below /, passes through a dot-folder, ~/Library or a package.
    static func hiddenPart(_ path: String) -> Bool {
        let absolute = clean(path)
        if within(absolute, home + "/Library") { return true }
        let rel = within(absolute, home) ? String(absolute.dropFirst(home.count)) : absolute
        return rel.split(separator: "/").contains { isHidden(String($0)) || isPackage(String($0)) }
    }

    /// Why Empty Folders won't search root, or nil when it can.
    public static func emptySearchProblem(_ root: String) -> String? {
        var isDir: ObjCBool = false
        if !FileManager.default.fileExists(atPath: root, isDirectory: &isDir) || !isDir.boolValue { return "That folder doesn't exist." }
        if isSystemPath(root) { return "Empty Folders doesn't search system folders, since programs may need the empty folders there." }
        if hiddenPart(root) { return "Empty Folders doesn't search hidden folders, your Library or app bundles, since programs keep their files there." }
        return nil
    }

    // MARK: Walking

    struct Entry {
        var name: String
        var path: String
        var mode: mode_t
        var device: UInt64
        var inode: UInt64
        var links: UInt64
        var size: Int64
        var modified: Double
        var isDirectory: Bool { mode & S_IFMT == S_IFDIR }
        var isFile: Bool { mode & S_IFMT == S_IFREG }
    }

    static func stat(_ path: String) -> Entry? {
        var st = Foundation.stat()
        guard lstat(path, &st) == 0 else { return nil }
        #if canImport(Darwin)
        let modified = Double(st.st_mtimespec.tv_sec)
        #else
        let modified = Double(st.st_mtim.tv_sec)
        #endif
        return Entry(name: (path as NSString).lastPathComponent, path: path, mode: st.st_mode, device: UInt64(st.st_dev),
                     inode: UInt64(st.st_ino), links: UInt64(st.st_nlink), size: Int64(st.st_size), modified: modified)
    }

    /// Counts folders and files, reports progress at most ten times a second, and checks for Stop.
    final class Ticker {
        let cancel: ScanCancel?
        let progress: ((Int, Int) -> Void)?
        var folders = 0, files = 0
        var last = Date.distantPast
        var stopped = false
        init(_ cancel: ScanCancel?, _ progress: ((Int, Int) -> Void)?) {
            self.cancel = cancel
            self.progress = progress
        }
        /// False once Stop was pressed.
        @discardableResult
        func tick(folders: Int = 0, files: Int = 0) -> Bool {
            self.folders += folders
            self.files += files
            if cancel?.isSet == true { stopped = true }
            let now = Date()
            if let progress, now.timeIntervalSince(last) >= 0.1 {
                last = now
                progress(self.folders, self.files)
            }
            return !stopped
        }
    }

    /// The entries of one folder (nil if unreadable), counted for progress.
    static func list(_ folder: String, _ ticker: Ticker) -> [Entry]? {
        ticker.tick(folders: 1)
        guard let names = try? FileManager.default.contentsOfDirectory(atPath: folder) else { return nil }
        let base = folder == "/" ? "" : folder
        return names.compactMap { stat(base + "/" + $0) }
    }

    /// Each regular file under root on root's drive. Links aren't followed, hard links are reported once.
    static func walkFiles(_ root: String, skipHidden: Bool, ticker: Ticker, _ body: (Entry) -> Void) {
        guard let top = stat(root) else { return }
        var seen = Set<[UInt64]>()
        var stack = [root]
        while let folder = stack.popLast(), !ticker.stopped {
            guard let entries = list(folder, ticker) else { continue }
            for entry in entries {
                if skipHidden && isHidden(entry.name) { continue }
                if entry.isDirectory {
                    if entry.device == top.device && !skipRoots.contains(entry.path) { stack.append(entry.path) }
                } else if entry.isFile && entry.device == top.device {
                    if entry.links > 1 && !seen.insert([entry.device, entry.inode]).inserted { continue }
                    guard ticker.tick(files: 1) else { return }
                    body(entry)
                }
            }
        }
    }

    // MARK: Disk Analyzer

    /// How much space each folder directly inside root takes (plus root's own loose files) and the largest files.
    public static func analyzeDisk(_ root: String, cancel: ScanCancel? = nil, progress: ((Int, Int) -> Void)? = nil) -> DiskReport {
        var report = DiskReport(root: root)
        let ticker = Ticker(cancel, progress)
        guard let top = stat(root), let entries = list(root, ticker) else {
            report.unreadable = 1
            return report
        }
        var loose = DiskEntry(name: "Files in This Folder", path: root, isFolder: false)
        var largest: [FoundFile] = []
        var smallestKept: Int64 = 0
        var seen = Set<[UInt64]>()

        func add(_ row: inout DiskEntry, _ entry: Entry) {
            if entry.links > 1 && !seen.insert([entry.device, entry.inode]).inserted { return }
            ticker.tick(files: 1)
            row.size += entry.size
            row.files += 1
            if largest.count < diskTopFiles || entry.size > smallestKept {
                largest.append(FoundFile(path: entry.path, size: entry.size, modified: entry.modified))
                if largest.count > diskTopFiles * 2 {
                    largest.sort { $0.size > $1.size }
                    largest.removeLast(largest.count - diskTopFiles)
                    smallestKept = largest.last?.size ?? 0
                }
            }
        }

        for item in entries {
            if ticker.stopped { break }
            if !item.isDirectory {
                if item.isFile { add(&loose, item) }
                continue
            }
            if item.device != top.device || skipRoots.contains(item.path) { continue }
            var row = DiskEntry(name: item.name, path: item.path, isFolder: true)
            var stack = [item.path]
            while let folder = stack.popLast(), !ticker.stopped {
                guard let inside = list(folder, ticker) else {
                    report.unreadable += 1
                    continue
                }
                for entry in inside {
                    if entry.isDirectory {
                        if entry.device == top.device && !skipRoots.contains(entry.path) { stack.append(entry.path) }
                    } else if entry.isFile {
                        add(&row, entry)
                    }
                }
            }
            report.entries.append(row)
        }
        if loose.files > 0 { report.entries.append(loose) }
        report.entries.sort { $0.size != $1.size ? $0.size > $1.size : $0.name.lowercased() < $1.name.lowercased() }
        report.total = report.entries.reduce(0) { $0 + $1.size }
        report.files = report.entries.reduce(0) { $0 + $1.files }
        report.largest = Array(largest.sorted { $0.size != $1.size ? $0.size > $1.size : $0.path < $1.path }.prefix(diskTopFiles))
        return report
    }

    /// Share of the total as a whole percent, "42%" (and "<1%" for tiny shares).
    public static func share(_ size: Int64, of total: Int64) -> String {
        guard total > 0 else { return "0%" }
        let percent = Double(size) * 100 / Double(total)
        if percent > 0 && percent < 1 { return "<1%" }
        return "\(Int(percent.rounded()))%"
    }

    // MARK: Duplicate Finder

    /// A hash of the file's contents (SHA-256 on the Mac), or of its first `limit` bytes; nil if unreadable.
    static func contentHash(_ path: String, limit: Int? = nil, ticker: Ticker? = nil) -> String? {
        guard let handle = FileHandle(forReadingAtPath: path) else { return nil }
        defer { try? handle.close() }
        var hasher = ContentHasher()
        var remaining = limit
        while remaining == nil || remaining! > 0 {
            let want = remaining.map { min(chunk, $0) } ?? chunk
            guard let block = try? handle.read(upToCount: want), !block.isEmpty else { break }
            hasher.update(block)
            if remaining != nil { remaining! -= block.count }
            if let ticker, !ticker.tick() { return nil }
        }
        return hasher.finish()
    }

    /// Groups of files under root with identical contents, biggest saving first; each group's files newest first. Files are
    /// grouped by size, then by a hash of the first 64 KB, then by a full hash.
    public static func findDuplicates(_ root: String, minSize: Int64 = mb, skipHidden: Bool = true, cancel: ScanCancel? = nil,
                                      progress: ((Int, Int) -> Void)? = nil) -> [DuplicateGroup] {
        findDuplicates(roots: [root], minSize: minSize, skipHidden: skipHidden, cancel: cancel, progress: progress)
    }

    /// The same over several folders (Duplicate Finder's Every Drive); a file reached twice counts once.
    public static func findDuplicates(roots: [String], minSize: Int64 = mb, skipHidden: Bool = true, cancel: ScanCancel? = nil,
                                      progress: ((Int, Int) -> Void)? = nil) -> [DuplicateGroup] {
        let ticker = Ticker(cancel, progress)
        var bySize: [Int64: [FoundFile]] = [:]
        var seen = Set<String>()
        for root in roots {
            walkFiles(root, skipHidden: skipHidden, ticker: ticker) { entry in
                if entry.size >= max(1, minSize), roots.count == 1 || seen.insert(entry.path).inserted {
                    bySize[entry.size, default: []].append(FoundFile(path: entry.path, size: entry.size, modified: entry.modified))
                }
            }
        }
        var groups: [DuplicateGroup] = []
        for (size, sameSize) in bySize where sameSize.count > 1 {
            if ticker.stopped { break }
            var byQuick: [String: [FoundFile]] = [:]
            for file in sameSize {
                if let quick = contentHash(file.path, limit: quickHashBytes, ticker: ticker) { byQuick[quick, default: []].append(file) }
            }
            for (quick, candidates) in byQuick where candidates.count > 1 {
                var byFull: [String: [FoundFile]] = [:]
                if size <= Int64(quickHashBytes) {
                    byFull[quick] = candidates
                } else {
                    for file in candidates {
                        if let full = contentHash(file.path, ticker: ticker) { byFull[full, default: []].append(file) }
                    }
                }
                for (digest, files) in byFull where files.count > 1 {
                    let sorted = files.sorted { $0.modified != $1.modified ? $0.modified > $1.modified : $0.path < $1.path }
                    groups.append(DuplicateGroup(size: size, digest: digest, files: sorted))
                }
            }
        }
        return groups.sorted { $0.wasted != $1.wasted ? $0.wasted > $1.wasted : ($0.files[0].path < $1.files[0].path) }
    }

    /// Paths of every copy except one per group: the newest kept ("newest") or the oldest kept ("oldest").
    public static func allButOne(_ groups: [DuplicateGroup], keep: String = "newest") -> [String] {
        groups.flatMap { group in
            group.files.sorted { keep == "newest" ? $0.modified > $1.modified : $0.modified < $1.modified }.dropFirst().map(\.path)
        }
    }

    /// The chosen paths that can go, making sure one copy of every group stays on disk. If every copy of a group is chosen (or
    /// the unchosen ones are gone), the newest chosen copy is kept back. Returns (paths, kept back count).
    public static func removableDuplicates(_ groups: [DuplicateGroup], chosen: Set<String>,
                                           exists: (String) -> Bool = { FileManager.default.fileExists(atPath: $0) })
        -> (paths: [String], keptBack: Int) {
        var allowed: [String] = []
        var keptBack = 0
        for group in groups {
            var picked = group.files.filter { chosen.contains($0.path) }
            if picked.isEmpty { continue }
            let othersLeft = group.files.contains { !chosen.contains($0.path) && exists($0.path) }
            if !othersLeft {
                picked = Array(picked.sorted { $0.modified != $1.modified ? $0.modified > $1.modified : $0.path < $1.path }.dropFirst())
                keptBack += 1
            }
            allowed += picked.map(\.path)
        }
        return (allowed, keptBack)
    }

    // MARK: Empty Folders

    /// Folders under root with nothing inside (a folder holding only empty folders counts as empty), top-most only, A to Z.
    /// Hidden folders, ~/Library, packages, system folders and other drives are never searched; the person's own folders are
    /// searched inside but never offered, and a folder holding one of them isn't empty.
    public static func findEmptyFolders(_ root: String, cancel: ScanCancel? = nil, progress: ((Int, Int) -> Void)? = nil) -> [EmptyFolder] {
        let root = clean(root)
        guard emptySearchProblem(root) == nil, let top = stat(root) else { return [] }
        let ticker = Ticker(cancel, progress)
        let protected = userDirs()
        var children: [String: [String]] = [:]
        var hasContent: [String: Bool] = [:]
        var order: [String] = []
        var stack = [root]
        while let folder = stack.popLast() {
            if ticker.stopped { return [] }
            order.append(folder)
            children[folder] = []
            guard let entries = list(folder, ticker) else {
                hasContent[folder] = true   // Unreadable: treat as not empty.
                continue
            }
            var content = false
            for entry in entries {
                if entry.name == ".DS_Store" || entry.name == ".localized" { continue }   // Finder's own notes don't count.
                if !entry.isDirectory { content = true; continue }
                if isHidden(entry.name) || isPackage(entry.name) || entry.device != top.device || skipRoots.contains(entry.path)
                    || isSystemPath(entry.path) || entry.path == home + "/Library" {
                    content = true   // Left alone, so its parent isn't empty either.
                    continue
                }
                children[folder]!.append(entry.path)
                stack.append(entry.path)
            }
            hasContent[folder] = content
        }
        var empty: [String: Bool] = [:]
        var nested: [String: Int] = [:]
        for folder in order.reversed() {
            let kids = children[folder] ?? []
            let isEmpty = !protected.contains(folder) && hasContent[folder] == false && kids.allSatisfy { empty[$0] == true }
            empty[folder] = isEmpty
            nested[folder] = isEmpty ? kids.reduce(0) { $0 + 1 + (nested[$1] ?? 0) } : 0
        }
        var found: [EmptyFolder] = []
        for folder in order where folder != root && empty[folder] == true {
            let parent = (folder as NSString).deletingLastPathComponent
            if parent != root && empty[parent] == true { continue }   // Its parent is listed and takes it along.
            found.append(EmptyFolder(path: folder, nested: nested[folder] ?? 0))
        }
        return found.sorted { $0.path.lowercased() < $1.path.lowercased() }
    }

    /// True if path is a real folder (not a link) with no files anywhere inside it (Finder's .DS_Store aside).
    public static func stillEmpty(_ path: String) -> Bool {
        guard let entry = stat(path), entry.isDirectory else { return false }
        var stack = [path]
        while let folder = stack.popLast() {
            guard let names = try? FileManager.default.contentsOfDirectory(atPath: folder) else { return false }
            for name in names where name != ".DS_Store" && name != ".localized" {
                guard let inside = stat(folder + "/" + name), inside.isDirectory else { return false }
                stack.append(inside.path)
            }
        }
        return true
    }

    /// The safety check before a folder goes to the Trash: not home, one of your folders, hidden, a package or a system folder.
    public static func canOfferEmpty(_ path: String) -> Bool {
        let absolute = clean(path)
        let safe = !userDirs().contains(absolute) && !hiddenPart(absolute) && !isSystemPath(absolute)
            && !skipRoots.contains(absolute) && absolute != "/"
        let place = within(absolute, home) || (within(absolute, "/Volumes") && absolute.split(separator: "/").count > 2)
        return safe && place
    }

    // MARK: Large Files

    /// Files under root of at least minSize, largest first. Hidden files and folders and other drives are skipped.
    public static func findLargeFiles(_ root: String, minSize: Int64 = 50 * mb, cancel: ScanCancel? = nil,
                                      progress: ((Int, Int) -> Void)? = nil) -> [FoundFile] {
        var found: [FoundFile] = []
        walkFiles(root, skipHidden: true, ticker: Ticker(cancel, progress)) { entry in
            if entry.size >= minSize { found.append(FoundFile(path: entry.path, size: entry.size, modified: entry.modified)) }
        }
        return found.sorted { $0.size != $1.size ? $0.size > $1.size : $0.path.lowercased() < $1.path.lowercased() }
    }

    // MARK: Trash

    /// Moves each path to the Trash (never a permanent delete). Returns (moved, {path: reason}).
    public static func moveToTrash(_ paths: [String], progress: ((Int) -> Void)? = nil) -> (moved: Int, failed: [String: String]) {
        var moved = 0
        var failed: [String: String] = [:]
        for (index, path) in paths.enumerated() {
            progress?(index)
            #if canImport(Darwin)
            do {
                try FileManager.default.trashItem(at: URL(fileURLWithPath: path), resultingItemURL: nil)
                moved += 1
            } catch {
                failed[path] = FileManager.default.fileExists(atPath: path) ? "macOS wouldn't move it to the Trash." : "It's already gone."
            }
            #else
            failed[path] = "The Trash needs a Mac."
            #endif
        }
        return (moved, failed)
    }
}

/// SHA-256 on the Mac (CryptoKit). Elsewhere (only the core tests built on Linux) a 128-bit FNV-1a, enough to group files.
struct ContentHasher {
    #if canImport(CryptoKit)
    private var sha = SHA256()
    mutating func update(_ data: Data) { sha.update(data: data) }
    func finish() -> String { sha.finalize().map { String(format: "%02x", $0) }.joined() }
    #else
    private var a: UInt64 = 0xcbf29ce484222325, b: UInt64 = 0x84222325cbf29ce4
    mutating func update(_ data: Data) {
        for byte in data {
            a = (a ^ UInt64(byte)) &* 0x100000001b3
            b = (b ^ UInt64(byte)) &* 0x100000001b3 &+ 1
        }
    }
    func finish() -> String { String(format: "%016llx%016llx", a, b) }
    #endif
}
