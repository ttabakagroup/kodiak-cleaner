import XCTest
@testable import KodiakCore

final class UpdateHistoryTests: XCTestCase {
    func plist() -> Data {
        let items: [[String: Any]] = [
            ["date": Date(timeIntervalSince1970: 1_700_000_000), "displayName": "macOS Tahoe 26.1", "displayVersion": "26.1", "processName": "softwareupdated", "packageIdentifiers": ["com.apple.pkg.x"]],
            ["date": Date(timeIntervalSince1970: 1_700_100_000), "displayName": "Pages", "displayVersion": "14.2", "processName": "appstoreagent"],
            ["date": Date(timeIntervalSince1970: 1_699_000_000), "displayName": "=Odd, Tool", "displayVersion": "1.0", "processName": "Installer"],
            ["displayName": "No Date"],
        ]
        return try! PropertyListSerialization.data(fromPropertyList: items, format: .xml, options: 0)
    }

    func testParseNewestFirst() {
        let found = UpdateHistory.parse(plist())
        XCTAssertEqual(found.map(\.name), ["Pages", "macOS Tahoe 26.1", "=Odd, Tool"])
        XCTAssertEqual(found.map(\.source), ["App Store", "macOS Update", "Installer"])
        XCTAssertEqual(found[1].packages, ["com.apple.pkg.x"])
        XCTAssertEqual(UpdateHistory.parse(Data("junk".utf8)), [])
    }

    func testFilterAndCSV() {
        let found = UpdateHistory.parse(plist())
        XCTAssertEqual(found.filter { UpdateHistory.matches($0, query: "tahoe") }.count, 1)
        XCTAssertEqual(found.filter { UpdateHistory.matches($0, query: "", source: "App Store") }.map(\.name), ["Pages"])
        XCTAssertEqual(found.filter { UpdateHistory.matches($0, query: "", since: Date(timeIntervalSince1970: 1_700_050_000)) }.count, 1)
        let csv = UpdateHistory.csv(found)
        XCTAssertTrue(csv.hasPrefix("When,Name,Version,Source\n"))
        XCTAssertTrue(csv.contains("\"'=Odd, Tool\""))
    }
}
