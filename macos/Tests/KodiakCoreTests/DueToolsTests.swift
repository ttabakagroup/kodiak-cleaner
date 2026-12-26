import XCTest
@testable import KodiakCore

final class DueToolsTests: XCTestCase {
    let now = Date(timeIntervalSince1970: 1_800_000_000)

    func testNewInstallWaitsADay() {
        var runs = DueTools.Runs()
        runs.trackingSince = now.timeIntervalSince1970
        var settings = AppSettings()
        settings.driveHealthQuick = "off"   // Drive Health's own schedule off, so it's watched here
        XCTAssertTrue(DueTools.find(settings, runs: runs, now: now).isEmpty)
        XCTAssertEqual(DueTools.find(settings, runs: runs, now: now, includeNew: true).map(\.tool.key), ["checkup", "drivehealth"])
        XCTAssertEqual(DueTools.find(settings, runs: runs, now: now.addingTimeInterval(86400)).count, 2)
    }

    func testPeriods() {
        var runs = DueTools.Runs()
        runs.trackingSince = now.timeIntervalSince1970 - 90 * 86400
        runs.lastRuns = ["checkup": now.timeIntervalSince1970 - 13 * 86400, "drivehealth": now.timeIntervalSince1970 - 31 * 86400]
        var settings = AppSettings()
        settings.driveHealthQuick = "off"
        XCTAssertEqual(DueTools.find(settings, runs: runs, now: now).map(\.tool.key), ["drivehealth"])
        settings.dueDays["drivehealth"] = 0
        XCTAssertTrue(DueTools.find(settings, runs: runs, now: now).isEmpty)
        settings.dueDays["checkup"] = 7
        XCTAssertEqual(DueTools.find(settings, runs: runs, now: now).map(\.tool.key), ["checkup"])
        settings.dueDays["checkup"] = 5
        XCTAssertTrue(DueTools.find(settings, runs: runs, now: now).isEmpty)
    }

    func testMayAskAndWords() {
        var settings = AppSettings()
        XCTAssertTrue(DueTools.mayAsk(settings, now: now))
        settings.dueQuietUntil = now.timeIntervalSince1970 + 3600
        XCTAssertFalse(DueTools.mayAsk(settings, now: now))
        settings.dueQuietUntil = nil
        settings.dueAutoRun = true
        XCTAssertFalse(DueTools.mayAsk(settings, now: now))
        XCTAssertEqual(DueTools.describe(nil), "Not run yet")
        XCTAssertEqual(DueTools.describe(now.addingTimeInterval(-34 * 86400), now: now), "Last run 34 days ago")
        XCTAssertEqual(DueTools.join(["A", "B", "C"]), "A, B and C")
        XCTAssertTrue(DueTools.ranNotice(["Drive Health"]).hasPrefix("Ran Drive Health because it was due."))
    }

    func testRecord() {
        let path = NSTemporaryDirectory() + "kc-runs-\(UUID().uuidString).json"
        defer { try? FileManager.default.removeItem(atPath: path) }
        DueTools.record("checkup", at: now, path: path)
        let runs = DueTools.loadRuns(path)
        XCTAssertEqual(runs.lastRuns["checkup"], now.timeIntervalSince1970)
        XCTAssertEqual(runs.trackingSince, now.timeIntervalSince1970)
    }
}

final class SettingsBackupTests: XCTestCase {
    func testBackUpAndNewest() throws {
        let folder = NSTemporaryDirectory() + "kc-sb-\(UUID().uuidString)"
        defer { try? FileManager.default.removeItem(atPath: folder) }
        var settings = AppSettings()
        settings.textSize = 150
        let first = try settings.backUp(folder: folder, now: Date(timeIntervalSince1970: 1_800_000_000))
        let second = try settings.backUp(folder: folder, now: Date(timeIntervalSince1970: 1_800_000_000))
        XCTAssertNotEqual(first, second)
        XCTAssertNotNil(AppSettings.newestBackup(folder: folder))
        XCTAssertEqual(AppSettings.load(from: first).textSize, 150)
    }
}
