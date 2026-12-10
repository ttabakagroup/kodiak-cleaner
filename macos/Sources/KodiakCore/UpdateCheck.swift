#if canImport(CryptoKit)
import CryptoKit
#endif
import Foundation
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif

/// Check for Updates (2026-12-10, as the Windows and Linux editions). Kodiak Cleaner only goes online when you click Check for
/// Updates, or at most once a day at start when Check for Updates Automatically is on. It reads one small file,
/// https://www.kodiakcleaner.app/updates/mac.json: {"channel": "mac", "version", "page", "dmg": {url, sha256},
/// "zip": {url, sha256}, "signature"}. The signature is Ted's update key over the same seven lines Windows signs
/// (kodiak-cleaner-update-1, mac, version, DMG url, its sha256, ZIP url, its sha256); once Resources/keys/update-public.pem
/// is built in, a file without a valid one is ignored. Download and Open saves the DMG to Downloads after its SHA-256 matches
/// and opens it, so the new copy can be dragged to Applications.
public enum UpdateCheck {
    public static let url = URL(string: "https://www.kodiakcleaner.app/updates/mac.json")!
    public static let site = "https://www.kodiakcleaner.app/"
    public static let changesURL = URL(string: "https://www.kodiakcleaner.app/mac/")!
    public static let channel = "mac"
    public static let onceADay: Double = 24 * 3600

    public struct Part: Codable, Equatable { public var url: String; public var sha256: String }
    public struct Info: Codable, Equatable {
        public var channel: String
        public var version: String
        public var dmg: Part
        public var zip: Part
        public var signature: String?
    }

    public enum Failure: Error, LocalizedError {
        case unreachable(String), untrusted, checksum, notOnSite
        public var errorDescription: String? {
            switch self {
            case .unreachable(let why): return "Couldn't reach kodiakcleaner.app: \(why)"
            case .untrusted: return "The update information from kodiakcleaner.app couldn't be trusted, so it was ignored."
            case .checksum: return "The download didn't match its checksum, so it was deleted. Try again later."
            case .notOnSite: return "The download isn't on kodiakcleaner.app, so it wasn't used."
            }
        }
    }

    public static var publicKey: String { Resources.text("keys/update-public.pem") }

    public static func payload(_ info: Info) -> Data {
        Data(([ "kodiak-cleaner-update-1", channel, info.version, info.dmg.url, info.dmg.sha256.lowercased(),
                info.zip.url, info.zip.sha256.lowercased() ].joined(separator: "\n") + "\n").utf8)
    }

    public static func verify(keyPEM: String, data: Data, signature: String?) -> Bool {
        #if canImport(CryptoKit)
        guard !keyPEM.isEmpty, let signature, let der = Data(base64Encoded: signature.trimmingCharacters(in: .whitespacesAndNewlines)),
              let key = try? P256.Signing.PublicKey(pemRepresentation: keyPEM),
              let sig = try? P256.Signing.ECDSASignature(derRepresentation: der) else { return false }
        return key.isValidSignature(sig, for: data)
        #else
        return false   // the Linux test build has no CryptoKit; a Mac always does
        #endif
    }

    static func sha256(_ data: Data) -> String {
        #if canImport(CryptoKit)
        return SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
        #else
        return ""
        #endif
    }

    /// The update file, or nil when this copy may not trust it.
    public static func parse(_ data: Data, keyPEM: String? = nil) -> Info? {
        guard let info = try? JSONDecoder().decode(Info.self, from: data), info.channel == channel else { return nil }
        for part in [info.dmg, info.zip] where !part.url.hasPrefix(site) || part.sha256.count != 64 { return nil }
        let key = keyPEM ?? publicKey
        if !key.isEmpty && !verify(keyPEM: key, data: payload(info), signature: info.signature) {
            ActivityLog.log("Updates", "Ignored an update file without a valid signature.")
            return nil
        }
        return info
    }

    public static func isNewer(_ info: Info, than current: String = AppInfo.version) -> Bool {
        AppInfo.isNewer(info.version, than: current)
    }

    public static func isDue(enabled: Bool, lastCheck: Double, now: Double = Date().timeIntervalSince1970) -> Bool {
        enabled && now - lastCheck >= onceADay
    }

    /// Checks now: the newer version's info, or nil when this is the newest.
    public static func check() async throws -> Info? {
        var request = URLRequest(url: url, timeoutInterval: 20)
        request.setValue("Kodiak Cleaner for Mac", forHTTPHeaderField: "User-Agent")
        let data: Data
        do { data = try await URLSession.shared.data(for: request).0 } catch { throw Failure.unreachable(error.localizedDescription) }
        guard let info = parse(data) else { throw Failure.untrusted }
        let newer = isNewer(info)
        ActivityLog.log("Updates", "Checked for updates: \(info.version) \(newer ? "is available" : "is the newest").")
        return newer ? info : nil
    }

    /// Downloads the DMG to ~/Downloads, checks its SHA-256 and returns its path. onBytes (about four times a second) and
    /// onCheck feed the update banner (Windows 0.9.61): "12.3 MB of 61.0 MB", then "Checking the download…".
    public static func downloadDMG(_ info: Info, onBytes: (@Sendable (Int64, Int64) -> Void)? = nil,
                                   onCheck: (@Sendable () -> Void)? = nil) async throws -> URL {
        guard info.dmg.url.hasPrefix(site), let source = URL(string: info.dmg.url) else { throw Failure.notOnSite }
        let temp: URL = try await withCheckedThrowingContinuation { continuation in
            let task = URLSession.shared.downloadTask(with: source) { file, _, error in
                if let error { continuation.resume(throwing: Failure.unreachable(error.localizedDescription)); return }
                guard let file else { continuation.resume(throwing: Failure.unreachable("No file arrived.")); return }
                // The system deletes the file when this returns, so it is moved somewhere of our own first.
                let kept = FileManager.default.temporaryDirectory.appendingPathComponent("kodiak-update-\(UUID().uuidString).dmg")
                do { try FileManager.default.moveItem(at: file, to: kept); continuation.resume(returning: kept) }
                catch { continuation.resume(throwing: Failure.unreachable(error.localizedDescription)) }
            }
            if let onBytes {
                // How far it has got, read from the task about four times a second until it finishes.
                @Sendable func poll() {
                    DispatchQueue.global().asyncAfter(deadline: .now() + 0.25) {
                        onBytes(task.countOfBytesReceived, max(0, task.countOfBytesExpectedToReceive))
                        if task.state == .running || task.state == .suspended { poll() }
                    }
                }
                poll()
            }
            task.resume()
        }
        onCheck?()
        guard let data = try? Data(contentsOf: temp, options: .mappedIfSafe),
              sha256(data) == info.dmg.sha256.lowercased() else {
            try? FileManager.default.removeItem(at: temp)
            throw Failure.checksum
        }
        let downloads = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Downloads")
        let target = downloads.appendingPathComponent("Kodiak Cleaner \(info.version).dmg")
        try? FileManager.default.removeItem(at: target)
        try FileManager.default.moveItem(at: temp, to: target)
        ActivityLog.log("Updates", "Downloaded \(target.lastPathComponent) to Downloads.")
        return target
    }
}
