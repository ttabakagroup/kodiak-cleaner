import Foundation
import XCTest
@testable import KodiakCore

final class UsbWriterTests: XCTestCase {
    func testScriptQuotesAndChecks() {
        let s = UsbWriter.script(image: "/Users/you/It's here.iso", disk: "disk4", size: 100, verify: true, log: "/tmp/l", stopFile: "/tmp/s")
        XCTAssertTrue(s.contains("if='/Users/you/It'\\''s here.iso' of=/dev/rdisk4"))
        XCTAssertTrue(s.contains("/usr/bin/cmp -n 100"))
        XCTAssertTrue(s.contains("diskutil eject /dev/disk4"))
        XCTAssertFalse(UsbWriter.script(image: "/a.iso", disk: "disk4", size: 1, verify: false, log: "/l", stopFile: "/s").contains("cmp"))
    }

    func testReadLogAndOutcome() {
        let log = "Unmount of all volumes on disk4 was successful\n  4194304 bytes (4 MB) transferred 1.0s\r  8388608 bytes (8 MB) transferred 2.0s\nWRITE-EXIT:0\nVERIFY-EXIT:0\n"
        let state = UsbWriter.readLog(log)
        XCTAssertEqual(state.written, 8388608)
        XCTAssertEqual(state.writeExit, 0)
        XCTAssertTrue(UsbWriter.outcome(state, verify: true, adminCode: 0, adminError: "").ok)
        var bad = state
        bad.verifyExit = 1
        XCTAssertFalse(UsbWriter.outcome(bad, verify: true, adminCode: 0, adminError: "").ok)
        XCTAssertTrue(UsbWriter.outcome(UsbWriter.LogState(), verify: true, adminCode: 1, adminError: "Cancelled").message.contains("cancelled"))
        XCTAssertTrue(UsbWriter.readLog("STOPPED\nWRITE-EXIT:143\n").stopped)
    }

    func testRefusal() {
        let disk = WipeDisk(id: "disk4", mediaName: "Stick", size: 16_000_000_000, kind: .flashDrive, isInternal: false, isRemovable: true,
                            bus: "USB", volumes: [], reason: nil)
        XCTAssertNil(UsbWriter.refusal(disk, imageSize: 6_000_000_000))
        XCTAssertNotNil(UsbWriter.refusal(disk, imageSize: 32_000_000_000))
        var inner = disk
        inner.isInternal = true
        XCTAssertEqual(UsbWriter.candidates([inner, disk]).map(\.id), ["disk4"])
    }
}
