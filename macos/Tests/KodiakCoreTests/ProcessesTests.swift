import XCTest
@testable import KodiakCore

final class ProcessesTests: XCTestCase {
    let sample = """
        1     0    0 root        0.0  12000   0   1:02.50 /sbin/launchd
      410     1  501 ted        12.5 512000   0 125:00.00 /Applications/Safari.app/Contents/MacOS/Safari
      411   410  501 ted         3.0 256000   0   0:03.25 /System/Library/Frameworks/WebKit.framework/Versions/A/XPCServices/com.apple.WebKit.WebContent.xpc/Contents/MacOS/com.apple.WebKit.WebContent
      500     1  501 ted         0.0   2048  10   0:00.00 /Applications/My Tool.app/Contents/MacOS/Helper Thing
      600     1    0 root        1.0   4096   0 1-02:00:00 /usr/sbin/sshd
    garbage line
    """

    func testParse() {
        let list = Processes.parse(sample)
        XCTAssertEqual(list.map(\.pid), [1, 410, 411, 500, 600])
        let safari = list[1]
        XCTAssertEqual(safari.name, "Safari")
        XCTAssertEqual(safari.appPath, "/Applications/Safari.app")
        XCTAssertEqual(safari.memory, 512000 * 1024)
        XCTAssertEqual(safari.cpu, 12.5)
        XCTAssertEqual(list[3].name, "My Tool (Helper Thing)")
        XCTAssertEqual(list[3].nice, 10)
        XCTAssertEqual(list[4].name, "sshd")
        XCTAssertNil(list[4].appPath)
        XCTAssertEqual(list[0].cpuSeconds, 62.5)
        XCTAssertEqual(list[1].cpuSeconds, 7500)
        XCTAssertEqual(list[4].cpuSeconds, 93600)
    }

    func testWhyNotEnd() {
        let list = Processes.parse(sample)
        XCTAssertNil(Processes.whyNotEnd(list[1], myUID: 501, myPID: 9999))
        XCTAssertNotNil(Processes.whyNotEnd(list[1], myUID: 501, myPID: 410))
        XCTAssertNotNil(Processes.whyNotEnd(list[0], myUID: 501, myPID: 9999))
        XCTAssertTrue(Processes.whyNotEnd(list[4], myUID: 501, myPID: 9999)?.contains("root") ?? false)
    }

    func testSortAndSearch() {
        let list = Processes.parse(sample)
        XCTAssertEqual(Processes.sorted(list, by: "cpu").first?.pid, 410)
        XCTAssertEqual(Processes.sorted(list, by: "memory").first?.pid, 410)
        XCTAssertEqual(Processes.sorted(list, by: "name").first?.name, "com.apple.WebKit.WebContent")
        XCTAssertEqual(list.filter { Processes.matches($0, "safari") }.count, 1)
        XCTAssertEqual(list.filter { Processes.matches($0, "root") }.count, 2)
    }

    func testVMStat() {
        let text = """
        Mach Virtual Memory Statistics: (page size of 16384 bytes)
        Pages free:                               10000.
        Pages active:                            100.
        Pages wired down:                         50.
        Pages occupied by compressor:             10.
        """
        XCTAssertEqual(Processes.parseVMStat(text), 160 * 16384)
    }

    func testPriorityLabels() {
        XCTAssertEqual([0, 10, 20, -5].map { Processes.priorityLabel(Int32($0)) }, ["Normal", "Below Normal", "Low", "High"])
    }
}
