import Foundation

/// Browser Extensions: the extensions in each browser profile (the Chromium family and the Firefox family) with their
/// versions and on or off state, so the person can spot ones they don't recognize. Read-only: nothing here writes to a
/// browser's folders. Browser folders come from `Cleaner`'s browser lists, so both features find the same browsers.
/// Safari's extensions live inside apps, so Safari isn't listed; Safari > Settings > Extensions shows them.
public struct BrowserExtension: Identifiable, Hashable, Sendable {
    public var id: String { "\(browser)|\(profile)|\(extensionID)" }
    public var extensionID: String
    public var name: String
    public var browser: String
    public var profile: String
    public var version: String
    public var state: String
    public var folder: String
    public var description: String
    /// A PNG inside the extension's folder, or "" when there's none.
    public var icon: String
    public var family: String   // chromium or firefox
}

public enum Extensions {
    public static let on = "On"
    public static let off = "Off"
    public static let unknown = "Unknown"

    /// Chromium's Manifest location values for extensions built into the browser (not on its Extensions page).
    static let chromiumComponentLocations: Set<Int> = [5, 10]
    /// Firefox add-on locations for the browser's own built-in and system add-ons.
    static let firefoxBuiltinLocations: Set<String> = [
        "app-system-defaults", "app-builtin", "app-system-addons", "app-builtin-addons", "app-system-share", "app-system-local",
    ]
    static let notBrowsers: Set<String> = ["Thunderbird"]

    static func readJSON(_ path: String) -> [String: Any] {
        guard var data = FileManager.default.contents(atPath: path) else { return [:] }
        if data.starts(with: [0xEF, 0xBB, 0xBF]) { data = data.dropFirst(3) }
        return (try? JSONSerialization.jsonObject(with: data)) as? [String: Any] ?? [:]
    }

    /// The path when it stays inside base (no ../ escapes or links out), else nil.
    static func inside(_ base: String, _ path: String) -> String? {
        let baseReal = URL(fileURLWithPath: base).resolvingSymlinksInPath().standardizedFileURL.path
        let real = URL(fileURLWithPath: path).resolvingSymlinksInPath().standardizedFileURL.path
        return real == baseReal || real.hasPrefix(baseReal + "/") ? real : nil
    }

    static func isDirectory(_ path: String) -> Bool {
        var dir: ObjCBool = false
        return FileManager.default.fileExists(atPath: path, isDirectory: &dir) && dir.boolValue
    }

    static func list(_ path: String) -> [String] {
        ((try? FileManager.default.contentsOfDirectory(atPath: path)) ?? []).sorted()
    }

    // MARK: Chromium family

    static func versionKey(_ text: String) -> [Int] {
        text.split(whereSeparator: { "._-".contains($0) }).map { Int($0) ?? 0 }
    }

    static func versionLess(_ a: String, _ b: String) -> Bool {
        let x = versionKey(a), y = versionKey(b)
        for i in 0..<max(x.count, y.count) {
            let l = i < x.count ? x[i] : 0, r = i < y.count ? y[i] : 0
            if l != r { return l < r }
        }
        return false
    }

    /// Resolves a __MSG_name__ placeholder from _locales/<locale>/messages.json (keys are case-insensitive).
    static func localized(_ value: Any?, _ versionDir: String, _ defaultLocale: String?) -> String {
        guard let text = (value as? String)?.trimmingCharacters(in: .whitespaces) else { return "" }
        guard text.hasPrefix("__MSG_"), text.hasSuffix("__"), text.count > 8 else { return text }
        let wanted = String(text.dropFirst(6).dropLast(2)).lowercased()
        let locales = (defaultLocale.map { [$0] } ?? []) + ["en", "en_US", "en_GB"]
        for locale in locales {
            let messages = readJSON("\(versionDir)/_locales/\(locale)/messages.json")
            for (key, value) in messages where key.lowercased() == wanted {
                if let message = (value as? [String: Any])?["message"] as? String {
                    return message.trimmingCharacters(in: .whitespaces)
                }
            }
        }
        return ""
    }

    /// The largest PNG named in the manifest's icons (or the toolbar button's icons).
    static func chromiumIcon(_ manifest: [String: Any], _ versionDir: String) -> String {
        var candidates: [(Int, String)] = []
        let sources: [Any?] = [
            manifest["icons"],
            (manifest["action"] as? [String: Any])?["default_icon"],
            (manifest["browser_action"] as? [String: Any])?["default_icon"],
        ]
        for source in sources {
            if let map = source as? [String: Any] {
                for (size, rel) in map { if let size = Int(size), let rel = rel as? String { candidates.append((size, rel)) } }
            } else if let rel = source as? String {
                candidates.append((0, rel))
            }
        }
        for (_, rel) in candidates.sorted(by: { $0.0 > $1.0 }) where rel.lowercased().hasSuffix(".png") {
            let trimmed = rel.drop(while: { $0 == "/" })
            if let path = inside(versionDir, "\(versionDir)/\(trimmed)"), FileManager.default.fileExists(atPath: path) {
                return path
            }
        }
        return ""
    }

    static func chromiumState(_ entry: [String: Any]?) -> String {
        guard let entry else { return unknown }
        if let reasons = entry["disable_reasons"] as? [Any], !reasons.isEmpty { return off }
        if let reasons = entry["disable_reasons"] as? Int, reasons != 0 { return off }
        if let state = entry["state"] as? Int, state == 0 { return off }
        return on
    }

    static func chromiumProfileNames(_ config: String) -> [String: String] {
        let profile = readJSON(config + "/Local State")["profile"] as? [String: Any]
        let cache = profile?["info_cache"] as? [String: Any] ?? [:]
        var names: [String: String] = [:]
        for (folder, entry) in cache {
            if let entry = entry as? [String: Any] {
                let name = entry["name"] as? String ?? ""
                names[folder] = name.isEmpty ? folder : name
            }
        }
        return names
    }

    /// Every extension in one Chromium-family profile folder.
    public static func chromiumProfile(browser: String, profileDir: String, profileName: String) -> [BrowserExtension] {
        let root = profileDir + "/Extensions"
        guard isDirectory(root) else { return [] }
        var settings: [String: [String: Any]] = [:]
        for prefs in ["Preferences", "Secure Preferences"] {
            let entries = (readJSON("\(profileDir)/\(prefs)")["extensions"] as? [String: Any])?["settings"] as? [String: Any]
            for (id, entry) in entries ?? [:] {
                if let entry = entry as? [String: Any] { settings[id, default: [:]].merge(entry) { $1 } }
            }
        }
        var found: [BrowserExtension] = []
        for id in list(root) {
            let dir = "\(root)/\(id)"
            if id.hasPrefix(".") || id == "Temp" || !isDirectory(dir) { continue }
            if (try? FileManager.default.destinationOfSymbolicLink(atPath: dir)) != nil { continue }
            let entry = settings[id]
            if let location = entry?["location"] as? Int, chromiumComponentLocations.contains(location) { continue }
            let versions = list(dir).filter { FileManager.default.fileExists(atPath: "\(dir)/\($0)/manifest.json") }
            guard let newest = versions.max(by: versionLess) else { continue }
            let versionDir = "\(dir)/\(newest)"
            let manifest = readJSON(versionDir + "/manifest.json")
            if manifest.isEmpty || manifest["theme"] != nil { continue }   // themes aren't extensions
            let locale = manifest["default_locale"] as? String
            var name = localized(manifest["name"], versionDir, locale)
            if name.isEmpty { name = localized(manifest["short_name"], versionDir, locale) }
            let version = manifest["version"] as? String ?? String(newest.split(separator: "_").first ?? "")
            found.append(BrowserExtension(
                extensionID: id, name: name.isEmpty ? id : name, browser: browser, profile: profileName, version: version,
                state: chromiumState(entry), folder: versionDir, description: localized(manifest["description"], versionDir, locale),
                icon: chromiumIcon(manifest, versionDir), family: "chromium"))
        }
        return found
    }

    static func chromiumScan() -> [BrowserExtension] {
        var found: [BrowserExtension] = []
        for browser in Cleaner.chromiumBrowsers where !notBrowsers.contains(browser.name) {
            for config in browser.configs.map(Paths.expandTilde) where isDirectory(config) {
                let names = chromiumProfileNames(config)
                if browser.profiles == [""] {
                    found += chromiumProfile(browser: browser.name, profileDir: config, profileName: "Default")
                    continue
                }
                for folder in list(config) where folder == "Default" || folder.hasPrefix("Profile ") {
                    found += chromiumProfile(browser: browser.name, profileDir: "\(config)/\(folder)",
                                             profileName: names[folder] ?? folder)
                }
            }
        }
        return found
    }

    // MARK: Firefox family

    /// Profile names from profiles.ini, keyed by the profile's full folder path. `root` holds profiles.ini.
    static func firefoxProfileNames(_ root: String) -> [String: String] {
        guard let text = try? String(contentsOfFile: root + "/profiles.ini", encoding: .utf8) else { return [:] }
        var names: [String: String] = [:]
        var section = "", values: [String: String] = [:]
        func finish() {
            guard section.hasPrefix("Profile"), let path = values["Path"], let name = values["Name"], !path.isEmpty, !name.isEmpty
            else { return }
            let full = values["IsRelative"] == "0" ? path : "\(root)/\(path)"
            names[URL(fileURLWithPath: full).standardizedFileURL.path] = name
        }
        for raw in text.components(separatedBy: .newlines) {
            let line = raw.trimmingCharacters(in: .whitespaces)
            if line.hasPrefix("["), line.hasSuffix("]") {
                finish()
                section = String(line.dropFirst().dropLast())
                values = [:]
            } else if let eq = line.firstIndex(of: "=") {
                values[String(line[..<eq])] = String(line[line.index(after: eq)...])
            }
        }
        finish()
        return names
    }

    static func firefoxIcon(_ addon: [String: Any]) -> String {
        var candidates: [(Int, String)] = []
        for (size, rel) in addon["icons"] as? [String: Any] ?? [:] {
            if let size = Int(size), let rel = rel as? String { candidates.append((size, rel)) }
        }
        if let url = addon["iconURL"] as? String { candidates.append((0, url)) }
        let path = addon["path"] as? String ?? ""
        guard isDirectory(path) else { return "" }   // icons inside a packed .xpi aren't read
        for (_, rel) in candidates.sorted(by: { $0.0 > $1.0 }) where rel.lowercased().hasSuffix(".png") && !rel.contains(":") {
            if let inside = inside(path, "\(path)/\(rel.drop(while: { $0 == "/" }))"), FileManager.default.fileExists(atPath: inside) {
                return inside
            }
        }
        return ""
    }

    /// Every extension listed in one Firefox-family profile's extensions.json.
    public static func firefoxProfile(browser: String, profileDir: String, profileName: String) -> [BrowserExtension] {
        let data = readJSON(profileDir + "/extensions.json")
        var found: [BrowserExtension] = []
        for case let addon as [String: Any] in data["addons"] as? [Any] ?? [] where addon["type"] as? String == "extension" {
            if let location = addon["location"] as? String, firefoxBuiltinLocations.contains(location) { continue }
            if addon["isSystem"] as? Bool == true || addon["isBuiltin"] as? Bool == true { continue }
            let locale = addon["defaultLocale"] as? [String: Any] ?? [:]
            let id = addon["id"] as? String ?? ""
            let path = addon["path"] as? String ?? ""
            let folder = isDirectory(path) ? path : (path.isEmpty ? profileDir + "/extensions" : (path as NSString).deletingLastPathComponent)
            let state: String
            if addon["userDisabled"] as? Bool == true || addon["appDisabled"] as? Bool == true || addon["softDisabled"] as? Bool == true {
                state = off
            } else if let active = addon["active"] as? Bool {
                state = active ? on : off
            } else {
                state = unknown
            }
            let name = locale["name"] as? String ?? ""
            found.append(BrowserExtension(
                extensionID: id, name: name.isEmpty ? id : name, browser: browser, profile: profileName,
                version: addon["version"] as? String ?? "", state: state, folder: folder,
                description: locale["description"] as? String ?? "", icon: firefoxIcon(addon), family: "firefox"))
        }
        return found
    }

    static func firefoxScan() -> [BrowserExtension] {
        var found: [BrowserExtension] = []
        for browser in Cleaner.firefoxBrowsers where !notBrowsers.contains(browser.name) {
            for profiles in browser.configs.map(Paths.expandTilde) where isDirectory(profiles) {
                let names = firefoxProfileNames((profiles as NSString).deletingLastPathComponent)
                for folder in list(profiles) {
                    let dir = "\(profiles)/\(folder)"
                    guard FileManager.default.fileExists(atPath: dir + "/extensions.json") else { continue }
                    let key = URL(fileURLWithPath: dir).standardizedFileURL.path
                    let name = names[key] ?? String(folder.split(separator: ".", maxSplits: 1).last ?? Substring(folder))
                    found += firefoxProfile(browser: browser.name, profileDir: dir, profileName: name)
                }
            }
        }
        return found
    }

    // MARK: Everything

    /// Every extension found: browser A to Z, then name A to Z, then profile.
    public static func scan() -> [BrowserExtension] {
        var unique: [String: BrowserExtension] = [:]
        for ext in chromiumScan() + firefoxScan() where unique[ext.id] == nil { unique[ext.id] = ext }
        return unique.values.sorted {
            ($0.browser.lowercased(), $0.name.lowercased(), $0.profile.lowercased(), $0.extensionID)
                < ($1.browser.lowercased(), $1.name.lowercased(), $1.profile.lowercased(), $1.extensionID)
        }
    }

    /// True when any browser has more than one profile with extensions (then the Profile column is worth showing).
    public static func showsProfiles(_ found: [BrowserExtension]) -> Bool {
        Dictionary(grouping: found, by: \.browser).values.contains { Set($0.map(\.profile)).count > 1 }
    }

    /// Where the browser itself manages this extension (to turn it off or remove it there).
    public static func manageAddress(_ ext: BrowserExtension) -> String {
        if ext.family == "firefox" { return "about:addons" }
        let scheme = ["Brave": "brave", "Microsoft Edge": "edge", "Opera": "opera", "Vivaldi": "vivaldi"][ext.browser] ?? "chrome"
        return "\(scheme)://extensions/?id=\(ext.extensionID)"
    }

    /// The browser's bundle ID, to open it.
    public static func bundleID(_ browser: String) -> String? {
        (Cleaner.chromiumBrowsers + Cleaner.firefoxBrowsers).first { $0.name == browser }?.bundleID
    }

    /// Search: name, browser, profile, ID or description.
    public static func matches(_ ext: BrowserExtension, _ query: String) -> Bool {
        let q = query.trimmingCharacters(in: .whitespaces).lowercased()
        if q.isEmpty { return true }
        return [ext.name, ext.browser, ext.profile, ext.extensionID, ext.description, ext.state].contains { $0.lowercased().contains(q) }
    }
}
