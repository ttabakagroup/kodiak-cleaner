import Foundation
#if canImport(Security)
import Security
#endif

/// Who published a startup program (Ted, 2026-12-20: allow publishers when a new startup program shows up, and always allow
/// Kodiak apps; the Windows edition's ProgramPublisher, the Linux edition's core/publishers.py). The publisher is the name on
/// the program's checked code signature ("Developer ID Application: Zoom Video Communications, Inc. (BJ4HAAB9B3)" gives
/// "Zoom Video Communications, Inc."), never what the program says about itself. Unsigned and ad-hoc signed programs have none.
public enum Publishers {
    public struct Info: Equatable, Sendable {
        public var publisher = ""
        public var isKodiak = false
        public init(publisher: String = "", isKodiak: Bool = false) { self.publisher = publisher; self.isKodiak = isKodiak }
    }

    /// "Developer ID Application: Name (TEAMID)" -> "Name"; Apple's own certificates -> "Apple".
    public static func name(fromCertificate summary: String) -> String {
        var s = summary.trimmingCharacters(in: .whitespaces)
        if s.hasPrefix("Apple ") || s == "Software Signing" { return "Apple" }
        for prefix in ["Developer ID Application: ", "Apple Development: ", "Apple Distribution: ", "Mac Developer: ", "3rd Party Mac Developer Application: "]
            where s.hasPrefix(prefix) { s = String(s.dropFirst(prefix.count)) }
        if let r = s.range(of: #"\s*\([A-Z0-9]{10}\)$"#, options: .regularExpression) { s.removeSubrange(r) }
        return s.trimmingCharacters(in: .whitespaces)
    }

    /// The app bundle a program sits in ("/Applications/Zoom.app/Contents/MacOS/zoom" -> "/Applications/Zoom.app"), or nil.
    public static func appBundle(of program: String) -> String? {
        guard let r = program.range(of: ".app/", options: .backwards) else { return program.hasSuffix(".app") ? program : nil }
        return String(program[..<r.lowerBound]) + ".app"
    }

    nonisolated(unsafe) private static var cache: [String: (Double, Info)] = [:]
    private static let lock = NSLock()

    /// Reads the signature (offline: no revocation check). Remembered per file and its modified time.
    public static func of(_ program: String) -> Info {
        guard !program.isEmpty, FileManager.default.fileExists(atPath: program) else { return Info() }
        let target = appBundle(of: program) ?? program
        let stamp = ((try? FileManager.default.attributesOfItem(atPath: target))?[.modificationDate] as? Date)?.timeIntervalSince1970 ?? 0
        lock.lock()
        if let hit = cache[target], hit.0 == stamp { lock.unlock(); return hit.1 }
        lock.unlock()
        let bundleID = appBundle(of: program).flatMap { Bundle(path: $0)?.bundleIdentifier }
        let info = Info(publisher: signer(target), isKodiak: KeepList.isKodiakProgram(program, bundleID: bundleID))
        lock.lock(); cache[target] = (stamp, info); lock.unlock()
        return info
    }

    private static func signer(_ path: String) -> String {
        #if canImport(Security)
        var code: SecStaticCode?
        guard SecStaticCodeCreateWithPath(URL(fileURLWithPath: path) as CFURL, [], &code) == errSecSuccess, let code else { return "" }
        guard SecStaticCodeCheckValidity(code, SecCSFlags(rawValue: 1 << 29) /* kSecCSNoNetworkAccess: never goes online */, nil) == errSecSuccess else { return "" }
        var info: CFDictionary?
        guard SecCodeCopySigningInformation(code, SecCSFlags(rawValue: kSecCSSigningInformation), &info) == errSecSuccess,
              let dict = info as? [String: Any],
              let certs = dict[kSecCodeInfoCertificates as String] as? [SecCertificate], let leaf = certs.first,
              let summary = SecCertificateCopySubjectSummary(leaf) as String? else { return "" }
        return name(fromCertificate: summary)
        #else
        return ""
        #endif
    }
}

/// New startup programs (Ted, 2026-12-20; the Windows edition's NewStartupWatch): launch agents that weren't there the last
/// time Kodiak Cleaner looked. The first look only records. Seen agents are in Triggers History/seen-startup.json.
public enum NewStartup {
    public static let fileName = "seen-startup.json"
    public static let allow = "Allow", allowPublisher = "Allow This Publisher", turnOff = "Turn Off", delete = "Delete"

    public static func actions(_ c: KeepList.Candidate) -> [String] {
        c.publisher.isEmpty ? [allow, turnOff, delete] : [allow, allowPublisher, turnOff, delete]
    }

    /// The candidates not seen before; records them all as seen. The first look returns nothing.
    public static func fresh(_ items: [KeepList.Candidate], folder: String = KeepList.folder) -> [KeepList.Candidate] {
        let path = folder + "/" + fileName
        let ids = Set(items.map(\.id))
        let seen = FileManager.default.contents(atPath: path).flatMap { try? JSONDecoder().decode([String].self, from: $0) }.map { Set($0.map { $0.uppercased() }) }
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        if let data = try? JSONEncoder().encode(Array(ids.union(seen ?? [])).sorted()) {
            try? data.write(to: URL(fileURLWithPath: path), options: .atomic)
        }
        guard let seen else { return [] }
        return items.filter { !seen.contains($0.id) }
    }

    /// Why a new one needs no question, or nil: a Kodiak app, allowed before, or from an allowed publisher.
    public static func allowedWithoutAsking(_ c: KeepList.Candidate, keep: KeepList) -> String? {
        if c.isKodiak { return "a Kodiak app" }
        if keep.isKeptItself(c) { return "allowed before" }
        if keep.isAllowedPublisher(c.publisher) { return "allowed publisher " + c.publisher }
        return nil
    }
}
