import XCTest
@testable import KodiakCore

/// The accent loading screen while the window gets ready (Windows 0.9.75, Ted 2026-12-14: no white flash on start).
final class LoadingScreenTests: XCTestCase {
    func testDotsComeAndGoOnlyWithMotion() {
        XCTAssertEqual((0..<5).map { LoadingScreen.dots($0, motion: true) }, ["", ".", "..", "...", ""])
        XCTAssertEqual(LoadingScreen.dots(2, motion: false), "...")
    }

    func testWordsReadOnEverySchemeAndAccent() {
        for scheme in Themes.schemes.keys {
            for dark in [false, true] {
                for accent in [""] + Themes.accents.map({ $0.0 }) {
                    let t = Themes.tokensFor(scheme, dark: dark, accent: accent)
                    let fore = LoadingScreen.textOn(t["accent"]!, t["bg"]!, t["text"]!)
                    XCTAssertGreaterThanOrEqual(Themes.contrast(t["accent"]!, fore), 4.5, "\(scheme) \(dark) \(accent)")
                }
            }
        }
    }
}
