import Foundation

/// One font file on this Mac.
public struct FontFile: Identifiable, Hashable, Sendable {
    public var id: String { path }
    public let path: String
    /// Name to show (the app fills it from the font itself; the file name until then).
    public var name: String
    /// PostScript name used to draw the preview ("" when unknown).
    public var postScript: String
    public let size: Int64
    /// "You", "Everyone" or "macOS".
    public let owner: String

    public init(path: String, name: String, postScript: String = "", size: Int64, owner: String) {
        self.path = path
        self.name = name
        self.postScript = postScript
        self.size = size
        self.owner = owner
    }

    /// Only your own fonts (in ~/Library/Fonts) can go to the Trash.
    public var removable: Bool { owner == Fonts.you }
}

/// Fonts (as the Windows and Linux editions, 2026-12-06): every font file on this Mac. Your own fonts can go to the Trash;
/// fonts for every account (/Library/Fonts) and the ones that came with macOS stay. No UI here.
public enum Fonts {
    public static let you = "You"
    public static let everyone = "Everyone"
    public static let macOS = "macOS"
    public static let extensions: Set<String> = ["ttf", "otf", "ttc", "otc", "dfont", "woff", "woff2"]

    public static func userFolder(home: String = NSHomeDirectory()) -> String { (home as NSString).appendingPathComponent("Library/Fonts") }

    /// The folders to read: yours first, then (when asked) everyone's and macOS's.
    public static func folders(includeSystem: Bool, home: String = NSHomeDirectory()) -> [(String, String)] {
        var list = [(userFolder(home: home), you)]
        if includeSystem {
            list += [("/Library/Fonts", everyone), ("/System/Library/Fonts", macOS)]
        }
        return list
    }

    public static func isFont(_ name: String) -> Bool { extensions.contains((name as NSString).pathExtension.lowercased()) }

    /// Font files in the folders (subfolders too), A to Z by name.
    public static func scan(includeSystem: Bool, home: String = NSHomeDirectory()) -> [FontFile] {
        var found: [FontFile] = []
        var seen = Set<String>()
        let fm = FileManager.default
        for (folder, owner) in folders(includeSystem: includeSystem, home: home) {
            guard let walker = fm.enumerator(atPath: folder) else { continue }
            while let rel = walker.nextObject() as? String {
                guard isFont(rel) else { continue }
                let path = (folder as NSString).appendingPathComponent(rel)
                guard !seen.contains(path), let attrs = try? fm.attributesOfItem(atPath: path),
                      (attrs[.type] as? FileAttributeType) == .typeRegular else { continue }
                seen.insert(path)
                let size = (attrs[.size] as? NSNumber)?.int64Value ?? 0
                found.append(FontFile(path: path, name: ((rel as NSString).lastPathComponent as NSString).deletingPathExtension, size: size, owner: owner))
            }
        }
        return sorted(found)
    }

    public static func sorted(_ fonts: [FontFile]) -> [FontFile] {
        fonts.sorted { a, b in
            let order = a.name.localizedCaseInsensitiveCompare(b.name)
            return order == .orderedSame ? a.path < b.path : order == .orderedAscending
        }
    }

    /// Search by name, file name or who the font is for.
    public static func matches(_ font: FontFile, query: String) -> Bool {
        let q = query.trimmingCharacters(in: .whitespaces)
        if q.isEmpty { return true }
        return [font.name, (font.path as NSString).lastPathComponent, font.owner].contains { $0.localizedCaseInsensitiveContains(q) }
    }

    /// Fonts installed more than once under the same name (the copies after the first).
    public static func duplicates(_ fonts: [FontFile]) -> [FontFile] {
        var seen = Set<String>()
        var extra: [FontFile] = []
        for f in fonts {
            let key = f.name.lowercased()
            if seen.contains(key) { extra.append(f) } else { seen.insert(key) }
        }
        return extra
    }

    /// Why a font can't be removed ("" when it can).
    public static func whyNot(_ font: FontFile) -> String {
        switch font.owner {
        case you: return ""
        case macOS: return "\(font.name) came with macOS and stays."
        default: return "\(font.name) is installed for every account on this Mac; remove it in Font Book."
        }
    }
}
