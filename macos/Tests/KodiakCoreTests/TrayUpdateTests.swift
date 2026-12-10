import XCTest
@testable import KodiakCore

/// Check for Updates in the menu bar menu (Windows 0.9.62, Ted 2026-12-10).
final class TrayUpdateTests: XCTestCase {
    func testStepFollowsTheUpdate() {
        XCTAssertEqual(TrayUpdate.step(.none), .checkAndInstall)
        XCTAssertEqual(TrayUpdate.step(.available), .checkAndInstall)
        XCTAssertEqual(TrayUpdate.step(.failed), .checkAndInstall)
        for stage in [UpdateBanner.Stage.checking, .downloading, .verifying] { XCTAssertEqual(TrayUpdate.step(stage), .wait) }
        XCTAssertEqual(TrayUpdate.step(.ready), .openUpdate)
    }

    func testLabelShowsHowFarItHasGot() {
        XCTAssertEqual(TrayUpdate.label(.none, progress: 0), "Check for Updates")
        XCTAssertEqual(TrayUpdate.label(.checking, progress: 0), "Checking for Updates…")
        XCTAssertEqual(TrayUpdate.label(.downloading, progress: 0), "Downloading Update…")
        XCTAssertEqual(TrayUpdate.label(.downloading, progress: 0.429), "Downloading Update (42%)…")
        XCTAssertEqual(TrayUpdate.label(.verifying, progress: 1), "Checking the Download…")
        XCTAssertEqual(TrayUpdate.label(.ready, progress: 1), "Open the Update")
        XCTAssertTrue(TrayUpdate.downloading("Kodiak Cleaner", "0.8.33").contains("Applications"))
    }

    func testBannerStaysOffPagesWithTheirOwnButton() {
        XCTAssertTrue(UpdateBanner.shows(.downloading, dismissed: false, onUpdatePage: false))
        XCTAssertFalse(UpdateBanner.shows(.downloading, dismissed: false, onUpdatePage: true))
        XCTAssertFalse(UpdateBanner.shows(.ready, dismissed: true, onUpdatePage: false))
        XCTAssertFalse(UpdateBanner.shows(.none, dismissed: false, onUpdatePage: false))
    }
}
