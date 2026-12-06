import Foundation
#if canImport(Darwin)
import Darwin
#else
import Glibc
#endif
#if canImport(ImageIO)
import ImageIO
#endif

/// Mass Rename (the Windows edition's MassRenamer, same rules as Linux): renames a set of files by a pattern. Nothing is
/// renamed until the preview is accepted; every rename is written to a journal first so Undo Last Rename can put the names
/// back. Rules apply in this order: the pattern builds the new name, Find and Replace edits it, then letter case, tidy
/// spaces and the extension.
public enum MassRename {
    // Choices, A to Z (As Is first by the alphabet, and the default).
    public static let cases = [("asis", "As Is"), ("lower", "Lower Case"), ("sentence", "Sentence Case"), ("title", "Title Case"), ("upper", "Upper Case")]
    public static let extensions = [("asis", "As Is"), ("changeto", "Change To"), ("lower", "Lower Case"), ("upper", "Upper Case")]
    public static let orders = [("created", "Date Created"), ("modified", "Date Modified"), ("name", "Name"), ("size", "Size")]

    /// The tokens a pattern can use, A to Z, with what each becomes.
    public static let tokens = [
        ("{created}", "date created, as 2026-10-12 (or {created:yyyy-MM-dd HH.mm})"),
        ("{ext}", "the current extension, without the dot"),
        ("{folder}", "the name of the folder the file is in"),
        ("{modified}", "date modified (or {modified:yyyy-MM-dd HH.mm})"),
        ("{name}", "the current name without the extension (or {name:1-5} for characters 1 to 5)"),
        ("{num}", "a number that counts up, padded to the Digits setting (or {num:3} for 3 digits)"),
        ("{taken}", "a picture's date taken, or date modified when it has none"),
    ]
    /// Ready-made patterns, A to Z by name.
    public static let examples = [
        ("Folder Name and Number", "{folder} {num:3}"),
        ("Number First", "{num:2} - {name}"),
        ("Original Name", "{name}"),
        ("Photos by Date Taken", "{taken} {num:3}"),
    ]

    static let tokenRegex = try! NSRegularExpression(pattern: #"\{(name|ext|num|folder|modified|created|taken)(?::([^{}]*))?\}"#,
                                                     options: [.caseInsensitive])
    static let minorWords: Set<String> = ["a", "an", "and", "as", "at", "but", "by", "for", "from", "if", "in", "nor", "of", "on", "or",
                                          "so", "the", "to", "up", "vs", "via", "with", "yet"]

    public struct File: Hashable, Sendable {
        public var path: String
        public var size: Int64
        public var modified: Date
        public var created: Date
        public var taken: Date?
        public init(path: String, size: Int64, modified: Date, created: Date, taken: Date? = nil) {
            self.path = path; self.size = size; self.modified = modified; self.created = created; self.taken = taken
        }
        public var name: String { (path as NSString).lastPathComponent }
        public var folder: String { (path as NSString).deletingLastPathComponent }
    }

    public struct Rules: Equatable, Sendable {
        public var pattern = "{name}"
        public var find = ""
        public var replace = ""
        public var matchCase = false
        public var useRegex = false
        public var letterCase = "asis"
        public var extensionRule = "asis"
        public var newExtension = ""
        public var tidySpaces = true
        public var start = 1
        public var step = 1
        public var digits = 1
        public var order = "name"
        public init() {}
    }

    public enum State: String, Sendable { case ready = "Ready", unchanged = "Unchanged", problem = "Problem", skipped = "Skipped" }

    public struct PlanItem: Identifiable, Sendable {
        public var file: File
        public var newName: String
        public var state: State
        public var note: String
        public var id: String { file.path }
        public var newPath: String { (file.folder as NSString).appendingPathComponent(newName) }
    }

    public struct Move: Codable, Equatable, Sendable {
        public var from: String
        public var to: String
        public init(from: String, to: String) { self.from = from; self.to = to }
    }

    public struct Outcome: Sendable {
        public var done: [Move] = []
        public var failed: [(path: String, reason: String)] = []
    }

    public struct PatternError: Error {}

    public static func usesTaken(_ pattern: String) -> Bool { pattern.lowercased().contains("{taken") }

    /// Orders "file 2" before "file 10", the way Finder does.
    public static func natural(_ a: String, _ b: String) -> Bool {
        a.compare(b, options: [.caseInsensitive, .numeric]) == .orderedAscending
    }

    public static func ordered(_ files: [File], _ order: String) -> [File] {
        files.sorted { x, y in
            switch order {
            case "created": return x.created != y.created ? x.created < y.created : natural(x.path, y.path)
            case "modified": return x.modified != y.modified ? x.modified < y.modified : natural(x.path, y.path)
            case "size": return x.size != y.size ? x.size < y.size : natural(x.path, y.path)
            default:
                if x.folder != y.folder { return natural(x.folder, y.folder) }
                return natural(x.name, y.name)
            }
        }
    }

    static func format(_ date: Date, _ spec: String?) -> String {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        let trimmed = spec?.trimmingCharacters(in: .whitespaces) ?? ""
        formatter.dateFormat = trimmed.isEmpty ? "yyyy-MM-dd" : trimmed
        return formatter.string(from: date)
    }

    /// "3" is the first 3 characters, "2-5" characters 2 to 5, "-4" the last 4 (counted from 1, like a person would).
    static func slice(_ text: String, _ arg: String) -> String {
        let chars = Array(text)
        let spec = arg.trimmingCharacters(in: .whitespaces)
        guard spec.allSatisfy({ $0.isNumber || $0 == "-" }), spec.filter({ $0 == "-" }).count <= 1 else { return text }
        let parts = spec.split(separator: "-", omittingEmptySubsequences: false).map(String.init)
        if parts.count == 1 {
            let a = Int(parts[0]) ?? 0
            return a <= 0 ? text : String(chars.prefix(a))
        }
        let a = Int(parts[0]) ?? 0, b = Int(parts[1]) ?? 0
        if parts[0].isEmpty { return b <= 0 ? text : String(chars.suffix(b)) }
        let from = max(1, a) - 1
        if from >= chars.count { return "" }
        let to = parts[1].isEmpty ? chars.count : min(chars.count, max(b, from + 1))
        return String(chars[from..<to])
    }

    public static func applyCase(_ text: String, _ mode: String) -> String {
        switch mode {
        case "lower": return text.lowercased()
        case "upper": return text.uppercased()
        case "title":
            // Every word starts with a capital except short joining words inside the name; apostrophes stay inside words.
            let lower = text.lowercased()
            let regex = try! NSRegularExpression(pattern: #"[\p{L}\p{N}]+(?:['’][\p{L}\p{N}]+)*"#)
            let ns = lower as NSString
            let words = regex.matches(in: lower, range: NSRange(location: 0, length: ns.length))
            let result = NSMutableString(string: lower)
            for (n, word) in words.enumerated() {
                let value = ns.substring(with: word.range)
                if n > 0, n < words.count - 1, minorWords.contains(value) { continue }
                let first = NSRange(location: word.range.location, length: (value as NSString).rangeOfComposedCharacterSequence(at: 0).length)
                result.replaceCharacters(in: first, with: ns.substring(with: first).uppercased())
            }
            return result as String
        case "sentence":
            let lower = text.lowercased()
            guard let i = lower.firstIndex(where: \.isLetter) else { return lower }
            return lower[..<i] + lower[i].uppercased() + lower[lower.index(after: i)...]
        default: return text
        }
    }

    static func split(_ name: String) -> (String, String) {
        // ".zshrc" is a name with no extension.
        guard let dot = name.lastIndex(of: "."), dot != name.startIndex else { return (name, "") }
        return (String(name[..<dot]), String(name[name.index(after: dot)...]))
    }

    /// The new name for one file (index counts from 0 in numbering order). Throws PatternError for a bad expression.
    public static func newName(_ file: File, _ rules: Rules, index: Int) throws -> String {
        let (stem, ext) = split(file.name)
        let pattern = rules.pattern as NSString
        var result = ""
        var last = 0
        for m in tokenRegex.matches(in: rules.pattern, range: NSRange(location: 0, length: pattern.length)) {
            result += pattern.substring(with: NSRange(location: last, length: m.range.location - last))
            let token = pattern.substring(with: m.range(at: 1)).lowercased()
            let arg: String? = m.range(at: 2).location == NSNotFound ? nil : pattern.substring(with: m.range(at: 2))
            switch token {
            case "name": result += arg.map { slice(stem, $0) } ?? stem
            case "ext": result += ext
            case "folder": result += (file.folder as NSString).lastPathComponent
            case "num":
                let digits = arg.flatMap { Int($0) } ?? rules.digits
                let value = rules.start + index * rules.step
                let text = String(abs(value))
                let padded = String(repeating: "0", count: max(0, min(max(digits, 1), 12) - text.count)) + text
                result += value < 0 ? "-" + padded : padded
            case "created": result += format(file.created, arg)
            case "taken": result += format(file.taken ?? file.modified, arg)
            default: result += format(file.modified, arg)
            }
            last = m.range.location + m.range.length
        }
        result += pattern.substring(from: last)

        if !rules.find.isEmpty {
            let options: NSRegularExpression.Options = rules.matchCase ? [] : [.caseInsensitive]
            if rules.useRegex {
                guard let regex = try? NSRegularExpression(pattern: rules.find, options: options) else { throw PatternError() }
                result = regex.stringByReplacingMatches(in: result, range: NSRange(location: 0, length: (result as NSString).length),
                                                        withTemplate: rules.replace)
            } else {
                result = result.replacingOccurrences(of: rules.find, with: rules.replace,
                                                     options: rules.matchCase ? [] : [.caseInsensitive])
            }
        }
        result = applyCase(result, rules.letterCase)
        if rules.tidySpaces {
            result = result.components(separatedBy: .whitespacesAndNewlines).filter { !$0.isEmpty }.joined(separator: " ")
        }
        let newExt: String
        switch rules.extensionRule {
        case "changeto": newExt = String(rules.newExtension.trimmingCharacters(in: .whitespaces).drop { $0 == "." })
        case "lower": newExt = ext.lowercased()
        case "upper": newExt = ext.uppercased()
        default: newExt = ext
        }
        return newExt.isEmpty ? result : "\(result).\(newExt)"
    }

    /// Why macOS wouldn't accept this file name, or nil when it's fine.
    public static func whyInvalid(_ name: String) -> String? {
        if name.trimmingCharacters(in: .whitespaces).isEmpty || (name.hasPrefix(".") && name.allSatisfy { $0 == "." }) {
            return "The new name is empty."
        }
        if name.contains("/") { return "A name can't have / in it." }
        if name.contains(":") { return "Finder doesn't allow : in a name." }
        if name.unicodeScalars.contains(where: { $0.value < 32 }) { return "The new name has a hidden control character." }
        if name.utf8.count > 255 { return "The new name is longer than macOS allows (255 bytes)." }
        return nil
    }

    /// The preview. `existing` maps each folder to the names already in it; nothing is read from disk here.
    public static func plan(_ files: [File], _ rules: Rules, existing: [String: Set<String>], skipped: Set<String> = []) -> [PlanItem] {
        var names: [(File, String?, String?)] = []
        var index = 0
        for file in ordered(files, rules.order) {
            if skipped.contains(file.path) { names.append((file, nil, nil)); continue }
            if let name = try? newName(file, rules, index: index) {
                names.append((file, name, nil))
                index += 1
            } else {
                names.append((file, file.name, "Find isn't a valid regular expression."))
            }
        }
        var leaving = Set<String>(), targets: [String: Int] = [:]
        for (file, name, _) in names {
            let final = name.map { (file.folder as NSString).appendingPathComponent($0) } ?? file.path
            targets[final.lowercased(), default: 0] += 1   // the Mac's disks ignore letter case
            if let name, name.lowercased() != file.name.lowercased() { leaving.insert(file.path.lowercased()) }
        }
        return names.map { file, name, error in
            guard let name else { return PlanItem(file: file, newName: file.name, state: .skipped, note: "Not ticked") }
            if let error { return PlanItem(file: file, newName: name, state: .problem, note: error) }
            if name == file.name { return PlanItem(file: file, newName: name, state: .unchanged, note: "No change") }
            if let why = whyInvalid(name) { return PlanItem(file: file, newName: name, state: .problem, note: why) }
            let final = (file.folder as NSString).appendingPathComponent(name).lowercased()
            if targets[final, default: 0] > 1 {
                return PlanItem(file: file, newName: name, state: .problem, note: "Another file would get the same name.")
            }
            let caseOnly = name.lowercased() == file.name.lowercased()
            let there = existing[file.folder].map { Set($0.map { $0.lowercased() }) } ?? []
            if !caseOnly, there.contains(name.lowercased()), !leaving.contains(final) {
                return PlanItem(file: file, newName: name, state: .problem, note: "A file with this name is already in the folder.")
            }
            return PlanItem(file: file, newName: name, state: .ready, note: caseOnly ? "Letter case only" : "")
        }
    }

    // MARK: Renaming and the journal

    public struct Journal: Codable, Sendable {
        public var when: Date
        public var moves: [Move]
        public var done: Bool
    }

    public static var journalPath: String { Paths.backups + "/Mass Rename/last-rename.json" }

    public static func saveJournal(_ path: String, _ journal: Journal) {
        try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        encoder.dateEncodingStrategy = .iso8601
        if let data = try? encoder.encode(journal) { try? data.write(to: URL(fileURLWithPath: path), options: .atomic) }
    }

    public static func loadJournal(_ path: String? = nil) -> Journal? {
        guard let data = FileManager.default.contents(atPath: path ?? journalPath) else { return nil }
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        return try? decoder.decode(Journal.self, from: data)
    }

    static func exists(_ path: String) -> Bool {
        (try? FileManager.default.attributesOfItem(atPath: path)) != nil   // links count too
    }

    /// Renames in two steps (each to a temporary name, then to its new name) so files can swap names and a change of letter
    /// case alone works. A file that fails keeps its old name. The journal is written first and rewritten with what was done.
    public static func rename(_ moves: [Move], journal: String?) -> Outcome {
        var outcome = Outcome()
        var staged: [(Move, String)] = []
        if let journal { saveJournal(journal, Journal(when: Date(), moves: moves, done: false)) }
        let fm = FileManager.default
        for move in moves {
            let temp = ((move.from as NSString).deletingLastPathComponent as NSString)
                .appendingPathComponent("~kodiak-rename-\(UUID().uuidString).tmp")
            do {
                try fm.moveItem(atPath: move.from, toPath: temp)
                staged.append((move, temp))
            } catch {
                outcome.failed.append((move.from, reason(error)))
            }
        }
        for (move, temp) in staged {
            do {
                if exists(move.to) { throw CocoaError(.fileWriteFileExists) }
                try fm.moveItem(atPath: temp, toPath: move.to)
                outcome.done.append(move)
            } catch {
                outcome.failed.append((move.from, (error as? CocoaError)?.code == .fileWriteFileExists ? "Another file now has that name." : reason(error)))
                if (try? fm.moveItem(atPath: temp, toPath: move.from)) == nil {
                    outcome.done.append(Move(from: move.from, to: temp))   // never lose track of a file
                }
            }
        }
        if let journal {
            if outcome.done.isEmpty { try? fm.removeItem(atPath: journal) }
            else { saveJournal(journal, Journal(when: Date(), moves: outcome.done, done: true)) }
        }
        return outcome
    }

    /// Puts back the names in a journal. Files renamed again or removed since then are left alone.
    public static func undo(_ journal: Journal, path: String?) -> Outcome {
        var back: [Move] = [], failed: [(path: String, reason: String)] = []
        let freed = Set(journal.moves.filter { exists($0.to) }.map(\.to))
        for move in journal.moves {
            if !exists(move.to) {
                failed.append((move.to, "It was moved, renamed or removed since."))
            } else if exists(move.from), !freed.contains(move.from), move.from.lowercased() != move.to.lowercased() {
                failed.append((move.to, "Another file now has its old name."))
            } else {
                back.append(Move(from: move.to, to: move.from))
            }
        }
        var outcome = rename(back, journal: nil)
        if let path { try? FileManager.default.removeItem(atPath: path) }
        outcome.failed = failed + outcome.failed
        return outcome
    }

    static func reason(_ error: Error) -> String {
        switch (error as? CocoaError)?.code {
        case .fileReadNoPermission?, .fileWriteNoPermission?: return "Access was denied."
        case .fileNoSuchFile?, .fileReadNoSuchFile?: return "It's no longer there."
        default: return "macOS couldn't rename it."
        }
    }

    // MARK: Finding the files

    /// Why Mass Rename won't work in this folder, or nil. Only the home folder (not Library or hidden folders) and
    /// external drives under /Volumes are offered, so system and app files are never renamed.
    public static func folderProblem(_ path: String) -> String? {
        var dir: ObjCBool = false
        guard FileManager.default.fileExists(atPath: path, isDirectory: &dir), dir.boolValue else {
            return "That folder doesn't exist any more. Choose another one."
        }
        let real = Paths.real(path)
        let home = Paths.real(Paths.home)
        if real == home { return nil }
        if real.hasPrefix(home + "/") {
            let rel = real.dropFirst(home.count + 1).split(separator: "/")
            if rel.first == "Library" || rel.contains(where: { $0.hasPrefix(".") }) || rel.contains(where: { $0.hasSuffix(".app") }) {
                return "Library, app and hidden folders hold settings, so their files aren't renamed here."
            }
            return nil
        }
        if real.hasPrefix("/Volumes/") { return nil }
        return "Choose a folder in your home folder or on an external drive. System and app files are never renamed."
    }

    /// " *.jpg; png" -> ["*.jpg", "*.png"].
    public static func filterPatterns(_ text: String) -> [String] {
        text.split(whereSeparator: { ";, \t".contains($0) }).map(String.init).map { part in
            if part.contains(where: { "*?[".contains($0) }) { return part }
            let bare = part.drop { $0 == "." }
            return bare.contains(".") ? part : "*." + bare
        }
    }

    static func matches(_ name: String, _ pattern: String) -> Bool {
        fnmatch(pattern.lowercased(), name.lowercased(), 0) == 0
    }

    /// The files to rename in root (and its subfolders when deep). Hidden files, links and packages are skipped.
    public static func collect(_ root: String, deep: Bool, patterns: [String], cancelled: () -> Bool = { false })
        -> (files: [File], existing: [String: Set<String>]) {
        var files: [File] = [], existing: [String: Set<String>] = [:]
        var stack = [root]
        let fm = FileManager.default
        while let folder = stack.popLast(), !cancelled() {
            guard let names = try? fm.contentsOfDirectory(atPath: folder) else { continue }
            existing[folder] = Set(names)
            for name in names where !name.hasPrefix(".") {
                let path = (folder as NSString).appendingPathComponent(name)
                guard let attrs = try? fm.attributesOfItem(atPath: path), let type = attrs[.type] as? FileAttributeType else { continue }
                if type == .typeDirectory {
                    if deep, !name.hasSuffix(".app"), !name.hasSuffix(".photoslibrary") { stack.append(path) }
                    continue
                }
                guard type == .typeRegular else { continue }
                if !patterns.isEmpty, !patterns.contains(where: { matches(name, $0) }) { continue }
                let modified = attrs[.modificationDate] as? Date ?? Date()
                files.append(File(path: path, size: (attrs[.size] as? NSNumber)?.int64Value ?? 0, modified: modified,
                                  created: attrs[.creationDate] as? Date ?? modified))
            }
        }
        return (files, existing)
    }

    /// A picture's date taken (EXIF DateTimeOriginal), or nil.
    public static func dateTaken(_ path: String) -> Date? {
        #if canImport(ImageIO)
        guard let source = CGImageSourceCreateWithURL(URL(fileURLWithPath: path) as CFURL, nil),
              let props = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [String: Any],
              let exif = props[kCGImagePropertyExifDictionary as String] as? [String: Any],
              let text = exif[kCGImagePropertyExifDateTimeOriginal as String] as? String else { return nil }
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = "yyyy:MM:dd HH:mm:ss"
        return formatter.date(from: text)
        #else
        return nil
        #endif
    }
}
