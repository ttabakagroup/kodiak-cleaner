import Foundation
import XCTest
@testable import KodiakCore

final class ProgramUpdatesTests: XCTestCase {
    func testParsers() {
        let brew = #"{"formulae":[{"name":"wget","installed_versions":["1.21.3"],"current_version":"1.21.4"},{"name":"bad;rm","installed_versions":["1"],"current_version":"2"}],"casks":[{"name":"firefox","installed_versions":"120.0","current_version":"121.0"}]}"#
        let b = ProgramUpdates.parseBrew(brew)
        XCTAssertEqual(b.map(\.key), ["wget", "firefox"])
        XCTAssertEqual(b[0].version, "1.21.3")
        XCTAssertTrue(b[1].isCask)
        let m = ProgramUpdates.parseMas("497799835 Xcode (15.0 -> 15.1)\nnoise\n")
        XCTAssertEqual(m, [ProgramUpdates.Upgrade(source: .appStore, key: "497799835", name: "Xcode", version: "15.0", available: "15.1")])
        let su = "Software Update Tool\n\nFinding available software\nSoftware Update found the following new or updated software:\n* Label: macOS Tahoe 26.2-25C56\n\tTitle: macOS Tahoe 26.2, Version: 26.2, Size: 3500000KiB, Recommended: YES, Action: restart,\n"
        let s = ProgramUpdates.parseSoftwareUpdate(su)
        XCTAssertEqual(s.first?.name, "macOS Tahoe 26.2")
        XCTAssertEqual(s.first?.available, "26.2")
    }

    func testUpdateRoutes() {
        final class Box: @unchecked Sendable { var calls: [[String]] = [] }
        let box = Box()
        let ups = [ProgramUpdates.Upgrade(source: .homebrew, key: "wget", name: "wget", version: "1", available: "2"),
                   ProgramUpdates.Upgrade(source: .appStore, key: "497799835", name: "Xcode", version: "1", available: "2"),
                   ProgramUpdates.Upgrade(source: .macOS, key: "macOS X", name: "macOS", version: "", available: "26.2")]
        let problems = ProgramUpdates.update(ups, run: { path, args in box.calls.append([path] + args); return (0, "") },
                                             brew: "/opt/homebrew/bin/brew", mas: "/opt/homebrew/bin/mas")
        XCTAssertEqual(problems, [])
        XCTAssertEqual(box.calls, [["/opt/homebrew/bin/brew", "upgrade", "--", "wget"], ["/opt/homebrew/bin/mas", "upgrade", "497799835"]])
    }
}
