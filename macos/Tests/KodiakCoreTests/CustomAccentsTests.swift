import XCTest
@testable import KodiakCore

/// Your own accent colors (Windows 0.9.78 CustomAccentsTests, Linux test_custom_accents.py).
final class CustomAccentsTests: XCTestCase {
    func testNormalize() {
        XCTAssertEqual(CustomAccents.normalize("#3a7bd5"), "#3A7BD5")
        XCTAssertEqual(CustomAccents.normalize("3a7bd5"), "#3A7BD5")
        XCTAssertEqual(CustomAccents.normalize(" #abc "), "#AABBCC")
        XCTAssertNil(CustomAccents.normalize("blue"))
        XCTAssertNil(CustomAccents.normalize("#12345"))
        XCTAssertNil(CustomAccents.normalize(nil))
    }

    func testSwatchNamesAreNeverCustom() {
        for name in Themes.accentNames("honey") { XCTAssertFalse(CustomAccents.isCustom(name), name) }
        XCTAssertTrue(CustomAccents.isCustom("#112233"))
    }

    func testCleanDropsRepeatsAndKeepsNewest() {
        let many = (0..<12).map { String(format: "#0000%02X", $0) }
        let clean = CustomAccents.clean(["junk", "#abc", "#AABBCC"] + many)
        XCTAssertEqual(clean.count, CustomAccents.max)
        XCTAssertEqual(clean.last, "#00000B")
        XCTAssertFalse(clean.contains("junk"))
    }

    func testAddAndRemove() {
        var (list, added) = CustomAccents.add([], "#ff8800")
        XCTAssertEqual(added, "#FF8800")
        (list, added) = CustomAccents.add(list, "ff8800")
        XCTAssertEqual(list, ["#FF8800"])
        XCTAssertNil(CustomAccents.add(list, "nope").1)
        let (after, accent) = CustomAccents.remove(list, "#FF8800", current: "#ff8800")
        XCTAssertEqual(after, [])
        XCTAssertEqual(accent, "")
        XCTAssertEqual(CustomAccents.remove(list, "#FF8800", current: "Teal").1, "Teal")
    }

    func testAccentNamesEndWithYourColors() {
        let names = Themes.accentNames("honey", custom: ["#123456"])
        XCTAssertEqual(names.last, "#123456")
        XCTAssertEqual(Themes.effectiveAccent("honey", "#123456"), "#123456")
    }

    func testHSLRoundTrip() {
        for c in ["#3A7BD5", "#FF8800", "#0F766E", "#808080"] {
            let (h, s, l) = CustomAccents.toHSL(c)
            let back = CustomAccents.fromHSL(h, s, l)
            let (a, b) = (Themes.parse(c), Themes.parse(back))
            XCTAssertLessThanOrEqual(abs(a.r - b.r) + abs(a.g - b.g) + abs(a.b - b.b), 6, c)
        }
    }

    func testAnyColorStaysReadable() {
        for color in ["#FFFF00", "#F0F0F0", "#00FFFF", "#101010"] {
            for dark in [false, true] {
                let t = Themes.tokensFor("honey", dark: dark, accent: color)
                XCTAssertGreaterThanOrEqual(Themes.contrast(t["on_primary"]!, t["primary"]!), 4.5, "\(color) dark \(dark)")
                XCTAssertGreaterThanOrEqual(Themes.contrast(t["accent_text"]!, t["surface"]!), 4.5, "\(color) dark \(dark)")
            }
        }
    }

    func testAdjustNote() {
        XCTAssertEqual(CustomAccents.adjustNote("#123456", shades: ["accent": "#123456", "primary": "#123456"]),
                       "Used exactly as picked.")
        XCTAssertTrue(CustomAccents.adjustNote("#FFFF00", shades: ["accent": "#8A8A00", "primary": "#6B6B00"])
                      .hasPrefix("Made a little darker"))
    }
}
