import Foundation
import XCTest
@testable import KodiakCore

/// Troubleshooter (Ted 2026-12-23, as Windows 0.9.80 and Linux 0.8.55): the power log, timers, reports and the ranked causes.
final class TroubleshooterTests: XCTestCase {
    let now = Date(timeIntervalSince1970: 1_800_000_000)
    typealias T = Troubleshooter

    func testPmsetSleepReasonsAndWakeTimes() {
        let pm = """
        2026-12-14 23:10:01 -0800 Sleep               	Entering Sleep state due to 'Idle Sleep':TCPKeepAlive=active Using AC (Charge:100%) 2 secs
        2026-12-15 01:00:00 -0800 DarkWake            	DarkWake from Deep Idle [CDNVA] : due to RTC/Maintenance Using AC
        2026-12-15 01:00:30 -0800 Sleep               	Entering Sleep state due to 'Maintenance Sleep':TCPKeepAlive=active
        2026-12-15 07:10:01 -0800 Wake                	DarkWake to FullWake from Deep Idle [CDNVA] : due to EC.LidOpen/Lid Open Using BATT
        """
        let signs = T.parsePmset(pm)
        XCTAssertEqual(signs.map(\.kind), [.slept, .darkWake, .woke])
        XCTAssertEqual(signs[0].reason, "sleep:idle")
        XCTAssertEqual(signs[2].asleep, 8 * 3600)
        XCTAssertTrue(signs[2].detail.contains("opening the lid"))
    }

    func testCustomTimers() {
        let s = T.parseCustom("Battery Power:\n sleep                1\n displaysleep         2\nAC Power:\n sleep                20\n displaysleep         10\n powernap             1\n")
        XCTAssertEqual(s.sleepAC, 1200)
        XCTAssertEqual(s.sleepBattery, 60)
        XCTAssertEqual(s.displayAC, 600)
        XCTAssertTrue(s.hasBattery)
        XCTAssertTrue(s.powerNap)
        XCTAssertEqual(T.timerText(0), "Never")
    }

    func testReports() {
        XCTAssertEqual(T.report(name: "WindowServer-2026-12-14-101010.gpuRestart", modified: now)?.kind, .graphicsReset)
        XCTAssertEqual(T.report(name: "Sleep Wake Failure-2026-12-14-101010.ips", modified: now)?.kind, .sleepWakeFailure)
        let panic = T.report(name: "Kernel-2026-12-14-101010.panic", modified: now, head: "panic(cpu 2 caller): AMDRadeonX6000 GPU hang")
        XCTAssertEqual(panic?.area, .drivers)
        XCTAssertEqual(T.report(name: "Safari-2026-12-14-101010.ips", modified: now)?.reason, "Safari")
    }

    func testNothingStandsOut() {
        let r = T.analyze([], T.SleepSettings(sleepAC: 0), [], since: now.addingTimeInterval(-7 * 86400), now: now)
        XCTAssertTrue(r.headline.hasPrefix("Nothing stands out."))
        XCTAssertEqual(r.sleep.kind, "turned_off")
    }

    func testNeverSleptNamesWhatKeepsItAwake() {
        let keeping = [CrashHistory.Assertion(who: "Google Chrome", keeps: "Awake", why: "Playing audio")]
        let r = T.analyze([], T.SleepSettings(sleepAC: 1200, displayAC: 300), keeping, since: now.addingTimeInterval(-7 * 86400), now: now)
        XCTAssertEqual(r.sleep.kind, "never")
        XCTAssertTrue(r.sleep.verdict.contains("Google Chrome is keeping it awake"))
        XCTAssertTrue(r.sleep.verdict.contains("browser tab"))
        XCTAssertTrue(r.sleep.facts.contains { $0.hasPrefix("A dark screen isn't sleep") })
    }

    func testSleepWakeFailureRanksFirst() {
        let signs = [T.Sign(when: now.addingTimeInterval(-86400), kind: .slept, area: .sleep, what: "Went to Sleep", detail: "", source: "Power Log"),
                     T.Sign(when: now.addingTimeInterval(-80000), kind: .sleepWakeFailure, area: .sleep, what: "Sleep Wake Failure", detail: "x", source: "Diagnostic Reports")]
        let r = T.analyze(signs, T.SleepSettings(sleepAC: 1200), [], since: now.addingTimeInterval(-7 * 86400), now: now)
        XCTAssertEqual(r.sleep.kind, "crashed")
        XCTAssertTrue(r.headline.hasPrefix("Most likely: Sleep and Power."))
    }

    func testDropsNearSleepAreNormal() {
        let sleepAt = now.addingTimeInterval(-86400)
        let signs = [T.Sign(when: sleepAt, kind: .slept, area: .sleep, what: "Went to Sleep", detail: "", source: "Power Log", reason: "sleep:idle"),
                     T.Sign(when: sleepAt.addingTimeInterval(-30), kind: .netDown, area: .network, what: "Network Dropped", detail: "x", source: "macOS Log", reason: "wifi")]
        let r = T.analyze(signs, T.SleepSettings(sleepAC: 1200), [], since: now.addingTimeInterval(-7 * 86400), symptom: "network", now: now)
        XCTAssertEqual(r.findings.first?.area, .network)
        XCTAssertEqual(r.findings.first?.score, 0)
    }

    func testWifiDropsWhileAwake() {
        let signs = [1.0, 3, 5].map { T.Sign(when: now.addingTimeInterval(-$0 * 3600), kind: .netDown, area: .network, what: "Network Dropped", detail: "Network en0: the router dropped the connection", source: "macOS Log", reason: "wifi") }
        let r = T.analyze(signs, T.SleepSettings(sleepAC: 0), [], since: now.addingTimeInterval(-7 * 86400), now: now)
        XCTAssertEqual(r.findings.first?.headline, "The network dropped 3 times while the Mac was awake.")
        XCTAssertEqual(T.reportLines(r)[2], "Does It Really Sleep?")
    }
}
