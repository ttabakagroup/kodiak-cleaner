import Foundation

/// Virtual Drives (Ted, 2026-12-06; the Windows edition's Virtual Drives and the Linux edition's virtual_drives.py): use a disk
/// image (DMG, ISO, IMG, sparse bundle) as if it were a real drive, without writing it anywhere. macOS's own hdiutil does the
/// work, read-only, and Eject takes it away again. No administrator password.
public enum VirtualDrives {
    public struct Opened: Identifiable, Equatable, Sendable {
        public var device: String
        public var image: String
        public var mountPoints: [String]
        public var kind: String
        public var id: String { device }
        public var name: String { (image as NSString).lastPathComponent }
    }

    public static let imageTypes = ["dmg", "iso", "img", "cdr", "sparseimage", "sparsebundle", "toast"]
    static let diskPattern = try! NSRegularExpression(pattern: #"^/dev/disk[0-9]{1,4}$"#)

    public typealias Runner = @Sendable ([String]) -> (Int32, Data)
    public static let hdiutil: Runner = { args in
        let r = Run.program("/usr/bin/hdiutil", args, timeout: 300)
        return (r.code, Data((r.output.isEmpty ? r.error : r.output).utf8))
    }

    /// Parses `hdiutil info -plist`: the whole device (/dev/diskN) and its mount points for each attached image.
    public static func parseInfo(_ data: Data) -> [Opened] {
        guard let root = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any] else { return [] }
        var found: [Opened] = []
        for image in root["images"] as? [[String: Any]] ?? [] {
            guard let path = image["image-path"] as? String else { continue }
            let entities = image["system-entities"] as? [[String: Any]] ?? []
            let devices = entities.compactMap { $0["dev-entry"] as? String }
            guard let whole = devices.min(by: { $0.count < $1.count }) else { continue }
            let points = entities.compactMap { $0["mount-point"] as? String }
            let kind = (image["image-type"] as? String) ?? ((path as NSString).pathExtension.uppercased())
            found.append(Opened(device: whole, image: path, mountPoints: points, kind: kind))
        }
        return found.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }

    public static func opened(run: Runner = hdiutil) -> [Opened] {
        let (code, data) = run(["info", "-plist"])
        return code == 0 ? parseInfo(data) : []
    }

    public static func isImage(_ path: String) -> Bool {
        imageTypes.contains((path as NSString).pathExtension.lowercased())
    }

    /// Opens the image read-only. Returns a problem or "".
    public static func open(_ path: String, run: Runner = hdiutil) -> String {
        guard isImage(path) else { return "That isn't a disk image (DMG, ISO, IMG, CDR or sparse image)." }
        let (code, data) = run(["attach", "-readonly", "-noverify", "--", path])
        return code == 0 ? "" : (String(decoding: data, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines).nonEmpty ?? "hdiutil couldn't open it.")
    }

    /// Ejects an image this Mac attached. Returns a problem or "".
    public static func eject(_ item: Opened, run: Runner = hdiutil) -> String {
        guard diskPattern.firstMatch(in: item.device, range: NSRange(item.device.startIndex..., in: item.device)) != nil else {
            return "\(item.device) isn't a disk image."
        }
        let (code, data) = run(["detach", item.device])
        return code == 0 ? "" : (String(decoding: data, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines).nonEmpty ?? "It's busy. Close any window or app using it.")
    }
}

extension String {
    var nonEmpty: String? { isEmpty ? nil : self }
}
