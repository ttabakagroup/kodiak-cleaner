import Foundation
import XCTest
@testable import KodiakCore

/// Allowed publishers, Kodiak apps and new startup programs (Ted, 2026-12-20; as Windows 0.9.78 and Linux 0.8.52).
final class PublishersTests: XCTestCase {
    let now = Date(timeIntervalSince1970: 1_797_768_000)

    func cand(_ key: String, publisher: String = "", kodiak: Bool = false) -> KeepList.Candidate {
        KeepList.Candidate(kind: "userAgent", key: key, name: key.capitalized, program: "/Applications/\(key)", on: true, isSystem: false,
                           publisher: publisher, isKodiak: kodiak)
    }

    func testAllowedPublisherLetsItsProgramsStart() {
        var k = KeepList()
        let zoom = cand("zoom", publisher: "Zoom Video Communications, Inc."), other = cand("other", publisher: "Someone"), plain = cand("plain")
        XCTAssertTrue(k.allowPublisher(" zoom video communications, inc. ", true, now: now))
        XCTAssertFalse(k.allowPublisher("Zoom Video Communications, Inc.", true, now: now))
        XCTAssertEqual(k.allowedPublishers.count, 1)
        XCTAssertTrue(k.isKept(zoom))
        XCTAssertFalse(k.isKeptItself(zoom))
        XCTAssertFalse(k.isKept(other))
        XCTAssertFalse(k.isAllowedPublisher(""))
        XCTAssertEqual(k.toTurnOff([zoom, other, plain]).map(\.key), ["other", "plain"])
        XCTAssertTrue(k.allowPublisher("Zoom Video Communications, Inc.", false, now: now))
        XCTAssertFalse(k.isKept(zoom))
    }

    func testOldKeepListStillLoads() throws {
        let old = #"{"kept":["USERAGENT|A"],"turnedOff":[],"reviewDays":7}"#
        let k = try JSONDecoder().decode(KeepList.self, from: Data(old.utf8))
        XCTAssertEqual(k.kept, ["USERAGENT|A"])
        XCTAssertTrue(k.allowedPublishers.isEmpty)
    }

    func testKodiakAppsAreAlwaysAllowed() {
        XCTAssertTrue(KeepList.isKodiakProgram("/Applications/Kodiak Snap.app/Contents/MacOS/Kodiak Snap", bundleID: "app.kodiaksnap.Mac"))
        XCTAssertFalse(KeepList.isKodiakProgram("/Applications/Kodiak Snap.app/Contents/MacOS/Kodiak Snap", bundleID: "com.someone.else"))
        XCTAssertFalse(KeepList.isKodiakProgram("/Applications/Snap.app/Contents/MacOS/Snap", bundleID: "app.kodiaksnap.Mac"))
        let snap = cand("snap", kodiak: true)
        XCTAssertTrue(KeepList().isKept(snap))
        XCTAssertTrue(KeepList().toTurnOff([snap]).isEmpty)
    }

    func testPublisherNameFromCertificate() {
        XCTAssertEqual(Publishers.name(fromCertificate: "Developer ID Application: Zoom Video Communications, Inc. (BJ4HAAB9B3)"),
                       "Zoom Video Communications, Inc.")
        XCTAssertEqual(Publishers.name(fromCertificate: "Software Signing"), "Apple")
        XCTAssertEqual(Publishers.appBundle(of: "/Applications/Zoom.us.app/Contents/MacOS/zoom.us"), "/Applications/Zoom.us.app")
        XCTAssertNil(Publishers.appBundle(of: "/usr/local/bin/tool"))
    }

    func testNewStartupFirstLookOnlyRecords() throws {
        let folder = NSTemporaryDirectory() + "kc-new-startup-\(UUID().uuidString)"
        defer { try? FileManager.default.removeItem(atPath: folder) }
        let a = cand("a"), b = cand("b")
        XCTAssertTrue(NewStartup.fresh([a], folder: folder).isEmpty)
        XCTAssertEqual(NewStartup.fresh([a, b], folder: folder).map(\.key), ["b"])
        XCTAssertTrue(NewStartup.fresh([a, b], folder: folder).isEmpty)
    }

    func testNewStartupSkipsAllowed() {
        var k = KeepList()
        k.allowPublisher("Valve", true, now: now)
        k.keep(cand("dropbox"), true, now: now)
        XCTAssertEqual(NewStartup.allowedWithoutAsking(cand("steam", publisher: "Valve"), keep: k), "allowed publisher Valve")
        XCTAssertEqual(NewStartup.allowedWithoutAsking(cand("dropbox"), keep: k), "allowed before")
        XCTAssertEqual(NewStartup.allowedWithoutAsking(cand("snap", kodiak: true), keep: k), "a Kodiak app")
        XCTAssertNil(NewStartup.allowedWithoutAsking(cand("other", publisher: "X"), keep: k))
        XCTAssertEqual(NewStartup.actions(cand("x", publisher: "P")), ["Allow", "Allow This Publisher", "Turn Off", "Delete"])
        XCTAssertEqual(NewStartup.actions(cand("x")), ["Allow", "Turn Off", "Delete"])
    }
}
