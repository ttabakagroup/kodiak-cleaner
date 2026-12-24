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
        XCTAssertEqual(T.reportLines(r)[2], "What Happened")
        XCTAssertTrue(T.reportLines(r).contains("Does It Really Sleep?"))
    }

    /// What Happened (Ted 2026-12-23, as Windows' Events tests): red for panics and sudden shutdowns, yellow for warnings.
    func testEventsMarkPanicsAndShutdownsSerious() {
        let h: TimeInterval = 3600
        let signs = [
            T.Sign(when: now.addingTimeInterval(-10 * h), kind: .kernelPanic, area: .drivers, what: "Kernel Panic", detail: "macOS stopped with a kernel panic in the graphics", source: "Diagnostic Reports", reason: "graphics"),
            T.Sign(when: now.addingTimeInterval(-10 * h + 30), kind: .unexpected, area: .hardware, what: "Unexpected Shutdown", detail: "It stopped", source: "macOS Log"),
            T.Sign(when: now.addingTimeInterval(-7 * h), kind: .unexpected, area: .hardware, what: "Unexpected Shutdown", detail: "It stopped", source: "macOS Log"),
            T.Sign(when: now.addingTimeInterval(-6 * h), kind: .graphicsReset, area: .drivers, what: "Graphics Restart", detail: "The graphics stopped responding", source: "Diagnostic Reports"),
            T.Sign(when: now.addingTimeInterval(-5 * h), kind: .netDown, area: .network, what: "Network Dropped", detail: "Network en0: the router dropped the connection", source: "macOS Log", reason: "wifi"),
        ]
        let found = T.events(signs)
        XCTAssertEqual(found.map(\.title), ["Wi-Fi Dropped", "Graphics Driver Reset", "Hard Shutdown", "Kernel Panic"])
        XCTAssertEqual(found.map(\.isSerious), [false, false, true, true])
        XCTAssertEqual(found[3].entries.count, 2)
        XCTAssertTrue(found[3].happened.contains("graphics"))
        XCTAssertTrue(found[2].happened.contains("without shutting down"))
        XCTAssertTrue(found[0].detailsText.contains("macOS Log: Network Dropped."))
        XCTAssertEqual(T.eventsSummary(found, span: "the last 7 days"), "2 serious events and 2 warnings in the last 7 days.")
        XCTAssertEqual(T.eventsSummary([], span: "the last day"), "Nothing serious happened in the last day.")
    }

    func testDropsAtSleepAndRoutineEntriesAreLeftOut() {
        let signs = [
            T.Sign(when: now.addingTimeInterval(-30), kind: .netDown, area: .network, what: "Network Dropped", detail: "Network en0: the link went down", source: "macOS Log", reason: "wifi"),
            T.Sign(when: now, kind: .slept, area: .sleep, what: "Went to Sleep", detail: "", source: "Power Log"),
            T.Sign(when: now.addingTimeInterval(3600), kind: .woke, area: .sleep, what: "Woke Up", detail: "", source: "Power Log", asleep: 3600),
        ]
        XCTAssertTrue(T.events(signs).isEmpty)
    }

    /// Power and Sleep (Ted 2026-12-23 21:50Z, as Windows): each sudden stop says how it happened.
    func testPowerAndSleepTellsHowEachStopHappened() {
        let h: TimeInterval = 3600
        let button = CrashHistory.shutdownWhy(3), low = CrashHistory.shutdownWhy(-103), hot = CrashHistory.shutdownWhy(-95)
        XCTAssertEqual([button, low, hot, CrashHistory.shutdownWhy(0)].map(CrashHistory.shutdownHow), ["button", "battery", "heat", ""])
        let log = "2026-12-14 08:00:00.123456-0800 0x1 Default 0x0 0 0 kernel: Previous shutdown cause: 3\n"
        XCTAssertEqual(CrashHistory.parseShutdownCauses(log).count, 1)
        func stop(_ hours: Double, _ why: String) -> T.Sign {
            T.Sign(when: now.addingTimeInterval(-hours * h), kind: .unexpected, area: .sleep, what: "Unexpected Shutdown", detail: why, source: "macOS Log", reason: CrashHistory.shutdownHow(why))
        }
        let signs = [stop(30, button), stop(20, low), stop(10, CrashHistory.shutdownWhy(0)),
                     T.Sign(when: now.addingTimeInterval(-5 * h), kind: .slept, area: .sleep, what: "Went to Sleep", detail: "", source: "Power Log", reason: "sleep:battery"),
                     T.Sign(when: now.addingTimeInterval(-4 * h), kind: .woke, area: .sleep, what: "Woke Up", detail: "", source: "Power Log")]
        let found = T.events(signs)
        XCTAssertEqual(found.map(\.title), ["Battery Ran Low", "Hard Shutdown", "Battery Ran Out", "Turned Off With the Power Button"])
        XCTAssertTrue(found.allSatisfy { $0.area == .sleep })
        XCTAssertTrue(found[1].happened.contains("lost power"))
        let r = T.analyze(signs, T.SleepSettings(sleepAC: 1200), [], since: now.addingTimeInterval(-7 * 86400), symptom: "wont_sleep", now: now)
        XCTAssertEqual(r.findings[0].area, .sleep)
        XCTAssertTrue(r.findings[0].headline.hasPrefix("The Mac turned off without shutting down 3 times: lost power once, power button held once, on battery once."), r.findings[0].headline)
        XCTAssertFalse(r.findings.contains { $0.area == .hardware })
        XCTAssertEqual(T.symptoms[1].1, "Power and Sleep")
    }

    func testNotSleepingByItselfIsAnEvent() {
        let r = T.analyze([], T.SleepSettings(sleepAC: 1200), [], since: now.addingTimeInterval(-7 * 86400), now: now)
        XCTAssertEqual(r.sleep.kind, "never")
        let found = T.events(r.signs, r.sleep)
        XCTAssertEqual(found.map(\.title), ["Doesn't Sleep by Itself"])
        XCTAssertFalse(found[0].isSerious)
    }

    /// The big red button's glass and gradient outline (Ted, 2026-12-23 22:43Z) keep its label readable in every scheme.
    func testGlassButtonLabelReadsInEveryScheme() {
        for scheme in Themes.schemeOrder {
            for dark in [false, true] {
                for medium in [false, true] where !(dark && medium) {
                    let t = Themes.tokensFor(scheme, dark: dark, accent: "", systemAccentColor: nil, medium: medium, nightLight: 0)
                    let look = ScanButtonLook.paint(dangerBg: t["danger_bg"]!, dangerFg: t["danger_fg"]!)
                    XCTAssertEqual(look.ring.count, 4)
                    for stop in look.face { XCTAssertGreaterThanOrEqual(Themes.contrast(t["danger_fg"]!, stop), 4.5, "\(scheme) \(dark) \(medium) \(stop)") }
                }
            }
        }
    }

    func testSimpleShowsAShortAnswer() {
        XCTAssertEqual(T.shortHeadline("Most likely: Sleep and Power. The Mac turned off twice. It sleeps when asked. Other causes are listed below."),
                       "Most likely: Sleep and Power. The Mac turned off twice.")
        XCTAssertEqual(T.shortHeadline("Nothing stands out. Try Watch from Now."), "Nothing stands out.")
    }

    // Dismissed (Ted, 2026-12-24, as Windows TroubleshooterDismissTests) and the ring's percentage.

    func crash(_ when: Date, _ program: String) -> T.Sign {
        T.Sign(when: when, kind: .programCrash, area: .programs, what: "Program Crashed", detail: program + " crashed", source: "Diagnostic Reports", reason: program)
    }

    func programs(_ program: String) -> T.Finding {
        T.Finding(area: .programs, score: 12, headline: program + " crashed 3 times.", toolKey: "programs", toolName: "Programs", key: "programs:" + program)
    }

    func testRingCountsUpTo95WhileReading() {
        XCTAssertEqual([T.scanPercent(0, 10), T.scanPercent(5, 10), T.scanPercent(10, 10), T.scanPercent(12, 10), T.scanPercent(3, 0)], [0, 48, 95, 95, 0])
    }

    func testDismissalsSurviveSavingWithAnyName() {
        let saved = [T.Dismissal(isEvent: true, key: "Hard Shutdown|sleep", name: "Hard Shutdown; again | twice", always: true, when: now),
                     T.Dismissal(isEvent: false, key: "programs:Game", name: "Programs: Game crashed 100% of the time", always: false, when: now.addingTimeInterval(60))]
        XCTAssertEqual(T.parseDismissed(T.formatDismissed(saved)), saved)
        XCTAssertEqual(T.parseDismissed("x|y;f|a|b|2|5;e|a|b|1|nope"), [])
    }

    func testHideForNowBringsACauseBackWhenItHappensAgain() {
        let f = programs("Game")
        let hidden = [T.hideFinding(f, always: false, now: now)]
        XCTAssertTrue(T.isDismissed(f, signs: [crash(now.addingTimeInterval(-86400), "Game")], hidden))
        XCTAssertTrue(T.isDismissed(f, signs: [crash(now.addingTimeInterval(86400), "Other")], hidden))
        XCTAssertFalse(T.isDismissed(f, signs: [crash(now.addingTimeInterval(86400), "Game")], hidden))
        XCTAssertTrue(T.isDismissed(f, signs: [crash(now.addingTimeInterval(86400), "Game")], [T.hideFinding(f, always: true, now: now)]))
    }

    func testHideForNowOnAnEventShowsANewerOne() {
        func event(_ when: Date) -> T.Event {
            T.Event(when: when, level: .serious, area: .sleep, title: "Hard Shutdown", happened: "", causes: [], toTry: [], entries: [])
        }
        let hidden = [T.hideEvent(event(now), always: false)]
        XCTAssertTrue(T.isDismissed(event(now.addingTimeInterval(-10)), hidden))
        XCTAssertFalse(T.isDismissed(event(now.addingTimeInterval(10)), hidden))
        let never = T.addDismissal(hidden, T.hideEvent(event(now), always: true))
        XCTAssertEqual(never.count, 1)
        XCTAssertTrue(T.isDismissed(event(now.addingTimeInterval(86400 * 30)), never))
    }

    func testADismissedCauseLeavesTheHeadline() {
        let f = programs("Game")
        let r = T.Result(since: now.addingTimeInterval(-7 * 86400), headline: "Most likely: Programs.", findings: [f],
                         sleep: T.SleepAnswer(kind: "sleeps", verdict: "", facts: [], problem: false), signs: [crash(now.addingTimeInterval(-86400), "Game")])
        let shown = T.withoutDismissed(r, [T.hideFinding(f, always: true, now: now)], now: now)
        XCTAssertTrue(shown.findings.isEmpty)
        XCTAssertTrue(shown.headline.hasPrefix("Nothing stands out."))
        XCTAssertEqual(T.withoutDismissed(r, [], now: now), r)
    }
}
