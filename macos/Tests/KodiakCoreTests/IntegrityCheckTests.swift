import Foundation
import XCTest
@testable import KodiakCore

final class IntegrityCheckTests: XCTestCase {
    func testProtection() {
        let found = IntegrityCheck.protection { _, args in
            args.contains("authenticated-root") ? (0, "Authenticated Root status: disabled") : (0, "System Integrity Protection status: enabled.")
        }
        XCTAssertEqual(found.map(\.status), [.ok, .problem])
        XCTAssertNil(IntegrityCheck.parseEnabled("usage: csrutil"))
    }

    func testVerify() {
        XCTAssertEqual(IntegrityCheck.parseVerify(code: 0, text: "Started file system verification on disk3s1\nThe volume /dev/rdisk3s1 appears to be OK\nFinished file system verification on disk3s1 Macintosh HD").0, .ok)
        let bad = IntegrityCheck.parseVerify(code: 1, text: "Checking the fsroot tree\nerror: inode 1234 is corrupt\nFile system check exit code is 8")
        XCTAssertEqual(bad.0, .problem)
        XCTAssertTrue(bad.1.contains("corrupt"))
        let root = IntegrityCheck.startupDisk { _, _ in (1, "Error: -69841: This operation must be run as root") }
        XCTAssertTrue(IntegrityCheck.needsAdmin(root))
    }

    func testCodesign() {
        XCTAssertEqual(IntegrityCheck.parseCodesign(code: 0, text: "").0, .ok)
        XCTAssertEqual(IntegrityCheck.parseCodesign(code: 1, text: "/Applications/X.app: code object is not signed at all").0, .notSigned)
        let changed = IntegrityCheck.parseCodesign(code: 1, text: "/Applications/X.app: a sealed resource is missing or invalid")
        XCTAssertEqual(changed.0, .problem)
        XCTAssertTrue(changed.1.contains("a sealed resource is missing or invalid"))
    }

    func testCheckAppsAndSummary() throws {
        let home = NSTemporaryDirectory() + "kc-integrity-\(UUID().uuidString)"
        try FileManager.default.createDirectory(atPath: home + "/Applications/Zed.app", withIntermediateDirectories: true)
        try FileManager.default.createDirectory(atPath: home + "/Applications/alpha.app", withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(atPath: home) }
        let mine = IntegrityCheck.apps(home: home).filter { $0.hasPrefix(home) }.map { ($0 as NSString).lastPathComponent }
        XCTAssertEqual(mine, ["alpha.app", "Zed.app"])
        let app = IntegrityCheck.checkApp(home + "/Applications/Zed.app") { _, _ in (1, "x: a sealed resource is missing or invalid") }
        XCTAssertEqual(app.name, "Zed")
        XCTAssertEqual(IntegrityCheck.summary([app]), "1 problem found (1 app checked).")
    }

    func testDiskErrorsAndReport() throws {
        let text = """
        Timestamp               Ty Process[PID:TID]
        2026-12-01 10:00:01.123 E  kernel[0:1a2] disk4s1: I/O error.
        2026-12-03 11:30:00.000 E  kernel[0:1a2] disk4s1: I/O error.
        2026-12-02 09:00:00.000 E  kernel[0:1a2] apfs: disk3s5 object corrupt
        """
        let found = IntegrityCheck.parseDiskErrors(text)
        XCTAssertEqual(found.map(\.device), ["disk4s1", "disk3s5"])
        XCTAssertEqual(found[0].times, 2)
        XCTAssertEqual(found[0].lastSeen, "2026-12-03 11:30")
        XCTAssertTrue(IntegrityCheck.diskErrorArguments().contains("30d"))
        let (none, why) = IntegrityCheck.diskErrors { _, _ in (0, "") }
        XCTAssertTrue(none.isEmpty)
        XCTAssertNil(why)
        let folder = NSTemporaryDirectory() + "kc-int-\(UUID().uuidString)"
        defer { try? FileManager.default.removeItem(atPath: folder) }
        let path = try IntegrityCheck.writeReport([("System Files", .noProblems, ["Everything is sound."])], folder: folder)
        XCTAssertTrue(try String(contentsOfFile: path, encoding: .utf8).contains("System Files: No Problems"))
    }
}
