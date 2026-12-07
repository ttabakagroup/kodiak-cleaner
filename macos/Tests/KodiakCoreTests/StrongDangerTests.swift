import XCTest
@testable import KodiakCore

/// Strong Danger Warnings is on by default since 0.8.23 (Windows 0.9.52): older settings get it turned on once,
/// then the person's choice sticks.
final class StrongDangerTests: TempHomeTestCase {
    func testOnByDefaultAndTurnedOnOnce() throws {
        XCTAssertTrue(AppSettings().strongDangerWarnings)
        let path = home + "/s.json"
        try #"{"strongDangerWarnings": false}"#.write(toFile: path, atomically: true, encoding: .utf8)
        var loaded = AppSettings.load(from: path)
        XCTAssertTrue(loaded.strongDangerWarnings)
        XCTAssertTrue(loaded.strongDangerDefaultApplied)
        loaded.strongDangerWarnings = false
        loaded.save(to: path)
        XCTAssertFalse(AppSettings.load(from: path).strongDangerWarnings)
    }
}
