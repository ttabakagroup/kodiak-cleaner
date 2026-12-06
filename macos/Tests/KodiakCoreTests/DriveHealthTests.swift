import Foundation
import XCTest
@testable import KodiakCore

final class DriveHealthTests: XCTestCase {
    let ata: [String: Any] = [
        "device": ["name": "/dev/disk4", "protocol": "ATA"], "model_name": "WDC WD40EFRX", "serial_number": "WD-123",
        "firmware_version": "82.00A82", "user_capacity": ["bytes": 4000787030016], "rotation_rate": 5400,
        "smart_status": ["passed": true], "power_on_time": ["hours": 50000], "power_cycle_count": 120, "temperature": ["current": 38],
        "ata_smart_attributes": ["table": [
            ["id": 5, "value": 200, "worst": 200, "thresh": 140, "flags": ["prefailure": true], "raw": ["value": 8]],
            ["id": 9, "value": 30, "worst": 30, "thresh": 0, "flags": ["prefailure": false], "raw": ["value": 50000]],
            ["id": 197, "value": 200, "worst": 200, "thresh": 0, "flags": ["prefailure": false], "raw": ["value": 2]],
        ]],
        "ata_smart_data": ["self_test": ["status": ["value": 0, "passed": true]]],
        "ata_smart_self_test_log": ["standard": ["table": [
            ["type": ["string": "Extended offline"], "status": ["value": 121, "passed": false], "lifetime_hours": 49000, "lba": 12345]]]],
        "ata_smart_error_log": ["summary": ["count": 3, "table": [
            ["error_description": "Error: UNC at LBA = 0x00003039 = 12345", "completion_registers": ["lba": 12345], "lifetime_hours": 49001]]]],
    ]
    let nvme: [String: Any] = [
        "device": ["name": "/dev/disk0", "protocol": "NVMe"], "model_name": "APPLE SSD AP1024Z", "serial_number": "S64",
        "user_capacity": ["bytes": 1000204886016], "smart_status": ["passed": true],
        "nvme_smart_health_information_log": ["critical_warning": 0, "temperature": 41, "available_spare": 100,
                                              "available_spare_threshold": 10, "percentage_used": 3, "data_units_read": 1000,
                                              "data_units_written": 2000, "power_cycles": 500, "power_on_hours": 3000,
                                              "unsafe_shutdowns": 40, "media_errors": 0, "num_err_log_entries": 12],
    ]

    func at(_ day: Int) -> Date { Date(timeIntervalSince1970: 1_796_083_200 + Double(day) * 86400) }

    func temp() -> String {
        let dir = NSTemporaryDirectory() + "dh-" + UUID().uuidString
        try? FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        return dir
    }

    func testReadsATA() {
        let s = DriveHealth.fromSmartctl(ata)
        XCTAssertEqual(s.kind, DriveHealth.hdd)
        XCTAssertEqual(s.powerOnHours, 50000)
        XCTAssertEqual(s.reallocated, 8)
        XCTAssertEqual(s.pending, 2)
        XCTAssertEqual(s.driveErrors, 3)
        XCTAssertEqual(s.limits, ["5": 140])
        XCTAssertEqual(s.selfTests.first?.result, "Failed (Couldn't Read Part of the Surface)")
        XCTAssertEqual(Set((s.badBlocks ?? []).map(\.source)), ["Drive's Self-Test", "Drive's Error Log"])
        XCTAssertEqual(s.attributes[2].status, .soon)
    }

    func testReadsNVMe() {
        let s = DriveHealth.fromSmartctl(nvme)
        XCTAssertEqual(s.kind, DriveHealth.nvme)
        XCTAssertEqual(s.wear, 3)
        XCTAssertEqual(s.spareThreshold, 10)
        XCTAssertEqual(s.dataWritten, 2000 * 512_000)
        let done = DriveHealth.finish(s, history: [], when: at(0))
        XCTAssertEqual(done.outlook, .good)
        XCTAssertTrue(done.estimate.contains("more powered-on hours"))
    }

    func testSystemProfiler() {
        let data: [String: Any] = ["SPNVMeDataType": [["_items": [["_name": "APPLE SSD", "device_model": "APPLE SSD AP1024Z",
            "device_serial": "S64", "bsd_name": "disk0", "size_in_bytes": 1000204886016, "smart_status": "Verified"]]]],
            "SPSerialATADataType": [["_items": [["device_model": "ST2000", "device_serial": "Z1", "bsd_name": "disk2",
            "spsata_medium_type": "Rotational", "smart_status": "Failing"]]]]]
        let found = DriveHealth.fromSystemProfiler(data)
        XCTAssertEqual(found.map(\.device), ["/dev/disk0", "/dev/disk2"])
        XCTAssertEqual(found[1].kind, DriveHealth.hdd)
        XCTAssertEqual(DriveHealth.finish(found[0], history: []).outlook, .good)
        XCTAssertEqual(DriveHealth.finish(found[1], history: []).outlook, .now)
    }

    func testRules() {
        let s = DriveHealth.finish(DriveHealth.fromSmartctl(ata), history: [], when: at(0))
        XCTAssertEqual(s.outlook, .soon)
        XCTAssertTrue(s.reasons[0].contains("waiting to be replaced"))
        var failing = ata
        failing["ata_smart_data"] = ["self_test": ["status": ["value": 0x74, "passed": false]]]
        XCTAssertEqual(DriveHealth.finish(DriveHealth.fromSmartctl(failing), history: [], when: at(0)).outlook, .now)
        var empty = DriveHealth.Snapshot(device: "/dev/disk9")
        empty.model = "Card"
        XCTAssertEqual(DriveHealth.finish(empty, history: []).outlook, .unknown)
    }

    func testLogChainAndGrowth() throws {
        let root = temp()
        var checked: [(DriveHealth.Snapshot, [DriveHealth.Snapshot])] = []
        for (i, day) in [0, 10, 20].enumerated() {
            var data = ata
            var table = (data["ata_smart_attributes"] as! [String: Any])["table"] as! [[String: Any]]
            table[0]["raw"] = ["value": 8 + i * 10]
            data["ata_smart_attributes"] = ["table": table]
            checked = DriveHealth.check([DriveHealth.fromSmartctl(data)], root: root, when: at(day))
        }
        let (s, history) = checked[0]
        XCTAssertEqual(history.count, 2)
        XCTAssertTrue(s.reasons.contains { $0.hasPrefix("Replaced sectors grew from 8 to 28") })
        let path = DriveHealth.logFile(s, root: root)
        XCTAssertEqual(DriveHealth.chainText(path), "3 checks, chain intact.")
        var lines = try String(contentsOfFile: path, encoding: .utf8).components(separatedBy: "\n")
        lines[1] = lines[1].replacingOccurrences(of: "\"temperature\":38", with: "\"temperature\":30")
        XCTAssertEqual(DriveHealth.verify(lines).1, "Line 2 was changed after it was written.")
        lines.remove(at: 1)
        XCTAssertEqual(DriveHealth.verify(lines).1, "A line before line 2 was removed or changed.")
        let f = DriveHealth.forecast(s, history: history)
        XCTAssertEqual(f.risk, 3)
        XCTAssertTrue(f.lines.contains { $0.hasPrefix("About 30 more replaced sectors a month") })
        XCTAssertTrue(DriveHealth.changeSummary(history.last!, s).hasPrefix("10 more drive errors since"))
        XCTAssertEqual(DriveHealth.compare(history.last!, s).first?.name, "Replaced Sectors")
        XCTAssertEqual(DriveHealth.lastChecks(root: root).count, 1)
        XCTAssertNotNil(DriveHealth.notice(checked))
        XCTAssertEqual(DriveHealthCommand.exitCode(checked), 5)
    }

    func testSHA256() {
        XCTAssertEqual(SHA256Hex.of("abc"), "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")
        XCTAssertEqual(SHA256Hex.of(""), "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")
    }

    func testSurfaceScanFindsBadAreas() {
        let path = temp() + "/disk.img"
        FileManager.default.createFile(atPath: path, contents: Data(count: 3 << 20))
        let bad: Int64 = (1 << 20) + (128 << 10)
        var tick = 0.0
        let result = DriveSurface.scan(path: path, size: 3 << 20, stop: { false }, emit: { _ in }, clock: { tick += 1; return tick },
                                       readAt: { _, _, count, offset in
                                           offset <= bad && bad < offset + Int64(count) ? -1 : count })
        XCTAssertEqual(result.read, 3 << 20)
        XCTAssertEqual(result.unreadable, [[bad, 64 << 10]])
        var s = DriveHealth.fromSmartctl(nvme)
        DriveHealth.applySurface(&s, result)
        XCTAssertEqual(s.surface, "1 unreadable, 0 slow")
        XCTAssertEqual(DriveHealth.finish(s, history: []).outlook, .now)
        var stops = 0
        let stopped = DriveSurface.scan(path: path, size: 3 << 20, stop: { stops += 1; return stops > 1 }, emit: { _ in })
        XCTAssertTrue(stopped.stopped)
    }

    func testCommandLineRules() {
        XCTAssertEqual(DriveHealthCommand.disk("/dev/rdisk4"), "disk4")
        XCTAssertNil(DriveHealthCommand.disk("disk4s1"))
        XCTAssertNil(DriveHealthCommand.disk("/dev/disk4; rm"))
        XCTAssertEqual(DriveHealthCommand.selfTestArguments("long", disk: "disk2"), ["-t", "long", "/dev/disk2"])
        XCTAssertNil(DriveHealthCommand.selfTestArguments("format", disk: "disk2"))
        XCTAssertTrue(DriveHealthSchedule.wants(["--drive-self-test=short", "disk0"]))
        XCTAssertNil(DriveHealthSchedule.calendar("off"))
        XCTAssertEqual(DriveHealthSchedule.calendar("weekly"), [["Weekday": 0, "Hour": 12, "Minute": 30]])
        let plist = String(decoding: DriveHealthSchedule.agent("monthly", executable: "/Applications/Kodiak Cleaner.app/Contents/MacOS/KodiakCleaner")!, as: UTF8.self)
        XCTAssertTrue(plist.contains("--drive-health") && plist.contains("--notify"))
        XCTAssertFalse(DriveSurface.validFolder("/etc"))
    }
}
