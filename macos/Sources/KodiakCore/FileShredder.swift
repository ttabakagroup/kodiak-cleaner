import Foundation

/// File Shredder (Ted, 2026-12-15; the Windows edition's Core Tools/FileShredder.cs, Linux core/file_shredder.py): writes over
/// a file's contents, renames it to random letters three times, empties it, sets its dates to 2000-01-01 and deletes it, so
/// undelete programs find nothing. Folders are shredded file by file, then removed deepest first. macOS's own folders, your
/// home folder and its standard folders themselves, and Kodiak Cleaner's own files are refused. Links are deleted, never
/// written through. Right-click: a Finder Quick Action ("Shred with Kodiak Cleaner") only lists the files on the page.
public enum FileShredder {
    public static let arg = "--shred"
    public static let levels: [(String, String)] = [("1", "1 Pass"), ("3", "3 Passes"), ("7", "7 Passes")]
    public static let levelNames = ["1": "1 Pass of Random Data (Recommended)", "3": "3 Passes (DoD 5220.22-M)", "7": "7 Passes (DoD 5220.22-M ECE)"]
    /// nil is a pass of random data; a number fills with that byte.
    static let passTable: [String: [UInt8?]] = ["1": [nil], "3": [0x00, 0xFF, nil], "7": [0x00, 0xFF, nil, nil, 0x00, 0xFF, nil]]
    public static let block = 1024 * 1024
    public static let flashNote = "On an SSD or flash drive the drive itself may keep an old copy in a spare cell that no program can reach. For a drive you're giving away, use Drive Wiper, which erases the whole drive."
    static let systemFolders = ["/System", "/Library", "/Applications", "/bin", "/sbin", "/usr", "/private", "/etc", "/var", "/opt", "/cores", "/Volumes/Macintosh HD"]
    static let standardFolders = ["Desktop", "Documents", "Downloads", "Movies", "Music", "Pictures", "Public", "Library", "Applications"]

    public struct Result: Equatable, Sendable {
        public var path: String
        public var done: Bool
        public var problem: String
        public var size: Int64
        public init(path: String, done: Bool, problem: String, size: Int64) {
            self.path = path; self.done = done; self.problem = problem; self.size = size
        }
    }

    public static func normalizeLevel(_ value: String) -> String { passTable[value] == nil ? "1" : value }
    public static func passes(_ level: String) -> [UInt8?] { passTable[normalizeLevel(level)]! }

    static func inside(_ path: String, _ folder: String) -> Bool {
        let f = folder.count > 1 && folder.hasSuffix("/") ? String(folder.dropLast()) : folder
        return path == f || path.hasPrefix(f == "/" ? "/" : f + "/")
    }

    public static func keepFolders(home: String = Paths.home) -> [String] { [home] + standardFolders.map { home + "/" + $0 } }
    public static func ownFolders() -> [String] { [Bundle.main.bundlePath, Paths.appSupport, Paths.data] }

    static func normalize(_ path: String) -> String { (path as NSString).standardizingPath }

    /// Why a file or folder can't be shredded, or "" when it can.
    public static func refusal(_ path: String, keep: [String]? = nil, own: [String]? = nil, system: Bool = true) -> String {
        guard path.hasPrefix("/") else { return "That isn't a full path." }
        let full = normalize(path)
        if full == "/" { return "A whole drive can't be shredded here. Use Drive Wiper." }
        for folder in keep ?? keepFolders() where inside(normalize(folder), full) {
            let name = (folder as NSString).lastPathComponent
            return "\(name.isEmpty ? folder : name) itself can't be shredded, only the files inside it."
        }
        for folder in systemFolders where system && inside(full, folder) { return "macOS and program files can't be shredded." }
        for folder in own ?? ownFolders() {
            let f = normalize(folder)
            if inside(full, f) || inside(f, full) { return "Kodiak Cleaner's own files can't be shredded." }
        }
        if full.hasPrefix("/Volumes/"), full.split(separator: "/").count == 2 { return "A whole drive can't be shredded here. Use Drive Wiper." }
        return ""
    }

    static func isLink(_ path: String) -> Bool {
        var st = stat()
        return lstat(path, &st) == 0 && (st.st_mode & S_IFMT) == S_IFLNK
    }

    static func isDirectory(_ path: String) -> Bool {
        var st = stat()
        return lstat(path, &st) == 0 && (st.st_mode & S_IFMT) == S_IFDIR
    }

    /// Every file under a path (the path itself for a file). Links are listed (to delete), never followed.
    public static func filesIn(_ path: String) -> [String] {
        if !isDirectory(path) { return FileManager.default.fileExists(atPath: path) || isLink(path) ? [path] : [] }
        var found: [String] = []
        var pending = [path]
        while let dir = pending.popLast() {
            guard let names = try? FileManager.default.contentsOfDirectory(atPath: dir) else { continue }
            for name in names {
                let child = dir + "/" + name
                if isDirectory(child) { pending.append(child) } else { found.append(child) }
            }
        }
        return found
    }

    public static func sizeOf(_ files: [String]) -> Int64 {
        files.reduce(0) { total, path in
            var st = stat()
            return lstat(path, &st) == 0 && (st.st_mode & S_IFMT) == S_IFREG ? total + Int64(st.st_size) : total
        }
    }

    public static func randomName(_ length: Int = 12) -> String {
        let letters = Array("abcdefghijklmnopqrstuvwxyz0123456789")
        return String((0..<min(64, max(8, length))).map { _ in letters.randomElement()! })
    }

    static func renameRandomly(_ path: String) -> String {
        let folder = (path as NSString).deletingLastPathComponent
        for _ in 0..<5 {
            let target = folder + "/" + randomName(max(8, (path as NSString).lastPathComponent.count))
            if FileManager.default.fileExists(atPath: target) || isLink(target) { continue }
            return rename(path, target) == 0 ? target : path
        }
        return path
    }

    /// Writes over the file with each pass (flushed to the drive), renames it three times, empties it and deletes it.
    /// `written` gets each block's size; `stopped` ends between blocks (the file is then left partly written over).
    public static func shredFile(_ path: String, level: String = "1", written: ((Int) -> Void)? = nil,
                                 stopped: (() -> Bool)? = nil) -> Result {
        var st = stat()
        guard lstat(path, &st) == 0 else { return Result(path: path, done: false, problem: "It's no longer there.", size: 0) }
        let kind = st.st_mode & S_IFMT
        if kind != S_IFREG {
            return unlink(path) == 0 ? Result(path: path, done: true, problem: "", size: 0)
                : Result(path: path, done: false, problem: problem(errno), size: 0)
        }
        if st.st_nlink > 1 {
            // Other names (hard links) share these bytes: writing over them would destroy files the person never picked (audit 2026-12-24).
            return Result(path: path, done: false, problem: "Other names (hard links) share this file's contents, so it wasn't written over. " +
                          "Shred or delete the other names first.", size: 0)
        }
        let size = Int64(st.st_size)
        if st.st_mode & S_IWUSR == 0 { chmod(path, (st.st_mode & 0o7777) | S_IWUSR) }
        let fd = open(path, O_WRONLY | O_NOFOLLOW)
        guard fd >= 0 else { return Result(path: path, done: false, problem: problem(errno), size: size) }
        var buffer = [UInt8](repeating: 0, count: block)
        for fill in passes(level) {
            lseek(fd, 0, SEEK_SET)
            var left = size
            while left > 0 {
                if stopped?() == true { close(fd); return Result(path: path, done: false, problem: "Stopped before it was finished.", size: size) }
                let n = Int(min(Int64(block), left))
                // Whole-block fills (not one byte at a time), so a big file is written over at the drive's speed (audit 2026-12-24).
                buffer.withUnsafeMutableBytes { raw in
                    if let fill { raw.baseAddress!.initializeMemory(as: UInt8.self, repeating: fill, count: n) }
                    else { arc4random_buf(raw.baseAddress!, n) }
                }
                let wrote = buffer.withUnsafeBytes { write(fd, $0.baseAddress, n) }
                if wrote != n { let e = errno; close(fd); return Result(path: path, done: false, problem: problem(e), size: size) }
                left -= Int64(n)
                written?(n)
            }
            fsync(fd)
        }
        ftruncate(fd, 0)
        fsync(fd)
        close(fd)
        var renamed = path
        for _ in 0..<3 { renamed = renameRandomly(renamed) }
        let old = Date(timeIntervalSince1970: 946_684_800)
        try? FileManager.default.setAttributes([.modificationDate: old, .creationDate: old], ofItemAtPath: renamed)
        return unlink(renamed) == 0 ? Result(path: path, done: true, problem: "", size: size)
            : Result(path: path, done: false, problem: problem(errno), size: size)
    }

    static func problem(_ code: Int32) -> String {
        code == EACCES || code == EPERM ? "macOS didn't allow it (the file may belong to another account or need Full Disk Access)."
            : String(cString: strerror(code))
    }

    /// After its files are shredded, removes a folder and the empty folders inside it (deepest first, each renamed first).
    @discardableResult
    public static func removeFolders(_ folder: String) -> Int {
        guard isDirectory(folder) else { return 0 }
        var dirs: [String] = []
        var pending = [folder]
        while let dir = pending.popLast() {
            for name in (try? FileManager.default.contentsOfDirectory(atPath: dir)) ?? [] where isDirectory(dir + "/" + name) {
                dirs.append(dir + "/" + name)
                pending.append(dir + "/" + name)
            }
        }
        dirs.append(folder)
        var removed = 0
        for dir in dirs.sorted(by: { $0.count > $1.count }) {
            guard ((try? FileManager.default.contentsOfDirectory(atPath: dir)) ?? ["x"]).filter({ $0 != ".DS_Store" }).isEmpty else { continue }
            try? FileManager.default.removeItem(atPath: dir + "/.DS_Store")
            var target = (dir as NSString).deletingLastPathComponent + "/" + randomName(12)
            if rename(dir, target) != 0 { target = dir }
            if rmdir(target) == 0 { removed += 1 }
        }
        return removed
    }

    public static func summary(_ results: [Result]) -> String {
        let done = results.filter(\.done)
        let failed = results.count - done.count
        let bytes = done.reduce(Int64(0)) { $0 + $1.size }
        let text = done.isEmpty ? "Nothing was shredded."
            : "Shredded \(done.count) file\(done.count == 1 ? "" : "s") (\(ByteCountFormatter.string(fromByteCount: bytes, countStyle: .file)))."
        return failed == 0 ? text : text + " \(failed) couldn't be shredded; see the list."
    }

    /// The paths after --shred (and any --shred=PATH), made absolute.
    public static func parseArgs(_ args: [String], cwd: String = FileManager.default.currentDirectoryPath) -> [String] {
        var paths: [String] = []
        var taking = false
        for arg in args {
            if arg == self.arg { taking = true }
            else if arg.hasPrefix(self.arg + "=") { paths.append(String(arg.dropFirst(self.arg.count + 1))) }
            else if taking && !arg.hasPrefix("-") { paths.append(arg) }
        }
        return paths.filter { !$0.isEmpty }.map { normalize($0.hasPrefix("/") ? $0 : cwd + "/" + $0) }
    }

    // MARK: The list handed over by Finder's Quick Action (as Linux's Shred Queue)

    public static var queueFile: String { Paths.appSupport + "/Shred Queue" }

    /// Adds paths for the File Shredder page to pick up (one per line; never shredded from here).
    public static func queue(_ paths: [String], file: String? = nil) {
        let path = file ?? queueFile
        let old = (try? String(contentsOfFile: path, encoding: .utf8)) ?? ""
        let lines = old.split(separator: "\n").map(String.init) + paths.filter { !$0.contains("\n") }
        try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        try? (lines.joined(separator: "\n") + "\n").write(toFile: path, atomically: true, encoding: .utf8)
    }

    public static func hasQueue(file: String? = nil) -> Bool {
        !(((try? String(contentsOfFile: file ?? queueFile, encoding: .utf8)) ?? "").trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
    }

    /// The queued paths (each once, in order), emptying the queue.
    public static func takeQueue(file: String? = nil) -> [String] {
        let path = file ?? queueFile
        let text = (try? String(contentsOfFile: path, encoding: .utf8)) ?? ""
        try? FileManager.default.removeItem(atPath: path)
        var seen = Set<String>()
        return text.split(separator: "\n").map(String.init).filter { $0.hasPrefix("/") && seen.insert($0).inserted }
    }

    // MARK: Finder's Quick Action

    public static var quickActionPath: String { Paths.home + "/Library/Services/Shred with Kodiak Cleaner.workflow" }

    /// The shell line the Quick Action runs: opens the files in Kodiak Cleaner's File Shredder (nothing is shredded there).
    public static func quickActionScript(app: String) -> String {
        "for f in \"$@\"; do set -- \"$@\" \"--shred=$f\"; shift; done\nexec \(shellQuote(app + "/Contents/MacOS/KodiakCleaner")) \"$@\"\n"
    }

    static func shellQuote(_ s: String) -> String { "'" + s.replacingOccurrences(of: "'", with: "'\\''") + "'" }

    /// The Automator workflow's two files (Info.plist and document.wflow) for a "Run Shell Script" Quick Action on files and folders in Finder.
    public static func quickActionFiles(app: String) -> [String: String] {
        let script = quickActionScript(app: app).replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;")
        let info = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0"><dict><key>NSServices</key><array><dict>
        <key>NSMenuItem</key><dict><key>default</key><string>Shred with Kodiak Cleaner</string></dict>
        <key>NSMessage</key><string>runWorkflowAsService</string>
        <key>NSRequiredContext</key><dict><key>NSApplicationIdentifier</key><string>com.apple.finder</string></dict>
        <key>NSSendFileTypes</key><array><string>public.item</string></array>
        </dict></array></dict></plist>
        """
        let wflow = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0"><dict>
        <key>AMApplicationBuild</key><string>523</string><key>AMApplicationVersion</key><string>2.10</string><key>AMDocumentVersion</key><string>2</string>
        <key>actions</key><array><dict><key>action</key><dict>
        <key>AMAccepts</key><dict><key>Container</key><string>List</string><key>Optional</key><true/><key>Types</key><array><string>com.apple.cocoa.string</string></array></dict>
        <key>AMActionVersion</key><string>2.0.3</string><key>AMApplication</key><array><string>Automator</string></array>
        <key>AMParameterProperties</key><dict><key>COMMAND_STRING</key><dict/><key>CheckedForUserDefaultShell</key><dict/><key>inputMethod</key><dict/><key>shell</key><dict/><key>source</key><dict/></dict>
        <key>AMProvides</key><dict><key>Container</key><string>List</string><key>Types</key><array><string>com.apple.cocoa.string</string></array></dict>
        <key>ActionBundlePath</key><string>/System/Library/Automator/Run Shell Script.action</string>
        <key>ActionName</key><string>Run Shell Script</string>
        <key>ActionParameters</key><dict><key>COMMAND_STRING</key><string>\(script)</string><key>CheckedForUserDefaultShell</key><true/><key>inputMethod</key><integer>1</integer><key>shell</key><string>/bin/sh</string><key>source</key><string></string></dict>
        <key>BundleIdentifier</key><string>com.apple.RunShellScript</string><key>CFBundleVersion</key><string>2.0.3</string>
        <key>CanShowSelectedItemsWhenRun</key><false/><key>CanShowWhenRun</key><true/><key>Class Name</key><string>RunShellScriptAction</string>
        <key>InputUUID</key><string>A1B2C3D4-0000-4000-8000-000000000001</string><key>OutputUUID</key><string>A1B2C3D4-0000-4000-8000-000000000002</string>
        <key>UUID</key><string>A1B2C3D4-0000-4000-8000-000000000003</string><key>isViewVisible</key><integer>1</integer>
        </dict></dict></array>
        <key>workflowMetaData</key><dict><key>serviceInputTypeIdentifier</key><string>com.apple.Automator.fileSystemObject</string>
        <key>serviceOutputTypeIdentifier</key><string>com.apple.Automator.nothing</string><key>serviceProcessesInput</key><integer>0</integer>
        <key>workflowTypeIdentifier</key><string>com.apple.Automator.servicesMenu</string></dict>
        </dict></plist>
        """
        return ["Contents/Info.plist": info, "Contents/document.wflow": wflow]
    }

    public static func quickActionExists() -> Bool { FileManager.default.fileExists(atPath: quickActionPath) }

    /// Adds or removes the Quick Action. Throws when it can't be written.
    public static func setQuickAction(_ on: Bool, app: String = Bundle.main.bundlePath) throws {
        let fm = FileManager.default
        if on {
            for (name, text) in quickActionFiles(app: app) {
                let path = quickActionPath + "/" + name
                try fm.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
                try text.write(toFile: path, atomically: true, encoding: .utf8)
            }
        } else if fm.fileExists(atPath: quickActionPath) {
            try fm.removeItem(atPath: quickActionPath)
        }
    }
}
