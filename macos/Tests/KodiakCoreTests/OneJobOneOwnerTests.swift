import XCTest
@testable import KodiakCore

/// One job, one owner; every action is also a reaction (Ted, 2026-12-26), as Windows OneJobOneOwnerTests.
final class OneJobOneOwnerTests: XCTestCase {
    func testDriveHealthScheduleStepsAsideInToolsThatAreDue() {
        var runs = DueTools.Runs()
        runs.trackingSince = 0
        var s = AppSettings()
        s.driveHealthQuick = "weekly"
        let now = Date(timeIntervalSince1970: 1_800_000_000)
        XCTAssertFalse(DueTools.find(s, runs: runs, now: now).contains { $0.tool.key == "drivehealth" })
        let tool = DueTools.all.first { $0.key == "drivehealth" }!
        XCTAssertEqual(DueTools.ownScheduleNote(tool, s), "Drive Health runs on its own schedule (Quick Scan every week), so it isn't watched here. Change it in Drive Health.")
        s.driveHealthQuick = "off"
        XCTAssertNil(DueTools.ownScheduleNote(tool, s))
        XCTAssertTrue(DueTools.find(s, runs: runs, now: now).contains { $0.tool.key == "drivehealth" })
    }

    func testTroubleshooterAndCrashAndWakeShareOneLookBack() {
        XCTAssertEqual(CrashHistory.days, Troubleshooter.days)
        XCTAssertEqual(Troubleshooter.days, [1, 7, 30, 90])
        let old = try! JSONDecoder().decode(AppSettings.self, from: Data(#"{"crashDays":90}"#.utf8))
        XCTAssertEqual(old.troubleshootDays, 90)
        let both = try! JSONDecoder().decode(AppSettings.self, from: Data(#"{"crashDays":90,"troubleshootDays":1}"#.utf8))
        XCTAssertEqual(both.troubleshootDays, 1)
    }

    func testEverythingOnATimerIsSortedAndNamesItsOwner() {
        var s = AppSettings()
        s.driveHealthQuick = "off"
        let rows = TimedJobs.read(s, schedules: [], guarded: 2)
        XCTAssertEqual(rows.map(\.name), rows.map(\.name).sorted())
        XCTAssertEqual(rows.first { $0.name == "Drive Health Scans" }?.state, "Off")
        XCTAssertEqual(rows.first { $0.name == "Startup Guard" }?.state, "On · keeps 2 programs off")
        XCTAssertEqual(rows.first { $0.name == "Startup Guard" }?.openLabel, "Open Choose What Starts")
    }

    func testKodiakSafeModeIsCalledSafeStart() {
        XCTAssertTrue(SafeMode.bannerText(.asked, paused: 1, likely: 0).hasPrefix("Safe Start, because"))
    }
}
