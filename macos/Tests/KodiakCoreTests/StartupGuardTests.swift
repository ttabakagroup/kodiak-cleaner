import Foundation
import XCTest
@testable import KodiakCore

/// Keeps Coming Back and Stop It Coming Back (KodiakCore/StartupGuard.swift; Windows StartupBlocksTests, Linux test_startup_guard.py).
final class StartupGuardTests: XCTestCase {
    let now = Date(timeIntervalSince1970: 1_797_588_000)  // 2026-12-18

    func agent(_ label: String, _ program: String, on: Bool = true, kind: Trigger.Kind = .userAgent) -> Trigger {
        Trigger(id: "/x/\(label).plist", kind: kind, label: label, name: Triggers.appName(program) ?? label,
                path: "/x/\(label).plist", program: program, enabled: on)
    }

    func entry(_ t: Trigger, _ action: Triggers.Action, restored: Bool = false) -> Triggers.HistoryEntry {
        Triggers.HistoryEntry(id: UUID().uuidString, date: 1_797_000_000, action: action, kind: t.kind, label: t.label, name: t.name,
                              path: t.path, backup: "/b/\(t.label).plist", cronLine: t.cronLine, restored: restored)
    }

    func testMatchNames() {
        XCTAssertEqual(StartupGuard.matchName("/Applications/OneDrive.app/Contents/MacOS/OneDrive Launcher"), "OneDrive")
        XCTAssertEqual(StartupGuard.matchName("/usr/local/bin/syncthing"), "syncthing")
        XCTAssertEqual(StartupGuard.matchName("/bin/sh"), "")
        XCTAssertEqual(StartupGuard.matchName("/usr/bin/osascript"), "")
        XCTAssertEqual(StartupGuard.matchName(""), "")
    }

    func testGroupsByProgramNowAndPast() {
        let a = agent("com.microsoft.OneDriveLauncher", "/Applications/OneDrive.app/Contents/MacOS/OneDrive Launcher")
        let b = agent("com.microsoft.OneDriveStandaloneUpdater", "/Applications/OneDrive.app/Contents/StandaloneUpdater.app/Contents/MacOS/Updater",
                      kind: .globalAgent)
        let old = agent("com.microsoft.OneDrive.old", "/Applications/OneDrive.app/Contents/MacOS/OneDrive")
        let zoom = agent("us.zoom.updater", "/Applications/zoom.us.app/Contents/MacOS/updater")
        let programs = StartupGuard.group([a, b, zoom], history: [entry(old, .removed)], pastProgram: { _ in old.program })
        XCTAssertEqual(programs.map(\.groupKey), ["exe:OneDrive", "exe:zoom.us"])
        let one = programs[0]
        XCTAssertEqual(one.now.count, 2)
        XCTAssertEqual(one.past.count, 1)
        XCTAssertTrue(one.keepsComingBack)
        XCTAssertEqual(one.placesText, "2 Launch Agents (1 more in the past)")
        XCTAssertFalse(programs[1].keepsComingBack)
    }

    func testCameBackAfterTurnedOff() {
        let a = agent("com.x.helper", "/Applications/X.app/Contents/MacOS/X")
        let programs = StartupGuard.group([a], history: [entry(a, .turnedOff), entry(a, .turnedOff)], pastProgram: { _ in "" })
        XCTAssertEqual(programs[0].timesReturned, 2)
        XCTAssertEqual(programs[0].cameBackText, "Twice")
        XCTAssertTrue(programs[0].keepsComingBack)
    }

    func testOwnAgentAppleAndRestoredLeftOut() {
        let own = agent(StartupGuard.agentLabel, "/bin/sh")
        let apple = agent("com.apple.x", "/System/x", kind: .appleAgent)
        let gone = agent("com.y", "/Applications/Y.app/Contents/MacOS/Y")
        XCTAssertTrue(StartupGuard.group([own, apple], history: [entry(gone, .removed, restored: true)], pastProgram: { _ in "" }).isEmpty)
    }

    func testPlanAndNewPlacesMatchedByName() {
        let a = agent("com.x.one", "/Applications/X.app/Contents/MacOS/X")
        let program = StartupGuard.group([a], history: [], pastProgram: { _ in "" })[0]
        var blocks = StartupGuard.Blocks()
        blocks.block(program, way: .both, remove: false, close: false, now: now)
        XCTAssertEqual(blocks.plan(program.now, guardOnly: false).map(\.action), [.off])
        let again = agent("com.x.two", "/Applications/X.app/Contents/MacOS/X Helper")
        let places = StartupGuard.group([again], history: [], pastProgram: { _ in "" })[0].now
        XCTAssertEqual(blocks.plan(places, guardOnly: true).count, 1)
        let off = agent("com.x.one", "/Applications/X.app/Contents/MacOS/X", on: false)
        XCTAssertTrue(blocks.plan(StartupGuard.group([off], history: [], pastProgram: { _ in "" })[0].now, guardOnly: false).isEmpty)
        blocks.block(program, way: .both, remove: true, close: false, now: now)
        XCTAssertEqual(blocks.plan(program.now, guardOnly: false).map(\.action), [.remove])
    }

    func testEveryoneAgentsAreOnlyTurnedOff() {
        let a = agent("com.x.all", "/Applications/X.app/Contents/MacOS/X", kind: .globalAgent)
        let program = StartupGuard.group([a], history: [], pastProgram: { _ in "" })[0]
        var blocks = StartupGuard.Blocks()
        blocks.block(program, way: .both, remove: true, close: false, now: now)
        XCTAssertEqual(blocks.plan(program.now, guardOnly: false).map(\.action), [.off])
    }

    func testTurnOffWayIsNotGuarded() {
        let a = agent("com.x.one", "/Applications/X.app/Contents/MacOS/X")
        let program = StartupGuard.group([a], history: [], pastProgram: { _ in "" })[0]
        var blocks = StartupGuard.Blocks()
        blocks.block(program, way: .turnOff, remove: false, close: false, now: now)
        XCTAssertFalse(blocks.needsGuard)
        XCTAssertTrue(blocks.plan(program.now, guardOnly: true).isEmpty)
        blocks.block(program, way: .guardOnly, remove: false, close: false, now: now)
        XCTAssertTrue(blocks.needsGuard)
    }

    func testSaveLoadUnblockAndNotice() throws {
        let folder = NSTemporaryDirectory() + "sg-" + UUID().uuidString
        defer { try? FileManager.default.removeItem(atPath: folder) }
        let a = agent("com.x.one", "/Applications/X.app/Contents/MacOS/X")
        let program = StartupGuard.group([a], history: [], pastProgram: { _ in "" })[0]
        var blocks = StartupGuard.Blocks()
        blocks.block(program, way: .guardOnly, remove: true, close: true, now: now)
        blocks.noteStopped(program.groupKey, what: "Launch Agent 'X'", now: now)
        blocks.tell = false
        blocks.save(folder: folder)
        var again = StartupGuard.Blocks.load(folder: folder)
        XCTAssertEqual(again, blocks)
        XCTAssertEqual(again.programs[0].timesStopped, 1)
        XCTAssertTrue(again.programs[0].stoppedText.hasPrefix("Stopped again once"))
        XCTAssertTrue(again.unblock(program.groupKey))
        XCTAssertTrue(again.programs.isEmpty)
        XCTAssertNil(StartupGuard.notice([]))
        XCTAssertEqual(StartupGuard.notice(["OneDrive"]), "Startup Guard stopped OneDrive from starting by itself again. It had put itself back.")
        XCTAssertEqual(StartupGuard.notice(["A", "B", "C"]), "Startup Guard stopped A and 2 more from starting by itself again. They had put themselves back.")
    }

    func testBlockedKeysAndAgent() throws {
        let a = agent("com.x.one", "/Applications/X.app/Contents/MacOS/X")
        let z = agent("com.z", "/Applications/Z.app/Contents/MacOS/Z")
        var blocks = StartupGuard.Blocks()
        blocks.block(StartupGuard.group([a], history: [], pastProgram: { _ in "" })[0], way: .both, remove: false, close: false, now: now)
        XCTAssertEqual(StartupGuard.blockedKeys([a, z], blocks), [a.path])
        let data = try XCTUnwrap(StartupGuard.agentData(executable: "/Applications/Kodiak Cleaner.app/Contents/MacOS/KodiakCleaner"))
        let plist = try XCTUnwrap(PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any])
        XCTAssertEqual(plist["Label"] as? String, StartupGuard.agentLabel)
        XCTAssertEqual(plist["RunAtLoad"] as? Bool, true)
        XCTAssertTrue(((plist["ProgramArguments"] as? [String]) ?? []).joined(separator: " ").contains("--startup-guard"))
    }
}
