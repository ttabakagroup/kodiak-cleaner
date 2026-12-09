import XCTest
@testable import KodiakCore

final class SettingsFilterTests: XCTestCase {
    private let entries: [SettingsFilter.Entry] = [
        .init(isCard: true, title: "Menu Bar", text: ""),
        .init(isCard: false, title: "Always Show the Menu Bar Icon", text: "Keep the icon in the menu bar."),
        .init(isCard: false, title: "Close to the Menu Bar", text: "Closing keeps it running."),
        .init(isCard: true, title: "Startup", text: ""),
        .init(isCard: false, title: "Show What's New After Updates", text: "Opens the list of changes."),
    ]

    func testOnlyMatchingSwitchesStayWithTheirCard() {
        XCTAssertEqual(SettingsFilter.shown("closing", page: "General", entries: entries), ["Menu Bar", "Close to the Menu Bar"])
        XCTAssertEqual(SettingsFilter.shown("new", page: "General", entries: entries), ["Startup", "Show What's New After Updates"])
    }

    func testACardThatMatchesKeepsEverything() {
        XCTAssertEqual(SettingsFilter.shown("menu bar", page: "General", entries: entries),
                       ["Menu Bar", "Always Show the Menu Bar Icon", "Close to the Menu Bar"])
    }

    func testNoWordsAPageNameOrNothingMatchingShowsTheWholePage() {
        XCTAssertNil(SettingsFilter.shown("  ", page: "General", entries: entries))
        XCTAssertNil(SettingsFilter.shown("general", page: "General", entries: entries))
        XCTAssertNil(SettingsFilter.shown("accent", page: "General", entries: entries))
    }
}
