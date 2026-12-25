import XCTest
@testable import KodiakCore

/// Updates inside the app are a Supporter perk (Ted 2026-12-25, as Windows UpdatePerkTests and Linux test_update_perk).
final class UpdatePerkTests: XCTestCase {
    func testOnlySupportersInstallInTheApp() {
        XCTAssertTrue(UpdatePerk.installsInApp(isSupporter: true))
        XCTAssertFalse(UpdatePerk.installsInApp(isSupporter: false))
    }

    func testUnreleasedChangesAreSkipped() {
        let releases = Changelog.parse("## [Unreleased]\n\n- Soon\n\n## [0.8.50 Dev] - 2026-12-25\n\n- Done\n")
        XCTAssertEqual(releases.map(\.version), ["0.8.50"])
    }

    func testWordsNeverSayDonate() {
        for text in [UpdatePerk.freeNote("Kodiak Cleaner"), UpdatePerk.freeOffer("Kodiak Cleaner", have: "0.8.49 Dev"),
                     UpdatePerk.freeAvailable("x.", app: "Kodiak Cleaner")] {
            XCTAssertFalse(text.lowercased().contains("donat"))
        }
    }
}
