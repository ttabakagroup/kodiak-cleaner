import CommonCrypto
import Foundation

/// Guard My Choices (Ted 2026-12-20, as Windows 0.9.78's Core/Guards and Linux 0.8.52's core/guards.py): the Startup Guard idea
/// for the other choices you make in Kodiak Cleaner. Something else changed what you chose, so a guard puts it back (Privacy
/// Guard) or tells you and offers to (Hosts File Guard, Browser Guard). One switch turns them all on or off, and each has its own.
/// A guard only acts on choices made in Kodiak Cleaner, and its first look only records what's there. Windows also has Built-In
/// Apps Guard; the Mac has no built-in apps an update puts back that Kodiak Cleaner removes, so it isn't here.
public enum ChoiceGuards {
    public struct Info: Equatable, Sendable {
        public var key: String
        public var title: String
        public var what: String
    }

    public static let browser = "browser", hostsFile = "hosts-file", privacy = "privacy"
    public static let tool = "Guard My Choices"

    /// A to Z by name (Ted's sort rule).
    public static let all: [Info] = [
        Info(key: browser, title: "Browser Guard", what: "Tells you when a browser gets a new extension, home page, start page or search engine."),
        Info(key: hostsFile, title: "Hosts File Guard", what: "Tells you when another program changes the hosts file, and can put it back the way it was."),
        Info(key: privacy, title: "Privacy Guard", what: "Turns a privacy switch you turned on back on when macOS or an update turns it off."),
    ]

    public static let firstLook: TimeInterval = 60
    public static let every: TimeInterval = 10 * 60

    /// Saved guard keys, known ones only, A to Z by name.
    public static func clean(_ keys: [String]) -> [String] {
        let wanted = Set(keys.map { $0.lowercased() })
        return all.map(\.key).filter { wanted.contains($0) }
    }

    /// "a, b and c" for messages.
    public static func joinNames(_ names: [String]) -> String {
        switch names.count {
        case 0: return ""
        case 1: return names[0]
        default: return names.dropLast().joined(separator: ", ") + " and " + names[names.count - 1]
        }
    }

    /// The chosen switch ids that are off now (isOn returns nil when this Mac doesn't have the switch).
    public static func turnedBack(_ chosen: [String], isOn: (String) -> Bool?) -> [String] {
        chosen.filter { isOn($0) == false }
    }
}

/// What the guards remember, in Backups/Guards/guards.json.
public struct GuardState: Codable, Equatable {
    public var privacy: [String]?
    public var hosts: String?
    public var extensions: [String]?
    public var pages: [String: String] = [:]

    public init() {}

    public static var path: String { Paths.backups + "/Guards/guards.json" }

    public static func load(from file: String = path) -> GuardState {
        guard let data = FileManager.default.contents(atPath: file),
              let state = try? JSONDecoder().decode(GuardState.self, from: data) else { return GuardState() }
        return state
    }

    public func save(to file: String = path) {
        try? FileManager.default.createDirectory(atPath: (file as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        guard let data = try? encoder.encode(self) else { return }
        try? data.write(to: URL(fileURLWithPath: file), options: .atomic)
    }

    public mutating func chosePrivacy(_ id: String, on: Bool) {
        var chosen = Set(privacy ?? [])
        if on { chosen.insert(id) } else { chosen.remove(id) }
        privacy = chosen.sorted()
    }

    /// A privacy switch changed in Kodiak Cleaner (not by Privacy Guard) is the new choice Privacy Guard keeps.
    public static func recordPrivacy(_ id: String, on: Bool, file: String = path) {
        var state = load(from: file)
        state.chosePrivacy(id, on: on)
        state.save(to: file)
    }

    /// The hosts file Kodiak Cleaner saved is the copy Hosts File Guard keeps.
    public static func recordHosts(_ text: String, file: String = path) {
        var state = load(from: file)
        state.hosts = text
        state.save(to: file)
    }
}

/// What another program changed in the hosts file.
public struct HostsChange: Equatable {
    public var added: [String]
    public var removed: [String]
    public var any: Bool { !added.isEmpty || !removed.isEmpty }

    public func describe(most: Int = 8) -> String {
        func some(_ lines: [String]) -> String {
            var shown = lines.prefix(most).map { "  " + $0 }
            if lines.count > most { shown.append("  and \(lines.count - most) more") }
            return shown.joined(separator: "\n")
        }
        var parts: [String] = []
        if !added.isEmpty { parts.append("Added:\n" + some(added)) }
        if !removed.isEmpty { parts.append("Removed:\n" + some(removed)) }
        return parts.joined(separator: "\n\n")
    }
}

/// Hosts File Guard: only lines that do something count, so spacing, blank lines and comments never raise a question.
public enum HostsGuard {
    public static func activeLines(_ text: String?) -> [String] {
        var seen = Set<String>(), found: [String] = []
        for raw in (text ?? "").replacingOccurrences(of: "\r\n", with: "\n").split(separator: "\n", omittingEmptySubsequences: false) {
            let code = raw.split(separator: "#", maxSplits: 1, omittingEmptySubsequences: false).first.map(String.init) ?? ""
            let line = code.split(whereSeparator: { $0 == " " || $0 == "\t" }).joined(separator: " ")
            guard !line.isEmpty, line.contains(" ") else { continue }
            if seen.insert(line.lowercased()).inserted { found.append(line) }
        }
        return found
    }

    public static func compare(_ before: String?, _ after: String?) -> HostsChange {
        let was = activeLines(before), now = activeLines(after)
        let wasSet = Set(was.map { $0.lowercased() }), nowSet = Set(now.map { $0.lowercased() })
        return HostsChange(added: now.filter { !wasSet.contains($0.lowercased()) }, removed: was.filter { !nowSet.contains($0.lowercased()) })
    }
}

/// A page a browser opens by itself: its home page, start pages or search engine, as its own settings file says.
public struct BrowserPage: Equatable, Sendable {
    public var browser: String
    public var profile: String
    public var what: String
    public var value: String
    public var key: String { "\(browser)|\(profile)|\(what)" }

    public init(browser: String, profile: String, what: String, value: String) {
        self.browser = browser; self.profile = profile; self.what = what; self.value = value
    }
}

public struct BrowserChange {
    public var newExtensions: [BrowserExtension]
    public var changedPages: [(now: BrowserPage, before: String)]
    public var any: Bool { !newExtensions.isEmpty || !changedPages.isEmpty }

    public func lines() -> [String] {
        func shown(_ v: String) -> String { v.isEmpty ? "none" : v }
        return newExtensions.map { "New extension in \($0.browser) (\($0.profile)): \($0.name)" }
            + changedPages.map { "\($0.now.browser) (\($0.now.profile)) \($0.now.what.lowercased()) changed from \(shown($0.before)) to \(shown($0.now.value))" }
    }
}

/// Browser Guard: compares each browser's extensions and the pages it opens by itself with what was there last time.
public enum BrowserGuard {
    public static let homePage = "Home Page", startPages = "Start Pages", searchEngine = "Search Engine"

    static func profileOf(_ key: String) -> String {
        key.split(separator: "|", omittingEmptySubsequences: false).prefix(2).joined(separator: "|").lowercased()
    }

    /// A browser or profile seen for the first time only records what it has.
    public static func compare(seenExtensions: [String], seenPages: [String: String], extensions: [BrowserExtension],
                               pages: [BrowserPage]) -> BrowserChange {
        let seen = Set(seenExtensions.map { $0.lowercased() })
        let known = Set(seenExtensions.map(profileOf) + seenPages.keys.map(profileOf))
        let fresh = extensions.filter { !seen.contains($0.id.lowercased()) && known.contains("\($0.browser)|\($0.profile)".lowercased()) }
            .sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
        let changed = pages.compactMap { p -> (now: BrowserPage, before: String)? in
            guard let was = seenPages[p.key], was.lowercased() != p.value.lowercased() else { return nil }
            return (p, was)
        }
        return BrowserChange(newExtensions: fresh, changedPages: changed)
    }

    /// The pages one Chromium Preferences file names.
    public static func chromiumPages(browser: String, profile: String, json: Data) -> [BrowserPage] {
        guard let root = (try? JSONSerialization.jsonObject(with: json)) as? [String: Any] else { return [] }
        var found: [BrowserPage] = []
        if let home = root["homepage"] as? String, !home.isEmpty {
            found.append(BrowserPage(browser: browser, profile: profile, what: homePage, value: home))
        }
        if let session = root["session"] as? [String: Any], (session["restore_on_startup"] as? Int) == 4 {   // 4 = open specific pages
            let urls = (session["startup_urls"] as? [Any] ?? []).compactMap { $0 as? String }.filter { !$0.isEmpty }
            if !urls.isEmpty { found.append(BrowserPage(browser: browser, profile: profile, what: startPages, value: urls.joined(separator: ", "))) }
        }
        if let search = root["default_search_provider_data"] as? [String: Any], let data = search["template_url_data"] as? [String: Any] {
            let name = data["short_name"] as? String ?? ""
            let url = data["url"] as? String ?? ""
            let host = URL(string: url.replacingOccurrences(of: "{searchTerms}", with: "x"))?.host ?? ""
            let value = !name.isEmpty && !host.isEmpty ? "\(name) (\(host))" : (name.isEmpty ? host : name)
            if !value.isEmpty { found.append(BrowserPage(browser: browser, profile: profile, what: searchEngine, value: value)) }
        }
        return found
    }

    static let homePref = try! NSRegularExpression(pattern: #"user_pref\(\s*"browser\.startup\.homepage"\s*,\s*"((?:[^"\\]|\\.)*)"\s*\)"#)

    public static func firefoxHomePage(_ prefs: String) -> String? {
        let range = NSRange(prefs.startIndex..., in: prefs)
        guard let m = homePref.firstMatch(in: prefs, range: range), let r = Range(m.range(at: 1), in: prefs) else { return nil }
        let raw = String(prefs[r])
        var out = "", escaped = false
        for ch in raw {
            if escaped { out.append(ch); escaped = false } else if ch == "\\" { escaped = true } else { out.append(ch) }
        }
        return out.replacingOccurrences(of: "|", with: ", ")
    }

    /// Every page in the browsers Browser Extensions reads, with the same profile names.
    public static func findAll() -> [BrowserPage] {
        var found: [BrowserPage] = []
        for browser in Cleaner.chromiumBrowsers where !Extensions.notBrowsers.contains(browser.name) {
            for config in browser.configs.map(Paths.expandTilde) where Extensions.isDirectory(config) {
                let names = Extensions.chromiumProfileNames(config)
                let folders = browser.profiles == [""] ? [""] : Extensions.list(config).filter { $0 == "Default" || $0.hasPrefix("Profile ") }
                for folder in folders {
                    let file = folder.isEmpty ? config + "/Preferences" : "\(config)/\(folder)/Preferences"
                    guard let data = FileManager.default.contents(atPath: file) else { continue }
                    found += chromiumPages(browser: browser.name, profile: folder.isEmpty ? "Default" : (names[folder] ?? folder), json: data)
                }
            }
        }
        for browser in Cleaner.firefoxBrowsers where !Extensions.notBrowsers.contains(browser.name) {
            for profiles in browser.configs.map(Paths.expandTilde) where Extensions.isDirectory(profiles) {
                let names = Extensions.firefoxProfileNames((profiles as NSString).deletingLastPathComponent)
                for folder in Extensions.list(profiles) {
                    let dir = "\(profiles)/\(folder)"
                    guard let prefs = try? String(contentsOfFile: dir + "/prefs.js", encoding: .utf8), let home = firefoxHomePage(prefs) else { continue }
                    let key = URL(fileURLWithPath: dir).standardizedFileURL.path
                    let name = names[key] ?? String(folder.split(separator: ".", maxSplits: 1).last ?? Substring(folder))
                    found.append(BrowserPage(browser: browser.name, profile: name, what: homePage, value: home))
                }
            }
        }
        return found
    }
}

/// Kodiak Lock (Ted 2026-12-20, as Windows 0.9.78 and Linux 0.8.52): a PIN or password asked for before the risky tools open.
/// Only a salted PBKDF2-SHA256 hash is saved, in the same "pbkdf2-sha256$iterations$salt$hash" form as Windows and Linux. Touch ID
/// or the Mac's own password can unlock it too. It keeps people who share this Mac out; it isn't account security.
public enum KodiakLock {
    public struct Tool: Equatable, Sendable {
        public var key: String
        public var title: String
        public var lockedByDefault: Bool
    }

    /// A to Z. Windows also has Driver Cleaner, Registry and Services, which the Mac doesn't.
    public static let tools: [Tool] = [
        Tool(key: "wiper", title: "Drive Wiper", lockedByDefault: true),
        Tool(key: "shredder", title: "File Shredder", lockedByDefault: true),
        Tool(key: "privacyswitches", title: "Privacy Switches", lockedByDefault: false),
        Tool(key: "programs", title: "Programs", lockedByDefault: true),
        Tool(key: "settings", title: "Settings", lockedByDefault: true),
        Tool(key: "startup", title: "Startup", lockedByDefault: false),
    ]
    public static var defaultTools: [String] { tools.filter(\.lockedByDefault).map(\.key) }
    /// Pages that open the same things as a locked tool (on Windows these are tabs of it).
    public static let sameAs = ["hosts": "privacyswitches", "programupdates": "programs"]

    public static let relockChoices: [(minutes: Int, label: String)] = [
        (0, "Right Away"), (5, "After 5 Minutes"), (15, "After 15 Minutes"), (60, "After 1 Hour"), (-1, "When Kodiak Cleaner Closes"),
    ]
    public static let defaultRelock = 5
    public static let minLength = 4
    public static let iterations = 210_000
    public static let honest = "It keeps people who share this computer out of the tools that erase or remove things. It isn't a replacement for "
        + "your own account password: someone who can change Kodiak Cleaner's files can still get around it."

    public static func title(_ key: String) -> String {
        let k = sameAs[key] ?? key
        return tools.first { $0.key == k }?.title ?? key
    }

    /// Why pin can't be used, or nil.
    public static func problem(_ pin: String, again: String) -> String? {
        if pin.count < minLength { return "Use at least \(minLength) characters." }
        if pin.count > 128 { return "Use 128 characters or fewer." }
        if pin != again { return "The two don't match. Type the same PIN or password twice." }
        return nil
    }

    public static func derive(_ pin: String, salt: [UInt8], iterations: Int, length: Int) -> [UInt8] {
        var out = [UInt8](repeating: 0, count: length)
        let status = CCKeyDerivationPBKDF(CCPBKDFAlgorithm(kCCPBKDF2), pin, pin.utf8.count, salt, salt.count,
                                          CCPseudoRandomAlgorithm(kCCPRFHmacAlgSHA256), UInt32(iterations), &out, length)
        return Int(status) == kCCSuccess ? out : []
    }

    public static func hash(_ pin: String, iterations: Int = iterations, salt: [UInt8]? = nil) -> String {
        let salt = salt ?? (0..<16).map { _ in UInt8.random(in: 0...255) }
        let digest = derive(pin, salt: salt, iterations: iterations, length: 32)
        return "pbkdf2-sha256$\(iterations)$\(Data(salt).base64EncodedString())$\(Data(digest).base64EncodedString())"
    }

    public static func verify(_ pin: String, stored: String) -> Bool {
        let parts = stored.split(separator: "$", omittingEmptySubsequences: false).map(String.init)
        guard parts.count == 4, parts[0] == "pbkdf2-sha256", let n = Int(parts[1]), n >= 10_000,
              let salt = Data(base64Encoded: parts[2]), let want = Data(base64Encoded: parts[3]), !want.isEmpty else { return false }
        let got = derive(pin, salt: Array(salt), iterations: n, length: want.count)
        guard got.count == want.count else { return false }
        var diff: UInt8 = 0
        for (a, b) in zip(got, want) { diff |= a ^ b }
        return diff == 0
    }

    public static func covers(on: Bool, hash: String, locked: [String], key: String) -> Bool {
        on && !hash.isEmpty && locked.contains(sameAs[key] ?? key)
    }

    /// Whether an unlock at unlockedAt still holds (Right Away ends when you leave the tool, not here).
    public static func stillOpen(_ unlockedAt: Date?, relockMinutes: Int, now: Date) -> Bool {
        guard let at = unlockedAt else { return false }
        return relockMinutes <= 0 || now.timeIntervalSince(at) < Double(relockMinutes) * 60
    }

    /// After 5 wrong tries in a row, the next try waits: 30 seconds, doubling, up to 5 minutes.
    public static func waitAfter(_ wrong: Int) -> Int {
        wrong < 5 ? 0 : min(300, 30 << min(10, wrong - 5))
    }

    /// Saved tool keys, known ones only, A to Z. nil (never saved) = the defaults.
    public static func read(_ saved: [String]?) -> [String] {
        guard let saved else { return defaultTools }
        let wanted = Set(saved.map { $0.lowercased() })
        return tools.map(\.key).filter { wanted.contains($0) }
    }

    /// Command-line tools whose plain words only list (File Shredder's paths are listed, never shredded there).
    public static let cliOnlyLists: Set<String> = ["shredder"]

    /// True when a locked tool is asked to change something from the command line.
    public static func cliRefused(_ key: String, words: [String], on: Bool, hash: String, locked: [String]) -> Bool {
        if cliOnlyLists.contains(key) || words.isEmpty || words[0].lowercased() == "list" { return false }
        return covers(on: on, hash: hash, locked: locked, key: key)
    }
}
