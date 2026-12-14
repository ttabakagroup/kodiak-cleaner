import XCTest
@testable import KodiakCore

/// Settings search sections and related words (as the Windows edition's SettingsFinderTests).
final class SettingsSearchTests: XCTestCase {
    private typealias E = SettingsSearch.Entry
    private let dark = E(page: "appearance", pageTitle: "Appearance", card: "Light or Dark", title: "Light or Dark",
                         text: "Follow macOS, or always light or dark.")
    private let menu = E(page: "general", pageTitle: "General", card: "Menu Bar", title: "Close to the Menu Bar",
                         text: "Closing the window keeps Kodiak Cleaner running.")
    private let size = E(page: "appearance", pageTitle: "Appearance", card: "Text Size", title: "Text Size",
                         text: "Makes every word bigger or smaller.")
    private let every = E(page: "general", pageTitle: "General", card: "Reports", title: "Keep Reports For",
                          text: "Older ones are deleted every time Kodiak Cleaner starts, after each cleaning and at night when it is open long enough.")
    private var all: [E] { [dark, menu, size, every] }

    func testExactFirstAndRelatedWordsFindSimilar() {
        XCTAssertEqual(SettingsSearch.find("dark", entries: all).matches, [dark])
        let r = SettingsSearch.find("night", entries: all)
        XCTAssertFalse(r.matches.contains(dark))
        XCTAssertTrue(r.similar.contains(dark))
        XCTAssertEqual(SettingsSearch.find("notification area", entries: all).similar, [menu])
        XCTAssertFalse(SettingsSearch.related("notification area").contains("notify"))
        XCTAssertEqual(SettingsSearch.find("zoom", entries: all).similar, [size])
    }

    func testRelatedWordsInLongHelpDontCount() {
        XCTAssertFalse(SettingsSearch.find("hourly", entries: all).similar.contains(every))
    }

    func testCardsWithoutSettingsAreSimilarByNameOnly() {
        let free = E(page: "supporter", pageTitle: "Supporter", card: "Free", title: "Free", text: "Every theme in light and dark.", helpOnly: true)
        XCTAssertFalse(SettingsSearch.find("night mode", entries: [dark, free]).similar.contains(free))
        XCTAssertTrue(SettingsSearch.find("dark", entries: [dark, free]).matches.contains(free))
    }

    func testExactTermsOnly() {
        XCTAssertEqual(SettingsSearch.find("night", entries: all, showSimilar: false).similar, [])
    }

    func testRecentAndMostChanged() {
        let recent = [size.key]
        let changed = [dark.key: 3, menu.key: 1]
        var r = SettingsSearch.find("", entries: all, recent: recent, changed: changed)
        XCTAssertEqual(r.recent, [size])
        XCTAssertEqual(r.mostChanged, [dark])   // once isn't often
        XCTAssertEqual(r.matches, [])
        r = SettingsSearch.find("dark", entries: all, recent: recent, changed: changed)
        XCTAssertEqual(r.recent, [])
        XCTAssertEqual(r.mostChanged, [dark])
        XCTAssertEqual(r.matches, [])           // one section only
        XCTAssertTrue(SettingsSearch.find("", entries: all, recent: recent, changed: changed, showRecent: false, showMostChanged: false).isEmpty)
    }

    func testRecentShowsOnlyTheTwoNewest() {
        XCTAssertEqual(SettingsSearch.recentMax, 2)
        let recent = [dark.key, menu.key, size.key].reduce([String]()) { SettingsSearch.addRecent($0, $1) }
        XCTAssertEqual(recent, [size.key, menu.key])
        XCTAssertEqual(SettingsSearch.find("", entries: all, recent: [size.key, menu.key, dark.key]).recent, [size, menu])
    }

    func testUsage() {
        XCTAssertEqual(SettingsSearch.addRecent(["a|b", "c|d"], "c|d"), ["c|d", "a|b"])
        XCTAssertEqual(SettingsSearch.noteChanged(["a|b": 1], "a|b"), ["a|b": 2])
    }

    func testPageShowsSimilarSettingsButARelatedCardTitleKeepsNothing() {
        let entries: [SettingsFilter.Entry] = [
            .init(isCard: true, title: "Window", text: ""),
            .init(isCard: false, title: "Close to the Menu Bar", text: "Keeps running."),
            .init(isCard: false, title: "Remember the Window Size", text: ""),
            .init(isCard: true, title: "Light or Dark", text: ""),
        ]
        XCTAssertNil(SettingsFilter.shown("notification area", page: "General", entries: entries))
        XCTAssertEqual(SettingsFilter.shown("notification area", page: "General", entries: entries, related: true),
                       ["Window", "Close to the Menu Bar"])
        XCTAssertEqual(SettingsFilter.shown("night", page: "Appearance", entries: entries, related: true), ["Light or Dark"])
    }
}
