import Foundation

/// The Archives editor (Ted, 2026-12-06; the Windows edition's Archives and Discs and the Linux edition's archive_edit.py):
/// open an archive or disc image, browse its folders, add files and folders, make new folders, rename, change a file
/// (Edit File) or delete, then Save, which builds the new file in a temporary file beside it, checks it lists everything
/// it should, and only then puts it in place of the original. Save As writes ISO, TAR, TAR.GZ or ZIP anywhere, so it also
/// converts. macOS's own bsdtar reads and writes ZIP and TAR; hdiutil makes ISO. Nothing changes until Save.
public enum ArchiveEditor {
    /// New and Save As, A to Z (as Windows): (format, label, ending).
    public static let formats: [(id: String, label: String, ending: String)] = [
        ("iso", "ISO", ".iso"), ("tar", "TAR", ".tar"), ("tar.gz", "TAR.GZ", ".tar.gz"), ("zip", "ZIP", ".zip"),
    ]
    public static let writable = ["iso", "tar", "tar.bz2", "tar.gz", "tar.xz", "zip"]
    /// Discs the status bar measures against: (label, bytes).
    public static let discs: [(label: String, bytes: Int64)] = [
        ("CD (700 MB)", 700 * 1024 * 1024), ("DVD (4.7 GB)", 4_700_000_000), ("DVD DL (8.5 GB)", 8_540_000_000),
        ("Blu-ray (25 GB)", 25_025_314_816), ("Blu-ray DL (50 GB)", 50_050_629_632),
    ]
    public static let opens = "ZIP, 7Z, RAR, TAR, TAR.GZ, TAR.BZ2, TAR.XZ, TAR.ZST, CAB, XAR, CPIO and ISO"
    public static let saves = "ZIP, TAR, TAR.GZ and ISO (7Z, RAR and the others open and extract only)"
    public static let hdiutil = "/usr/bin/hdiutil"
    public static let zipinfo = "/usr/bin/zipinfo"

    /// Runs a program (path, arguments) and returns (exit code, output or error text).
    public typealias Runner = @Sendable (String, [String]) -> (Int32, String)
    public static let system: Runner = { path, args in
        let r = Run.program(path, args, timeout: 60 * 60)
        return (r.code, r.code == 0 ? r.output : (r.error.isEmpty ? r.output : r.error))
    }

    public static func formatOf(_ path: String) -> String? {
        let lower = path.lowercased()
        if lower.hasSuffix(".zip") { return "zip" }
        if lower.hasSuffix(".tar.gz") || lower.hasSuffix(".tgz") { return "tar.gz" }
        if lower.hasSuffix(".tar.bz2") || lower.hasSuffix(".tbz2") { return "tar.bz2" }
        if lower.hasSuffix(".tar.xz") || lower.hasSuffix(".txz") { return "tar.xz" }
        if lower.hasSuffix(".tar") { return "tar" }
        if lower.hasSuffix(".iso") { return "iso" }
        return Archives.isArchive(path) ? "other" : nil
    }

    public static func label(_ format: String) -> String {
        formats.first { $0.id == format }?.label ?? format.uppercased()
    }

    public static func ending(_ format: String) -> String {
        formats.first { $0.id == format }?.ending ?? "." + format
    }

    /// A member name as a tidy relative path inside the archive, or nil when it isn't safe (absolute, "..", empty).
    public static func cleanPath(_ name: String) -> String? {
        var parts: [String] = []
        for part in name.replacingOccurrences(of: "\\", with: "/").split(separator: "/") {
            if part == "." || part.isEmpty { continue }
            if part == ".." { return nil }
            parts.append(String(part))
        }
        if name.hasPrefix("/") || parts.isEmpty { return nil }
        return parts.joined(separator: "/")
    }

    public static func validName(_ name: String) -> String? {
        let name = name.trimmingCharacters(in: .whitespaces)
        if name.isEmpty || name == "." || name == ".." || name.contains("/") || name.contains("\\") || name.contains("\0") { return nil }
        return name
    }

    /// How much of a disc the files fill (Windows' FitText).
    public static func fitText(_ total: Int64, _ disc: (label: String, bytes: Int64)) -> String {
        if total <= disc.bytes {
            let percent = Int((Double(total) * 100 / Double(disc.bytes)).rounded())
            return "\(DriveHealth.sizeText(total)) of \(disc.label): \(percent)% full, \(DriveHealth.sizeText(disc.bytes - total)) left"
        }
        let short = disc.label.components(separatedBy: " (")[0]
        return "\(DriveHealth.sizeText(total)) won't fit on a \(short): \(DriveHealth.sizeText(total - disc.bytes)) too much"
    }

    public static func typeText(_ item: ArchiveItem) -> String {
        if item.folder { return "Folder" }
        let ending = (item.name as NSString).pathExtension.uppercased()
        return ending.isEmpty ? "File" : "\(ending) File"
    }

    public static func saveAsName(_ session: ArchiveSession, _ format: String) -> String {
        var base = session.path.isEmpty ? "New Archive" : (session.path as NSString).lastPathComponent
        let endings = [".tar.gz", ".tar.bz2", ".tar.xz", ".tar.zst"] + Archives.openTypes.map { "." + $0 }
        if let end = endings.first(where: { base.lowercased().hasSuffix($0) }) { base = String(base.dropLast(end.count)) }
        return base + ending(format)
    }

    public static var logFolder: String { Paths.appSupport + "/Logs/Archives" }

    /// One line in the Archives log (Tools > Logs): what was saved or extracted, never file contents.
    public static func log(_ line: String) {
        let day = DateFormatter(), time = DateFormatter()
        day.dateFormat = "yyyy-MM-dd"
        time.dateFormat = "HH:mm:ss"
        let now = Date()
        try? FileManager.default.createDirectory(atPath: logFolder, withIntermediateDirectories: true)
        let file = logFolder + "/\(day.string(from: now)).log"
        let text = time.string(from: now) + " " + line + "\n"
        if let handle = FileHandle(forWritingAtPath: file) {
            handle.seekToEndOfFile()
            handle.write(Data(text.utf8))
            try? handle.close()
        } else {
            try? text.write(toFile: file, atomically: true, encoding: .utf8)
        }
    }

    /// `zipinfo -l` lines: "-rw-r--r--  3.0 unx  2400 tx  32 defN 25-Dec-06 21:18 README.txt" -> name: packed size.
    public static func parsePacked(_ text: String) -> [String: Int64] {
        var out: [String: Int64] = [:]
        for raw in text.split(separator: "\n") {
            let parts = raw.split(separator: " ", maxSplits: 9, omittingEmptySubsequences: true)
            guard parts.count == 10, let packed = Int64(parts[5]), parts[0].count == 10 else { continue }
            out[String(parts[9])] = packed
        }
        return out
    }

    /// `bsdtar -tv` date columns ("Dec  6 10:00" or "Dec  6  2024") as shown text.
    public static func listingDate(_ raw: Substring) -> String {
        let parts = raw.split(separator: " ", maxSplits: 8, omittingEmptySubsequences: true)
        guard parts.count == 9 else { return "" }
        return "\(parts[5]) \(parts[6]) \(parts[7])"
    }

    static func dateText(_ date: Date) -> String {
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd HH:mm"
        return f.string(from: date)
    }
}

public struct ArchiveItem: Equatable, Sendable, Identifiable {
    public enum Source: Equatable, Sendable {
        case member(String)   // a name inside the open archive
        case disk(String)     // a file on this Mac
    }

    public var path: String          // inside the archive, "folder/file.txt"
    public var folder: Bool
    public var size: Int64 = 0
    public var packed: Int64 = 0
    public var modified = ""
    public var source: Source?
    public var status = ""           // "", "Added", "Changed", "New Folder", "Renamed"

    public var id: String { path }
    public var name: String { (path as NSString).lastPathComponent }
    public var parent: String { (path as NSString).deletingLastPathComponent }
}

/// One open (or new) archive and every change not saved yet.
public final class ArchiveSession: @unchecked Sendable {
    public private(set) var path: String
    public private(set) var format: String
    public private(set) var items: [String: ArchiveItem] = [:]
    public private(set) var dirty = false
    let run: ArchiveEditor.Runner
    private var cache: String?

    public init(new format: String = "zip", run: @escaping ArchiveEditor.Runner = ArchiveEditor.system) {
        path = ""
        self.format = ArchiveEditor.formats.contains { $0.id == format } ? format : "zip"
        self.run = run
    }

    public init(open path: String, run: @escaping ArchiveEditor.Runner = ArchiveEditor.system) throws {
        guard let format = ArchiveEditor.formatOf(path) else { throw ArchiveError(message: "That isn't an archive or disc image Kodiak Cleaner can open.") }
        self.path = (path as NSString).standardizingPath
        self.format = format
        self.run = run
        let (code, text) = run(Archives.bsdtar, ["-tvf", path])
        guard code == 0 else { throw ArchiveError(message: Archives.firstLine(text).map { "It couldn't be read: \($0)" } ?? "It couldn't be read.") }
        var packed: [String: Int64] = [:]
        if format == "zip", FileManager.default.isExecutableFile(atPath: ArchiveEditor.zipinfo) {
            let (zcode, ztext) = run(ArchiveEditor.zipinfo, ["-l", path])
            if zcode == 0 { packed = ArchiveEditor.parsePacked(ztext) }
        }
        let lines = text.split(separator: "\n")
        for (entry, raw) in zip(Archives.parseListing(text), lines.filter { $0.split(separator: " ", omittingEmptySubsequences: true).count >= 9 }) {
            if raw.hasPrefix("l") { continue }   // links aren't copied out, as on Windows and Linux
            guard let inner = ArchiveEditor.cleanPath(entry.name) else { continue }
            ensureParents(inner)
            items[inner] = ArchiveItem(path: inner, folder: entry.folder, size: entry.folder ? 0 : entry.size,
                                       packed: entry.folder ? 0 : (packed[entry.name] ?? 0), modified: ArchiveEditor.listingDate(raw),
                                       source: entry.folder ? nil : .member(entry.name))
        }
    }

    deinit { close() }

    private func ensureParents(_ inner: String, status: String = "") {
        var parent = (inner as NSString).deletingLastPathComponent
        while !parent.isEmpty && items[parent] == nil {
            items[parent] = ArchiveItem(path: parent, folder: true, status: status)
            parent = (parent as NSString).deletingLastPathComponent
        }
    }

    // MARK: Reading

    public var title: String { path.isEmpty ? "New \(ArchiveEditor.label(format))" : (path as NSString).lastPathComponent }

    public var formatText: String {
        format == "other" ? "Opens and extracts only; Save As makes an editable copy" : ArchiveEditor.label(format)
    }

    /// A disc image that can start a computer (Windows' Bootable Image chip).
    public var bootable: Bool {
        format == "iso" && items.keys.contains { ["isolinux", "efi/boot", "boot/grub", "boot"].contains($0.lowercased()) }
    }

    /// What's in a folder: folders first, then files, each A to Z.
    public func children(_ folder: String = "") -> [ArchiveItem] {
        items.values.filter { $0.parent == folder }.sorted {
            $0.folder != $1.folder ? $0.folder : $0.name.localizedStandardCompare($1.name) == .orderedAscending
        }
    }

    /// Every folder, as (path, depth), in tree order.
    public func folders() -> [(path: String, depth: Int)] {
        var out: [(String, Int)] = []
        func walk(_ folder: String, _ depth: Int) {
            for item in children(folder) where item.folder {
                out.append((item.path, depth))
                walk(item.path, depth + 1)
            }
        }
        walk("", 0)
        return out
    }

    /// The items and everything inside the folders among them.
    public func under(_ paths: [String]) -> [ArchiveItem] {
        var found = Set<String>()
        for p in paths {
            found.insert(p)
            for key in items.keys where key.hasPrefix(p + "/") { found.insert(key) }
        }
        return found.sorted().compactMap { items[$0] }
    }

    public func total(_ paths: [String]? = nil) -> Int64 {
        (paths.map(under) ?? Array(items.values)).filter { !$0.folder }.reduce(0) { $0 + $1.size }
    }

    public var fileCount: Int { items.values.filter { !$0.folder }.count }

    // MARK: Changing (nothing touches the file until Save)

    private func join(_ folder: String, _ name: String) -> String { folder.isEmpty ? name : folder + "/" + name }

    /// name, or "name (2)" and so on when that's taken in folder.
    public func unique(_ folder: String, _ name: String) -> String {
        let base = (name as NSString).deletingPathExtension, ext = (name as NSString).pathExtension
        var candidate = name, n = 2
        while items[join(folder, candidate)] != nil {
            candidate = "\(base) (\(n))" + (ext.isEmpty ? "" : "." + ext)
            n += 1
        }
        return candidate
    }

    /// Adds files (and folders, with what's in them) into folder. Returns how many files were added.
    @discardableResult
    public func add(_ paths: [String], to folder: String = "") -> Int {
        var count = 0
        let fm = FileManager.default
        for source in paths {
            var isDir: ObjCBool = false
            guard (try? fm.destinationOfSymbolicLink(atPath: source)) == nil, fm.fileExists(atPath: source, isDirectory: &isDir) else { continue }
            if isDir.boolValue { count += addTree(source, folder) } else { count += addDiskFile(source, folder, (source as NSString).lastPathComponent) }
        }
        if count > 0 { dirty = true }
        return count
    }

    private func addDiskFile(_ source: String, _ folder: String, _ name: String) -> Int {
        let inner = join(folder, name)
        let old = items[inner]
        if old?.folder == true { return 0 }
        let attrs = (try? FileManager.default.attributesOfItem(atPath: source)) ?? [:]
        ensureParents(inner, status: "Added")
        items[inner] = ArchiveItem(path: inner, folder: false, size: (attrs[.size] as? NSNumber)?.int64Value ?? 0,
                                   modified: (attrs[.modificationDate] as? Date).map(ArchiveEditor.dateText) ?? "",
                                   source: .disk(source), status: old == nil ? "Added" : "Changed")
        return 1
    }

    private func addTree(_ source: String, _ folder: String) -> Int {
        let fm = FileManager.default
        let top = join(folder, (source as NSString).lastPathComponent)
        if items[top] == nil {
            ensureParents(top, status: "Added")
            items[top] = ArchiveItem(path: top, folder: true, status: "Added")
        }
        var count = 0
        let inside = ((try? fm.subpathsOfDirectory(atPath: source)) ?? []).sorted()
        for rel in inside {
            let full = source + "/" + rel
            if (try? fm.destinationOfSymbolicLink(atPath: full)) != nil { continue }
            var isDir: ObjCBool = false
            guard fm.fileExists(atPath: full, isDirectory: &isDir) else { continue }
            let inner = top + "/" + rel
            if isDir.boolValue {
                if items[inner] == nil { ensureParents(inner, status: "Added"); items[inner] = ArchiveItem(path: inner, folder: true, status: "Added") }
            } else {
                count += addDiskFile(full, (inner as NSString).deletingLastPathComponent, (inner as NSString).lastPathComponent)
            }
        }
        return count
    }

    @discardableResult
    public func newFolder(in folder: String = "", name: String = "New Folder") -> String {
        let path = join(folder, unique(folder, ArchiveEditor.validName(name) ?? "New Folder"))
        ensureParents(path, status: "New Folder")
        items[path] = ArchiveItem(path: path, folder: true, modified: ArchiveEditor.dateText(Date()), status: "New Folder")
        dirty = true
        return path
    }

    /// Renames a file or folder (and everything inside a folder). Returns the new path.
    @discardableResult
    public func rename(_ path: String, to newName: String) throws -> String {
        guard let name = ArchiveEditor.validName(newName) else { throw ArchiveError(message: "A name can't be empty or hold a slash.") }
        guard let item = items[path] else { throw ArchiveError(message: "It isn't there any more.") }
        let newPath = join(item.parent, name)
        if newPath == path { return path }
        if items[newPath] != nil { throw ArchiveError(message: "\(name) is already in this folder.") }
        for key in Array(items.keys) where key == path || key.hasPrefix(path + "/") {
            var moved = items.removeValue(forKey: key)!
            moved.path = newPath + key.dropFirst(path.count)
            if moved.status.isEmpty { moved.status = "Renamed" }
            items[moved.path] = moved
        }
        dirty = true
        return newPath
    }

    @discardableResult
    public func delete(_ paths: [String]) -> Int {
        var gone = 0
        for key in Array(items.keys) where paths.contains(where: { key == $0 || key.hasPrefix($0 + "/") }) {
            items.removeValue(forKey: key)
            gone += 1
        }
        if gone > 0 { dirty = true }
        return gone
    }

    /// Edit File: the changed copy goes in when Save is clicked.
    public func replace(_ path: String, with diskFile: String) {
        guard var item = items[path] else { return }
        let attrs = (try? FileManager.default.attributesOfItem(atPath: diskFile)) ?? [:]
        item.source = .disk(diskFile)
        item.size = (attrs[.size] as? NSNumber)?.int64Value ?? item.size
        item.modified = (attrs[.modificationDate] as? Date).map(ArchiveEditor.dateText) ?? item.modified
        item.status = item.status == "Added" ? "Added" : "Changed"
        items[path] = item
        dirty = true
    }

    // MARK: Reading files out

    /// The open archive unpacked once to a private temporary folder, to read its files.
    private func unpacked() throws -> String {
        if let cache { return cache }
        let folder = NSTemporaryDirectory() + "kodiak-archive-\(UUID().uuidString)"
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let (code, text) = run(Archives.bsdtar, ["-xf", path, "-C", folder])
        if code != 0 {
            try? FileManager.default.removeItem(atPath: folder)
            throw ArchiveError(message: Archives.firstLine(text) ?? "It couldn't be unpacked.")
        }
        cache = folder
        return folder
    }

    private func copyOut(_ item: ArchiveItem, to target: String) throws {
        let fm = FileManager.default
        try fm.createDirectory(atPath: (target as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        if fm.fileExists(atPath: target) { try fm.removeItem(atPath: target) }
        switch item.source {
        case .disk(let file):
            try fm.copyItem(atPath: file, toPath: target)
        case .member(let name):
            guard let inner = ArchiveEditor.cleanPath(name) else { throw ArchiveError(message: "\(item.name) has an unsafe name.") }
            try fm.copyItem(atPath: try unpacked() + "/" + inner, toPath: target)
        case nil:
            try fm.createDirectory(atPath: target, withIntermediateDirectories: true)
        }
    }

    /// Copies the items (folders with what's inside) into folder, keeping their places below base. Returns
    /// (written, kept because already there).
    @discardableResult
    public func extract(_ paths: [String]?, to folder: String, overwrite: Bool = false, base: String = "") throws -> (written: Int, kept: Int) {
        var written = 0, kept = 0
        let fm = FileManager.default
        for item in paths.map(under) ?? items.values.sorted(by: { $0.path < $1.path }) {
            let rel = !base.isEmpty && item.path.hasPrefix(base + "/") ? String(item.path.dropFirst(base.count + 1)) : item.path
            guard let inner = ArchiveEditor.cleanPath(rel) else { continue }
            let target = folder + "/" + inner
            if item.folder {
                try fm.createDirectory(atPath: target, withIntermediateDirectories: true)
                continue
            }
            if fm.fileExists(atPath: target) && !overwrite { kept += 1; continue }
            try copyOut(item, to: target)
            written += 1
        }
        ArchiveEditor.log("Extracted \(written) files from \(title) (\(kept) kept)")
        return (written, kept)
    }

    /// A copy of one file in a private temporary folder, to open or edit.
    public func tempCopy(_ path: String) throws -> String {
        guard let item = items[path] else { throw ArchiveError(message: "It isn't there any more.") }
        let folder = NSTemporaryDirectory() + "kodiak-open-\(UUID().uuidString)"
        let target = folder + "/" + item.name
        try copyOut(item, to: target)
        return target
    }

    // MARK: Saving

    /// The program and arguments that pack stage (holding names) into temp as format.
    public static func packArguments(_ format: String, temp: String, stage: String, names: [String], label: String) -> (String, [String]) {
        switch format {
        case "iso":
            return (ArchiveEditor.hdiutil, ["makehybrid", "-quiet", "-iso", "-joliet", "-default-volume-name", label, "-o", temp, stage])
        case "zip": return (Archives.bsdtar, ["--format", "zip", "-cf", temp, "-C", stage] + names)
        case "tar.gz": return (Archives.bsdtar, ["-czf", temp, "-C", stage] + names)
        case "tar.bz2": return (Archives.bsdtar, ["-cjf", temp, "-C", stage] + names)
        case "tar.xz": return (Archives.bsdtar, ["-cJf", temp, "-C", stage] + names)
        default: return (Archives.bsdtar, ["--format", "pax", "-cf", temp, "-C", stage] + names)
        }
    }

    /// Writes everything to target (the open file when nil) as format, in a temporary file beside it that's checked
    /// before it replaces anything. Returns the number of files written.
    @discardableResult
    public func save(to target: String? = nil, as format: String? = nil) throws -> Int {
        let target = target ?? path
        let format = format ?? self.format
        guard !target.isEmpty else { throw ArchiveError(message: "Pick where to save it.") }
        guard ArchiveEditor.writable.contains(format) else {
            throw ArchiveError(message: "Kodiak Cleaner can't write \(format.uppercased()). Use Save As for ISO, TAR, TAR.GZ or ZIP.")
        }
        guard !items.isEmpty else { throw ArchiveError(message: "Add files or a folder first: an empty archive isn't saved.") }
        let fm = FileManager.default
        let folder = (target as NSString).deletingLastPathComponent
        let temp = folder + "/.kodiak-save-\(UUID().uuidString)" + ArchiveEditor.ending(format)
        let stage = NSTemporaryDirectory() + "kodiak-stage-\(UUID().uuidString)"
        defer { try? fm.removeItem(atPath: stage) }
        let files = items.values.filter { !$0.folder }.sorted { $0.path < $1.path }
        do {
            try fm.createDirectory(atPath: stage, withIntermediateDirectories: true)
            for item in items.values.sorted(by: { $0.path < $1.path }) {
                if item.folder { try fm.createDirectory(atPath: stage + "/" + item.path, withIntermediateDirectories: true) }
                else { try copyOut(item, to: stage + "/" + item.path) }
            }
            let names = Set(items.keys.map { String($0.split(separator: "/")[0]) }).sorted()
            var label = ((target as NSString).lastPathComponent as NSString).deletingPathExtension.uppercased()
            label = String(label.prefix(32))
            let (program, args) = Self.packArguments(format, temp: temp, stage: stage, names: names, label: label.isEmpty ? "DISC" : label)
            let (code, text) = run(program, args)
            guard code == 0, fm.fileExists(atPath: temp) else {
                throw ArchiveError(message: Archives.firstLine(text) ?? "The new file couldn't be made, so the original wasn't changed.")
            }
            if format != "iso" { try check(temp, files) }
            if moveIntoPlace(temp, target) != 0 { throw ArchiveError(message: "The new file couldn't be put in place (\(String(cString: strerror(errno)))).") }
        } catch {
            try? fm.removeItem(atPath: temp)
            throw error
        }
        let size = ((try? fm.attributesOfItem(atPath: target))?[.size] as? NSNumber)?.int64Value ?? 0
        ArchiveEditor.log("Saved \(files.count) files as \((target as NSString).lastPathComponent) (\(ArchiveEditor.label(format)), \(DriveHealth.sizeText(size)))")
        if target == path || path.isEmpty { reload(target, format) }
        return files.count
    }

    /// The new file must open and list every file with its size.
    private func check(_ temp: String, _ files: [ArchiveItem]) throws {
        let (code, text) = run(Archives.bsdtar, ["-tvf", temp])
        guard code == 0 else { throw ArchiveError(message: "The new file didn't check out, so the original wasn't changed.") }
        var got: [String: Int64] = [:]
        for e in Archives.parseListing(text) where !e.folder {
            if let inner = ArchiveEditor.cleanPath(e.name) { got[inner] = e.size }
        }
        let want = Dictionary(uniqueKeysWithValues: files.map { ($0.path, $0.size) })
        guard got == want else { throw ArchiveError(message: "The new file didn't list everything it should, so the original wasn't changed.") }
    }

    private func reload(_ target: String, _ format: String) {
        close()
        if ArchiveEditor.formatOf(target) == format, let fresh = try? ArchiveSession(open: target, run: run) {
            path = fresh.path
            self.format = fresh.format
            items = fresh.items
        } else {
            path = target
            self.format = format
            for key in Array(items.keys) { items[key]?.status = "" }
        }
        dirty = false
    }

    public func close() {
        if let cache { try? FileManager.default.removeItem(atPath: cache) }
        cache = nil
    }
}

/// rename(2): the new file takes the old one's place in one step.
private func moveIntoPlace(_ from: String, _ to: String) -> Int32 { rename(from, to) }
