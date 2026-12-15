import XCTest
@testable import KodiakCore

/// Windows 0.9.61 (Ted, 2026-12-10): Settings > Appearance > Size and the update banner's words.
final class SizeAndUpdateBannerTests: XCTestCase {
    func testSavedSizesReadBackOrFallBackToMedium() {
        XCTAssertEqual(AppSize.parse("Compact"), "compact")
        XCTAssertEqual(AppSize.parse(" large "), "large")
        XCTAssertEqual(AppSize.parse(""), "medium")
        XCTAssertEqual(AppSize.parse(nil), "medium")
        XCTAssertEqual(AppSize.parse("huge"), "medium")
        XCTAssertEqual(AppSize.sizes.map(\.1), ["Compact", "Medium", "Large"])
        XCTAssertEqual(AppSettings().appSize, "medium")
    }

    func testCompactIsSmallerWithTighterEdges() {
        XCTAssertLessThan(AppSize.scale("compact"), 0.95)
        XCTAssertGreaterThanOrEqual(AppSize.scale("compact"), 0.8)
        XCTAssertEqual(AppSize.scale("medium"), 1)
        XCTAssertEqual(AppSize.scale("large"), 1)
        XCTAssertLessThan(AppSize.pagePadding("compact"), AppSize.pagePadding("medium"))
        XCTAssertEqual(AppSize.pagePadding("medium"), 28)
    }

    func testLargeIsAlwaysBiggerThanMediumAndGrowsWithTheWindow() {
        XCTAssertEqual(AppSize.largeScale(width: 1280, height: 800), 1.15, accuracy: 0.0001)
        XCTAssertEqual(AppSize.largeScale(width: 1000, height: 640), 1.15, accuracy: 0.0001)
        XCTAssertEqual(AppSize.largeScale(width: 1920, height: 1030), 1.25, accuracy: 0.0001)
        XCTAssertEqual(AppSize.largeScale(width: 3840, height: 2100), 1.5, accuracy: 0.0001)
        XCTAssertEqual(AppSize.largeScale(width: 0, height: 0), 1.15, accuracy: 0.0001)
        XCTAssertEqual(AppSize.largeScale(width: .nan, height: 800), 1.15, accuracy: 0.0001)
    }

    func testTheBannerSaysEverythingInFull() {
        XCTAssertEqual(UpdateBanner.downloading("Kodiak Cleaner", "0.8.32 Dev", done: 12 * 1024 * 1024, total: 60 * 1024 * 1024),
                       "Downloading Kodiak Cleaner 0.8.32 Dev: 12.0 MB of 60.0 MB (20%).")
        XCTAssertTrue(UpdateBanner.downloading("Kodiak Cleaner", "0.8.32", done: 1024, total: 0).hasSuffix("so far."))
        XCTAssertEqual(UpdateBanner.percent(999, 1000), 99)
        XCTAssertEqual(UpdateBanner.percent(1000, 1000), 100)
        XCTAssertTrue(UpdateBanner.ready("Kodiak Cleaner", "0.8.32").contains("Open the Update"))
        XCTAssertTrue(UpdateBanner.ready("Kodiak Cleaner", "0.8.32", selfInstall: true).contains("Restart to Update"))
        XCTAssertFalse(UpdateBanner.ready("Kodiak Cleaner", "0.8.32", selfInstall: true).contains("Downloads"))
        XCTAssertTrue(UpdateBanner.available("Found.", app: "Kodiak Cleaner").contains("Download Update"))
        XCTAssertTrue(UpdateBanner.failed("Kodiak Cleaner", "0.8.32", why: "Gone.").contains("Try Again"))
        XCTAssertFalse(UpdateBanner.failed("Kodiak Cleaner", "0.8.32", why: "Gone.").contains(".."))
        XCTAssertTrue(UpdateBanner.showsBar(.downloading))
        XCTAssertFalse(UpdateBanner.showsBar(.ready))
        XCTAssertTrue(UpdateBanner.barMoves(.downloading, total: 0))
        XCTAssertFalse(UpdateBanner.barMoves(.downloading, total: 10))
    }

    /// Install Update replaces the app in place only where it safely can (Windows 0.9.76, Ted 2026-12-15).
    func testSelfUpdateOnlyWhereItCanReplaceTheApp() {
        XCTAssertTrue(SelfUpdate.canReplace(bundlePath: "/Applications/Kodiak Cleaner.app", folderWritable: true, bundleWritable: true))
        XCTAssertFalse(SelfUpdate.canReplace(bundlePath: "/Applications/Kodiak Cleaner.app", folderWritable: false, bundleWritable: true))
        XCTAssertFalse(SelfUpdate.canReplace(bundlePath: "/Applications/Kodiak Cleaner.app", folderWritable: true, bundleWritable: false))
        XCTAssertFalse(SelfUpdate.canReplace(bundlePath: "/Volumes/Kodiak Cleaner/Kodiak Cleaner.app", folderWritable: true, bundleWritable: true))
        XCTAssertFalse(SelfUpdate.canReplace(bundlePath: "/private/var/folders/x/AppTranslocation/ABC/d/Kodiak Cleaner.app",
                                             folderWritable: true, bundleWritable: true))
        XCTAssertFalse(SelfUpdate.canReplace(bundlePath: "/usr/local/bin/KodiakCleaner", folderWritable: true, bundleWritable: true))
        XCTAssertEqual(TrayUpdate.label(.ready, progress: 1, selfInstall: true), "Restart to Update")
        // The script waits for the app to quit, mounts read-only out of sight, keeps the old copy until the swap works, then opens.
        for part in ["kill -0 \"$pid\"", "hdiutil attach -nobrowse -readonly", "ditto \"$app\" \"$staged\"", "mv \"$target.kodiak-old\" \"$target\"",
                     "hdiutil detach", "open \"$target\""] {
            XCTAssertTrue(SelfUpdate.script.contains(part), part)
        }
    }
}
