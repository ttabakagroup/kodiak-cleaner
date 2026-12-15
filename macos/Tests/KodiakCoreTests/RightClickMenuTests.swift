import Foundation
import XCTest
@testable import KodiakCore

final class RightClickMenuTests: XCTestCase {
    func testParseExtensions() {
        let text = """
        +    com.dropbox.sync(1.0)\tA-B\t2026-01-01\t/Applications/Dropbox.app/Contents/PlugIns/Garcon.appex
        -    com.example.badges(2.1)\tC-D\t2026-01-01\t/Applications/Badges.app/Contents/PlugIns/Badges.appex
        +    com.apple.finder.thing(1)\tE\t2026\t/System/Library/Thing.appex
        =    com.example.locked(1)\tF\t2026\t/Applications/Locked.app/Contents/PlugIns/Locked.appex
        nonsense; rm -rf
        """
        let found = RightClickMenu.parseExtensions(text)
        XCTAssertEqual(found.map(\.key), ["com.dropbox.sync", "com.example.badges", "com.apple.finder.thing", "com.example.locked"])
        XCTAssertEqual(found[0].name, "Dropbox: Garcon")
        XCTAssertTrue(found[0].on && found[0].canChange)
        XCTAssertFalse(found[1].on)
        XCTAssertEqual(found[1].name, "Badges")
        XCTAssertFalse(found[2].canChange)
        XCTAssertFalse(found[3].canChange)
    }

    func testRealNamesAndEntryNames() {
        let text = "+    com.dropbox.sync(1.0)\tA-B\t2026-01-01\t/Applications/Dropbox.app/Contents/PlugIns/Garcon.appex"
        let found = RightClickMenu.parseExtensions(text, named: { $0.hasSuffix("Garcon.appex") ? "Dropbox Finder Integration" : nil })
        XCTAssertEqual(found[0].name, "Dropbox: Dropbox Finder Integration")
        XCTAssertEqual(found[0].entryName, "com.dropbox.sync")
        let same = RightClickMenu.parseExtensions(text, named: { _ in "Dropbox" })
        XCTAssertEqual(same[0].name, "Dropbox")
        let svc = RightClickMenu.Entry(id: "svc:/u/Library/Services/Resize.workflow", name: "Resize Images", kind: .service,
                                       key: "/u/Library/Services/Resize.workflow", from: "You", on: true, canChange: true)
        XCTAssertEqual(svc.entryName, "Resize.workflow")
        XCTAssertEqual(RightClickMenu.shownName(["NSServices": [["NSMenuItem": ["default": "Resize Images"]]], "CFBundleName": "x"]), "Resize Images")
        XCTAssertEqual(RightClickMenu.shownName(["CFBundleDisplayName": " Sync ", "CFBundleName": "x"]), "Sync")
        XCTAssertNil(RightClickMenu.shownName(["CFBundleName": "  "]))
    }

    func testExtensionOnOffUsesPluginkit() {
        final class Box: @unchecked Sendable { var args: [String] = [] }
        let box = Box()
        let e = RightClickMenu.Entry(id: "ext:x", name: "X", kind: .extensionItem, key: "com.example.x", from: "X", on: true, canChange: true)
        XCTAssertEqual(RightClickMenu.set(e, on: false, run: { box.args = $0; return (true, "") }), "")
        XCTAssertEqual(box.args, ["-e", "ignore", "-i", "com.example.x"])
        var bad = e
        bad.key = "com.x; rm"
        XCTAssertFalse(RightClickMenu.set(bad, on: false, run: { _ in (true, "") }).isEmpty)
    }

    func testServicesMoveToBackupsAndBack() throws {
        let root = NSTemporaryDirectory() + "rc-\(UUID().uuidString)"
        let home = root + "/home", backups = root + "/backups"
        let fm = FileManager.default
        try fm.createDirectory(atPath: home + "/Library/Services/Resize.workflow", withIntermediateDirectories: true)
        var list = RightClickMenu.services(home: home, backupsFolder: backups).filter { $0.from == "You" }
        XCTAssertEqual(list.map(\.name), ["Resize"])
        XCTAssertEqual(RightClickMenu.set(list[0], on: false, home: home, backupsFolder: backups), "")
        XCTAssertFalse(fm.fileExists(atPath: home + "/Library/Services/Resize.workflow"))
        list = RightClickMenu.services(home: home, backupsFolder: backups).filter { $0.from == "You" }
        XCTAssertEqual(list.map(\.on), [false])
        XCTAssertEqual(RightClickMenu.set(list[0], on: true, home: home, backupsFolder: backups), "")
        XCTAssertTrue(fm.fileExists(atPath: home + "/Library/Services/Resize.workflow"))
        let outside = RightClickMenu.Entry(id: "s", name: "S", kind: .service, key: "/etc/passwd", from: "You", on: true, canChange: true)
        XCTAssertFalse(RightClickMenu.set(outside, on: false, home: home, backupsFolder: backups).isEmpty)
    }
}
