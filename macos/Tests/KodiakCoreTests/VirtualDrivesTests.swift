import Foundation
import XCTest
@testable import KodiakCore

final class VirtualDrivesTests: XCTestCase {
    func testParseInfo() throws {
        let info: [String: Any] = ["images": [[
            "image-path": "/Users/you/Downloads/Installer.dmg", "image-type": "UDIF read-only compressed (zlib)",
            "system-entities": [["dev-entry": "/dev/disk5", "content-hint": "GUID_partition_scheme"],
                                ["dev-entry": "/dev/disk5s1", "mount-point": "/Volumes/Installer"]]]]]
        let data = try PropertyListSerialization.data(fromPropertyList: info, format: .xml, options: 0)
        let found = VirtualDrives.parseInfo(data)
        XCTAssertEqual(found.first?.device, "/dev/disk5")
        XCTAssertEqual(found.first?.mountPoints, ["/Volumes/Installer"])
        XCTAssertEqual(found.first?.name, "Installer.dmg")
    }

    func testOpenReadOnlyAndEjectChecksDevice() {
        final class Box: @unchecked Sendable { var args: [[String]] = [] }
        let box = Box()
        let run: VirtualDrives.Runner = { box.args.append($0); return (0, Data()) }
        XCTAssertEqual(VirtualDrives.open("/x/a.iso", run: run), "")
        XCTAssertEqual(box.args.last, ["attach", "-readonly", "-noverify", "--", "/x/a.iso"])
        XCTAssertFalse(VirtualDrives.open("/x/notes.txt", run: run).isEmpty)
        XCTAssertEqual(VirtualDrives.eject(.init(device: "/dev/disk5", image: "/a.iso", mountPoints: [], kind: ""), run: run), "")
        XCTAssertFalse(VirtualDrives.eject(.init(device: "/dev/disk0s1; rm", image: "", mountPoints: [], kind: ""), run: run).isEmpty)
    }
}
