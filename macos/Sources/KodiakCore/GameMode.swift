import Foundation

/// Game Mode (Ted, 2026-12-20, from Kodiak Snap; the same rules as Windows 0.9.78's Core GameMode): while a game, or anything
/// else full screen, is the app in front, Kodiak Cleaner steps aside. Pop-ups and notices wait until it ends, and so do
/// scheduled cleanings, scheduled Drive Health scans and Tools That Are Due. One switch (on); the details are sub-settings:
/// full-screen apps, games (game stores' folders and apps the App Store files under Games), and Always / Never lists of app
/// names with * for any letters.
public enum GameMode {
    public static let lookEvery: TimeInterval = 15
    public static let longestWait: TimeInterval = 4 * 3600

    /// Folders game stores install games into. An app inside one counts as a game (Games Installed by Game Stores).
    public static let storeFolders = ["/steamapps/common/", "/Epic Games/", "/GOG Galaxy/Games/", "/GOG Games/", "/Battle.net/",
                                      "/Riot Games/", "/EA Games/", "/Ubisoft Game Launcher/games/", "/Amazon Games/Library/",
                                      "/itch/apps/", "/CrossOver/", "/Whisky/"]

    /// What is in front: the app's path, whether one of its windows covers its screen, whether it's the desktop (Finder,
    /// Dock), and whether the app says it's a game (LSApplicationCategoryType public.app-category.*-games).
    public struct Look: Sendable {
        public var path: String?
        public var coversScreen: Bool
        public var isDesktop: Bool
        public var isGameApp: Bool
        public init(path: String?, coversScreen: Bool, isDesktop: Bool = false, isGameApp: Bool = false) {
            self.path = path
            self.coversScreen = coversScreen
            self.isDesktop = isDesktop
            self.isGameApp = isGameApp
        }
    }

    public static func gameFor(_ look: Look, on: Bool, fullScreen: Bool, gameStores: Bool, always: [String], never: [String],
                               own: String = "Kodiak Cleaner") -> String? {
        guard on, let path = look.path, !path.isEmpty, !look.isDesktop else { return nil }
        let name = fileName(path)
        guard !name.isEmpty, shown(name) != own, !shown(name).hasPrefix("Kodiak") else { return nil }
        if never.contains(where: { matches(name, $0) }) { return nil }
        if always.contains(where: { matches(name, $0) }) { return shown(name) }
        if gameStores && (look.isGameApp || fromGameStore(path)) { return shown(name) }
        if fullScreen && look.coversScreen { return shown(name) }
        return nil
    }

    public static func fromGameStore(_ path: String) -> Bool {
        let p = path.replacingOccurrences(of: "\\", with: "/").lowercased()
        return storeFolders.contains { p.contains($0.lowercased()) }
    }

    /// A file name against a list entry: whole name, any letter case, * for any letters ("Steam.app" also matches "Steam").
    public static func matches(_ name: String, _ pattern: String) -> Bool {
        let p = fileName(pattern.trimmingCharacters(in: .whitespaces))
        guard !p.isEmpty else { return false }
        let regex = "^" + NSRegularExpression.escapedPattern(for: p).replacingOccurrences(of: "\\*", with: ".*") + "$"
        let test = { (s: String) in s.range(of: regex, options: [.regularExpression, .caseInsensitive]) != nil }
        return test(name) || test(shown(name)) || test(name + ".app")
    }

    public static func entry(_ text: String) -> String {
        let name = fileName(text.trimmingCharacters(in: .whitespaces).trimmingCharacters(in: CharacterSet(charactersIn: "\"")))
        return name.rangeOfCharacter(from: CharacterSet(charactersIn: "|<>\":?")) == nil ? name : ""
    }

    /// Program names, sorted, without repeats (any letter case) or bad entries.
    public static func clean(_ names: [String]) -> [String] {
        var seen: [String: String] = [:]
        for n in names {
            let e = entry(n)
            if !e.isEmpty, seen[e.lowercased()] == nil { seen[e.lowercased()] = e }
        }
        return seen.values.sorted { $0.lowercased() < $1.lowercased() }
    }

    public static func heldText(_ count: Int) -> String {
        count == 1 ? "1 pop-up waited while you played." : "\(count) pop-ups waited while you played."
    }

    static func fileName(_ path: String) -> String {
        var p = path.replacingOccurrences(of: "\\", with: "/")
        while p.hasSuffix("/") { p.removeLast() }
        return p.split(separator: "/").last.map(String.init) ?? p
    }

    static func shown(_ name: String) -> String {
        let lower = name.lowercased()
        return lower.hasSuffix(".app") || lower.hasSuffix(".exe") ? String(name.dropLast(4)) : name
    }
}

/// Animation Speed (Ted, 2026-12-20, from Kodiak Snap; as Windows' AnimationSpeed): fast, medium (as before) or slow.
public enum AnimationSpeed {
    public static let choices = ["fast", "medium", "slow"]
    public static func label(_ value: String) -> String { normalize(value).capitalized }
    public static func normalize(_ value: String) -> String {
        let v = value.trimmingCharacters(in: .whitespaces).lowercased()
        return choices.contains(v) ? v : "medium"
    }
    public static func factor(_ value: String) -> Double {
        switch normalize(value) {
        case "fast": return 0.7
        case "slow": return 1.5
        default: return 1.0
        }
    }
}
