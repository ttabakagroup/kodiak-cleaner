import Foundation

/// Program Updates (Ted, 2026-12-06; the Windows edition's Program Updates, which uses winget, and the Linux edition's
/// program_updates.py): the programs on this Mac that have a newer version, from Homebrew, the App Store (through `mas`, when
/// installed) and macOS's Software Update. These tools look versions up online, so the page asks once before the first check
/// (`programUpdatesAllowed`) and the privacy policy says so; Kodiak Cleaner itself sends nothing. Homebrew and App Store apps
/// update from here; macOS updates open Software Update in System Settings, which installs them.
public enum ProgramUpdates {
    public enum Source: String, Sendable { case homebrew = "Homebrew", appStore = "App Store", macOS = "macOS" }

    public struct Upgrade: Identifiable, Equatable, Sendable {
        public var source: Source
        /// Formula or cask name, App Store ID, or Software Update label.
        public var key: String
        public var name: String
        public var version: String
        public var available: String
        public var isCask = false
        public var id: String { "\(source.rawValue)|\(key)" }

        public init(source: Source, key: String, name: String, version: String, available: String, isCask: Bool = false) {
            self.source = source; self.key = key; self.name = name; self.version = version; self.available = available; self.isCask = isCask
        }
    }

    static let safeName = try! NSRegularExpression(pattern: #"^[A-Za-z0-9][A-Za-z0-9+._@/-]{0,200}$"#)

    public static func validName(_ s: String) -> Bool {
        safeName.firstMatch(in: s, range: NSRange(s.startIndex..., in: s)) != nil && !s.contains("..")
    }

    // MARK: Parsers

    /// `brew outdated --json=v2`: {"formulae": [{"name", "installed_versions", "current_version"}], "casks": [...]}.
    public static func parseBrew(_ text: String) -> [Upgrade] {
        guard let data = text.data(using: .utf8),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else { return [] }
        var found: [Upgrade] = []
        for (list, cask) in [("formulae", false), ("casks", true)] {
            for item in root[list] as? [[String: Any]] ?? [] {
                guard let name = item["name"] as? String, validName(name) else { continue }
                let installed = (item["installed_versions"] as? [String])?.last ?? (item["installed_versions"] as? String) ?? ""
                let current = item["current_version"] as? String ?? ""
                found.append(Upgrade(source: .homebrew, key: name, name: name, version: installed, available: current, isCask: cask))
            }
        }
        return found
    }

    /// `mas outdated`: "497799835 Xcode (15.0 -> 15.1)".
    public static func parseMas(_ text: String) -> [Upgrade] {
        let pattern = try! NSRegularExpression(pattern: #"^\s*(\d+)\s+(.+?)\s+\((\S+)\s+->\s+(\S+)\)\s*$"#)
        return text.split(separator: "\n").compactMap { raw in
            let line = String(raw)
            guard let m = pattern.firstMatch(in: line, range: NSRange(line.startIndex..., in: line)) else { return nil }
            func g(_ i: Int) -> String { Range(m.range(at: i), in: line).map { String(line[$0]) } ?? "" }
            return Upgrade(source: .appStore, key: g(1), name: g(2), version: g(3), available: g(4))
        }
    }

    /// `softwareupdate -l`: "* Label: macOS Tahoe 26.2-25C56" then "\tTitle: macOS Tahoe 26.2, Version: 26.2, Size: …".
    public static func parseSoftwareUpdate(_ text: String) -> [Upgrade] {
        var found: [Upgrade] = []
        var label: String?
        for raw in text.split(separator: "\n") {
            let line = raw.trimmingCharacters(in: .whitespaces)
            if line.hasPrefix("* Label:") {
                label = line.dropFirst("* Label:".count).trimmingCharacters(in: .whitespaces)
            } else if let current = label, line.hasPrefix("Title:") {
                let fields = Dictionary(line.split(separator: ",").compactMap { part -> (String, String)? in
                    let kv = part.split(separator: ":", maxSplits: 1).map { $0.trimmingCharacters(in: .whitespaces) }
                    return kv.count == 2 ? (kv[0], kv[1]) : nil
                }, uniquingKeysWith: { a, _ in a })
                found.append(Upgrade(source: .macOS, key: current, name: fields["Title"] ?? current, version: "", available: fields["Version"] ?? ""))
                label = nil
            }
        }
        return found
    }

    // MARK: Running

    public typealias Runner = @Sendable (_ path: String, _ args: [String]) -> (Int32, String)
    public static let runner: Runner = { path, args in
        let r = Run.program(path, args, timeout: 1800)
        return (r.code, r.output)
    }

    public static func brewPath() -> String? {
        ["/opt/homebrew/bin/brew", "/usr/local/bin/brew"].first { FileManager.default.isExecutableFile(atPath: $0) }
    }

    public static func masPath() -> String? {
        ["/opt/homebrew/bin/mas", "/usr/local/bin/mas"].first { FileManager.default.isExecutableFile(atPath: $0) }
    }

    /// Every program with an update, A to Z.
    public static func check(run: Runner = runner, brew: String? = brewPath(), mas: String? = masPath()) -> [Upgrade] {
        var found: [Upgrade] = []
        if let brew {
            let (code, out) = run(brew, ["outdated", "--json=v2"])
            if code == 0 { found += parseBrew(out) }
        }
        if let mas {
            let (code, out) = run(mas, ["outdated"])
            if code == 0 { found += parseMas(out) }
        }
        let (_, out) = run("/usr/sbin/softwareupdate", ["-l"])
        found += parseSoftwareUpdate(out)
        return found.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }

    /// Updates Homebrew and App Store programs (macOS updates go through Software Update). Returns problems.
    public static func update(_ upgrades: [Upgrade], run: Runner = runner, brew: String? = brewPath(), mas: String? = masPath()) -> [String] {
        var problems: [String] = []
        let formulae = upgrades.filter { $0.source == .homebrew && validName($0.key) }
        if !formulae.isEmpty {
            if let brew {
                let (code, out) = run(brew, ["upgrade", "--"] + formulae.map(\.key))
                if code != 0 { problems.append("Homebrew: " + (out.split(separator: "\n").last.map(String.init) ?? "didn't update")) }
            } else {
                problems.append("Homebrew isn't installed any more.")
            }
        }
        for u in upgrades where u.source == .appStore {
            guard let mas, u.key.allSatisfy(\.isNumber) else { problems.append("\(u.name): didn't update"); continue }
            let (code, _) = run(mas, ["upgrade", u.key])
            if code != 0 { problems.append("\(u.name): didn't update") }
        }
        for u in upgrades where !validName(u.key) && u.source == .homebrew {
            problems.append("\(u.name): its name has characters Kodiak Cleaner won't pass on")
        }
        return problems
    }
}
