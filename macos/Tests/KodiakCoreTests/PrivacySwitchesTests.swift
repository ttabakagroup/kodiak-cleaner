import Foundation
import XCTest
@testable import KodiakCore

final class PrivacySwitchesTests: XCTestCase {
    final class Fake: @unchecked Sendable {
        var store: [String: String] = [:]
        var calls: [[String]] = []
        var runner: PrivacySwitches.Runner {
            { args in
                self.calls.append(args)
                let k = args.count > 2 ? args[1] + "|" + args[2] : ""
                switch args.first {
                case "read": return self.store[k].map { (true, $0) } ?? (false, "")
                case "write":
                    let v = args[4]
                    self.store[k] = args[3] == "-bool" ? (["true", "1", "yes"].contains(v) ? "1" : "0") : v
                    return (true, "")
                case "delete": return self.store.removeValue(forKey: k) == nil ? (false, "") : (true, "")
                default: return (false, "")
                }
            }
        }
    }

    func test_sortedAndUniqueIds() {
        let titles = PrivacySwitches.all.map(\.title)
        XCTAssert(titles == titles.sorted())
        XCTAssert(Set(PrivacySwitches.all.map(\.id)).count == titles.count)
        XCTAssert(PrivacySwitches.all.first?.id == "dont-remember-recent-documents")
    }

    func test_onWritesPrivateValueAndOffDeletes() {
        let fake = Fake()
        let s = PrivacySwitches.all.first { $0.id == "turn-off-personalized-ads" }!
        XCTAssert(!PrivacySwitches.isOn(s, run: fake.runner))
        XCTAssert(PrivacySwitches.set(s, on: true, run: fake.runner).isEmpty)
        XCTAssert(fake.calls.last == ["write", "com.apple.AdLib", "allowApplePersonalizedAdvertising", "-bool", "false"])
        XCTAssert(PrivacySwitches.isOn(s, run: fake.runner))
        XCTAssert(PrivacySwitches.set(s, on: false, run: fake.runner).isEmpty)
        XCTAssert(fake.calls.last?.first == "delete")
        XCTAssert(!PrivacySwitches.isOn(s, run: fake.runner))
    }

    func test_intValuesReadBack() {
        let fake = Fake()
        let siri = PrivacySwitches.all.first { $0.id == "never-share-siri-recordings" }!
        _ = PrivacySwitches.set(siri, on: true, run: fake.runner)
        XCTAssert(PrivacySwitches.isOn(siri, run: fake.runner))
    }

    func test_restartsOnlyDockAndFinderOnce() {
        XCTAssert(PrivacySwitches.restarts(PrivacySwitches.all) == ["Dock", "Finder"])
        XCTAssert(PrivacySwitches.restarts([PrivacySwitches.all[0]]).isEmpty)
    }
}
