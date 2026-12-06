import XCTest
@testable import KodiakCore

final class ProgramsTests: XCTestCase {
    var root = ""
    var savedHome = ""

    override func setUp() {
        savedHome = Paths.home
        root = Paths.real(NSTemporaryDirectory()) + "/kc-programs-\(UUID().uuidString)"
        try? FileManager.default.createDirectory(atPath: root, withIntermediateDirectories: true)
        Paths.home = root
    }

    override func tearDown() {
        Paths.home = savedHome
        try? FileManager.default.removeItem(atPath: root)
    }

    func makeApp(_ name: String, id: String, version: String = "1.0", store: Bool = false) -> String {
        let path = root + "/Applications/\(name).app"
        try? FileManager.default.createDirectory(atPath: path + "/Contents", withIntermediateDirectories: true)
        let plist: [String: Any] = ["CFBundleIdentifier": id, "CFBundleShortVersionString": version, "CFBundleName": String(name.prefix(15))]
        let data = try! PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0)
        FileManager.default.createFile(atPath: path + "/Contents/Info.plist", contents: data)
        if store {
            try? FileManager.default.createDirectory(atPath: path + "/Contents/_MASReceipt", withIntermediateDirectories: true)
            FileManager.default.createFile(atPath: path + "/Contents/_MASReceipt/receipt", contents: Data([1]))
        }
        return path
    }

    func touch(_ rel: String, _ bytes: Int = 10) {
        let path = root + "/" + rel
        try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        FileManager.default.createFile(atPath: path, contents: Data(repeating: 1, count: bytes))
    }

    func testScanReadsInfoAndSortsAToZ() {
        _ = makeApp("Zebra Paint Studio Pro", id: "com.example.zebra", version: "3.2")
        _ = makeApp("apple notes", id: "com.apple.notes")
        _ = makeApp("Bear", id: "net.shinyfrog.bear", store: true)
        FileManager.default.createFile(atPath: root + "/Applications/readme.txt", contents: nil)
        let apps = Programs.scan(folders: [root + "/Applications"])
        XCTAssertEqual(apps.map(\.name), ["apple notes", "Bear", "Zebra Paint Studio Pro"])
        XCTAssertEqual(apps[2].version, "3.2")
        XCTAssertEqual(apps.map(\.source), ["Apple", "App Store", "Downloaded"])
        XCTAssertFalse(apps[0].canRemove)
        XCTAssertTrue(apps[1].canRemove)
    }

    func testLeftoversSkipWhatOtherAppsUse() {
        let gone = Programs.read(makeApp("Bear", id: "net.shinyfrog.bear"))!
        let stays = Programs.read(makeApp("Bear Helper", id: "net.shinyfrog.helper"))!
        touch("Library/Containers/net.shinyfrog.bear/Data/notes.db", 500)
        touch("Library/Preferences/net.shinyfrog.bear.plist")
        touch("Library/Caches/net.shinyfrog.helper/cache.bin")
        touch("Library/Application Support/Bear/state.json")
        let found = Programs.leftovers(removed: [gone], remaining: [stays])
        XCTAssertEqual(found.map { $0.path.replacingOccurrences(of: root + "/Library/", with: "") },
                       ["Application Support/Bear", "Containers/net.shinyfrog.bear", "Preferences/net.shinyfrog.bear.plist"])
        XCTAssertEqual(found.first { $0.path.hasSuffix("Containers/net.shinyfrog.bear") }?.size, 500)
        // Apple's apps leave nothing to offer.
        XCTAssertTrue(Programs.leftovers(removed: [MacApp(name: "Notes", path: "/System/Applications/Notes.app",
                                                          bundleID: "com.apple.Notes", version: "", installed: 0, fromAppStore: false)],
                                         remaining: []).isEmpty)
    }

    func testHistoryAndPutBack() {
        try? FileManager.default.createDirectory(atPath: root + "/Library/Application Support/Kodiak Cleaner", withIntermediateDirectories: true)
        let app = Programs.read(makeApp("Bear", id: "net.shinyfrog.bear"))!
        let trashed = root + "/.Trash/Bear.app"
        try? FileManager.default.createDirectory(atPath: root + "/.Trash", withIntermediateDirectories: true)
        try? FileManager.default.moveItem(atPath: app.path, toPath: trashed)
        Programs.record(app, trashedAt: trashed)
        let entry = Programs.history().first!
        XCTAssertEqual(entry.name, "Bear")
        XCTAssertNil(Programs.putBack(entry))
        XCTAssertTrue(FileManager.default.fileExists(atPath: app.path))
        XCTAssertTrue(Programs.history().first!.restored)
        XCTAssertNotNil(Programs.putBack(entry))   // already back: an app is there now
    }
}
