import Foundation

/// Battery Health for System Information (Ted, 2026-12-06, the same grades as the Windows edition's BatteryHealth): how much
/// charge the battery holds now compared with when it was new. Good at 80% or more, Worn at 60% or more, otherwise Replace Soon.
/// Read-only, from `ioreg -rn AppleSmartBattery`; the parser takes the text so tests can feed samples.
public struct BatteryInfo: Equatable {
    public var maxCapacity: Int?      // mAh the battery holds now
    public var designCapacity: Int?   // mAh when new
    public var cycles: Int?
    public var charge: Int?           // percent
    public var charging = false
    public var condition = ""

    public var health: Int? {
        guard let maxCapacity, let designCapacity, maxCapacity > 0, designCapacity > 0 else { return nil }
        return min(100, Int((Double(maxCapacity) * 100 / Double(designCapacity)).rounded()))
    }
}

public enum Battery {
    public static func grade(_ percent: Int) -> String { percent >= 80 ? "Good" : percent >= 60 ? "Worn" : "Replace Soon" }

    /// Reads `"Key" = value` lines from ioreg's AppleSmartBattery entry; nil when the Mac has no battery.
    public static func parse(_ ioreg: String) -> BatteryInfo? {
        var values: [String: String] = [:]
        for line in ioreg.split(separator: "\n") {
            let text = line.trimmingCharacters(in: .whitespaces)
            guard text.hasPrefix("\""), let eq = text.range(of: "\" = ") else { continue }
            let key = String(text[text.index(after: text.startIndex)..<eq.lowerBound])
            values[key] = String(text[eq.upperBound...]).trimmingCharacters(in: CharacterSet(charactersIn: "\" "))
        }
        guard !values.isEmpty, values["BatteryInstalled"] != "No" else { return nil }
        func number(_ key: String) -> Int? { values[key].flatMap { Int($0) } }
        var info = BatteryInfo()
        // Apple silicon reports MaxCapacity as a percent; the real mAh is AppleRawMaxCapacity (or NominalChargeCapacity).
        let max = number("AppleRawMaxCapacity") ?? number("NominalChargeCapacity") ?? number("MaxCapacity").flatMap { $0 > 100 ? $0 : nil }
        info.maxCapacity = max
        info.designCapacity = number("DesignCapacity")
        info.cycles = number("CycleCount")
        if let current = number("CurrentCapacity"), let reported = number("MaxCapacity"), reported > 0 {
            info.charge = reported <= 100 ? current : Int((Double(current) * 100 / Double(reported)).rounded())
        }
        info.charging = values["IsCharging"] == "Yes"
        info.condition = values["BatteryHealthCondition"] ?? ""
        if info.designCapacity == nil && info.maxCapacity == nil && info.cycles == nil { return nil }
        return info
    }

    public static func read() -> BatteryInfo? {
        parse(Run.program("/usr/sbin/ioreg", ["-rn", "AppleSmartBattery"], timeout: 10).output)
    }

    /// The Battery card's rows (label, value).
    public static func rows(_ info: BatteryInfo) -> [(String, String)] {
        var rows: [(String, String)] = []
        if let health = info.health {
            rows.append(("Health", "\(grade(health)): holds \(health)% of its original charge"))
            rows.append(("Capacity", "\(info.maxCapacity!) mAh now, \(info.designCapacity!) mAh when new"))
        } else {
            rows.append(("Health", "Unknown (this battery doesn't report its original capacity)"))
        }
        if let cycles = info.cycles, cycles > 0 { rows.append(("Charge Cycles", "\(cycles)")) }
        if let charge = info.charge { rows.append(("Charge", "\(charge)%\(info.charging ? " (Charging)" : "")")) }
        if !info.condition.isEmpty { rows.append(("macOS Says", info.condition)) }
        return rows
    }
}
