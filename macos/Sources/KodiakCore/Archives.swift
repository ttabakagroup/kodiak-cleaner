import Foundation

/// Archives (Ted, 2026-12-06; the Windows edition's Archives and Discs and the Linux edition's archives.py): see what's
/// inside a ZIP, TAR, 7Z, RAR, ISO, XAR or CAB, extract it, or make a ZIP, TAR or TAR.GZ. macOS's own bsdtar does the work;
/// it never writes outside the chosen folder (no absolute paths, no "..", no writing through links), and files already
/// there are kept unless overwrite is on.
public enum Archives {
    public static let openTypes = ["zip", "tar", "gz", "tgz", "bz2", "tbz2", "xz", "txz", "7z", "rar", "iso", "xar", "cab", "cpio", "zst"]
    public static let createTypes = ["zip", "tar", "gz", "tgz"]
    public static let bsdtar = "/usr/bin/bsdtar"

    public struct Entry: Equatable, Sendable {
        public var name: String
        public var size: Int64
        public var folder: Bool
    }

    public typealias Runner = @Sendable ([String]) -> (Int32, String)
    public static let system: Runner = { args in
        let r = Run.program(bsdtar, args, timeout: 60 * 60)
        return (r.code, r.code == 0 ? r.output : (r.error.isEmpty ? r.output : r.error))
    }

    public static func isArchive(_ path: String) -> Bool {
        openTypes.contains((path as NSString).pathExtension.lowercased())
    }

    /// `bsdtar -tvf` lines: "-rw-r--r--  0 you staff 1234 Dec  6 10:00 name".
    public static func parseListing(_ text: String) -> [Entry] {
        text.split(separator: "\n").compactMap { raw in
            let parts = raw.split(separator: " ", maxSplits: 8, omittingEmptySubsequences: true)
            guard parts.count == 9 else { return nil }
            var name = String(parts[8])
            if let arrow = name.range(of: " -> ") { name = String(name[..<arrow.lowerBound]) }
            let folder = raw.hasPrefix("d")
            if folder && name.hasSuffix("/") { name.removeLast() }
            return Entry(name: name, size: Int64(parts[4]) ?? 0, folder: folder)
        }
    }

    public static func entries(_ path: String, run: Runner = system) throws -> [Entry] {
        let (code, text) = run(["-tvf", path])
        guard code == 0 else { throw ArchiveError(message: firstLine(text) ?? "It couldn't be read.") }
        return parseListing(text)
    }

    /// Beside the archive, named after it.
    public static func defaultFolder(_ path: String) -> String {
        var name = (path as NSString).lastPathComponent
        for ending in [".tar.gz", ".tar.bz2", ".tar.xz", ".tar.zst"] where name.lowercased().hasSuffix(ending) {
            name = String(name.dropLast(ending.count))
        }
        if name == (path as NSString).lastPathComponent { name = (name as NSString).deletingPathExtension }
        return ((path as NSString).deletingLastPathComponent as NSString).appendingPathComponent(name.isEmpty ? "Extracted" : name)
    }

    public static func extractArguments(_ path: String, to folder: String, overwrite: Bool) -> [String] {
        ["-xf", path, "-C", folder] + (overwrite ? [] : ["-k"])
    }

    /// Copies everything out. Returns the folder.
    @discardableResult
    public static func extract(_ path: String, to folder: String? = nil, overwrite: Bool = false, run: Runner = system) throws -> String {
        let folder = folder ?? defaultFolder(path)
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let (code, text) = run(extractArguments(path, to: folder, overwrite: overwrite))
        // -k reports each kept file as an error; that's expected, not a failure.
        let problems = text.split(separator: "\n").filter { !$0.contains("File exists") && !$0.contains("Error exit delayed") }
        if code != 0 && !problems.isEmpty { throw ArchiveError(message: firstLine(problems.joined(separator: "\n")) ?? "It wasn't extracted.") }
        return folder
    }

    /// The arguments to make an archive from files and folders; the kind comes from the new file's ending (-a).
    public static func createArguments(_ target: String, _ sources: [String]) throws -> [String] {
        guard createTypes.contains((target as NSString).pathExtension.lowercased()) else { throw ArchiveError(message: "Name it .zip, .tar or .tar.gz.") }
        guard !sources.isEmpty else { throw ArchiveError(message: "There's nothing to put in it.") }
        var args = ["-a", "-cf", target]
        for source in sources {
            args += ["-C", (source as NSString).deletingLastPathComponent, (source as NSString).lastPathComponent]
        }
        return args
    }

    public static func create(_ target: String, _ sources: [String], run: Runner = system) throws {
        guard !FileManager.default.fileExists(atPath: target) else { throw ArchiveError(message: "\((target as NSString).lastPathComponent) already exists.") }
        let (code, text) = run(try createArguments(target, sources))
        if code != 0 { throw ArchiveError(message: firstLine(text) ?? "The archive wasn't made.") }
    }

    public static func summary(_ found: [Entry]) -> String {
        let files = found.filter { !$0.folder }
        return "\(files.count) file\(files.count == 1 ? "" : "s"), \(DriveHealth.sizeText(files.reduce(0) { $0 + $1.size })) when extracted"
    }

    static func firstLine(_ text: String) -> String? {
        text.split(separator: "\n").map { $0.trimmingCharacters(in: .whitespaces) }.first { !$0.isEmpty }
    }
}

public struct ArchiveError: Error, Equatable {
    public var message: String
}
