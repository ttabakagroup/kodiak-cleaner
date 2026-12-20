import Foundation
@testable import KodiakCore
import XCTest

/// Guard My Choices and Kodiak Lock (Ted 2026-12-20, as Windows 0.9.78's GuardsTests and Linux 0.8.52's test_guards.py).
final class GuardsTests: XCTestCase {
    func testGuardsAToZAndSaved() {
        let titles = ChoiceGuards.all.map(\.title)
        XCTAssertEqual(titles, ["Browser Guard", "Hosts File Guard", "Privacy Guard"])
        XCTAssertEqual(ChoiceGuards.clean(["Privacy", "nonsense", "browser"]), ["browser", "privacy"])
        XCTAssertEqual(ChoiceGuards.joinNames([]), "")
        XCTAssertEqual(ChoiceGuards.joinNames(["a"]), "a")
        XCTAssertEqual(ChoiceGuards.joinNames(["a", "b", "c"]), "a, b and c")
        let state = ["a": false, "b": true]
        XCTAssertEqual(ChoiceGuards.turnedBack(["a", "b", "c"]) { state[$0] }, ["a"])
    }

    func testStateRoundTrip() throws {
        let folder = NSTemporaryDirectory() + "guards-\(UUID().uuidString)"
        defer { try? FileManager.default.removeItem(atPath: folder) }
        let file = folder + "/Guards/guards.json"
        XCTAssertNil(GuardState.load(from: file).privacy)
        GuardState.recordPrivacy("save-new-documents-on-this-mac", on: true, file: file)
        GuardState.recordPrivacy("turn-off-personalized-ads", on: true, file: file)
        GuardState.recordPrivacy("save-new-documents-on-this-mac", on: false, file: file)
        GuardState.recordHosts("127.0.0.1 localhost\n", file: file)
        let state = GuardState.load(from: file)
        XCTAssertEqual(state.privacy, ["turn-off-personalized-ads"])
        XCTAssertEqual(state.hosts, "127.0.0.1 localhost\n")
    }

    func testHostsOnlyActiveLinesCount() {
        XCTAssertFalse(HostsGuard.compare("127.0.0.1 localhost\n# note\n0.0.0.0   ads.example.com\n",
                                          "127.0.0.1\tlocalhost   # still\n\n0.0.0.0 ads.example.com\n# new\n").any)
        let change = HostsGuard.compare("127.0.0.1 localhost\n0.0.0.0 ads.example.com\n", "127.0.0.1 localhost\n10.0.0.5 bank.example.com\n")
        XCTAssertEqual(change.added, ["10.0.0.5 bank.example.com"])
        XCTAssertEqual(change.removed, ["0.0.0.0 ads.example.com"])
        XCTAssertTrue(change.describe().contains("Added:\n  10.0.0.5 bank.example.com"))
        let many = HostsGuard.compare("", (0..<12).map { "0.0.0.0 s\($0).example" }.joined(separator: "\n"))
        XCTAssertTrue(many.describe().contains("and 4 more"))
    }

    func testBrowserPages() {
        let prefs = #"{"homepage":"https://home.example/","session":{"restore_on_startup":4,"startup_urls":["https://a.example/","https://b.example/"]},"default_search_provider_data":{"template_url_data":{"short_name":"Finder","url":"https://find.example/?q={searchTerms}"}}}"#
        let pages = BrowserGuard.chromiumPages(browser: "Chrome", profile: "Person 1", json: Data(prefs.utf8))
        XCTAssertEqual(pages.map(\.what), ["Home Page", "Start Pages", "Search Engine"])
        XCTAssertEqual(pages.map(\.value), ["https://home.example/", "https://a.example/, https://b.example/", "Finder (find.example)"])
        XCTAssertEqual(BrowserGuard.chromiumPages(browser: "Chrome", profile: "P", json: Data("nope".utf8)), [])
        XCTAssertEqual(BrowserGuard.firefoxHomePage(#"user_pref("browser.startup.homepage", "https://one.example/|https://two.example/");"#),
                       "https://one.example/, https://two.example/")
        XCTAssertNil(BrowserGuard.firefoxHomePage(#"user_pref("other", 1);"#))
    }

    func testBrowserCompareOnlyKnownProfiles() {
        func ext(_ browser: String, _ profile: String, _ id: String, _ name: String) -> BrowserExtension {
            BrowserExtension(extensionID: id, name: name, browser: browser, profile: profile, version: "1", state: "On", folder: "/x",
                             description: "", icon: "", family: "chromium")
        }
        let found = [ext("Chrome", "Person 1", "aaa", "Old"), ext("Chrome", "Person 1", "bbb", "Sneaky Toolbar"), ext("Brave", "Default", "ccc", "New Browser")]
        let change = BrowserGuard.compare(seenExtensions: ["Chrome|Person 1|aaa"], seenPages: ["Chrome|Person 1|Home Page": "https://home.example/"],
                                          extensions: found, pages: [BrowserPage(browser: "Chrome", profile: "Person 1", what: "Home Page", value: "https://bad.example/")])
        XCTAssertEqual(change.lines(), ["New extension in Chrome (Person 1): Sneaky Toolbar",
                                        "Chrome (Person 1) home page changed from https://home.example/ to https://bad.example/"])
    }

    func testLockTools() {
        XCTAssertEqual(KodiakLock.tools.map(\.title), ["Drive Wiper", "File Shredder", "Privacy Switches", "Programs", "Settings", "Startup"])
        XCTAssertEqual(KodiakLock.read(nil), ["wiper", "shredder", "programs", "settings"])
        XCTAssertEqual(KodiakLock.read([]), [])
        XCTAssertEqual(KodiakLock.read(["startup", "WIPER", "nonsense"]), ["wiper", "startup"])
        XCTAssertEqual(KodiakLock.title("hosts"), "Privacy Switches")
        XCTAssertEqual(KodiakLock.problem("12", again: "12"), "Use at least 4 characters.")
        XCTAssertNil(KodiakLock.problem("4821", again: "4821"))
    }

    func testHashMatchesWindowsAndLinux() {
        // PBKDF2-HMAC-SHA256 of "4821", salt 0...15, 10,000 rounds, as Windows' Rfc2898DeriveBytes and Python's hashlib make it.
        XCTAssertTrue(KodiakLock.verify("4821", stored: "pbkdf2-sha256$10000$AAECAwQFBgcICQoLDA0ODw==$ai3UbCeDBT5nKdEHXGutZKoXwZELT3vm4xIneno6vN8="))
        let stored = KodiakLock.hash("4821", iterations: 20_000)
        XCTAssertTrue(stored.hasPrefix("pbkdf2-sha256$20000$"))
        XCTAssertTrue(KodiakLock.verify("4821", stored: stored))
        XCTAssertFalse(KodiakLock.verify("4822", stored: stored))
        XCTAssertFalse(KodiakLock.verify("4821", stored: "pbkdf2-sha256$100$abc$def"))
        XCTAssertFalse(KodiakLock.verify("4821", stored: ""))
        XCTAssertEqual(KodiakLock.iterations, 210_000)
    }

    func testCoversOpenWaitAndCommandLine() {
        XCTAssertTrue(KodiakLock.covers(on: true, hash: "h", locked: ["privacyswitches"], key: "hosts"))
        XCTAssertFalse(KodiakLock.covers(on: true, hash: "", locked: ["wiper"], key: "wiper"))
        XCTAssertFalse(KodiakLock.covers(on: false, hash: "h", locked: ["wiper"], key: "wiper"))
        let at = Date(timeIntervalSince1970: 1000)
        XCTAssertTrue(KodiakLock.stillOpen(at, relockMinutes: 5, now: at.addingTimeInterval(299)))
        XCTAssertFalse(KodiakLock.stillOpen(at, relockMinutes: 5, now: at.addingTimeInterval(300)))
        XCTAssertTrue(KodiakLock.stillOpen(at, relockMinutes: -1, now: at.addingTimeInterval(1e9)))
        XCTAssertFalse(KodiakLock.stillOpen(nil, relockMinutes: 5, now: at))
        XCTAssertEqual([4, 5, 6, 7, 20].map(KodiakLock.waitAfter), [0, 30, 60, 120, 300])
        XCTAssertTrue(KodiakLock.cliRefused("hosts", words: ["block", "x.example"], on: true, hash: "h", locked: ["privacyswitches"]))
        XCTAssertFalse(KodiakLock.cliRefused("hosts", words: ["list"], on: true, hash: "h", locked: ["privacyswitches"]))
        XCTAssertFalse(KodiakLock.cliRefused("shredder", words: ["/tmp/x"], on: true, hash: "h", locked: ["shredder"]))
    }

    func testUseDefaultsKeepsTheLock() throws {
        var s = AppSettings()
        s.lockOn = true
        s.lockHash = "pbkdf2-sha256$1$a$b"
        s.lockTools = ["wiper"]
        s.guardMyChoices = false
        let fresh = s.reset()
        XCTAssertTrue(fresh.lockOn)
        XCTAssertEqual(fresh.lockTools, ["wiper"])
        XCTAssertTrue(fresh.guardMyChoices)
        let old = try JSONDecoder().decode(AppSettings.self, from: Data("{}".utf8))
        XCTAssertFalse(old.lockOn)
        XCTAssertNil(old.lockTools)
        XCTAssertEqual(old.lockRelock, 5)
    }
}
