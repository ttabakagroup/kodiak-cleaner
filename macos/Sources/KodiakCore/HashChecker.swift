import Foundation
#if canImport(CryptoKit)
import CryptoKit
#endif

/// Hash Checker (Ted, 2026-12-06; the Windows and Linux editions' Hash Checker): works out MD5, SHA-1, SHA-256, SHA-384 and
/// SHA-512 of a file in one read, reads lists of expected hashes in the formats people meet (shasum/sha256sum, BSD and macOS
/// "SHA256 (name) = hash", certutil, PowerShell Get-FileHash, bare hashes) and checks files against them. Read-only and local:
/// files are only read and nothing goes online.
public enum HashChecker {
    public static let kinds = ["md5", "sha1", "sha256", "sha384", "sha512"]
    public static let names = ["md5": "MD5", "sha1": "SHA-1", "sha256": "SHA-256", "sha384": "SHA-384", "sha512": "SHA-512"]
    static let byLength = [32: "md5", 40: "sha1", 64: "sha256", 96: "sha384", 128: "sha512"]
    static let labels = ["MD5": "md5", "SHA1": "sha1", "SHA256": "sha256", "SHA2256": "sha256", "SHA384": "sha384",
                         "SHA2384": "sha384", "SHA512": "sha512", "SHA2512": "sha512"]
    static let listExtensions = [".md5", ".sha1", ".sha256", ".sha384", ".sha512", ".md5sum", ".sha1sum", ".sha256sum",
                                 ".sha384sum", ".sha512sum"]
    static let listNames = ["MD5SUMS", "SHA1SUMS", "SHA256SUMS", "SHA384SUMS", "SHA512SUMS", "CHECKSUMS"]
    static let chunk = 4 << 20

    public enum Verdict: String, Sendable { case noList, verified, mismatch, notInList }
    public static let verdictText: [Verdict: String] = [.noList: "", .verified: "Verified", .mismatch: "Doesn't Match",
                                                        .notInList: "Not in the List"]

    /// One hash from a pasted or loaded list, with the file name it was listed for (nil for a bare hash).
    public struct Expected: Equatable, Sendable {
        public var kind: String
        public var hash: String
        public var name: String?
        public var line: Int
    }

    public struct FileHashes: Identifiable, Equatable, Sendable {
        public var path: String
        public var size: Int64
        public var hashes: [String: String]
        public var id: String { path }
        public init(path: String, size: Int64, hashes: [String: String]) {
            self.path = path
            self.size = size
            self.hashes = hashes
        }
    }

    public struct Check: Equatable, Sendable {
        public var verdict: Verdict
        public var kind: String? = nil
        public var entry: Expected? = nil
    }

    public static func kind(forLength length: Int) -> String? { byLength[length] }

    /// The kind an algorithm label names ("SHA256", "sha-1", "SHA2-256", "MD5"), or nil.
    public static func kind(forLabel label: String) -> String? {
        labels[label.uppercased().filter { $0.isLetter || $0.isNumber }]
    }

    /// True for a checksum list (game.iso.sha256, SHA256SUMS, files.md5): it's read as a list, not hashed.
    public static func isListFile(_ path: String) -> Bool {
        let name = (path as NSString).lastPathComponent
        let stem = name.contains(".") ? String(name[..<name.lastIndex(of: ".")!]) : name
        return listExtensions.contains { name.lowercased().hasSuffix($0) } || listNames.contains(name.uppercased())
            || listNames.contains(stem.uppercased())
    }

    /// A hash as typed or pasted, without spaces, dashes or colons, in lowercase.
    public static func normalize(_ text: String) -> String {
        text.filter { !$0.isWhitespace && $0 != ":" && $0 != "-" }.lowercased()
    }

    /// One line of a checksum file the way shasum writes it in binary mode; shasum -c and most tools read it.
    public static func checksumLine(_ digest: String, _ name: String) -> String { "\(digest) *\(name)" }

    public static func hashFile(for path: String, kind: String) -> String { path + "." + kind }

    /// Writes the hash file beside a file, naming it by file name only. Returns its path.
    public static func writeHashFile(_ path: String, kind: String, digest: String) throws -> String {
        let target = hashFile(for: path, kind: kind)
        try (checksumLine(digest, (path as NSString).lastPathComponent) + "\n").write(toFile: target, atomically: true, encoding: .utf8)
        return target
    }

    /// Reads the file once and returns every kind's lowercase hex. nil when it can't be read or Stop was pressed.
    public static func compute(_ path: String, progress: ((Int64) -> Void)? = nil, cancel: ScanCancel? = nil) -> FileHashes? {
        guard let handle = FileHandle(forReadingAtPath: path) else { return nil }
        defer { try? handle.close() }
        let size = Int64(FS.info(path)?.size ?? 0)
        #if canImport(CryptoKit)
        // Each kind works on its own thread (speed review, as Windows 0.9.66), so all five take about as long as the slowest.
        final class Kinds: @unchecked Sendable {
            var md5 = Insecure.MD5(), sha1 = Insecure.SHA1(), sha256 = SHA256(), sha384 = SHA384(), sha512 = SHA512()
        }
        let kinds = Kinds()
        var done: Int64 = 0
        while true {
            if cancel?.isSet == true { return nil }
            let block: Data
            do { block = try handle.read(upToCount: chunk) ?? Data() } catch { return nil }   // nil is the end of the file
            if block.isEmpty { break }
            DispatchQueue.concurrentPerform(iterations: 5) { kind in
                switch kind {
                case 0: kinds.md5.update(data: block)
                case 1: kinds.sha1.update(data: block)
                case 2: kinds.sha256.update(data: block)
                case 3: kinds.sha384.update(data: block)
                default: kinds.sha512.update(data: block)
                }
            }
            done += Int64(block.count)
            progress?(done)
        }
        let md5 = kinds.md5, sha1 = kinds.sha1, sha256 = kinds.sha256, sha384 = kinds.sha384, sha512 = kinds.sha512
        func hex<D: Sequence>(_ digest: D) -> String where D.Element == UInt8 { digest.map { String(format: "%02x", $0) }.joined() }
        return FileHashes(path: path, size: size, hashes: ["md5": hex(md5.finalize()), "sha1": hex(sha1.finalize()),
                                                           "sha256": hex(sha256.finalize()), "sha384": hex(sha384.finalize()),
                                                           "sha512": hex(sha512.finalize())])
        #else
        return FileHashes(path: path, size: size, hashes: [:])
        #endif
    }

    // MARK: Lists

    static func regex(_ pattern: String, _ options: NSRegularExpression.Options = []) -> NSRegularExpression {
        try! NSRegularExpression(pattern: pattern, options: options)
    }

    static let bsd = regex(#"^(?<alg>[A-Za-z0-9-]+)\s*\((?<name>.*)\)\s*=\s*(?<hash>[0-9A-Fa-f]+)$"#)
    static let certutil = regex(#"^(?<alg>[A-Za-z0-9-]+) hash of (?:file )?(?<name>.+?):?$"#, .caseInsensitive)
    static let psPath = regex(#"^Path\s*:\s*(?<name>.+)$"#, .caseInsensitive)
    static let hexToken = regex(#"(?<![0-9A-Fa-f])[0-9A-Fa-f]{32,128}(?![0-9A-Fa-f])"#)
    static let spaced = regex(#"^(?:[0-9A-Fa-f]{2}[ :-]?){16,64}$"#)
    static let hashPrefix = regex(#"^(?:Hash\s*:|Hash$|[:=,|])\s*"#, .caseInsensitive)

    static func match(_ re: NSRegularExpression, _ text: String) -> NSTextCheckingResult? {
        re.firstMatch(in: text, range: NSRange(text.startIndex..., in: text))
    }

    static func group(_ m: NSTextCheckingResult, _ name: String, _ text: String) -> String {
        Range(m.range(withName: name), in: text).map { String(text[$0]) } ?? ""
    }

    static func cleanName(_ name: String) -> String? {
        var n = name.trimmingCharacters(in: .whitespaces)
        if n.hasPrefix("*") { n.removeFirst() }
        n = n.trimmingCharacters(in: .whitespaces).trimmingCharacters(in: CharacterSet(charactersIn: "\"")).trimmingCharacters(in: .whitespaces)
        return n.isEmpty ? nil : n
    }

    /// Every hash in a list. A line can be "hash  name" or "hash *name" (shasum), "SHA256 (name) = hash" (BSD, macOS),
    /// certutil's "SHA256 hash of name:" followed by the hash, a PowerShell Get-FileHash table or list, "name hash", or just a
    /// hash. Lines starting with # or ; are comments; hashes of other lengths are skipped.
    public static func parseList(_ text: String) -> [Expected] {
        var found: [Expected] = []
        var pending: String?
        let lines = text.replacingOccurrences(of: "\r\n", with: "\n").components(separatedBy: "\n")
        for (index, raw) in lines.enumerated() {
            let number = index + 1
            var line = raw.trimmingCharacters(in: .whitespaces)
            while line.hasPrefix("\u{FEFF}") { line.removeFirst() }
            if line.isEmpty || line.hasPrefix("#") || line.hasPrefix(";") { continue }
            if let m = match(bsd, line) {
                let hash = group(m, "hash", line)
                if let byLen = kind(forLength: hash.count) {
                    found.append(Expected(kind: kind(forLabel: group(m, "alg", line)) ?? byLen, hash: hash.lowercased(),
                                          name: cleanName(group(m, "name", line)), line: number))
                    continue
                }
            }
            if let m = match(certutil, line), kind(forLabel: group(m, "alg", line)) != nil {
                pending = cleanName(group(m, "name", line))
                continue
            }
            if match(spaced, line) != nil, let k = kind(forLength: normalize(line).count) {
                found.append(Expected(kind: k, hash: normalize(line), name: pending, line: number))
                pending = nil
                continue
            }
            if let m = match(psPath, line), let last = found.last, last.name == nil, last.line == number - 1 {
                found[found.count - 1].name = cleanName(group(m, "name", line))
                continue
            }
            let tokens = hexToken.matches(in: line, range: NSRange(line.startIndex..., in: line))
            guard let token = tokens.first(where: { kind(forLength: $0.range.length) != nil }),
                  let range = Range(token.range, in: line) else { continue }
            let hash = String(line[range])
            var rest = (String(line[..<range.lowerBound]) + " " + String(line[range.upperBound...])).trimmingCharacters(in: .whitespaces)
            let words = rest.split(separator: " ", maxSplits: 1, omittingEmptySubsequences: true).map(String.init)
            // The hash's length decides its kind; a label such as "SHA256" only has to come off the name.
            if let first = words.first, kind(forLabel: first) != nil, words.count == 1 || rest.hasPrefix(first + " ") {
                rest = words.count > 1 ? words[1] : ""
            }
            rest = hashPrefix.stringByReplacingMatches(in: rest, range: NSRange(rest.startIndex..., in: rest), withTemplate: "")
                .trimmingCharacters(in: .whitespaces)
            while let last = rest.last, ":,|".contains(last) { rest.removeLast() }
            found.append(Expected(kind: kind(forLength: hash.count)!, hash: hash.lowercased(),
                                  name: cleanName(rest.trimmingCharacters(in: .whitespaces)), line: number))
        }
        return found
    }

    static func resolved(_ listed: String, in folder: String?) -> String? {
        let name = listed.replacingOccurrences(of: "\\", with: "/")
        if name.hasPrefix("/") { return FileTools.clean(name) }
        guard let folder else { return nil }
        return FileTools.clean(folder + "/" + name)
    }

    /// True when a listed name is this file: the same full path (relative names count from the list's folder), else the same
    /// file name.
    public static func nameMatches(_ entry: Expected, _ path: String, listFolder: String? = nil) -> Bool {
        guard let listed = entry.name else { return false }
        if let full = resolved(listed, in: listFolder), full == FileTools.clean(path) { return true }
        return (listed.replacingOccurrences(of: "\\", with: "/") as NSString).lastPathComponent == (path as NSString).lastPathComponent
    }

    /// How one file compares with the list. When the list names the file its hash must match one of those entries (else
    /// Doesn't Match); otherwise any entry with the same hash verifies it (a bare hash from a download page, a renamed file).
    public static func check(_ file: FileHashes, _ expected: [Expected], listFolder: String? = nil) -> Check {
        if expected.isEmpty { return Check(verdict: .noList) }
        func same(_ e: Expected) -> Bool { file.hashes[e.kind] == e.hash }
        let named = expected.filter { nameMatches($0, file.path, listFolder: listFolder) }
        if !named.isEmpty {
            if let hit = named.first(where: same) { return Check(verdict: .verified, kind: hit.kind, entry: hit) }
            return Check(verdict: .mismatch, kind: named[0].kind, entry: named[0])
        }
        if let hit = expected.first(where: same) { return Check(verdict: .verified, kind: hit.kind, entry: hit) }
        return Check(verdict: .notInList)
    }

    /// The files a loaded list names that exist beside it (so loading SHA256SUMS adds the files it lists).
    public static func listedFiles(_ expected: [Expected], listFolder: String) -> [String] {
        var paths: [String] = []
        for entry in expected {
            guard let name = entry.name, let full = resolved(name, in: listFolder), FS.info(full)?.kind == .file,
                  !paths.contains(full) else { continue }
            paths.append(full)
        }
        return paths
    }

    /// Every regular file under folder (not following links), A to Z, for Add Folder.
    public static func files(in folder: String) -> [String] {
        var found: [String] = []
        var stack = [folder]
        while let current = stack.popLast() {
            guard let names = try? FileManager.default.contentsOfDirectory(atPath: current) else { continue }
            for name in names.sorted() {
                let path = current + "/" + name
                switch FS.info(path)?.kind {
                case .file: found.append(path)
                case .directory: stack.append(path)
                default: break
                }
            }
        }
        return found.sorted()
    }

    /// Cmd+F: a file matches by any part of its name or of any of its hashes.
    public static func matchesSearch(_ file: FileHashes, _ text: String) -> Bool {
        let query = text.trimmingCharacters(in: .whitespaces).lowercased()
        if query.isEmpty || (file.path as NSString).lastPathComponent.lowercased().contains(query) { return true }
        let bare = normalize(query)
        return !bare.isEmpty && file.hashes.values.contains { $0.contains(bare) }
    }
}
