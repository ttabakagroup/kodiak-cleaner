import XCTest
@testable import KodiakCore

final class SchedulesTests: XCTestCase {
    func schedule(_ days: [String] = [], day: Int = 0, time: String = "07:30") -> Schedule {
        var s = Schedule(id: "abcd1234", name: "Morning")
        s.items = ["system.logs"]
        s.days = days
        s.dayOfMonth = day
        s.time = time
        return s
    }

    var calendar: Calendar {
        var c = Calendar(identifier: .gregorian)
        c.timeZone = TimeZone(identifier: "UTC")!
        return c
    }

    func date(_ text: String) -> Date {
        let f = DateFormatter()
        f.calendar = calendar
        f.timeZone = calendar.timeZone
        f.dateFormat = "yyyy-MM-dd HH:mm"
        return f.date(from: text)!
    }

    func testWords() {
        XCTAssertEqual(Schedules.describe(schedule(["Mon", "Wed", "Fri"])), "Mon, Wed and Fri at 07:30")
        XCTAssertEqual(Schedules.describe(schedule(Schedules.weekdays)), "Every day at 07:30")
        XCTAssertEqual(Schedules.describe(schedule(["Mon", "Tue", "Wed", "Thu", "Fri"])), "Weekdays at 07:30")
        XCTAssertEqual(Schedules.describe(schedule(["Sat", "Sun"])), "Weekends at 07:30")
        XCTAssertEqual(Schedules.describe(schedule(["Tue"])), "Every Tuesday at 07:30")
        XCTAssertEqual(Schedules.describe(schedule(day: 22)), "22nd of each month at 07:30")
        XCTAssertEqual(Schedules.describe(schedule(day: 11)), "11th of each month at 07:30")
        XCTAssertEqual(Schedules.describe(schedule(day: Schedules.lastDay)), "Last day of each month at 07:30")
    }

    func testProblems() {
        XCTAssertTrue(Schedules.problems(schedule(["Mon"])).isEmpty)
        var bad = schedule([], time: "25:00")
        bad.name = " "
        bad.items = []
        bad.id = "BAD!"
        XCTAssertEqual(Schedules.problems(bad).count, 5)
        XCTAssertEqual(Schedules.problems(schedule(day: 40)), ["Pick a day of the month."])
    }

    func testNextRun() {
        // 2026-12-06 is a Sunday.
        let now = date("2026-12-06 08:00")
        XCTAssertEqual(Schedules.nextRun(schedule(["Mon"]), now: now, calendar: calendar), date("2026-12-07 07:30"))
        XCTAssertEqual(Schedules.nextRun(schedule(["Sun"], time: "09:00"), now: now, calendar: calendar), date("2026-12-06 09:00"))
        XCTAssertEqual(Schedules.nextRun(schedule(day: Schedules.lastDay), now: now, calendar: calendar), date("2026-12-31 07:30"))
        XCTAssertEqual(Schedules.nextRun(schedule(day: 31), now: date("2027-02-01 00:00"), calendar: calendar), date("2027-03-31 07:30"))
        var off = schedule(["Mon"])
        off.enabled = false
        XCTAssertNil(Schedules.nextRun(off, now: now, calendar: calendar))
        XCTAssertFalse(Schedules.isDue(schedule(day: Schedules.lastDay), on: date("2026-12-28 07:30"), calendar: calendar))
        XCTAssertTrue(Schedules.isDue(schedule(day: Schedules.lastDay), on: date("2026-12-31 07:30"), calendar: calendar))
    }

    func testLaunchdIntervals() {
        XCTAssertEqual(Schedules.calendarIntervals(schedule(["Mon", "Sun"])),
                       [["Weekday": 0, "Hour": 7, "Minute": 30], ["Weekday": 1, "Hour": 7, "Minute": 30]])
        XCTAssertEqual(Schedules.calendarIntervals(schedule(Schedules.weekdays)), [["Hour": 7, "Minute": 30]])
        XCTAssertEqual(Schedules.calendarIntervals(schedule(day: 15)), [["Day": 15, "Hour": 7, "Minute": 30]])
        XCTAssertEqual(Schedules.calendarIntervals(schedule(day: Schedules.lastDay)).count, 4)
    }

    func testAgentCommandRemovesItselfWhenTheAppIsGone() {
        let command = Schedules.command("/Applications/Kodiak Cleaner.app/Contents/MacOS/KodiakCleaner", ["--run-schedule", "abcd1234"],
                                        label: "app.kodiakcleaner.schedule.abcd1234")
        XCTAssertEqual(command[0], "/bin/sh")
        XCTAssertTrue(command[2].contains("exec '/Applications/Kodiak Cleaner.app/Contents/MacOS/KodiakCleaner' '--run-schedule' 'abcd1234'"))
        XCTAssertTrue(command[2].contains("bootout gui/$(id -u)/app.kodiakcleaner.schedule.abcd1234"))
        XCTAssertEqual(Schedules.shellQuote("it's"), "'it'\\''s'")
        let data = Schedules.agentData(label: "x", command: command, calendar: [["Hour": 1, "Minute": 2]])!
        let plist = try! PropertyListSerialization.propertyList(from: data, format: nil) as! [String: Any]
        XCTAssertEqual(plist["Label"] as? String, "x")
        XCTAssertNotNil(plist["StartCalendarInterval"])
    }

    func testSaveAndLoad() {
        let saved = Paths.home
        let root = NSTemporaryDirectory() + "kc-sched-\(UUID().uuidString)"
        Paths.home = root
        defer { Paths.home = saved; try? FileManager.default.removeItem(atPath: root) }
        Schedules.save([schedule(["Mon"])])
        XCTAssertEqual(Schedules.load(), [schedule(["Mon"])])
    }
}
