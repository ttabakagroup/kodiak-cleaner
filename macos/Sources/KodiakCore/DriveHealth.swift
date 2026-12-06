import Foundation

/// Drive Health (the Windows edition's Drive Health, as on Linux, Ted 2026-12-06): every drive's health in plain words.
/// It reads the drive's own self-monitoring through smartctl when it's installed (Homebrew's smartmontools), or macOS's
/// own verdict (system_profiler) when it isn't, judges it with the same rules as the Windows and Linux editions (Good,
/// Keep an Eye on It, Replace Soon, Replace Now, reasons worst first), keeps a hash-chained log of every check per drive,
/// compares checks, lists bad blocks from the drive's own logs and the Deep Scan, and forecasts from trends. Nothing is
/// ever written to a drive. No UI here.
public enum DriveHealth {
    public enum Outlook: Int, Codable, Comparable, Sendable {
        case unknown = 0, good, watch, soon, now
        public static func < (a: Outlook, b: Outlook) -> Bool { a.rawValue < b.rawValue }
        public var name: String {
            switch self {
            case .good: return "Good"
            case .watch: return "Keep an Eye on It"
            case .soon: return "Replace Soon"
            case .now: return "Replace Now"
            case .unknown: return "Not Shared"
            }
        }
        public var summary: String {
            switch self {
            case .good: return "Nothing points to a problem. Keep a backup anyway: about a quarter of drives fail without any warning."
            case .watch: return "The drive works, but something is worth watching. Check it again in a few weeks and keep a backup."
            case .soon: return "Signs of wear or damage are showing. Back up its files and plan to replace it in the next few weeks."
            case .now: return "This drive is failing or about to. Copy anything you need off it now and replace it."
            case .unknown: return "The drive didn't share its health (common for USB enclosures, memory cards and some RAID setups)."
            }
        }
    }

    public static let hdd = "Hard Drive", ssd = "SSD", nvme = "NVMe SSD"
    static let oldHDDHours = 5 * 8766
    public static let forecastMinDays = 7.0
    public static let surface = "Deep Scan"

    public static let attributes: [Int: (String, String)] = [
        1: ("Read Error Rate", "How often reads needed the drive's error correction. Makers count it differently; large raw numbers are normal on many drives."),
        3: ("Spin-Up Time", "How long the platters take to reach full speed."),
        4: ("Start/Stop Count", "How many times the platters started spinning."),
        5: ("Replaced Sectors", "Worn sectors the drive moved to spare ones. A few can happen; a number that keeps growing means the surface is wearing out."),
        7: ("Seek Error Rate", "Errors moving the heads. Makers count it differently; large raw numbers are normal on many drives."),
        9: ("Power-On Hours", "Hours the drive has been powered on in its life."),
        10: ("Spin Retry Count", "Times the platters needed a second try to spin up. Above zero can mean a motor or power problem."),
        12: ("Power Cycle Count", "Times the drive was turned on."),
        169: ("Life Left", "Percent of the flash's rated life left."),
        170: ("Spare Blocks Left", "Spare flash blocks still available to replace worn ones."),
        171: ("Program Fail Count", "Times writing to flash failed."),
        172: ("Erase Fail Count", "Times erasing flash failed."),
        173: ("Wear Leveling Count", "How evenly the flash is worn, or the average erase count, depending on the maker."),
        174: ("Unexpected Power Loss", "Times power was cut without a proper shutdown."),
        177: ("Wear Range Delta", "How evenly the flash is worn."),
        183: ("Runtime Bad Blocks", "Blocks found bad while in use."),
        184: ("End-to-End Errors", "Data damaged between the drive's memory and its storage. Above zero is serious."),
        187: ("Reported Uncorrectable Errors", "Reads the drive couldn't fix even with error correction. Above zero means data was lost somewhere."),
        188: ("Command Timeouts", "Commands the drive didn't finish in time. A loose cable or power problem can also cause these."),
        190: ("Airflow Temperature", "Temperature of the air inside the drive."),
        192: ("Unsafe Shutdowns", "Times power was cut while the drive was busy."),
        193: ("Load Cycle Count", "Times the heads parked and unparked."),
        194: ("Temperature", "The drive's temperature now."),
        196: ("Reallocation Events", "Times the drive moved data off a worn sector."),
        197: ("Pending Sectors", "Sectors that couldn't be read and wait to be replaced. Above zero means some data may already be unreadable."),
        198: ("Uncorrectable Sectors", "Sectors the drive's own scan couldn't read. Above zero means the surface is damaged."),
        199: ("Interface CRC Errors", "Data damaged on its way through the cable. Usually a loose or poor cable, not the drive."),
        202: ("Data Address Mark Errors", "Errors finding data on the surface, or percent of life used on some SSDs."),
        231: ("Life Left", "Percent of rated life left (SSDs), or temperature on some drives."),
        232: ("Endurance Remaining", "Percent of rated life or spare blocks left."),
        233: ("Media Wearout Indicator", "Flash wear: 100 when new, counting down."),
        241: ("Total Data Written", "Everything written in the drive's life, in the maker's units (often 512-byte sectors)."),
        242: ("Total Data Read", "Everything read in the drive's life, in the maker's units (often 512-byte sectors)."),
    ]

    public static func attributeName(_ id: Int) -> String { attributes[id]?.0 ?? "Maker's Own Value" }

    // MARK: Types

    public struct Attribute: Codable, Hashable, Sendable, Identifiable {
        public var id: Int
        public var current: Int
        public var worst: Int
        public var threshold: Int
        public var raw: Int
        public var prefailure: Bool
        public var name: String { DriveHealth.attributeName(id) }
        public var meaning: String { DriveHealth.attributes[id]?.1 ?? "A value only the drive's maker documents." }
        public var value: Int { [190, 194].contains(id) ? raw & 0xFF : raw }
        public var pastThreshold: Bool { threshold > 0 && current > 0 && current <= threshold }
        public var status: Outlook {
            if pastThreshold { return prefailure ? .now : .watch }
            let low = raw & 0xFFFF_FFFF
            if [197, 198, 184].contains(id) && low > 0 { return .soon }
            if [5, 187, 188, 10, 199].contains(id) && low > 0 { return .watch }
            return DriveHealth.attributes[id] == nil ? .unknown : .good
        }
    }

    public struct BadBlock: Codable, Hashable, Sendable {
        public var source: String
        public var lba: Int
        public var what: String
        public var hour: Int?
        public var length: Int = 0
    }

    public struct SelfTest: Codable, Hashable, Sendable {
        public var test: String
        public var result: String
        public var hours: Int?
    }

    /// One check of one drive. nil means the drive didn't share it.
    public struct Snapshot: Codable, Hashable, Sendable, Identifiable {
        public var when = ""
        public var device = ""
        public var model = ""
        public var serial = ""
        public var firmware = ""
        public var kind = ""
        public var bus = ""
        public var size: Int64 = 0
        public var source = ""
        public var passed: Bool?
        public var powerOnHours: Int?
        public var powerCycles: Int?
        public var temperature: Int?
        public var wear: Int?
        public var spare: Int?
        public var spareThreshold: Int?
        public var reallocated: Int?
        public var pending: Int?
        public var uncorrectable: Int?
        public var reportedUncorrectable: Int?
        public var timeouts: Int?
        public var cableErrors: Int?
        public var mediaErrors: Int?
        public var unsafeShutdowns: Int?
        public var dataWritten: Int64?
        public var dataRead: Int64?
        public var nvmeWarning: Int?
        public var selfTest = ""
        public var driveErrors: Int?
        public var surface = ""
        public var unreadableAreas = 0
        public var slowAreas = 0
        public var outlook: Outlook = .unknown
        public var reasons: [String] = []
        public var estimate = ""
        public var normalized: [String: Int]?
        public var limits: [String: Int]?
        public var badBlocks: [BadBlock]?
        public var prev: String?
        public var hash: String?
        // Not kept in the log (they're in the report).
        public var attributes: [Attribute] = []
        public var selfTests: [SelfTest] = []

        enum CodingKeys: String, CodingKey {
            case when, device, model, serial, firmware, kind, bus, size, source, passed, powerOnHours, powerCycles, temperature,
                 wear, spare, spareThreshold, reallocated, pending, uncorrectable, reportedUncorrectable, timeouts, cableErrors,
                 mediaErrors, unsafeShutdowns, dataWritten, dataRead, nvmeWarning, selfTest, driveErrors, surface,
                 unreadableAreas, slowAreas, outlook, reasons, estimate, normalized, limits, badBlocks, prev, hash
        }

        public init(device: String = "", source: String = "") {
            self.device = device
            self.source = source
        }

        public var id: String { key }
        public var time: Date { DriveHealth.parseTime(when) }
        public var name: String { model.isEmpty ? device : model }
        public var key: String { DriveHealth.logKey(model, serial) }
    }

    // MARK: Text

    static let stampFormat: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd'T'HH:mm:ss"
        return f
    }()

    public static func stamp(_ date: Date) -> String { stampFormat.string(from: date) }
    static func parseTime(_ text: String) -> Date { stampFormat.date(from: text) ?? .distantPast }

    public static func shown(_ when: String) -> String { when.replacingOccurrences(of: "T", with: " ") }

    static func day(_ date: Date) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "d MMM yyyy"
        return f.string(from: date)
    }

    static func month(_ date: Date) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "MMMM yyyy"
        return f.string(from: date)
    }

    public static func n(_ value: Int) -> String {
        let f = NumberFormatter()
        f.numberStyle = .decimal
        f.locale = Locale(identifier: "en_US")
        return f.string(from: NSNumber(value: value)) ?? "\(value)"
    }

    public static func hoursText(_ hours: Int) -> String {
        let years = Double(hours) / 8766
        return n(hours) + " h" + (years >= 0.1 ? String(format: " (%.1f years)", years) : "")
    }

    public static func sizeText(_ bytes: Int64) -> String {
        var value = Double(bytes)
        for unit in ["bytes", "KB", "MB", "GB", "TB", "PB"] {
            if value < 1000 || unit == "PB" { return unit == "bytes" ? "\(Int(value)) bytes" : String(format: "%.1f %@", value, unit) }
            value /= 1000
        }
        return ""
    }

    static func plural(_ count: Int, _ one: String, _ many: String) -> String { count == 1 ? one : many }

    // MARK: Reading smartctl

    static func dict(_ any: Any?) -> [String: Any] { any as? [String: Any] ?? [:] }
    static func list(_ any: Any?) -> [[String: Any]] { any as? [[String: Any]] ?? [] }
    static func int(_ any: Any?) -> Int? {
        if let v = any as? Int { return v }
        if let v = any as? NSNumber { return v.intValue }
        if let v = any as? Double { return Int(v) }
        return nil
    }

    static func rawOf(_ list: [Attribute], _ id: Int) -> Int? { list.first { $0.id == id }.map { $0.raw & 0xFFFF_FFFF } }

    /// A snapshot from `smartctl -x -j` output. Its attributes, self-test log and bad blocks are filled in.
    public static func fromSmartctl(_ data: [String: Any], device: String = "") -> Snapshot {
        let dev = dict(data["device"])
        var s = Snapshot(device: device.isEmpty ? (dev["name"] as? String ?? "") : device, source: "smartctl")
        s.model = ((data["model_name"] as? String) ?? (data["scsi_model_name"] as? String) ?? "").trimmingCharacters(in: .whitespaces)
        s.serial = (data["serial_number"] as? String ?? "").trimmingCharacters(in: .whitespaces)
        s.firmware = (data["firmware_version"] as? String ?? "").trimmingCharacters(in: .whitespaces)
        s.size = Int64(int(dict(data["user_capacity"])["bytes"]) ?? 0)
        let proto = (dev["protocol"] as? String ?? "").uppercased()
        let rotation = int(data["rotation_rate"])
        s.kind = proto == "NVME" ? nvme : (rotation ?? 0) > 0 ? hdd : rotation == 0 ? ssd : ""
        s.bus = proto == "NVME" ? "NVMe" : proto == "ATA" ? "SATA" : proto
        if let passed = dict(data["smart_status"])["passed"] as? Bool { s.passed = passed }
        s.powerOnHours = int(dict(data["power_on_time"])["hours"])
        s.powerCycles = int(data["power_cycle_count"])
        s.temperature = int(dict(data["temperature"])["current"])
        var attrs: [Attribute] = []
        for a in list(dict(data["ata_smart_attributes"])["table"]) {
            guard let id = int(a["id"]) else { continue }
            attrs.append(Attribute(id: id, current: int(a["value"]) ?? 0, worst: int(a["worst"]) ?? 0, threshold: int(a["thresh"]) ?? 0,
                                   raw: int(dict(a["raw"])["value"]) ?? 0, prefailure: dict(a["flags"])["prefailure"] as? Bool ?? false))
        }
        s.attributes = attrs.sorted { $0.id < $1.id }
        if !attrs.isEmpty {
            s.reallocated = rawOf(attrs, 5)
            s.pending = rawOf(attrs, 197)
            s.uncorrectable = rawOf(attrs, 198)
            s.reportedUncorrectable = rawOf(attrs, 187)
            s.timeouts = rawOf(attrs, 188)
            s.cableErrors = rawOf(attrs, 199)
            s.unsafeShutdowns = rawOf(attrs, 192) ?? rawOf(attrs, 174)
            for i in [231, 169, 233, 202, 177] {
                if let a = attrs.first(where: { $0.id == i }), a.current > 0, a.current <= 100, s.kind != hdd {
                    s.wear = max(0, 100 - a.current)
                    break
                }
            }
            s.normalized = Dictionary(uniqueKeysWithValues: attrs.filter { $0.threshold > 0 }.map { (String($0.id), $0.current) })
            s.limits = Dictionary(uniqueKeysWithValues: attrs.filter { $0.threshold > 0 }.map { (String($0.id), $0.threshold) })
        }
        let nv = dict(data["nvme_smart_health_information_log"])
        if !nv.isEmpty {
            s.nvmeWarning = int(nv["critical_warning"])
            s.spare = int(nv["available_spare"])
            s.spareThreshold = int(nv["available_spare_threshold"])
            s.wear = int(nv["percentage_used"])
            s.mediaErrors = int(nv["media_errors"])
            s.unsafeShutdowns = int(nv["unsafe_shutdowns"])
            s.driveErrors = int(nv["num_err_log_entries"])
            if let w = int(nv["data_units_written"]) { s.dataWritten = Int64(w) * 512_000 }
            if let r = int(nv["data_units_read"]) { s.dataRead = Int64(r) * 512_000 }
            s.powerOnHours = int(nv["power_on_hours"]) ?? s.powerOnHours
            s.powerCycles = int(nv["power_cycles"]) ?? s.powerCycles
            if s.temperature == nil { s.temperature = int(nv["temperature"]) }
        }
        let test = dict(dict(dict(data["ata_smart_data"])["self_test"])["status"])
        if !test.isEmpty { s.selfTest = selfTestText(int(test["value"]), remaining: int(test["remaining_percent"]), passed: test["passed"] as? Bool) }
        var blocks: [BadBlock] = []
        for t in list(dict(dict(data["ata_smart_self_test_log"])["standard"])["table"]) {
            let st = dict(t["status"])
            let value = int(st["value"]) ?? 0
            let failed = (st["passed"] as? Bool) == false && (3...8).contains(value >> 4)
            s.selfTests.append(SelfTest(test: dict(t["type"])["string"] as? String ?? "Self-Test",
                                        result: selfTestText(int(st["value"]), remaining: nil, passed: st["passed"] as? Bool),
                                        hours: int(t["lifetime_hours"])))
            if failed, let lba = int(t["lba"]) {
                blocks.append(BadBlock(source: "Drive's Self-Test", lba: lba, what: "Couldn't Be Read", hour: int(t["lifetime_hours"])))
            }
        }
        for t in list(dict(data["nvme_self_test_log"])["table"]) {
            let code = int(dict(t["self_test_result"])["value"])
            s.selfTests.append(SelfTest(test: dict(t["self_test_code"])["string"] as? String ?? "Self-Test",
                                        result: code == 0 ? "Passed" : (5...7).contains(code ?? -1) ? "Failed" : "Stopped Before It Finished",
                                        hours: int(t["power_on_hours"])))
            if code == 7, let lba = int(t["lba"]) {
                blocks.append(BadBlock(source: "Drive's Self-Test", lba: lba, what: "Couldn't Be Read", hour: int(t["power_on_hours"])))
            }
        }
        if s.kind == nvme, s.selfTest.isEmpty, let first = s.selfTests.first { s.selfTest = first.result }
        let errorLog = dict(data["ata_smart_error_log"])
        let log = errorLog["extended"] != nil ? dict(errorLog["extended"]) : dict(errorLog["summary"])
        if !log.isEmpty {
            s.driveErrors = int(log["count"]) ?? 0
            for e in list(log["table"]) {
                let text = e["error_description"] as? String ?? ""
                if text.contains("UNC"), let lba = int(dict(e["completion_registers"])["lba"]) {
                    blocks.append(BadBlock(source: "Drive's Error Log", lba: lba, what: "Couldn't Be Read", hour: int(e["lifetime_hours"])))
                }
            }
        }
        s.badBlocks = blocks
        return s
    }

    public static func selfTestText(_ value: Int?, remaining: Int?, passed: Bool?) -> String {
        guard let value else { return "" }
        let status = value >> 4
        switch status {
        case 0: return "Passed"
        case 1: return "Stopped Before It Finished"
        case 2: return "Interrupted by a Restart"
        case 15: return "Running (\(100 - (remaining ?? 0))% done)"
        case 5: return "Failed (Electrical Part)"
        case 6: return "Failed (Head Movement)"
        case 7: return "Failed (Couldn't Read Part of the Surface)"
        case 8: return "Failed (Likely Physical Damage)"
        case 3, 4: return "Failed"
        default: return passed == true ? "Passed" : ""
        }
    }

    // MARK: Reading macOS's own verdict

    /// Snapshots from `system_profiler -json SPNVMeDataType SPSerialATADataType` (no smartctl): model, serial, size and
    /// macOS's own Verified/Failing verdict. Enough to log and to warn, not to forecast.
    public static func fromSystemProfiler(_ data: [String: Any]) -> [Snapshot] {
        var found: [Snapshot] = []
        for (type, isNVMe) in [("SPNVMeDataType", true), ("SPSerialATADataType", false)] {
            for controller in list(data[type]) {
                for d in list(controller["_items"]) {
                    var s = Snapshot(device: (d["bsd_name"] as? String).map { "/dev/" + $0 } ?? "", source: "macOS")
                    s.model = (d["device_model"] as? String ?? d["_name"] as? String ?? "").trimmingCharacters(in: .whitespaces)
                    s.serial = (d["device_serial"] as? String ?? "").trimmingCharacters(in: .whitespaces)
                    s.firmware = (d["device_revision"] as? String ?? "").trimmingCharacters(in: .whitespaces)
                    s.size = Int64(int(d["size_in_bytes"]) ?? 0)
                    s.kind = isNVMe ? nvme : (d["spsata_medium_type"] as? String ?? "").contains("Solid") ? ssd : (d["spsata_medium_type"] as? String ?? "").contains("Rotational") ? hdd : ""
                    s.bus = isNVMe ? "NVMe" : "SATA"
                    switch (d["smart_status"] as? String ?? "").lowercased() {
                    case "verified": s.passed = true
                    case "failing": s.passed = false
                    default: break
                    }
                    s.badBlocks = []
                    found.append(s)
                }
            }
        }
        return found
    }

    /// smartctl from Homebrew or MacPorts, or nil.
    public static var smartctl: String? {
        ["/opt/homebrew/sbin/smartctl", "/opt/homebrew/bin/smartctl", "/usr/local/sbin/smartctl", "/usr/local/bin/smartctl",
         "/opt/local/sbin/smartctl"].first { FileManager.default.isExecutableFile(atPath: $0) }
    }

    /// Whole physical disks ("disk0", "disk4"), from `diskutil list -plist physical`.
    public static func wholeDisks() -> [String] {
        let r = Run.program("/usr/sbin/diskutil", ["list", "-plist", "physical"], timeout: 30)
        guard let data = r.output.data(using: .utf8),
              let plist = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any] else { return [] }
        return (plist["WholeDisks"] as? [String] ?? []).filter(validDisk)
    }

    public static func validDisk(_ name: String) -> Bool {
        name.range(of: #"^disk[0-9]{1,3}$"#, options: .regularExpression) != nil
    }

    /// Every drive, with no password: smartctl for each whole disk when it's installed, else macOS's own verdict. Drives
    /// smartctl can't read (most USB enclosures) still show, from system_profiler or diskutil.
    public static func read(only: String? = nil) -> [Snapshot] {
        var found: [Snapshot] = []
        let disks = wholeDisks().filter { only == nil || $0 == only }
        if let tool = smartctl {
            for disk in disks {
                let r = Run.program(tool, ["-x", "-j", "/dev/" + disk], timeout: 60)
                if let data = r.output.data(using: .utf8), let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                   json["model_name"] != nil || json["serial_number"] != nil {
                    found.append(fromSmartctl(json, device: "/dev/" + disk))
                }
            }
        }
        let r = Run.program("/usr/sbin/system_profiler", ["-json", "SPNVMeDataType", "SPSerialATADataType"], timeout: 60)
        if let data = r.output.data(using: .utf8), let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any] {
            for s in fromSystemProfiler(json) where !found.contains(where: { $0.serial == s.serial && !s.serial.isEmpty })
                && (only == nil || s.device == "/dev/" + (only ?? "")) {
                found.append(s)
            }
        }
        for disk in disks where !found.contains(where: { $0.device == "/dev/" + disk }) {
            found.append(fromDiskutil(disk))
        }
        return found
    }

    /// What diskutil knows about a disk that shared nothing else (its name, size and type; health Not Shared).
    static func fromDiskutil(_ disk: String) -> Snapshot {
        var s = Snapshot(device: "/dev/" + disk, source: "diskutil")
        let r = Run.program("/usr/sbin/diskutil", ["info", "-plist", disk], timeout: 30)
        if let data = r.output.data(using: .utf8),
           let p = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any] {
            s.model = (p["MediaName"] as? String ?? "").trimmingCharacters(in: .whitespaces)
            s.size = Int64(int(p["TotalSize"]) ?? int(p["Size"]) ?? 0)
            s.kind = (p["SolidState"] as? Bool) == true ? ssd : ""
            s.bus = p["BusProtocol"] as? String ?? ""
            switch (p["SMARTStatus"] as? String ?? "").lowercased() {
            case "verified": s.passed = true
            case "failing": s.passed = false
            default: break
            }
        }
        s.badBlocks = []
        return s
    }

    // MARK: Judging

    public static func judge(_ s: Snapshot, history: [Snapshot]) -> (Outlook, [String]) {
        var found: [(Outlook, String)] = []
        func add(_ level: Outlook, _ text: String) { found.append((level, text)) }
        let isHDD = s.kind == hdd
        if s.passed == false { add(.now, "The drive's own self-monitoring predicts it will fail.") }
        if let w = s.nvmeWarning, w != 0 {
            let texts = [(1, "Spare space has fallen below the drive's own safe level"), (2, "Temperature is outside its safe range"),
                         (4, "The drive reports its reliability has degraded"),
                         (8, "The drive has switched itself to read-only to protect your data"),
                         (16, "The drive's power-loss backup has failed"), (32, "Part of the drive's memory has become read-only")]
            for (bit, text) in texts where w & bit != 0 { add(w & 0b101101 != 0 ? .now : .watch, text + ".") }
        }
        if let spare = s.spare, let limit = s.spareThreshold, limit > 0, spare > limit, spare <= limit * 2 {
            add(.soon, "Only \(spare)% of its spare space is left (the drive's own safe level is \(limit)%).")
        }
        for a in s.attributes where a.pastThreshold {
            add(a.prefailure ? .now : .watch, "\(a.name) has reached the maker's failure threshold (\(a.current), threshold \(a.threshold)).")
        }
        if let p = s.pending, p > 0 {
            add(.soon, "\(n(p)) \(plural(p, "sector is", "sectors are")) waiting to be replaced because \(plural(p, "it", "they")) couldn't be read.")
        }
        if let u = s.uncorrectable, u > 0 { add(.soon, "The drive's own scan found \(n(u)) \(plural(u, "sector", "sectors")) it couldn't read.") }
        if let m = s.mediaErrors, m > 0 { add(.soon, "The drive counted \(n(m)) data integrity \(plural(m, "error", "errors")) it couldn't fix.") }
        if (s.pending ?? 0) > 0 && (s.uncorrectable ?? 0) > 0 && (s.reallocated ?? 0) > 0 {
            add(.now, "Replaced, pending and unreadable sectors together: the surface is failing.")
        }
        let previous = history.filter { $0.time < s.time }
        var grew = false
        if let first = previous.first, let last = previous.last {
            if let now = s.reallocated, let then = first.reallocated, now > then {
                grew = true
                add(now - then >= 50 ? .now : .soon, "Replaced sectors grew from \(n(then)) to \(n(now)) since \(day(first.time)). "
                    + "A growing count is one of the strongest signs a drive is failing.")
            }
            if let now = s.pending, let then = first.pending, then > 0, now > then {
                add(.soon, "Pending sectors grew from \(n(then)) to \(n(now)) since \(day(first.time)).")
            }
            if let now = s.mediaErrors, let then = first.mediaErrors, now > then {
                add(.soon, "Data integrity errors grew from \(n(then)) to \(n(now)) since \(day(first.time)).")
            }
            if let now = s.driveErrors, let then = last.driveErrors, now > then {
                add(.watch, "The drive logged \(n(now - then)) new \(plural(now - then, "error", "errors")) in its own error log since \(day(last.time)).")
            }
            if let now = s.reportedUncorrectable, let then = last.reportedUncorrectable, now > then {
                add(.soon, "Reads it couldn't correct grew from \(n(then)) to \(n(now)) since \(day(last.time)).")
            }
        }
        let own = (s.badBlocks ?? []).filter { $0.source != surface }.count
        if own > 0 { add(.watch, "The drive's own logs name \(own) \(plural(own, "block", "blocks")) it couldn't read (see Bad Blocks).") }
        if let r = s.reallocated, r > 0, !grew {
            add(.watch, "\(n(r)) worn \(plural(r, "sector was", "sectors were")) already replaced with spares. Watch whether this grows.")
        }
        if let r = s.reportedUncorrectable, r > 0 { add(.watch, "The drive reported \(n(r)) \(plural(r, "read", "reads")) it couldn't correct.") }
        if let t = s.timeouts, t > 0 { add(.watch, "\(n(t)) \(plural(t, "command", "commands")) timed out. Check the cable and power connection too.") }
        if let c = s.cableErrors, c > 0 {
            add(.watch, "\(n(c)) \(plural(c, "transfer was", "transfers were")) damaged in the cable. Reseat or replace the data cable; this is rarely the drive itself.")
        }
        if let w = s.wear {
            if w >= 100 { add(.soon, "It has used up its rated life (\(w)% worn). Many drives keep working past this, but the maker no longer promises it.") }
            else if w >= 90 { add(.soon, "\(w)% of its rated life is used up.") }
            else if w >= 70 { add(.watch, "\(w)% of its rated life is used up.") }
        }
        if let t = s.temperature, t >= (isHDD ? 55 : 70) { add(.watch, "It's running hot (\(t) °C). Heat shortens a drive's life; check its airflow.") }
        if isHDD, let h = s.powerOnHours, h > oldHDDHours {
            add(.watch, "It has been powered on for \(hoursText(h)). Hard drives this old fail more often, even when every value looks fine.")
        }
        if s.selfTest.hasPrefix("Failed") { add(.now, "The drive's own self-test failed: \(s.selfTest).") }
        if s.unreadableAreas > 0 { add(.now, "The Deep Scan found \(s.unreadableAreas) unreadable \(plural(s.unreadableAreas, "area", "areas")).") }
        if s.slowAreas > 0 { add(.watch, "The Deep Scan found \(s.slowAreas) unusually slow \(plural(s.slowAreas, "area", "areas")), where the drive had to retry.") }
        let shared = s.passed != nil || !s.attributes.isEmpty || s.nvmeWarning != nil || s.wear != nil || s.powerOnHours != nil || !s.surface.isEmpty
        let outlook = found.map(\.0).max() ?? (shared ? .good : .unknown)
        var reasons: [String] = []
        for (_, text) in found.enumerated().sorted(by: { $0.element.0 != $1.element.0 ? $0.element.0 > $1.element.0 : $0.offset < $1.offset }).map(\.element)
            where !reasons.contains(text) {
            reasons.append(text)
        }
        return (outlook, reasons)
    }

    static func span(_ days: Double) -> String {
        if days > 365 * 2 { return String(format: "%.0f years", days / 365.25) }
        if days > 60 { return String(format: "%.0f months", days / 30.4) }
        return String(format: "%.0f days", max(1, days))
    }

    public static func estimate(_ s: Snapshot, history: [Snapshot]) -> String {
        if s.outlook == .now { return "" }
        if let w = s.wear, w < 100 {
            if let earlier = history.first(where: { $0.wear != nil && s.time.timeIntervalSince($0.time) >= 14 * 86400 }),
               let then = earlier.wear, w > then {
                let perDay = Double(w - then) / max(1e-9, s.time.timeIntervalSince(earlier.time) / 86400)
                return "At the pace since \(day(earlier.time)), its rated life runs out in about \(span(Double(100 - w) / perDay)). "
                    + "Rated life isn't a failure date; most drives keep working well past it."
            }
            if w > 0, let h = s.powerOnHours, h > 0 {
                let more = Double(h) * Double(100 - w) / Double(w)
                return "At the same use, its rated life runs out after about \(n(Int(more))) more powered-on hours "
                    + String(format: "(%.1f years if it ran non-stop). ", more / 8766) + "Check again in a few weeks for an estimate in months or years."
            }
            if w == 0 { return "Less than 1% of its rated life is used." }
        }
        if s.kind == hdd {
            if let h = s.powerOnHours, h > 0 {
                return "Hard drives give no countdown. It's \(hoursText(h)) old by powered-on time; most hard drives last 4 to 6 years "
                    + "of normal use. Check it monthly so changes show up early."
            }
            return "Hard drives give no countdown. Check it monthly so changes show up early."
        }
        return ""
    }

    /// Stamps, judges and estimates a snapshot.
    public static func finish(_ s: Snapshot, history: [Snapshot], when: Date = Date()) -> Snapshot {
        var s = s
        s.when = stamp(when)
        (s.outlook, s.reasons) = judge(s, history: history)
        s.estimate = estimate(s, history: history)
        return s
    }

    // MARK: Logs (one per drive, hash-chained)

    public static let logName = "History.jsonl"
    public static var logsFolder: String { Paths.appSupport + "/Drive Health Logs" }
    public static var reportsFolder: String { Paths.appSupport + "/Reports/Drive Health" }

    public static func logKey(_ model: String, _ serial: String) -> String {
        let s = serial.trimmingCharacters(in: .whitespaces)
        let raw = "\(model.trimmingCharacters(in: .whitespaces)) \(s.isEmpty ? "No Serial" : s)".trimmingCharacters(in: .whitespaces)
        let clean = String(raw.map { $0.isLetter || $0.isNumber || " -_.".contains($0) ? $0 : "_" })
            .trimmingCharacters(in: CharacterSet(charactersIn: ". "))
        return clean.isEmpty ? "Drive" : String(clean.prefix(100))
    }

    public static func logFile(_ s: Snapshot, root: String? = nil) -> String { (root ?? logsFolder) + "/" + s.key + "/" + logName }

    static func body(_ s: Snapshot, prev: String) -> String {
        var copy = s
        copy.prev = prev
        copy.hash = nil
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys, .withoutEscapingSlashes]
        let data = (try? encoder.encode(copy)) ?? Data("{}".utf8)
        return String(decoding: data, as: UTF8.self)
    }

    public static func logLine(_ s: Snapshot, prev: String) -> String {
        let text = body(s, prev: prev)
        return String(text.dropLast()) + ",\"hash\":\"" + SHA256Hex.of(text) + "\"}"
    }

    @discardableResult
    public static func append(_ s: inout Snapshot, root: String? = nil) -> String {
        let path = logFile(s, root: root)
        try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        let prev = loadPath(path).compactMap(\.hash).last ?? ""
        let line = logLine(s, prev: prev)
        s.prev = prev
        s.hash = String(line.suffix(66).prefix(64))
        if let handle = FileHandle(forWritingAtPath: path) {
            handle.seekToEndOfFile()
            handle.write(Data((line + "\n").utf8))
            handle.closeFile()
        } else {
            FileManager.default.createFile(atPath: path, contents: Data((line + "\n").utf8), attributes: [.posixPermissions: 0o600])
        }
        return path
    }

    public static func loadPath(_ path: String) -> [Snapshot] {
        guard let text = try? String(contentsOfFile: path, encoding: .utf8) else { return [] }
        let decoder = JSONDecoder()
        return text.split(separator: "\n").compactMap { try? decoder.decode(Snapshot.self, from: Data($0.utf8)) }.sorted { $0.time < $1.time }
    }

    public static func load(_ model: String, _ serial: String, root: String? = nil) -> [Snapshot] {
        loadPath((root ?? logsFolder) + "/" + logKey(model, serial) + "/" + logName)
    }

    /// (lines checked, problem or ""): every line must hash to its own hash and name the line before it.
    public static func verify(_ lines: [String]) -> (Int, String) {
        var prev = "", count = 0
        for line in lines where !line.trimmingCharacters(in: .whitespaces).isEmpty {
            count += 1
            guard let data = line.data(using: .utf8), let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
                return (count, "Line \(count) of the log can't be read: it was changed.")
            }
            guard let hash = json["hash"] as? String, hash.count == 64 else { return (count, "Line \(count) has no check mark: it was added by hand.") }
            if (json["prev"] as? String ?? "") != prev { return (count, "A line before line \(count) was removed or changed.") }
            let marker = ",\"hash\":\"" + hash + "\"}"
            guard line.hasSuffix(marker), SHA256Hex.of(String(line.dropLast(marker.count)) + "}") == hash else {
                return (count, "Line \(count) was changed after it was written.")
            }
            prev = hash
        }
        return (count, "")
    }

    public static func chainText(_ path: String) -> String {
        guard let text = try? String(contentsOfFile: path, encoding: .utf8) else { return "No checks saved yet." }
        let (count, problem) = verify(text.components(separatedBy: "\n"))
        if !problem.isEmpty { return problem }
        return count > 0 ? "\(n(count)) \(plural(count, "check", "checks")), chain intact." : "No checks saved yet."
    }

    // MARK: Changes and forecast

    public struct Change: Hashable, Sendable {
        public var name: String, before: String, after: String, change: String
        public var worse: Bool
    }

    static let counters: [(String, KeyPath<Snapshot, Int?>, Bool)] = [
        ("Replaced Sectors", \.reallocated, true), ("Pending Sectors", \.pending, true), ("Unreadable Sectors", \.uncorrectable, true),
        ("Reported Uncorrectable Errors", \.reportedUncorrectable, true), ("Data Integrity Errors", \.mediaErrors, true),
        ("Drive's Error Log", \.driveErrors, true), ("Command Timeouts", \.timeouts, true), ("Cable Errors", \.cableErrors, true),
        ("Bad Blocks Found", \.badBlockCount, true), ("Rated Life Used (%)", \.wear, true), ("Unsafe Shutdowns", \.unsafeShutdowns, false),
        ("Times Turned On", \.powerCycles, false), ("Powered On (h)", \.powerOnHours, false),
    ]

    public static func errors(_ s: Snapshot) -> Int {
        [\Snapshot.reallocated, \.pending, \.uncorrectable, \.reportedUncorrectable, \.mediaErrors, \.driveErrors, \.timeouts, \.cableErrors]
            .reduce(0) { $0 + (s[keyPath: $1] ?? 0) }
    }

    public static func compare(_ before: Snapshot, _ after: Snapshot) -> [Change] {
        var found: [Change] = []
        for (name, path, err) in counters {
            guard let b = before[keyPath: path], let a = after[keyPath: path], a != b else { continue }
            found.append(Change(name: name, before: n(b), after: n(a), change: (a > b ? "+" : "") + n(a - b), worse: err && a > b))
        }
        if let b = before.spare, let a = after.spare, a != b {
            found.append(Change(name: "Spare Space Left (%)", before: "\(b)", after: "\(a)", change: (a > b ? "+" : "") + "\(a - b)", worse: a < b))
        }
        if let b = before.temperature, let a = after.temperature, abs(a - b) >= 5 {
            found.append(Change(name: "Temperature (°C)", before: "\(b)", after: "\(a)", change: (a > b ? "+" : "") + "\(a - b)", worse: false))
        }
        if before.outlook != after.outlook && before.outlook != .unknown {
            found.append(Change(name: "Recommendation", before: before.outlook.name, after: after.outlook.name,
                                change: after.outlook > before.outlook ? "Worse" : "Better", worse: after.outlook > before.outlook))
        }
        return found.filter(\.worse) + found.filter { !$0.worse }
    }

    public static func changeSummary(_ before: Snapshot, _ after: Snapshot) -> String {
        let more = errors(after) - errors(before)
        let since = day(before.time)
        let changes = compare(before, after)
        if more <= 0 {
            return changes.contains(where: \.worse) ? "Something got worse since \(since); see the changes below." : "No new errors since \(since)."
        }
        let worst = changes.filter { $0.worse && $0.name != "Recommendation" }.prefix(2).map { "\($0.name) \($0.before) → \($0.after)" }
        return "\(n(more)) more drive \(plural(more, "error", "errors")) since \(since) (\(worst.joined(separator: ", "))). "
            + "Check again, and run a Deep Scan to see where the damage is."
    }

    public struct Forecast: Sendable {
        public var risk: Int
        public var name: String
        public var text: String
        public var lines: [String]
        public var when: Date?
    }

    public static let risks = [0: "Not Enough Data", 1: "Low", 2: "Higher Than Usual", 3: "High", 4: "Very High"]
    public static let riskTexts = [
        4: "Failure may be days away or already under way.",
        3: "Damage is present and growing or close to a failure point. Drives like this often fail within weeks to months.",
        2: "Drives showing signs like these failed several times more often than drives showing none in large public studies, but many keep working for years.",
        1: "Like most drives: in large studies about 1 to 2 in every 100 drives fail in a year.",
        0: "The drive doesn't share enough to judge.",
    ]

    /// Least squares: (slope per day, last value, span in days), or nil with fewer than 2 points or under 7 days.
    public static func trend(_ points: [(Date, Double)]) -> (Double, Double, Double)? {
        guard points.count >= 2, let t0 = points.first?.0 else { return nil }
        let xs = points.map { $0.0.timeIntervalSince(t0) / 86400 }
        let spanDays = xs.last! - xs.first!
        guard spanDays >= forecastMinDays else { return nil }
        let mx = xs.reduce(0, +) / Double(xs.count), my = points.map(\.1).reduce(0, +) / Double(points.count)
        let sxx = xs.reduce(0) { $0 + ($1 - mx) * ($1 - mx) }
        guard sxx > 0 else { return nil }
        let slope = zip(xs, points).reduce(0) { $0 + ($1.0 - mx) * ($1.1.1 - my) } / sxx
        return (slope, points.last!.1, spanDays)
    }

    public static func forecast(_ now: Snapshot, history: [Snapshot]) -> Forecast {
        let every = (history.filter { $0.time < now.time } + [now]).sorted { $0.time < $1.time }
        var lines: [String] = []
        var earliest: Date?
        func point(_ what: String, _ days: Double, _ checks: Int, _ spanDays: Double) {
            guard days >= 0, days <= 3650 else { return }
            let when = now.time.addingTimeInterval(days * 86400)
            if earliest == nil || when < earliest! { earliest = when }
            lines.append("If the trend of the last \(checks) checks over \(Int(spanDays.rounded())) days holds, \(what) around \(month(when)).")
        }
        for (key, limit) in (now.limits ?? [:]).sorted(by: { $0.key < $1.key }) where limit > 0 {
            let pts = every.compactMap { h in h.normalized?[key].map { (h.time, Double($0)) } }
            if let t = trend(pts), t.0 < 0 {
                point("\(attributeName(Int(key) ?? 0)) reaches the maker's failure threshold (\(limit))", (t.1 - Double(limit)) / -t.0, pts.count, t.2)
            }
        }
        let wear = every.compactMap { h in h.wear.map { (h.time, Double($0)) } }
        if let w = now.wear, w < 100, let t = trend(wear), t.0 > 0 { point("its rated life is used up", (100 - t.1) / t.0, wear.count, t.2) }
        if let limit = now.spareThreshold, limit > 0 {
            let spare = every.compactMap { h in h.spare.map { (h.time, Double($0)) } }
            if let t = trend(spare), t.0 < 0 {
                point("spare space falls to the drive's safe level (\(limit)%)", (t.1 - Double(limit)) / -t.0, spare.count, t.2)
            }
        }
        var growing = false
        for (name, path) in [("replaced sectors", \Snapshot.reallocated), ("pending sectors", \.pending),
                             ("data integrity errors", \.mediaErrors), ("errors in the drive's own log", \.driveErrors)] {
            let pts = every.compactMap { h in h[keyPath: path].map { (h.time, Double($0)) } }
            if let t = trend(pts), t.0 > 0, pts.last!.1 > pts.first!.1 {
                growing = true
                lines.append("About \(Int(max(1, t.0 * 30).rounded())) more \(name) a month (from \(n(Int(pts.first!.1))) to \(n(Int(pts.last!.1))) over \(Int(t.2.rounded())) days).")
            }
        }
        let signs = [now.reallocated, now.pending, now.uncorrectable, now.reportedUncorrectable, now.mediaErrors].contains { ($0 ?? 0) > 0 }
            || !(now.badBlocks ?? []).isEmpty
        let risk: Int
        if now.outlook == .now { risk = 4 }
        else if growing || now.outlook == .soon || (earliest.map { $0 < now.time.addingTimeInterval(180 * 86400) } ?? false) { risk = 3 }
        else if signs || now.outlook == .watch { risk = 2 }
        else if now.outlook == .good { risk = 1 }
        else { risk = 0 }
        if every.count < 2 || now.time.timeIntervalSince(every[0].time) < forecastMinDays * 86400 {
            lines.append("A date can be estimated once this drive has two checks at least \(Int(forecastMinDays)) days apart.")
        } else if earliest == nil && risk >= 2 {
            lines.append("No value is trending toward a failure point yet, so no date can be given.")
        }
        return Forecast(risk: risk, name: risks[risk]!, text: riskTexts[risk]!, lines: lines, when: earliest)
    }

    // MARK: Deep Scan results, reports

    public struct SurfaceResult: Codable, Sendable {
        public var read: Int64 = 0
        public var total: Int64 = 0
        public var unreadable: [[Int64]] = []
        public var slow: [[Int64]] = []
        public var stopped = false
        public var done = false
        public var problem = ""
        public init() {}
    }

    public static func applySurface(_ s: inout Snapshot, _ result: SurfaceResult) {
        s.unreadableAreas = result.unreadable.count
        s.slowAreas = result.slow.count
        if result.stopped { s.surface = "Stopped after \(sizeText(result.read))" }
        else { s.surface = result.unreadable.isEmpty && result.slow.isEmpty ? "No problems" : "\(result.unreadable.count) unreadable, \(result.slow.count) slow" }
        s.badBlocks = (s.badBlocks ?? []).filter { $0.source != surface }
            + result.unreadable.map { BadBlock(source: surface, lba: Int($0[0] / 512), what: "Couldn't Be Read", hour: nil, length: Int($0.count > 1 ? $0[1] : 0)) }
    }

    public static func details(_ s: Snapshot) -> [(String, String)] {
        func v(_ x: Int?, _ unit: String = "") -> String { x.map { n($0) + unit } ?? "" }
        return [
            ("Model", s.model), ("Serial Number", s.serial), ("Firmware", s.firmware), ("Type", s.kind), ("Connection", s.bus),
            ("Size", s.size > 0 ? sizeText(s.size) : ""), ("Device", s.device),
            ("Drive Predicts Failure", s.passed == nil ? "" : s.passed! ? "No" : "Yes"),
            ("Powered On", s.powerOnHours.map(hoursText) ?? ""), ("Times Turned On", v(s.powerCycles)), ("Temperature", v(s.temperature, " °C")),
            ("Rated Life Used", v(s.wear, "%")),
            ("Spare Space Left", s.spare.map { "\($0)% (safe level \(s.spareThreshold ?? 0)%)" } ?? ""),
            ("Replaced Sectors", v(s.reallocated)), ("Pending Sectors", v(s.pending)), ("Unreadable Sectors", v(s.uncorrectable)),
            ("Reported Uncorrectable", v(s.reportedUncorrectable)), ("Command Timeouts", v(s.timeouts)), ("Cable Errors", v(s.cableErrors)),
            ("Data Integrity Errors", v(s.mediaErrors)), ("Unsafe Shutdowns", v(s.unsafeShutdowns)),
            ("Errors in the Drive's Own Log", v(s.driveErrors)),
            ("Data Written", (s.dataWritten ?? 0) > 0 ? sizeText(s.dataWritten!) : ""), ("Data Read", (s.dataRead ?? 0) > 0 ? sizeText(s.dataRead!) : ""),
            ("Self-Test", s.selfTest), ("Deep Scan", s.surface), ("Read With", s.source),
        ]
    }

    public static func reportText(_ s: Snapshot, history: [Snapshot]) -> String {
        let f = forecast(s, history: history)
        var out = ["Kodiak Cleaner Drive Health report, \(shown(s.when))", "", "Drive: \(s.name)", "Device: \(s.device)",
                   "Serial Number: \(s.serial.isEmpty ? "Not shared" : s.serial)",
                   "Type: \(s.kind.isEmpty ? "Unknown" : s.kind)   Connection: \(s.bus.isEmpty ? "Unknown" : s.bus)   Size: \(s.size > 0 ? sizeText(s.size) : "Unknown")",
                   "", "Recommendation: \(s.outlook.name)"]
        out += s.reasons.isEmpty ? ["  " + s.outlook.summary] : s.reasons.map { "  - " + $0 }
        if !s.estimate.isEmpty { out += ["", "Estimate: " + s.estimate] }
        out += ["", "Failure Forecast: \(f.name)", "  " + f.text] + f.lines.map { "  - " + $0 }
        out += ["", "Details:"] + details(s).filter { !$0.1.isEmpty }.map { "  \($0.0): \($0.1)" }
        if let last = history.filter({ $0.time < s.time }).last {
            out += ["", "Changes Since \(shown(last.when)):", "  " + changeSummary(last, s)]
            out += compare(last, s).map { "  \($0.name): \($0.before) -> \($0.after) (\($0.change))" }
        }
        if let blocks = s.badBlocks, !blocks.isEmpty { out += ["", "Bad Blocks:"] + blocks.map { "  \($0.source): sector \(n($0.lba)), \($0.what)" } }
        if !s.attributes.isEmpty {
            out += ["", "Self-Monitoring Values (ID, name, current, worst, threshold, raw):"]
            out += s.attributes.map { "  \($0.id) \($0.name): \($0.current) \($0.worst) \($0.threshold) \($0.raw)" }
        }
        return out.joined(separator: "\n") + "\n"
    }

    @discardableResult
    public static func saveReport(_ s: Snapshot, history: [Snapshot], folder: String? = nil) -> String? {
        let dir = folder ?? reportsFolder
        try? FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HH-mm"
        let path = dir + "/\(s.key) \(f.string(from: s.time)).txt"
        return (try? reportText(s, history: history).write(toFile: path, atomically: true, encoding: .utf8)) != nil ? path : nil
    }

    // MARK: Checking every drive

    /// Finishes and (with save) logs fresh snapshots. Returns [(snapshot, history before it)].
    public static func check(_ snapshots: [Snapshot], root: String? = nil, save: Bool = true, when: Date = Date()) -> [(Snapshot, [Snapshot])] {
        snapshots.map { fresh in
            let named = !fresh.model.isEmpty || !fresh.serial.isEmpty
            let history = named ? load(fresh.model, fresh.serial, root: root) : []
            var s = finish(fresh, history: history, when: when)
            if save && named { append(&s, root: root) }
            return (s, history)
        }
    }

    /// Each drive's last logged check (so the page isn't empty before a scan).
    public static func lastChecks(root: String? = nil) -> [(Snapshot, [Snapshot])] {
        let dir = root ?? logsFolder
        let names = ((try? FileManager.default.contentsOfDirectory(atPath: dir)) ?? []).sorted()
        return names.compactMap { name in
            let all = loadPath(dir + "/" + name + "/" + logName)
            guard let last = all.last else { return nil }
            return (last, Array(all.dropLast()))
        }
    }

    public static func worst(_ checked: [(Snapshot, [Snapshot])]) -> Outlook { checked.map(\.0.outlook).max() ?? .unknown }

    /// A scan's result in one or two sentences, worst drive first, for the notification and the command line (as the
    /// Windows edition's DriveHealthScan.Notice). nil when every drive is fine.
    public static func notice(_ checked: [(Snapshot, [Snapshot])]) -> String? {
        let bad = checked.filter { $0.0.outlook >= .watch }.sorted { $0.0.outlook > $1.0.outlook }
        var parts = bad.map { "\($0.0.name): \($0.0.outlook.name)." }
        let grew = checked.compactMap { pair -> String? in
            guard let last = pair.1.last else { return nil }
            let more = errors(pair.0) - errors(last)
            return more > 0 ? "\(pair.0.name): \(n(more)) more drive \(plural(more, "error", "errors")) since the last scan." : nil
        }
        parts += grew
        return parts.isEmpty ? nil : parts.joined(separator: " ")
    }
}

extension DriveHealth.Snapshot {
    var badBlockCount: Int? { badBlocks.map(\.count) }
}

/// SHA-256 in plain Swift (the log's check marks), so it runs the same on every system without CryptoKit.
enum SHA256Hex {
    static let k: [UInt32] = [
        0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5, 0xd807aa98, 0x12835b01,
        0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174, 0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc,
        0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da, 0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147,
        0x06ca6351, 0x14292967, 0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
        0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070, 0x19a4c116, 0x1e376c08,
        0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3, 0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208,
        0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
    ]

    static func of(_ text: String) -> String {
        var message = Array(text.utf8)
        let bitLength = UInt64(message.count) * 8
        message.append(0x80)
        while message.count % 64 != 56 { message.append(0) }
        for i in (0..<8).reversed() { message.append(UInt8((bitLength >> (UInt64(i) * 8)) & 0xff)) }
        var h: [UInt32] = [0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19]
        func rotr(_ x: UInt32, _ n: UInt32) -> UInt32 { (x >> n) | (x << (32 - n)) }
        var w = [UInt32](repeating: 0, count: 64)
        for chunk in stride(from: 0, to: message.count, by: 64) {
            for i in 0..<16 {
                let j = chunk + i * 4
                w[i] = UInt32(message[j]) << 24 | UInt32(message[j + 1]) << 16 | UInt32(message[j + 2]) << 8 | UInt32(message[j + 3])
            }
            for i in 16..<64 {
                let s0 = rotr(w[i - 15], 7) ^ rotr(w[i - 15], 18) ^ (w[i - 15] >> 3)
                let s1 = rotr(w[i - 2], 17) ^ rotr(w[i - 2], 19) ^ (w[i - 2] >> 10)
                w[i] = w[i - 16] &+ s0 &+ w[i - 7] &+ s1
            }
            var a = h[0], b = h[1], c = h[2], d = h[3], e = h[4], f = h[5], g = h[6], hh = h[7]
            for i in 0..<64 {
                let s1 = rotr(e, 6) ^ rotr(e, 11) ^ rotr(e, 25)
                let ch = (e & f) ^ (~e & g)
                let t1 = hh &+ s1 &+ ch &+ k[i] &+ w[i]
                let s0 = rotr(a, 2) ^ rotr(a, 13) ^ rotr(a, 22)
                let maj = (a & b) ^ (a & c) ^ (b & c)
                let t2 = s0 &+ maj
                hh = g; g = f; f = e; e = d &+ t1; d = c; c = b; b = a; a = t1 &+ t2
            }
            h[0] = h[0] &+ a; h[1] = h[1] &+ b; h[2] = h[2] &+ c; h[3] = h[3] &+ d
            h[4] = h[4] &+ e; h[5] = h[5] &+ f; h[6] = h[6] &+ g; h[7] = h[7] &+ hh
        }
        return h.map { String(format: "%08x", $0) }.joined()
    }
}

/// The Deep Scan: reads every byte of a whole disk (or, in tests, a file) without writing. Unreadable 1 MB blocks are read
/// again in 64 KB pieces to narrow them down; blocks that took over 3 seconds count as slow. The app runs it as root
/// (`KodiakCleaner --drive-surface diskN FOLDER`, through macOS's administrator prompt) and the window follows
/// FOLDER/progress.json; a file named stop in FOLDER ends it.
public enum DriveSurface {
    public static let block = 1 << 20
    public static let retry = 64 << 10
    public static let slowSeconds = 3.0

    public static func scan(path: String, size: Int64, stop: () -> Bool, emit: (DriveHealth.SurfaceResult) -> Void,
                            clock: () -> Double = { ProcessInfo.processInfo.systemUptime },
                            readAt: ((Int32, UnsafeMutableRawPointer, Int, Int64) -> Int)? = nil) -> DriveHealth.SurfaceResult {
        var result = DriveHealth.SurfaceResult()
        result.total = size
        let fd = open(path, O_RDONLY)
        guard fd >= 0 else { result.problem = "Couldn't open \(path) to read it."; result.done = true; return result }
        defer { close(fd) }
        let read = readAt ?? { fd, buffer, count, offset in pread(fd, buffer, count, off_t(offset)) }
        let buffer = UnsafeMutableRawPointer.allocate(byteCount: block, alignment: 4096)
        defer { buffer.deallocate() }
        var offset: Int64 = 0
        var last = -10.0
        while offset < size {
            if stop() { result.stopped = true; break }
            let length = Int(min(Int64(block), size - offset))
            let began = clock()
            if read(fd, buffer, length, offset) == length {
                if clock() - began > slowSeconds { result.slow.append([offset, Int64(length)]) }
            } else {
                var piece = offset
                while piece < offset + Int64(length) {
                    let count = Int(min(Int64(retry), offset + Int64(length) - piece))
                    if read(fd, buffer, count, piece) != count {
                        if let end = result.unreadable.last, end[0] + end[1] == piece {
                            result.unreadable[result.unreadable.count - 1][1] += Int64(count)
                        } else {
                            result.unreadable.append([piece, Int64(count)])
                        }
                    }
                    piece += Int64(count)
                }
            }
            offset += Int64(length)
            result.read = offset
            let now = clock()
            if now - last >= 1 { last = now; emit(result) }
        }
        result.done = true
        emit(result)
        return result
    }

    /// The progress file the root scan writes and the window reads.
    public static func save(_ result: DriveHealth.SurfaceResult, to folder: String) {
        guard let data = try? JSONEncoder().encode(result) else { return }
        let temp = folder + "/progress.tmp"
        unlink(temp)
        let fd = open(temp, O_WRONLY | O_CREAT | O_EXCL | O_NOFOLLOW, 0o644)
        guard fd >= 0 else { return }
        _ = data.withUnsafeBytes { write(fd, $0.baseAddress, data.count) }
        close(fd)
        rename(temp, folder + "/progress.json")
    }

    public static func readProgress(_ folder: String) -> DriveHealth.SurfaceResult? {
        guard let data = FileManager.default.contents(atPath: folder + "/progress.json") else { return nil }
        return try? JSONDecoder().decode(DriveHealth.SurfaceResult.self, from: data)
    }

    /// The folder must be a private temporary folder the person made (only its owner can write it); the root scan won't
    /// write anywhere else.
    public static func validFolder(_ folder: String) -> Bool {
        let real = Paths.real(folder)
        guard real.hasPrefix("/private/var/folders/") || real.hasPrefix("/private/tmp/kodiak-drive-health-"),
              !real.contains("/../"), let attrs = try? FileManager.default.attributesOfItem(atPath: real),
              attrs[.type] as? FileAttributeType == .typeDirectory,
              let mode = attrs[.posixPermissions] as? Int, mode & 0o022 == 0 else { return false }
        return true
    }
}
