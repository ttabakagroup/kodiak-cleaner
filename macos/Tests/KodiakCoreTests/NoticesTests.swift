@testable import KodiakCore
import XCTest

/// Settings > General > Notifications (Windows 0.9.64, Ted 2026-12-10).
final class NoticesTests: XCTestCase {
    func testDefaultsShowEverythingForTwoMinutes() {
        let d = AppSettings()
        XCTAssertEqual(d.noticeSeconds, 120)
        XCTAssertEqual(d.notices, NoticeChoices())
        XCTAssertTrue(d.notices.hidesByItself)
    }

    func testNormalize() {
        XCTAssertEqual(Notices.normalize(0), 0)
        XCTAssertEqual(Notices.normalize(-1), -1)
        XCTAssertEqual(Notices.normalize(-5), 120)
        XCTAssertEqual(Notices.normalize(1), 10)
        XCTAssertEqual(Notices.normalize(29), 30)
        XCTAssertEqual(Notices.normalize(100), 120)
        XCTAssertEqual(Notices.normalize(1000), 900)
        XCTAssertEqual(Notices.normalize(5000), 3600)
    }

    func testTimesRunFromTenSecondsToAnHour() {
        // Ted, 2026-12-11: "it can range from 10 seconds to an hour", default 2 minutes; same choices as Windows.
        let timed = Notices.hideChoices.map(\.seconds).filter { $0 > 0 }
        XCTAssertEqual(timed.min(), 10)
        XCTAssertEqual(timed.max(), 3600)
        XCTAssertEqual(timed, timed.sorted())
        XCTAssertEqual(Notices.hideText(3600), "1 hour")
        XCTAssertEqual(Notices.hideChoices.last?.label, "Never Hide Them")
        // Ted, 2026-12-11: "It should also ensure that it disappears when minimized to the tray": on by default.
        XCTAssertTrue(NoticeChoices().clearWhenAway)
        XCTAssertFalse(NoticeChoices().keepWarnings)
    }

    func testKeptWarningsAndNeverHide() {
        let keep = NoticeChoices(keepWarnings: true)
        XCTAssertEqual(keep.secondsFor(.warning), 0)
        XCTAssertEqual(keep.secondsFor(.good), 120)
        XCTAssertEqual(NoticeChoices().secondsFor(.warning), 120)
        XCTAssertEqual(NoticeChoices(seconds: Notices.untilRestart).secondsFor(.info), 0)
        XCTAssertTrue(NoticeChoices(seconds: Notices.neverHide).keepsAcrossRestarts)
        XCTAssertFalse(NoticeChoices(seconds: Notices.untilRestart).keepsAcrossRestarts)
    }

    func testAnswersAlwaysShow() {
        let none = NoticeChoices(good: false, info: false, warnings: false)
        XCTAssertFalse(none.shows(.good))
        XCTAssertFalse(none.shows(.warning))
        XCTAssertTrue(none.shows(.good, asked: true))
        XCTAssertTrue(NoticeChoices(good: false).shows(.warning))
    }

    func testCountdownPausesAndNeverHidesWhenUntilClosed() {
        var c = NoticeCountdown()
        XCTAssertFalse(c.tick(100, paused: false, hideAfter: 120))
        XCTAssertFalse(c.tick(100, paused: true, hideAfter: 120))
        XCTAssertTrue(c.tick(20, paused: false, hideAfter: 120))
        c.restart()
        XCTAssertFalse(c.tick(10_000, paused: false, hideAfter: 0))
    }

    func testSummaryMatchesWindows() {
        XCTAssertEqual(Notices.summary(NoticeChoices(clearWhenAway: false)),
                       "Good news, updates and progress, and warnings are shown; they hide by themselves after 2 minutes.")
        XCTAssertEqual(Notices.summary(NoticeChoices(seconds: 0, good: false, info: false, clearWhenAway: false)),
                       "Only warnings are shown; they stay until you close them, even after a restart.")
        XCTAssertEqual(Notices.summary(NoticeChoices(seconds: -1, good: false, info: false, clearWhenAway: false)),
                       "Only warnings are shown; they stay until you close them or Kodiak Cleaner restarts.")
        XCTAssertEqual(Notices.summary(NoticeChoices(clearWhenAway: false, keepWarnings: true)),
                       "Good news, updates and progress, and warnings are shown; they hide by themselves after 2 minutes. Warnings stay until you close them.")
        XCTAssertEqual(Notices.summary(NoticeChoices(seconds: 30, warnings: false, clearWhenAway: false)),
                       "Good news and updates and progress are shown; they hide by themselves after 30 seconds.")
        XCTAssertEqual(Notices.summary(NoticeChoices()),
                       "Good news, updates and progress, and warnings are shown; they hide by themselves after 2 minutes. They're cleared when the window closes or minimizes.")
    }

    func testOldSettingsFileKeepsDefaults() throws {
        let s = try JSONDecoder().decode(AppSettings.self, from: Data("{}".utf8))
        XCTAssertEqual(s.noticeSeconds, 120)
        XCTAssertTrue(s.noticeWarnings)
    }

    func testMenuBarAnswerTitles() {
        XCTAssertEqual(TrayUpdate.resultTitle(.good), "You're Up to Date")
        XCTAssertEqual(TrayUpdate.resultTitle(.warning), "Couldn't Update")
        XCTAssertEqual(TrayUpdate.resultTitle(.info), "Kodiak Cleaner Update")
    }

    func testCheckedStageKeepsTheBanner() {
        // Ted 2026-12-11: the banner "briefly appears and then disappears" (Windows 0.9.65).
        XCTAssertTrue(UpdateBanner.shows(.checked, dismissed: false, onUpdatePage: false))
        XCTAssertFalse(UpdateBanner.showsBar(.checked))
        XCTAssertEqual(TrayUpdate.step(.checked), .checkAndInstall)
    }
}
