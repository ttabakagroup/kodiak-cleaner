import Foundation

/// Settings search sections (as the Windows edition, Ted 2026-12-09): Recent, Most Changed, Exact Matches and Similar
/// Settings, each with its own title. Similar Settings come from words with a related meaning: "night" finds Light or Dark,
/// "notification area" finds the menu bar settings. The same groups are in the Windows (SettingsRelated.cs) and Linux
/// (core/settings_search.py) editions; change all three together.
public enum SettingsSearch {
    public static let groups: [[String]] = [
        ["dark", "night", "black", "dim", "dark mode", "night mode"],
        ["light", "bright", "white", "day", "light mode"],
        ["night light", "blue light", "blue-light", "eye strain", "eyes", "warm", "warmth", "filter", "night mode", "evening", "sleep"],
        ["medium", "dusk", "in between", "middle", "softer", "not so bright"],
        ["theme", "color scheme", "colour", "color", "colors", "appearance", "look", "skin", "style", "palette"],
        ["accent", "highlight", "tint", "color"],
        ["text size", "font", "zoom", "bigger", "smaller", "larger", "scale", "magnify", "readability", "dpi", "read"],
        ["size", "compact", "dense", "density", "small screen", "laptop", "fit", "spacing", "room", "medium", "large", "zoom", "scale"],
        ["animation", "animations", "motion", "effects", "transitions", "movement", "fade", "slide"],
        ["tray", "notification area", "system tray", "clock", "taskbar", "menu bar", "icon"],
        ["minimize", "hide", "hidden", "tray", "background"],
        ["close", "exit", "quit", "x button"],
        ["startup", "start", "starts", "boot", "sign in", "log in", "login", "launch", "windows starts", "autostart", "when you log in"],
        ["update", "updates", "upgrade", "new version", "latest", "patch", "download", "install"],
        ["automatic", "automatically", "auto", "schedule", "scheduled", "unattended", "background", "without a window"],
        ["schedule", "how often", "interval", "frequency", "daily", "weekly", "monthly", "hourly", "every", "time"],
        ["reset", "default", "factory", "start over", "restore"],
        ["backup", "back up", "backups", "copy", "save", "export", "restore", "undo"],
        ["registry", "reg", "regedit", "keys"],
        ["log", "logs", "activity", "history", "record", "journal"],
        ["report", "reports", "summary", "results", "html"],
        ["delete", "remove", "erase", "clean", "cleaning", "wipe", "clear", "purge", "trash"],
        ["recycle bin", "trash", "bin", "deleted files"],
        ["temp", "temporary", "tmp", "cache"],
        ["cookies", "sign-ins", "signed in", "stay signed in", "sites", "browser"],
        ["privacy", "private", "tracking", "telemetry", "personal"],
        ["warning", "warn", "alert", "caution", "danger", "confirm", "ask", "prompt", "notify", "notification", "remind"],
        ["admin", "administrator", "elevated", "uac", "user account control", "permission", "rights", "run as"],
        ["sidebar", "navigation", "side panel", "favorites", "pinned", "pin", "menu"],
        ["tools", "utilities", "features", "apps"],
        ["command line", "cli", "terminal", "cmd", "command prompt", "powershell", "script", "scripts", "switches", "arguments", "batch"],
        ["progress", "progress bar", "percent", "status"],
        ["space", "disk space", "storage", "full", "almost full", "low space", "free space", "gb"],
        ["drive", "disk", "ssd", "hard drive", "storage", "volume"],
        ["supporter", "support", "ko-fi", "code", "license", "perks", "badge", "thanks"],
        ["beta", "test", "preview", "notice"],
        ["what's new", "changelog", "changes", "release notes", "new version"],
        ["jump list", "taskbar", "right-click", "context menu"],
        ["right-click", "context menu", "explorer", "recycle bin menu"],
        ["window", "size", "position", "maximize", "width"],
        ["settings file", "ini", "config", "configuration", "preferences", "options", "settings"],
        ["sort", "order", "arrange", "a to z", "alphabetical"],
        ["toolbar", "buttons", "ribbon"],
        ["paperclip", "lock", "width", "resize", "drag"],
        ["safe", "safety", "safeguard", "protect", "protection", "guard"],
        ["contact", "feedback", "bug", "help", "email", "report a bug"],
        ["faq", "help", "questions", "answers", "how to"],
        ["terms", "legal", "license", "agreement"],
        ["startup programs", "new programs", "apps that start", "programs that start"],
        ["simple", "advanced", "view", "mode", "one click"],
        ["rainbow", "colorful", "colourful"],
        ["due", "reminder", "remind", "overdue", "run them"],
    ]

    public static let sectionMax = 5
    public static let matchMax = 30
    public static let similarMax = 15
    /// A setting counts as often changed from this many changes.
    public static let oftenChanged = 2
    /// Settings kept and shown under Recent (Ted, 2026-12-14: two).
    public static let recentMax = 2
    /// Related words count only in lines this short (names, choices), not in long help sentences.
    public static let shortLine = 60

    /// One setting (or a card with no settings in it, helpOnly: its text is only searched for the exact words).
    public struct Entry: Equatable, Sendable {
        public let page: String
        public let pageTitle: String
        public let card: String
        public let title: String
        public let text: String
        public let helpOnly: Bool
        public init(page: String, pageTitle: String, card: String, title: String, text: String, helpOnly: Bool = false) {
            self.page = page
            self.pageTitle = pageTitle
            self.card = card
            self.title = title
            self.text = text
            self.helpOnly = helpOnly
        }
        /// "page|title": how Recent and Most Changed remember it.
        public var key: String { page + "|" + title }
    }

    public struct Results: Equatable, Sendable {
        public var recent: [Entry] = []
        public var mostChanged: [Entry] = []
        public var matches: [Entry] = []
        public var similar: [Entry] = []
        public var isEmpty: Bool { recent.isEmpty && mostChanged.isEmpty && matches.isEmpty && similar.isEmpty }
    }

    public enum Match { case exact, similar }

    /// Every word related to `word`: the groups holding a word that starts with it (3 letters or more), or that it starts
    /// with (so "updates" finds "update", but "notification area" isn't "notification").
    public static func related(_ word: String) -> [String] {
        let w = word.trimmingCharacters(in: .whitespaces).lowercased()
        guard w.count >= 3 else { return [] }
        var found: [String] = []
        for group in groups where group.contains(where: { m in
            m.hasPrefix(w) || (m.count >= 4 && w.hasPrefix(m) && !w.dropFirst(m.count).contains(" "))
        }) {
            for m in group where !found.contains(m) { found.append(m) }
        }
        return found.filter { $0 != w }
    }

    /// The typed words, keeping a phrase from the groups ("notification area", "dark mode") as one.
    public static func relatedWords(_ query: String) -> [String] {
        var text = " " + query.lowercased() + " "
        var phrases: [String] = []
        let all = Set(groups.joined().filter { $0.contains(" ") }).sorted { $0.count > $1.count || ($0.count == $1.count && $0 < $1) }
        for phrase in all where text.contains(" " + phrase + " ") {
            phrases.append(phrase)
            text = text.replacingOccurrences(of: " " + phrase + " ", with: " ")
        }
        return phrases + text.split(whereSeparator: \.isWhitespace).map(String.init)
    }

    /// A related word only counts as a whole word ("tint" doesn't find "printing"); a plural s is fine.
    static func hasWord(_ text: String, _ word: String) -> Bool {
        let chars = Array(text), w = Array(word)
        guard !w.isEmpty, chars.count >= w.count else { return false }
        func letter(_ i: Int) -> Bool { i >= 0 && i < chars.count && (chars[i].isLetter || chars[i].isNumber) }
        for at in 0...(chars.count - w.count) where Array(chars[at..<at + w.count]) == w {
            let end = at + w.count
            let after = !letter(end) || (chars[end] == "s" && !letter(end + 1))
            if !letter(at - 1) && after { return true }
        }
        return false
    }

    /// Every typed word appears, itself or as one of its related words (whole words, in short lines only).
    public static func matchesRelated(_ query: String, _ phrases: [String]) -> Bool {
        let words = relatedWords(query)
        guard !words.isEmpty else { return true }
        let text = phrases.joined(separator: "\n").lowercased()
        let names = text.components(separatedBy: "\n").filter { $0.count <= shortLine }.joined(separator: "\n")
        return words.allSatisfy { w in text.contains(w) || related(w).contains { hasWord(names, $0) } }
    }

    public static func match(_ query: String, _ e: Entry) -> Match? {
        let phrases = [e.pageTitle, e.card, e.title, e.text]
        if SettingsFilter.matches(query, phrases) { return .exact }
        if matchesRelated(query, e.helpOnly ? Array(phrases.prefix(3)) : phrases) { return .similar }
        return nil
    }

    /// The sections in Ted's order. With nothing typed only Recent and Most Changed have entries; while typing they keep only
    /// the settings that match. A setting shows in one section only, the first it belongs to.
    public static func find(_ query: String, entries: [Entry], recent: [String] = [], changed: [String: Int] = [:],
                            showRecent: Bool = true, showMostChanged: Bool = true, showSimilar: Bool = true) -> Results {
        let typed = !SettingsFilter.words(query).isEmpty
        var byKey: [String: Entry] = [:]
        for e in entries where byKey[e.key] == nil { byKey[e.key] = e }
        var used = Set<String>()
        func fits(_ e: Entry) -> Bool {
            guard typed else { return true }
            switch match(query, e) {
            case .exact: return true
            case .similar: return showSimilar
            case nil: return false
            }
        }
        func take(_ list: [Entry], _ most: Int) -> [Entry] {
            var taken: [Entry] = []
            for e in list {
                if taken.count >= most { break }
                if fits(e) && !used.contains(e.key) {
                    used.insert(e.key)
                    taken.append(e)
                }
            }
            return taken
        }
        var r = Results()
        if showRecent { r.recent = take(recent.compactMap { byKey[$0] }, recentMax) }
        if showMostChanged {
            let often = changed.filter { $0.value >= oftenChanged && byKey[$0.key] != nil }
                .sorted { $0.value != $1.value ? $0.value > $1.value : $0.key < $1.key }
            r.mostChanged = take(often.compactMap { byKey[$0.key] }, sectionMax)
        }
        guard typed else { return r }
        func rank(_ e: Entry) -> Int {
            SettingsFilter.matches(query, [e.title]) ? 0 : SettingsFilter.matches(query, [e.title, e.card]) ? 1 : 2
        }
        func ranked(_ kind: Match) -> [Entry] {
            entries.enumerated().filter { match(query, $0.element) == kind }
                .sorted { (rank($0.element), $0.offset) < (rank($1.element), $1.offset) }.map(\.element)
        }
        r.matches = take(ranked(.exact), matchMax)
        if showSimilar { r.similar = take(ranked(.similar), similarMax) }
        return r
    }

    /// Puts `key` first in the recent list (newest first, at most `recentMax`).
    public static func addRecent(_ recent: [String], _ key: String) -> [String] {
        Array(([key] + recent.filter { $0 != key }).prefix(recentMax))
    }

    /// One more change to a setting; keeps the 50 most changed.
    public static func noteChanged(_ counts: [String: Int], _ key: String) -> [String: Int] {
        var c = counts
        c[key, default: 0] += 1
        if c.count > 50 { c = Dictionary(uniqueKeysWithValues: c.sorted { $0.value > $1.value }.prefix(50).map { ($0.key, $0.value) }) }
        return c
    }
}
