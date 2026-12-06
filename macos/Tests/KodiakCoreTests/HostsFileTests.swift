import Foundation
import XCTest
@testable import KodiakCore

final class HostsFileTests: XCTestCase {
    let sample = """
    ##
    # Host Database
    ##
    127.0.0.1\tlocalhost
    255.255.255.255\tbroadcasthost
    ::1             localhost
    0.0.0.0 ads.example.com tracker.example.com # ad servers
    # 0.0.0.0 old.example.com
    192.168.1.20  nas.home
    # this is a note, not an entry

    """

    func testParse() {
        let e = HostsFile.parse(sample)
        XCTAssertEqual(e.map(\.hosts), ["localhost", "broadcasthost", "localhost", "ads.example.com tracker.example.com", "old.example.com", "nas.home"])
        XCTAssertTrue(e[0].isSystem && e[1].isSystem && e[2].isSystem)
        XCTAssertEqual(e[0].what, "This Mac")
        XCTAssertEqual(e[3].what, "Blocked")
        XCTAssertEqual(e[3].comment, "ad servers")
        XCTAssertFalse(e[4].isOn)
        XCTAssertEqual(e[5].what, "Goes to 192.168.1.20")
    }

    func testChangesKeepOtherLines() {
        let e = HostsFile.parse(sample)
        let off = HostsFile.setOn(sample, [e[3], e[0]], false)
        XCTAssertTrue(off.contains("# 0.0.0.0 ads.example.com"))
        XCTAssertTrue(off.contains("\n127.0.0.1\tlocalhost"))
        XCTAssertTrue(off.contains("# Host Database"))
        let on = HostsFile.setOn(sample, [e[4]], true)
        XCTAssertTrue(on.contains("\n0.0.0.0 old.example.com"))
        let gone = HostsFile.remove(sample, [e[5], e[0]])
        XCTAssertFalse(gone.contains("nas.home"))
        XCTAssertEqual(HostsFile.lines(gone).count, HostsFile.lines(sample).count - 1)
        XCTAssertTrue(HostsFile.add(sample, address: "0.0.0.0", hosts: "a.com, b.com", comment: "mine").hasSuffix("0.0.0.0\ta.com b.com\t# mine\n"))
        XCTAssertEqual(HostsFile.add("x", address: "1.2.3.4", hosts: "n"), "x\n1.2.3.4\tn\n")
    }

    func testProblems() {
        XCTAssertEqual(HostsFile.problem(address: "0.0.0.0", hosts: "ads.example.com"), "")
        XCTAssertTrue(HostsFile.problem(address: "300.1.1.1", hosts: "a.com").contains("address"))
        XCTAssertTrue(HostsFile.problem(address: "::1", hosts: " ").contains("at least one name"))
        XCTAssertEqual(HostsFile.fileProblem(sample), "")
        XCTAssertEqual(HostsFile.fileProblem("127.0.0.1 localhost\nrm -rf /\n"), "Line 2 isn't an address followed by names.")
        XCTAssertTrue(HostsFile.commands(staged: "/tmp/it's").first!.contains("'/tmp/it'\\''s'"))
    }

    func testBackupsKeepNewest() throws {
        let folder = NSTemporaryDirectory() + "hosts-\(UUID().uuidString)"
        defer { try? FileManager.default.removeItem(atPath: folder) }
        for i in 0..<(HostsFile.keepBackups + 3) {
            try HostsFile.backup("v\(i)", folder: folder, now: Date(timeIntervalSince1970: 1_700_000_000 + Double(i)))
        }
        XCTAssertEqual(HostsFile.backups(folder: folder).count, HostsFile.keepBackups)
    }
}
