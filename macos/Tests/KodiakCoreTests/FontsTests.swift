import Foundation
import XCTest
@testable import KodiakCore

final class FontsTests: XCTestCase {
    private func tempHome() throws -> String {
        let home = (NSTemporaryDirectory() as NSString).appendingPathComponent("fonts-\(UUID().uuidString)")
        try FileManager.default.createDirectory(atPath: home + "/Library/Fonts/Sub", withIntermediateDirectories: true)
        return home
    }

    func testScanFindsOnlyFontFilesInYourFolder() throws {
        let home = try tempHome()
        defer { try? FileManager.default.removeItem(atPath: home) }
        try Data(repeating: 1, count: 10).write(to: URL(fileURLWithPath: home + "/Library/Fonts/Zeta.ttf"))
        try Data(repeating: 1, count: 20).write(to: URL(fileURLWithPath: home + "/Library/Fonts/Sub/alpha.OTF"))
        try Data("x".utf8).write(to: URL(fileURLWithPath: home + "/Library/Fonts/readme.txt"))
        let found = Fonts.scan(includeSystem: false, home: home)
        XCTAssertEqual(found.map(\.name), ["alpha", "Zeta"])
        XCTAssertEqual(found.first?.size, 20)
        XCTAssertTrue(found.allSatisfy { $0.removable && $0.owner == Fonts.you })
    }

    func testFoldersAddSystemOnlyWhenAsked() {
        XCTAssertEqual(Fonts.folders(includeSystem: false, home: "/Users/a").map(\.0), ["/Users/a/Library/Fonts"])
        XCTAssertEqual(Fonts.folders(includeSystem: true, home: "/Users/a").map(\.1), [Fonts.you, Fonts.everyone, Fonts.macOS])
    }

    func testMatchesDuplicatesAndWhyNot() {
        let a = FontFile(path: "/x/Inter.ttf", name: "Inter", size: 1, owner: Fonts.you)
        let b = FontFile(path: "/Library/Fonts/Inter.ttf", name: "inter", size: 1, owner: Fonts.everyone)
        let c = FontFile(path: "/System/Library/Fonts/Helvetica.ttc", name: "Helvetica", size: 1, owner: Fonts.macOS)
        XCTAssertTrue(Fonts.matches(a, query: "int"))
        XCTAssertTrue(Fonts.matches(c, query: "macos"))
        XCTAssertFalse(Fonts.matches(c, query: "inter"))
        XCTAssertEqual(Fonts.duplicates([a, b, c]).map(\.path), [b.path])
        XCTAssertEqual(Fonts.whyNot(a), "")
        XCTAssertTrue(Fonts.whyNot(c).contains("came with macOS"))
        XCTAssertTrue(Fonts.whyNot(b).contains("every account"))
    }
}
