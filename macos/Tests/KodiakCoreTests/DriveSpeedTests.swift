import Foundation
import XCTest
@testable import KodiakCore

final class DriveSpeedTests: XCTestCase {
    func testSizeIsAQuarterOfFreeSpaceUpTo1GB() {
        XCTAssertEqual(DriveSpeed.size(forFree: 100 << 30), 1 << 30)
        XCTAssertEqual(DriveSpeed.size(forFree: 256 << 20), 64 << 20)
        XCTAssertEqual(DriveSpeed.size(forFree: 200 << 20), 0)
    }

    func testRunsAndLeavesNoFile() throws {
        let dir = NSTemporaryDirectory() + "kc-speed-\(UUID().uuidString)"
        try FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(atPath: dir) }
        let r = try DriveSpeed.run(folder: dir, size: 8 << 20)
        XCTAssertTrue(r.write > 0 && r.read > 0 && r.random > 0)
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: dir), [])
        XCTAssertThrowsError(try DriveSpeed.run(folder: dir, size: 8 << 20, stop: { true }))
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: dir), [])
    }

    func testVerdictAndWholeDisk() {
        XCTAssertTrue(DriveSpeed.verdict(.init(write: 450, read: 520, random: 30, bytes: 1 << 30)).contains("SATA SSD"))
        XCTAssertEqual(DriveSpeed.wholeDisk("/dev/disk3s1s1"), "disk3")
        XCTAssertEqual(DriveSpeed.wholeDisk("disk0s2"), "disk0")
        XCTAssertEqual(DriveSpeed.wholeDisk("/dev/rdisk4"), "disk4")
    }
}
