import Foundation
import XCTest
@testable import KodiakCore

final class KeepListTests: XCTestCase {
    let now = Date(timeIntervalSince1970: 1_796_558_400)  // 2026-12-06

    func cand(_ key: String, on: Bool = true, system: Bool = false) -> KeepList.Candidate {
        KeepList.Candidate(kind: "userAgent", key: key, name: key.capitalized, program: "/Applications/\(key)", on: on, isSystem: system)
    }

    func trigger(_ label: String, kind: Trigger.Kind = .userAgent, on: Bool? = true) -> Trigger {
        Trigger(id: "t-" + label, kind: kind, label: label, name: label.capitalized, path: "/x/\(label).plist", enabled: on)
    }

    func testKeepAllOnAndToTurnOff() {
        var k = KeepList()
        let items = [cand("zoom"), cand("dropbox"), cand("daemon", system: true), cand("old", on: false)]
        XCTAssertFalse(k.isSetUp)
        XCTAssertEqual(k.toTurnOff(items).map(\.key), ["dropbox", "zoom"])
        XCTAssertEqual(k.keepAllOn(items, now: now), 2)
        XCTAssertTrue(k.isSetUp)
        XCTAssertTrue(k.toTurnOff(items).isEmpty)
        k.keep(items[0], false, now: now)
        XCTAssertEqual(k.toTurnOff(items).map(\.key), ["zoom"])
    }

    func testReviewAfterDaysAndCameBack() {
        var k = KeepList()
        k.noteTurnedOff(cand("a"), why: KeepList.whyNotKept, now: now)
        k.noteTurnedOff(cand("b"), why: KeepList.whyNotKept, now: now)
        XCTAssertTrue(k.toReview(now: now.addingTimeInterval(6 * 86400)).isEmpty)
        let back = k.observe([cand("b"), cand("a", on: false)], now: now.addingTimeInterval(86400))
        XCTAssertEqual(back.map(\.key), ["b"])
        XCTAssertEqual(k.toReview(now: now.addingTimeInterval(86400)).map(\.key), ["b"])
        XCTAssertEqual(k.toReview(now: now.addingTimeInterval(7 * 86400)).map(\.key), ["a", "b"])
        XCTAssertTrue(k.mayAsk(now: now.addingTimeInterval(7 * 86400)))
        k.askLater(now: now.addingTimeInterval(7 * 86400))
        XCTAssertFalse(k.mayAsk(now: now.addingTimeInterval(7 * 86400 + 3600)))
        k.markReviewed(["userAgent|a", "userAgent|b"], now: now.addingTimeInterval(9 * 86400))
        XCTAssertTrue(k.toReview(now: now.addingTimeInterval(9 * 86400)).isEmpty)
        k.reviewDays = 0
        XCTAssertTrue(k.toReview(now: now.addingTimeInterval(30 * 86400)).isEmpty)
    }

    func testSaveLoadAndDescribe() throws {
        let folder = NSTemporaryDirectory() + "keep-\(UUID().uuidString)"
        var k = KeepList()
        k.keepAllOn([cand("a")], now: now)
        k.noteTurnedOff(cand("b"), why: KeepList.whyNotKept, now: now)
        k.reviewDays = 14
        k.save(folder: folder)
        let again = KeepList.load(folder: folder)
        XCTAssertEqual(again, k)
        XCTAssertTrue(KeepList.describe(again.turnedOff[0]).hasSuffix("· Not on your Keep List"))
        XCTAssertTrue(KeepList.reviewIntro(days: 7, count: 1).hasPrefix("This was turned off in the past 7 days, or turned itself"))
        XCTAssertEqual(KeepList.reviewLabel(0), "Never")
    }

    func testCandidatesAndSet() {
        let triggers = [trigger("com.zoom.updater"), trigger("com.cloud.sync", kind: .globalAgent), trigger("com.x.daemon", kind: .daemon),
                        trigger("com.bad"), trigger("com.apple.thing", kind: .appleAgent)]
        let items = KeepList.candidates(triggers)
        XCTAssertEqual(items.map(\.key).sorted(), ["com.bad", "com.cloud.sync", "com.zoom.updater"])
        var k = KeepList()
        var asked: [String] = []
        let problems = k.set(items, on: false, why: KeepList.whyNotKept, triggers: triggers, now: now) { list, action in
            asked = list.map(\.label)
            XCTAssertEqual(action, .turnedOff)
            return ["t-com.bad": "locked"]
        }
        XCTAssertEqual(asked.count, 3)
        XCTAssertEqual(problems, ["Com.Bad: locked"])
        XCTAssertEqual(k.turnedOff.count, 2)
    }
}
