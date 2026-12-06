import Foundation

/// Low Space Alert (Ted, 2026-12-06; the same rule as the Windows edition's LowSpace, 0.9.43): a drive with less free space
/// than the limit picked in Settings > General gets one notification, and no other until it has had room again. A small drive
/// is warned about at a fifth free; drives under 1 GB are left out.
public enum LowSpace {
    public static let choicesGB = [5, 10, 20, 50]
    public static let defaultGB = 10
    static let gb: Int64 = 1 << 30

    /// 0 (Off) or one of the choices; anything else is the default.
    public static func normalize(_ value: Int) -> Int { value == 0 || choicesGB.contains(value) ? value : defaultGB }

    public static func isLow(total: Int64, free: Int64, limitGB: Int) -> Bool {
        total >= gb && free < min(Int64(normalize(limitGB)) * gb, total / 5)
    }

    /// The drives to warn about now, and the new warned set (only drives that are still low stay in it).
    public static func check(_ drives: [(name: String, total: Int64, free: Int64)], warned: Set<String>, limitGB: Int)
        -> (warn: [(name: String, total: Int64, free: Int64)], warned: Set<String>) {
        let low = drives.filter { isLow(total: $0.total, free: $0.free, limitGB: limitGB) }
        return (low.filter { !warned.contains($0.name) }, Set(low.map(\.name)))
    }

    /// "Macintosh HD is almost full: 4.2 GB free of 494 GB. Click to see what you can clean."
    public static func message(name: String, free: Int64, total: Int64) -> String {
        "\(name) is almost full: \(Bytes.format(free)) free of \(Bytes.format(total)). Click to see what you can clean."
    }
}

/// Sizes the way Finder shows them (the app's formatBytes uses the same).
public enum Bytes {
    public static func format(_ bytes: Int64) -> String {
        ByteCountFormatter.string(fromByteCount: bytes, countStyle: .file)
    }
}
