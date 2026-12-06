import XCTest
@testable import KodiakCore

/// The same cases as the Linux edition's tests/test_extensions.py, with Mac browser folders.
final class ExtensionsTests: XCTestCase {
    var root = ""
    var savedHome = ""
    let png = Data([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A] + [UInt8](repeating: 0, count: 32))

    override func setUp() {
        savedHome = Paths.home
        root = Paths.real(NSTemporaryDirectory()) + "/kc-ext-\(UUID().uuidString)"
        try? FileManager.default.createDirectory(atPath: root, withIntermediateDirectories: true)
        Paths.home = root
    }

    override func tearDown() {
        Paths.home = savedHome
        try? FileManager.default.removeItem(atPath: root)
    }

    func write(_ rel: String, _ value: Any) {
        let path = root + "/" + rel
        try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        let data: Data
        if let d = value as? Data { data = d }
        else if let s = value as? String { data = Data(s.utf8) }
        else { data = try! JSONSerialization.data(withJSONObject: value) }
        FileManager.default.createFile(atPath: path, contents: data)
    }

    func chromeExt(_ profile: String, _ id: String, _ version: String, _ manifest: [String: Any], locales: [String: Any] = [:]) {
        let base = "\(profile)/Extensions/\(id)/\(version)"
        write(base + "/manifest.json", manifest)
        for (locale, messages) in locales { write("\(base)/_locales/\(locale)/messages.json", messages) }
    }

    let chrome = "Library/Application Support/Google/Chrome/Default"

    func setUpChrome() {
        chromeExt(chrome, "aaaa", "1.0.0_0", ["name": "__MSG_appName__", "version": "1.0.0", "default_locale": "en",
                                              "icons": ["16": "i16.png", "128": "i128.png"]],
                  locales: ["en": ["APPNAME": ["message": "uBlock Origin Lite"]]])
        write("\(chrome)/Extensions/aaaa/1.0.0_0/i16.png", png)
        write("\(chrome)/Extensions/aaaa/1.0.0_0/i128.png", png)
        chromeExt(chrome, "bbbb", "2.1_0", ["name": "Dark Reader", "version": "2.1"])
        chromeExt(chrome, "bbbb", "2.0_0", ["name": "Dark Reader Old", "version": "2.0"])
        chromeExt(chrome, "bbbb", "10.0_0", ["name": "Dark Reader", "version": "10.0"])
        chromeExt(chrome, "cccc", "1_0", ["name": "Built In", "version": "1"])
        chromeExt(chrome, "dddd", "1_0", ["name": "Some Theme", "version": "1", "theme": [String: Any]()])
        chromeExt(chrome, "eeee", "3_0", ["name": "Evil", "version": "3", "icons": ["128": "../../../../../../etc/x.png"]])
        write("\(chrome)/Preferences", ["extensions": ["settings": [
            "aaaa": ["state": 1], "bbbb": ["disable_reasons": [1]], "cccc": ["location": 5]]]])
        write("\(chrome)/Secure Preferences", ["extensions": ["settings": ["eeee": ["disable_reasons": 0]]]])
    }

    func testChromiumProfile() {
        setUpChrome()
        let found = Dictionary(uniqueKeysWithValues: Extensions.scan().map { ($0.extensionID, $0) })
        XCTAssertEqual(Set(found.keys), ["aaaa", "bbbb", "eeee"])   // built-in and theme skipped
        XCTAssertEqual(found["aaaa"]?.name, "uBlock Origin Lite")
        XCTAssertEqual(found["aaaa"]?.state, Extensions.on)
        XCTAssertTrue(found["aaaa"]?.icon.hasSuffix("i128.png") ?? false)
        XCTAssertEqual(found["bbbb"]?.version, "10.0")   // newest version folder, compared as numbers
        XCTAssertEqual(found["bbbb"]?.state, Extensions.off)
        XCTAssertEqual(found["eeee"]?.state, Extensions.on)
        XCTAssertEqual(found["eeee"]?.icon, "")   // paths outside the extension are ignored
        XCTAssertEqual(found["aaaa"]?.browser, "Google Chrome")
        XCTAssertEqual(found["aaaa"].map(Extensions.manageAddress), "chrome://extensions/?id=aaaa")
    }

    func testProfileNames() {
        let brave = "Library/Application Support/BraveSoftware/Brave-Browser"
        chromeExt("\(brave)/Profile 1", "zzzz", "1_0", ["name": "Work Tool", "version": "1"])
        chromeExt("\(brave)/Default", "yyyy", "1_0", ["name": "Home Tool", "version": "1"])
        write("\(brave)/Local State", ["profile": ["info_cache": ["Profile 1": ["name": "Work"], "Default": ["name": "Personal"]]]])
        let found = Extensions.scan()
        XCTAssertEqual(found.map { "\($0.browser)|\($0.profile)|\($0.name)" }, ["Brave|Personal|Home Tool", "Brave|Work|Work Tool"])
        XCTAssertEqual(found.first?.state, Extensions.unknown)
        XCTAssertTrue(Extensions.showsProfiles(found))
        XCTAssertEqual(found.first.map(Extensions.manageAddress), "brave://extensions/?id=yyyy")
    }

    func testOperaKeepsItsProfileInTheFolderItself() {
        chromeExt("Library/Application Support/com.operasoftware.Opera", "oooo", "1_0", ["name": "Opera Tool", "version": "1"])
        XCTAssertEqual(Extensions.scan().map(\.name), ["Opera Tool"])
    }

    func testFirefoxProfile() {
        let profiles = "Library/Application Support/Firefox/Profiles"
        let unpacked = root + "/\(profiles)/abc.default-release/extensions/unpacked@x"
        write("\(profiles)/abc.default-release/extensions/unpacked@x/img/icon_64.png", png)
        write("Library/Application Support/Firefox/profiles.ini",
              "[Profile0]\nName=default-release\nIsRelative=1\nPath=Profiles/abc.default-release\n")
        let addons: [[String: Any]] = [
            ["id": "unpacked@x", "type": "extension", "location": "app-profile", "version": "1.60", "active": true,
             "userDisabled": false, "path": unpacked, "icons": ["32": "img/icon_32.png", "64": "img/icon_64.png"],
             "defaultLocale": ["name": "uBlock Origin"]],
            ["id": "off@x", "type": "extension", "location": "app-profile", "version": "2", "active": false,
             "userDisabled": true, "defaultLocale": ["name": "Turned Off"]],
            ["id": "formautofill@mozilla.org", "type": "extension", "location": "app-builtin", "version": "1", "active": true],
            ["id": "pip@mozilla.org", "type": "extension", "location": "app-system-defaults", "active": true],
            ["id": "default-theme@mozilla.org", "type": "theme", "location": "app-builtin", "active": true],
            ["id": "fr@dictionaries", "type": "dictionary", "location": "app-profile", "active": true],
        ]
        write("\(profiles)/abc.default-release/extensions.json", ["addons": addons])
        let found = Dictionary(uniqueKeysWithValues: Extensions.scan().map { ($0.extensionID, $0) })
        XCTAssertEqual(Set(found.keys), ["unpacked@x", "off@x"])
        let ublock = found["unpacked@x"]!
        XCTAssertEqual([ublock.name, ublock.version, ublock.state, ublock.profile], ["uBlock Origin", "1.60", "On", "default-release"])
        XCTAssertTrue(ublock.icon.hasSuffix("img/icon_64.png"))
        XCTAssertEqual(found["off@x"]?.state, Extensions.off)
        XCTAssertEqual(Extensions.manageAddress(ublock), "about:addons")
        XCTAssertFalse(Extensions.showsProfiles(Array(found.values)))
    }

    func testSortedBrowserThenName() {
        chromeExt("Library/Application Support/Vivaldi/Default", "v1", "1_0", ["name": "alpha", "version": "1"])
        chromeExt("Library/Application Support/Chromium/Default", "c2", "1_0", ["name": "Zed", "version": "1"])
        chromeExt("Library/Application Support/Chromium/Default", "c1", "1_0", ["name": "beta", "version": "1"])
        XCTAssertEqual(Extensions.scan().map(\.name), ["beta", "Zed", "alpha"])
    }

    func testBrokenFilesDontFail() {
        write("Library/Application Support/Chromium/Default/Preferences", "{not json")
        write("Library/Application Support/Chromium/Default/Extensions/q/1_0/manifest.json", "[]")
        write("Library/Application Support/Firefox/Profiles/x.default/extensions.json", "garbage")
        XCTAssertEqual(Extensions.scan(), [])
    }

    func testSearch() {
        setUpChrome()
        let all = Extensions.scan()
        XCTAssertEqual(all.filter { Extensions.matches($0, "dark") }.map(\.extensionID), ["bbbb"])
        XCTAssertEqual(all.filter { Extensions.matches($0, "chrome") }.count, 3)
        XCTAssertEqual(all.filter { Extensions.matches($0, " ") }.count, 3)
    }
}
