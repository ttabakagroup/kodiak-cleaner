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
        // Ted 2026-12-14: "an option to disable notifications ... such as showing Updates notifications or not".
        let none = NoticeChoices(on: false)
        XCTAssertFalse(none.shows(.updates))
        XCTAssertFalse(none.showsAny)
        XCTAssertTrue(none.shows(.updates, asked: true))
        let noUpdates = NoticeChoices(off: [.updates])
        XCTAssertFalse(noUpdates.shows(.updates))
        XCTAssertTrue(noUpdates.shows(.driveSpace))
        XCTAssertTrue(NoticeChoices().showsAny)
    }

    func testKindsAreAToZAndSaved() {
        let labels = Notices.topics.map(\.label)
        XCTAssertEqual(labels, labels.sorted { $0.lowercased() < $1.lowercased() })
        XCTAssertEqual(Notices.topics.count, NoticeTopic.allCases.count)
        XCTAssertEqual(Notices.saveOff([.updates, .dueTools]), ["due-tools", "updates"])
        XCTAssertEqual(Notices.readOff([" UPDATES", "gone-kind"]), [.updates])
        XCTAssertEqual(Notices.fromOldSwitches(good: false, info: true, warnings: true), [.dueTools])
        XCTAssertTrue(Notices.fromOldSwitches(good: true, info: true, warnings: false).contains(.driveHealth))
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
        XCTAssertEqual(Notices.summary(NoticeChoices()),
                       "Every notification is on; they hide by themselves after 2 minutes. They're cleared when the window closes or minimizes.")
        XCTAssertEqual(Notices.summary(NoticeChoices(on: false)),
                       "Off: Kodiak Cleaner doesn't show notifications by itself. Answers to something you click still show.")
        XCTAssertEqual(Notices.summary(NoticeChoices(seconds: 0, off: [.updates], clearWhenAway: false)),
                       "On, except Updates; they stay until you close them, even after a restart.")
        XCTAssertEqual(Notices.summary(NoticeChoices(seconds: -1, off: [.updates, .driveSpace], clearWhenAway: false)),
                       "On, except Drive Almost Full and Updates; they stay until you close them or Kodiak Cleaner restarts.")
        XCTAssertEqual(Notices.summary(NoticeChoices(clearWhenAway: false, keepWarnings: true)),
                       "Every notification is on; they hide by themselves after 2 minutes. Warnings stay until you close them.")
        XCTAssertEqual(Notices.summary(NoticeChoices(seconds: 30, off: [.cleaningSafety, .driveSpace, .guards, .resourceWatch, .dueTools], clearWhenAway: false)),
                       "Only Drive Health Problems and Updates are on; they hide by themselves after 30 seconds.")
    }

    func testOldSettingsFileKeepsDefaults() throws {
        let s = try JSONDecoder().decode(AppSettings.self, from: Data("{}".utf8))
        XCTAssertEqual(s.noticeSeconds, 120)
        XCTAssertTrue(s.noticeWarnings)
        XCTAssertTrue(s.noticesOn)
        XCTAssertEqual(s.noticesOff, [])
        // A kind turned off with the old switches stays off.
        let old = try JSONDecoder().decode(AppSettings.self, from: Data(#"{"noticeInfo": false}"#.utf8))
        XCTAssertEqual(old.noticesOff, ["guards", "updates"])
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
