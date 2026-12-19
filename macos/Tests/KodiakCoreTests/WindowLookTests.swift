import XCTest
@testable import KodiakCore

/// Window Style (Windows 0.9.78, Ted 2026-12-19, from Kodiak Snap): the same five styles as Windows, readable in every scheme and mode.
final class WindowLookTests: XCTestCase {
    func testSameStylesAsWindows() {
        XCTAssertEqual(WindowLooks.styles.map(\.name), ["Solid", "Gradient", "Glass", "Gradient Glass", "Liquid Glass"])
        XCTAssertEqual(AppSettings().windowStyle, "solid")
        XCTAssertEqual(WindowLooks.effective("gradient-glass", supporter: false), "gradient")
        XCTAssertEqual(WindowLooks.effective("liquid-glass", supporter: false), "solid")
        XCTAssertEqual(WindowLooks.effective("glass", supporter: true, glassAvailable: false), "solid")
        XCTAssertEqual(WindowLooks.effective("liquid-glass", supporter: true), "liquid-glass")
        XCTAssertEqual(WindowLooks.effective("nonsense", supporter: true), "solid")
    }

    func testEveryStyleKeepsTextReadable() {
        for scheme in Themes.schemeOrder {
            for (dark, medium) in [(false, false), (true, true), (true, false)] {
                let t = Themes.tokensFor(scheme, dark: dark, accent: "", systemAccentColor: nil, medium: medium, nightLight: 0)
                for style in WindowLooks.styles.map(\.key) {
                    let p = WindowLooks.paint(style, t)
                    let backdrops = WindowLooks.isGlass(style) ? (dark ? WindowLooks.darkBackdrops : WindowLooks.lightBackdrops) : ["#808080"]
                    var fills = [p.window, p.sidebar, p.card].flatMap { $0.stops.map(\.color) }
                    if let light = p.pointerLight { fills.append(light) }
                    for fill in fills {
                        for b in backdrops {
                            let seen = Themes.over(fill, b)
                            for text in ["text", "muted"] {
                                XCTAssertGreaterThanOrEqual(Themes.contrast(t[text]!, seen), 4.5, "\(scheme) \(dark) \(medium) \(style) \(text) on \(fill) over \(b)")
                            }
                        }
                    }
                }
                XCTAssertEqual(WindowLooks.paint("liquid-glass", t).radiusCard, 30)
                XCTAssertEqual(WindowLooks.paint("solid", t).window.stops.first?.color, t["bg"])
            }
        }
    }
}
