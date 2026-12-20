import Foundation

/// Keep Programs Off and Keep It Off at Startup (Ted, 2026-12-18; the Windows edition's Core Startup/StartupBlocks.cs and App
/// StartupGuard, and the Linux edition's core/startup_guard.py). Every launch agent, launch daemon and cron job that starts a
/// program by itself, now and in Triggers History, grouped by the program it starts. A program you stop is stopped two
/// ways: turned off now (launchctl disable, the crontab marker) and Startup Guard, a launch agent of Kodiak Cleaner's own
/// (app.kodiakcleaner.startup-guard, RunAtLoad) that runs `--startup-guard` when you log in and again three minutes later,
/// turning it off again wherever it put itself back. Blocks live in Triggers History/blocked.json.
///
/// Gap (the OS forces it): apps added under System Settings > Login Items with SMAppService have no file Kodiak Cleaner can
/// turn off; only macOS's own switch changes them, so the window links there.
public enum StartupGuard {
    public static let flag = "--startup-guard"
    public static let agentLabel = "app.kodiakcleaner.startup-guard"
    public static let secondLookSeconds: UInt32 = 180
    public static let fileName = "blocked.json"

    public enum Way: String, Codable, CaseIterable, Sendable {
        case both = "Both", turnOff = "TurnOff", guardOnly = "Guard"
        public var label: String {
            switch self {
            case .both: return "Both Ways (Recommended)"
            case .turnOff: return "Keep It Turned Off"
            case .guardOnly: return "Startup Guard Only"
            }
        }
        public var text: String {
            switch self {
            case .both: return "Both Ways"
            case .turnOff: return "Kept Turned Off"
            case .guardOnly: return "Startup Guard"
            }
        }
    }

    /// Programs whose name says nothing about what they start: matched by their own entry only.
    static let sharedHosts: Set<String> = ["sh", "bash", "zsh", "dash", "env", "python", "python3", "perl", "ruby", "node", "java",
                                           "osascript", "open", "launchctl", "sleep", "nohup", "caffeinate", "exec"]
    static let kinds: Set<Trigger.Kind> = [.userAgent, .globalAgent, .daemon, .cron]

    /// The name to match a program by: the app's name for anything inside an .app ("OneDrive" for
    /// /Applications/OneDrive.app/Contents/MacOS/OneDrive Launcher), else the file name, or "" for shells and unknowns.
    public static func matchName(_ program: String) -> String {
        if let app = Triggers.appName(program) { return app }
        let name = program.split(whereSeparator: { $0 == "/" }).last.map(String.init) ?? ""
        return name.isEmpty || sharedHosts.contains(name) ? "" : name
    }

    public static func location(_ kind: Trigger.Kind) -> String {
        switch kind {
        case .userAgent, .globalAgent: return "Launch Agent"
        case .daemon: return "Launch Daemon"
        case .cron: return "Cron Job"
        default: return Triggers.groupNames[kind] ?? kind.rawValue
        }
    }

    public struct Place: Sendable {
        public var key: String
        public var name: String
        public var location: String
        public var present: Bool
        public var on: Bool
        public var removedOn: Double = 0
        public var timesReturned = 0
        public var exe = ""
        public var trigger: Trigger?
    }

    public struct Program: Identifiable, Sendable {
        public var groupKey: String
        public var name: String
        public var exe: String
        public var places: [Place] = []
        public var id: String { groupKey }

        public var now: [Place] { places.filter(\.present) }
        public var past: [Place] { places.filter { !$0.present } }
        public var timesReturned: Int { places.reduce(0) { $0 + $1.timesReturned } }
        public var startsNow: Bool { places.contains { $0.present && $0.on } }
        public var keepsComingBack: Bool { timesReturned > 0 || now.count > 1 || (!now.isEmpty && !past.isEmpty) }
        /// Startup Guard is offered only for a program that keeps trying to start (Ted, 2026-12-19): it came back after being
        /// turned off or removed, or is back under a new entry after an old one was removed.
        public var cameBackBefore: Bool { timesReturned > 0 || (!now.isEmpty && !past.isEmpty) }

        public var placesText: String {
            var order: [String] = [], counts: [String: Int] = [:]
            for p in now {
                if counts[p.location] == nil { order.append(p.location) }
                counts[p.location, default: 0] += 1
            }
            var text = order.map { counts[$0]! == 1 ? $0 : "\(counts[$0]!) \($0)s" }.joined(separator: " + ")
            if text.isEmpty { text = "Not Starting Now" }
            if !past.isEmpty { text += " (\(past.count) more in the past)" }
            return text
        }

        public var cameBackText: String {
            switch timesReturned {
            case 0: return ""
            case 1: return "Once"
            case 2: return "Twice"
            default: return "\(timesReturned) times"
            }
        }
    }

    public struct Blocked: Codable, Equatable, Sendable {
        public var groupKey: String
        public var name: String
        public var exe = ""
        public var keys: [String] = []
        public var way: Way = .both
        public var remove = false
        public var closeIfRunning = false
        public var blocked: Double = 0
        public var timesStopped = 0
        public var lastStopped: Double = 0
        public var lastStoppedWhat = ""

        public var guarded: Bool { way != .turnOff }

        public var stoppedText: String {
            guard timesStopped > 0 else { return "Hasn't tried to come back" }
            let n = timesStopped == 1 ? "once" : timesStopped == 2 ? "twice" : "\(timesStopped) times"
            return "Stopped again \(n)" + (lastStopped > 0 ? ", last " + Date(timeIntervalSince1970: lastStopped).formatted(date: .abbreviated, time: .shortened) : "")
        }
    }

    public enum Action: String, Sendable { case off, remove }

    public struct Step: Sendable {
        public var groupKey: String
        public var place: Place
        public var action: Action
    }

    public struct Blocks: Codable, Equatable, Sendable {
        public var programs: [Blocked] = []
        public var tell = true
        public var nextWay: Way = .both
        public var nextRemove = false
        public var nextClose = false
        public var onlyComingBack = true
        public var guardLastRan: Double = 0
        public var guardLastResult = ""

        public init() {}

        public var needsGuard: Bool { programs.contains(where: \.guarded) }

        public static func load(folder: String? = nil) -> Blocks {
            let path = (folder ?? Paths.triggersHistory) + "/" + StartupGuard.fileName
            guard let data = FileManager.default.contents(atPath: path),
                  let blocks = try? JSONDecoder().decode(Blocks.self, from: data) else { return Blocks() }
            return blocks
        }

        public func save(folder: String? = nil) {
            let folder = folder ?? Paths.triggersHistory
            try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
            let encoder = JSONEncoder()
            encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
            if let data = try? encoder.encode(self) {
                try? data.write(to: URL(fileURLWithPath: folder + "/" + StartupGuard.fileName), options: .atomic)
            }
        }

        public func find(_ groupKey: String) -> Blocked? { programs.first { $0.groupKey == groupKey } }

        public func match(key: String, exe: String) -> Blocked? {
            programs.first { $0.keys.contains(key) } ?? (exe.isEmpty ? nil : programs.first { $0.exe == exe })
        }

        @discardableResult
        public mutating func block(_ program: Program, way: Way, remove: Bool, close: Bool, now: Date = Date()) -> Blocked {
            var b = find(program.groupKey) ?? Blocked(groupKey: program.groupKey, name: program.name, blocked: now.timeIntervalSince1970)
            b.name = program.name
            b.exe = program.exe
            b.way = way
            b.remove = remove
            b.closeIfRunning = close
            for p in program.places where !b.keys.contains(p.key) { b.keys.append(p.key) }
            programs.removeAll { $0.groupKey == b.groupKey }
            programs.append(b)
            programs.sort { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
            return b
        }

        @discardableResult
        public mutating func unblock(_ groupKey: String) -> Bool {
            let before = programs.count
            programs.removeAll { $0.groupKey == groupKey }
            return programs.count != before
        }

        /// What to change now. Entries already off are left alone unless removing; entries with no switch are removed.
        public func plan(_ places: [Place], guardOnly: Bool) -> [Step] {
            var steps: [Step] = []
            for place in places where place.present {
                guard let b = match(key: place.key, exe: place.exe), !(guardOnly && !b.guarded) else { continue }
                let canOff = place.trigger.map { $0.canToggle && !$0.isProtected } ?? true
                let canRemove = place.trigger?.canRemove ?? true
                let action: Action = (b.remove && canRemove) || !canOff ? .remove : .off
                if action == .off && !place.on { continue }
                if action == .remove && !canRemove { continue }
                steps.append(Step(groupKey: b.groupKey, place: place, action: action))
            }
            return steps
        }

        public mutating func noteStopped(_ groupKey: String, what: String, now: Date = Date()) {
            guard let i = programs.firstIndex(where: { $0.groupKey == groupKey }) else { return }
            programs[i].timesStopped += 1
            programs[i].lastStopped = now.timeIntervalSince1970
            programs[i].lastStoppedWhat = what
        }
    }

    public static func notice(_ stoppedNames: [String]) -> String? {
        var names: [String] = []
        for n in stoppedNames where !names.contains(n) { names.append(n) }
        guard let first = names.first else { return nil }
        let who = names.count == 1 ? first : names.count == 2 ? "\(first) and \(names[1])" : "\(first) and \(names.count - 1) more"
        let one = names.count == 1
        return "Startup Guard stopped \(who) from starting by itself again. \(one ? "It" : "They") had put \(one ? "itself" : "themselves") back."
    }

    // MARK: Grouping

    /// How many times Kodiak Cleaner turned each entry off or removed it (not put back since), by path (cron: line).
    static func returnedCounts(_ history: [Triggers.HistoryEntry]) -> [String: Int] {
        var counts: [String: Int] = [:]
        for e in history where (e.action == .removed || e.action == .turnedOff) && !e.restored {
            counts[key(kind: e.kind, path: e.path, cronLine: e.cronLine), default: 0] += 1
        }
        return counts
    }

    /// A key that stays the same between reads: the plist's path, or the cron line.
    public static func key(kind: Trigger.Kind, path: String, cronLine: String) -> String {
        kind == .cron ? "cron:" + cronLine : path
    }

    public static func key(_ t: Trigger) -> String { key(kind: t.kind, path: t.path, cronLine: t.cronLine) }

    /// The program a past entry started, from its backup copy (agents) or its line (cron).
    public static func pastProgram(_ e: Triggers.HistoryEntry) -> String {
        if e.kind == .cron { return Triggers.cronJobs(e.cronLine).first?.program ?? "" }
        return Triggers.launchItem(kind: e.kind, path: e.backup, overrides: [:])?.program ?? ""
    }

    /// Programs that start by themselves, now and before, A to Z. `history` newest first (as Triggers.history()).
    public static func group(_ current: [Trigger], history: [Triggers.HistoryEntry],
                             pastProgram: (Triggers.HistoryEntry) -> String = StartupGuard.pastProgram) -> [Program] {
        var groups: [String: Program] = [:]
        let present = Set(current.map { key($0) })
        let counts = returnedCounts(history)

        func add(_ exe: String, name: String, entryKey: String, place: Place) {
            let g = exe.isEmpty ? "entry:" + entryKey : "exe:" + exe
            var program = groups[g] ?? Program(groupKey: g, name: name, exe: exe)
            var place = place
            place.exe = exe
            program.places.append(place)
            groups[g] = program
        }

        for t in current where kinds.contains(t.kind) && t.canToggle && !t.isProtected && t.label != agentLabel {
            let k = key(t)
            let on = t.enabled != false
            add(matchName(t.program), name: t.name, entryKey: k,
                place: Place(key: k, name: t.name, location: location(t.kind), present: true, on: on,
                             timesReturned: on ? counts[k] ?? 0 : 0, trigger: t))
        }
        var seen = Set<String>()
        for e in history where e.action == .removed && !e.restored && kinds.contains(e.kind) && e.label != agentLabel {
            let k = key(kind: e.kind, path: e.path, cronLine: e.cronLine)
            if present.contains(k) || seen.contains(k) { continue }
            seen.insert(k)
            add(matchName(pastProgram(e)), name: e.name, entryKey: k,
                place: Place(key: k, name: e.name, location: location(e.kind), present: false, on: false, removedOn: e.date))
        }
        return groups.values.map { g -> Program in
            var g = g
            let pool = g.now.isEmpty ? g.places : g.now
            if let best = pool.min(by: { $0.name.count < $1.name.count }) { g.name = best.name }
            g.places.sort { a, b in a.present != b.present ? a.present : a.name.lowercased() < b.name.lowercased() }
            return g
        }.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }

    /// Keys of the triggers a block covers (the Triggers page's Kept Off at Startup chip).
    public static func blockedKeys(_ current: [Trigger], _ blocks: Blocks) -> Set<String> {
        guard !blocks.programs.isEmpty else { return [] }
        return Set(current.filter { blocks.match(key: key($0), exe: matchName($0.program)) != nil }.map { key($0) })
    }

    // MARK: Doing it

    /// Startup Guard's question (Ted, 2026-12-19: "it looks like this has already been turned off once before. Would you like
    /// us to enable Startup Guard to prevent it from happening again?").
    public static func guardQuestion(_ programs: [Program], system: String = "this Mac") -> String {
        if programs.count == 1 {
            let p = programs[0]
            let times = p.timesReturned > 1 ? " \(p.cameBackText.lowercased())" : ""
            return "It looks like \(p.name) was turned off or removed before and came back\(times). Would you like to turn on Startup Guard to keep it from starting with \(system) again?"
        }
        return "It looks like these \(programs.count) programs were turned off or removed before and came back. Would you like to turn on Startup Guard to keep them from starting with \(system) again?"
    }

    public static func readPrograms() -> [Program] {
        group(Triggers.list(includeSystem: true, includeApple: false), history: Triggers.history())
    }

    /// Carries the steps out through Triggers.change (backed up, in Triggers History). Launch daemons need the
    /// administrator password: skipped at login and on a page's own look. Returns (done, problems).
    static func apply(_ steps: [Step], askAdmin: Bool) -> (done: [Step], problems: [String]) {
        var done: [Step] = [], problems: [String] = []
        var batches: [Triggers.Action: [Step]] = [:]
        for s in steps {
            guard let t = s.place.trigger else { continue }
            if t.needsAdmin && !askAdmin { problems.append("\(s.place.name): needs the administrator password"); continue }
            batches[s.action == .remove ? .removed : .turnedOff, default: []].append(s)
        }
        for (action, list) in batches {
            let errors = Triggers.change(list.compactMap(\.place.trigger), to: action)
            for s in list {
                if let error = errors[s.place.trigger!.id] { problems.append("\(s.place.name): \(error)"); continue }
                done.append(s)
                ActivityLog.log("Startup Guard", "\(s.place.name): \(s.action == .remove ? "removed" : "turned off") \(s.place.location)")
            }
        }
        return (done, problems)
    }

    /// Close It If It Starts Anyway: ends this person's processes with the program's name.
    static func closeProgram(_ b: Blocked) -> Bool {
        guard b.closeIfRunning, !b.exe.isEmpty else { return false }
        let result = Run.program("/usr/bin/pkill", ["-x", "-U", "\(FS.userID)", b.exe], timeout: 10)
        if result.code == 0 { ActivityLog.log("Startup Guard", "Closed \(b.exe) (it started anyway)") }
        return result.code == 0
    }

    static func report(_ title: String, _ lines: [String]) { _ = ToolReport.save("Startup", title, lines) }

    static func describe(_ s: Step, _ blocks: Blocks) -> String {
        "\(blocks.find(s.groupKey)?.name ?? s.place.name): \(s.action == .remove ? "removed" : "turned off") \(s.place.location) '\(s.place.name)'"
    }

    /// Keep It Off at Startup. Returns the problems.
    public static func block(_ programs: [Program], way: Way, remove: Bool, close closeIt: Bool, executable: String) -> [String] {
        var blocks = Blocks.load()
        for p in programs {
            blocks.block(p, way: way, remove: remove, close: closeIt)
            ActivityLog.log("Startup Guard", "Blocked '\(p.name)' (\(way.text))")
        }
        blocks.save()
        let (done, problems) = apply(blocks.plan(programs.flatMap(\.now), guardOnly: false), askAdmin: true)
        for p in programs { if let b = blocks.find(p.groupKey) { _ = closeProgram(b) } }
        let guardProblem = syncAgent(blocks, executable: executable)
        report("Startup Guard", programs.map { "Blocked \($0.name)." } + done.map { describe($0, blocks) } + problems
               + (guardProblem.map { ["Startup Guard: " + $0] } ?? []))
        return problems + (guardProblem.map { ["Startup Guard: " + $0] } ?? [])
    }

    /// Let It Start Again: the block goes and entries that are off are turned back on. Returns the problems.
    public static func unblock(_ programs: [Program], executable: String) -> [String] {
        var blocks = Blocks.load()
        var problems: [String] = []
        for p in programs {
            blocks.unblock(p.groupKey)
            let off = p.now.filter { !$0.on }.compactMap(\.trigger).filter { $0.canToggle && !$0.isProtected }
            let errors = off.isEmpty ? [:] : Triggers.change(off, to: .turnedOn)
            problems += off.compactMap { t in errors[t.id].map { "\(t.name): \($0)" } }
            ActivityLog.log("Startup Guard", "Let '\(p.name)' start by itself again")
        }
        blocks.save()
        _ = syncAgent(blocks, executable: executable)
        report("Let It Start Again", programs.map { "Let \($0.name) start by itself again." } + problems)
        return problems
    }

    /// Startup Guard's look (at login, or when Triggers or Startup loads). Returns the notice text, or nil.
    public static func enforce(signIn: Bool, askAdmin: Bool? = nil, now: Date = Date()) -> String? {
        var blocks = Blocks.load()
        guard !blocks.programs.isEmpty else { return nil }
        let places = group(Triggers.list(includeSystem: true, includeApple: false), history: []).flatMap(\.now)
        let (done, problems) = apply(blocks.plan(places, guardOnly: signIn), askAdmin: askAdmin ?? !signIn)
        var stopped: [String] = []
        var whats: [String: [String]] = [:]
        for s in done {
            if whats[s.groupKey] == nil { stopped.append(s.groupKey) }
            whats[s.groupKey, default: []].append("\(s.place.location) '\(s.place.name)'")
        }
        for g in stopped { blocks.noteStopped(g, what: whats[g]!.joined(separator: ", "), now: now) }
        let closed = signIn ? blocks.programs.filter(\.guarded).filter { closeProgram($0) }.count : 0
        if signIn {
            blocks.guardLastRan = now.timeIntervalSince1970
            if done.isEmpty && closed == 0 {
                blocks.guardLastResult = "Nothing had come back."
            } else {
                blocks.guardLastResult = "Stopped \(done.count) \(done.count == 1 ? "entry" : "entries")"
                    + (problems.isEmpty ? "" : ", \(problems.count) couldn't be changed") + (closed > 0 ? ", closed \(closed)" : "") + "."
            }
        }
        blocks.save()
        if !done.isEmpty || !problems.isEmpty {
            report(signIn ? "Startup Guard" : "Stopped Again", done.map { describe($0, blocks) } + problems)
        }
        return blocks.tell ? notice(stopped.compactMap { blocks.find($0)?.name }) : nil
    }

    // MARK: The login agent

    public static func agentData(executable: String) -> Data? {
        Schedules.agentData(label: agentLabel, command: Schedules.command(executable, [flag], label: agentLabel), atLoad: true)
    }

    /// Installs the launch agent when a block needs it and removes it when none does. Returns a problem, or nil.
    @discardableResult
    public static func syncAgent(_ blocks: Blocks, executable: String) -> String? {
        guard blocks.needsGuard else {
            if FS.exists(Schedules.agentPath(agentLabel)) {
                Schedules.uninstall(agentLabel)
                ActivityLog.log("Startup Guard", "Login agent removed (nothing left for it to watch)")
            }
            return nil
        }
        guard !executable.isEmpty, let data = agentData(executable: executable) else { return "Couldn't make the launch agent." }
        return Schedules.install(agentLabel, data)
    }
}
