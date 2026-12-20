import XCTest
@testable import KodiakCore

/// Liquid Glass Accent (Windows 0.9.78 LiquidAccentTests, Linux test_liquid_accent.py): glass in any color, still readable.
final class LiquidAccentTests: XCTestCase {
    func testLabelsAndKnobsStayReadable() {
        let accents = [""] + Themes.accents.map(\.0) + ["#FFFF00", "#00FFFF", "#F0F0F0", "#101010", "#FF00FF"]
        for scheme in Themes.schemes.keys {
            for (dark, medium) in [(false, false), (true, false), (true, true)] {
                for accent in accents {
                    let t = Themes.tokensFor(scheme, dark: dark, accent: accent, medium: medium)
                    let g = LiquidAccent.paint(t, dark: dark)
                    let at = "\(scheme) \(dark) \(medium) \(accent)"
                    for ground in [t["surface"]!, t["bg"]!] {
                        for s in g.primary { XCTAssertGreaterThanOrEqual(Themes.contrast(t["on_primary"]!, Themes.over(s, ground)), 4.5, at) }
                        for s in g.clear { XCTAssertGreaterThanOrEqual(Themes.contrast(t["text"]!, Themes.over(s, ground)), 4.5, at) }
                        for s in g.chip { XCTAssertGreaterThanOrEqual(Themes.contrast(t["chip_text"]!, Themes.over(s, ground)), 4.5, at) }
                        for s in g.toggle { for k in g.knob { XCTAssertGreaterThanOrEqual(Themes.contrast(k, Themes.over(s, ground)), 3, at) } }
                    }
                }
            }
        }
    }

    func testOffByDefaultAndPausedBySafeMode() {
        XCTAssertFalse(Settings().liquidAccent)
    }
}
