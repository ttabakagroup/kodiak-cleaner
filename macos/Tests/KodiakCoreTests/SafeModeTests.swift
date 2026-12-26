import XCTest
@testable import KodiakCore

/// Safe Mode (Ted 2026-12-20), the same cases as Windows SafeModeTests and Linux tests/test_safe_mode.py.
final class SafeModeTests: XCTestCase {
    override func tearDown() { SafeMode.end() }

    func risky() -> AppSettings {
        var s = AppSettings()
        s.windowStyle = "liquid-glass"
        s.animations = true
        s.gameMode = true
        s.textSize = 150
        s.resourceWatch = true
        return s
    }

    func testPauseSetsSafeValuesAndKeepsReal() {
        var s = risky()
        let paused = SafeMode.pause(&s, worked: nil)
        XCTAssertEqual(s.windowStyle, "solid")
        XCTAssertFalse(s.animations)
        XCTAssertFalse(s.gameMode)
        XCTAssertEqual(s.textSize, 100)
        XCTAssertFalse(s.resourceWatch)
        XCTAssertEqual(paused.first { $0.id == "windowStyle" }?.real, "liquid-glass")
        XCTAssertNil(paused.first { $0.id == "nightLight" }, "already off, so not paused")
    }

    func testChangedSinceLastNormalCloseComesFirst() {
        var worked = risky()
        worked.textSize = 100
        var s = risky()
        let paused = SafeMode.pause(&s, worked: worked)
        XCTAssertEqual(paused.first?.id, "textSize")
        XCTAssertTrue(paused.first!.changedRecently)
        XCTAssertEqual(paused.filter(\.changedRecently).count, 1)
    }

    func testSaveableWritesRealValuesBack() {
        var s = risky()
        SafeMode.begin(.asked, SafeMode.pause(&s, worked: nil))
        let saved = SafeMode.saveable(s)
        XCTAssertEqual(saved.windowStyle, "liquid-glass")
        XCTAssertTrue(saved.animations)
        XCTAssertEqual(saved.textSize, 150)
    }

    func testChangingAPausedSettingReleasesIt() {
        var s = risky()
        SafeMode.begin(.asked, SafeMode.pause(&s, worked: nil))
        s.textSize = 120
        XCTAssertEqual(SafeMode.saveable(s).textSize, 120)
        XCTAssertTrue(SafeMode.paused.first { $0.id == "textSize" }!.released)
        XCTAssertFalse(SafeMode.stillPaused.contains { $0.id == "textSize" })
    }

    func testKeepItOffSavesTheSafeValue() {
        var s = risky()
        SafeMode.begin(.asked, SafeMode.pause(&s, worked: nil))
        SafeMode.paused.first { $0.id == "gameMode" }!.keepOff = true
        let saved = SafeMode.saveable(s)
        XCTAssertFalse(saved.gameMode)
        XCTAssertTrue(saved.animations)
    }

    func testOutsideSafeModeNothingChanges() {
        let s = risky()
        XCTAssertEqual(SafeMode.saveable(s), s)
    }

    func testDecide() {
        var last = SafeMode.RunState()
        XCTAssertEqual(SafeMode.decide(last, now: Date(), startInSafeMode: false, asked: false, automaticAfterCrashes: true).0, .none)
        XCTAssertEqual(SafeMode.decide(last, now: Date(), startInSafeMode: true, asked: false, automaticAfterCrashes: true).0, .alwaysOn)
        XCTAssertEqual(SafeMode.decide(last, now: Date(), startInSafeMode: true, asked: true, automaticAfterCrashes: true).0, .asked)
        last.nextStartSafe = true
        XCTAssertEqual(SafeMode.decide(last, now: Date(), startInSafeMode: false, asked: false, automaticAfterCrashes: true).0, .asked)
    }

    func testTwoStartCrashesInARowTurnItOn() {
        var last = SafeMode.RunState()
        last.open = true
        let first = SafeMode.decide(last, now: Date(), startInSafeMode: false, asked: false, automaticAfterCrashes: true)
        XCTAssertEqual(first.0, .none)
        XCTAssertTrue(first.1)
        XCTAssertEqual(first.2.startCrashesInARow, 1)
        let second = SafeMode.decide(first.2, now: Date(), startInSafeMode: false, asked: false, automaticAfterCrashes: true)
        XCTAssertEqual(second.0, .crashedWhileStarting)
        XCTAssertEqual(SafeMode.decide(first.2, now: Date(), startInSafeMode: false, asked: false, automaticAfterCrashes: false).0, .none)
    }

    func testACrashAfterSettlingDoesNotCount() {
        var last = SafeMode.RunState()
        last.open = true
        last.settled = true
        last.startCrashesInARow = 1
        let d = SafeMode.decide(last, now: Date(), startInSafeMode: false, asked: false, automaticAfterCrashes: true)
        XCTAssertTrue(d.1)
        XCTAssertEqual(d.2.startCrashesInARow, 0)
        XCTAssertEqual(d.0, .none)
    }

    func testRunMarkerFiles() throws {
        let folder = NSTemporaryDirectory() + "safe-mode-\(UUID().uuidString)"
        defer { try? FileManager.default.removeItem(atPath: folder) }
        let settingsFile = folder + "-settings.json"
        defer { try? FileManager.default.removeItem(atPath: settingsFile) }
        risky().save(to: settingsFile)
        let run = SafeModeRun(folder: folder)
        XCTAssertEqual(run.begin(startInSafeMode: false, asked: false, automaticAfterCrashes: true), .none)
        XCTAssertFalse(run.lastUnclean)
        run.cleanExit(settingsFile: settingsFile)
        XCTAssertEqual(run.worked()?.windowStyle, "liquid-glass")
        let again = SafeModeRun(folder: folder)
        _ = again.begin(startInSafeMode: false, asked: false, automaticAfterCrashes: true)
        XCTAssertFalse(again.lastUnclean)
        // Never closed: the next two starts count it.
        let third = SafeModeRun(folder: folder)
        _ = third.begin(startInSafeMode: false, asked: false, automaticAfterCrashes: true)
        XCTAssertTrue(third.lastCrashedWhileStarting)
        XCTAssertEqual(SafeModeRun(folder: folder).begin(startInSafeMode: false, asked: false, automaticAfterCrashes: true), .crashedWhileStarting)
    }

    func testBannerWords() {
        XCTAssertEqual(SafeMode.bannerText(.alwaysOn, paused: 3, likely: 1),
                       "Safe Start, because Always Use Safe Start is on. 3 settings are paused for now, 1 of them changed just before the problem.")
        XCTAssertEqual(SafeMode.bannerText(.asked, paused: 1, likely: 0), "Safe Start, because you asked for it. 1 setting is paused for now. Nothing is lost.")
        XCTAssertEqual(SafeMode.valueText("150"), "150%")
        XCTAssertEqual(SafeMode.valueText("liquid-glass"), "Liquid Glass")
    }

    func testNewSettingsDefaults() {
        let s = AppSettings()
        XCTAssertFalse(s.startInSafeMode)
        XCTAssertTrue(s.safeModeAfterCrashes)
    }
}
