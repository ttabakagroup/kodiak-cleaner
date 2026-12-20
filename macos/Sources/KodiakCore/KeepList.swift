import Foundation

/// The Keep List (Ted, 2026-12-06; the Windows edition's Core Startup/KeepList.cs and the Linux edition's keep_list.py): the
/// launch agents you want to start with this Mac. One button keeps everything that's on now; one button turns off everything
/// that isn't kept (turned off with launchctl, never deleted, so it can be turned back on). Every turn-off is recorded with when
/// and why, and after `reviewDays` days the review asks whether any should come back (sooner when one turned itself back on).
/// Kept in Backups/Triggers History/keep-list.json. Launch daemons (they need the administrator password) and Apple's own are
/// always kept.
public struct KeepList: Codable, Equatable, Sendable {
    public struct Candidate: Equatable, Sendable, Identifiable {
        public var kind: String
        public var key: String
        public var name: String
        public var program: String
        public var on: Bool
        public var isSystem: Bool
        /// Who signed the program (Publishers.swift, checked signature); "" when unsigned. Allowed publishers start without asking.
        public var publisher = ""
        /// One of the Kodiak apps (Ted, 2026-12-20): always allowed, like Apple's own.
        public var isKodiak = false
        public var id: String { KeepList.idOf(kind, key) }

        public init(kind: String, key: String, name: String, program: String, on: Bool, isSystem: Bool, publisher: String = "", isKodiak: Bool = false) {
            self.kind = kind; self.key = key; self.name = name; self.program = program; self.on = on; self.isSystem = isSystem
            self.publisher = publisher; self.isKodiak = isKodiak
        }
    }

    public struct TurnedOff: Codable, Equatable, Sendable, Identifiable {
        public var kind: String
        public var key: String
        public var name: String
        public var program: String
        public var turnedOff: Double
        public var why: String
        public var turnedBackOn: Double?
        public var turnedBackOnBy: String?
        public var reviewed: Double?

        public var id: String { KeepList.idOf(kind, key) }
        public var isOff: Bool { turnedBackOn == nil }
        /// Turned off here, then found on again without Kodiak Cleaner: the program most likely turned itself back on.
        public var cameBack: Bool { turnedBackOn != nil && turnedBackOnBy == KeepList.somethingElse }
    }

    public static let fileName = "keep-list.json"
    public static let somethingElse = "Something else"
    public static let whyNotKept = "Not allowed to start"
    public static let whyYou = "You turned it off"
    public static let defaultReviewDays = 7
    /// The choices for Ask About Turned-Off Items; 0 never asks.
    public static let reviewChoices = [3, 7, 14, 30, 0]

    public var kept: [String] = []
    /// Allowed publishers (Ted, 2026-12-20). Optional so a keep-list.json from before still loads.
    public var publishers: [String]?
    public var turnedOff: [TurnedOff] = []
    public var reviewDays = KeepList.defaultReviewDays
    public var setUp: Double?
    public var askAfter: Double?

    public init() {}

    public static func idOf(_ kind: String, _ key: String) -> String { "\(kind)|\(key)".uppercased() }

    public var isSetUp: Bool { setUp != nil }

    // MARK: Saving

    public static var folder: String { Paths.triggersHistory }

    public static func load(folder: String = KeepList.folder) -> KeepList {
        guard let data = FileManager.default.contents(atPath: folder + "/" + fileName),
              var list = try? JSONDecoder().decode(KeepList.self, from: data) else { return KeepList() }
        if !reviewChoices.contains(list.reviewDays) { list.reviewDays = defaultReviewDays }
        return list
    }

    public func save(folder: String = KeepList.folder) {
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        if let data = try? encoder.encode(self) { try? data.write(to: URL(fileURLWithPath: folder + "/" + KeepList.fileName), options: .atomic) }
    }

    // MARK: The list

    public func isKept(_ c: Candidate) -> Bool { c.isSystem || c.isKodiak || isKeptItself(c) || isAllowedPublisher(c.publisher) }

    /// Allowed by its own tick, not because it's Apple's, a Kodiak app or from an allowed publisher.
    public func isKeptItself(_ c: Candidate) -> Bool { kept.contains { $0.uppercased() == c.id } }

    public var allowedPublishers: [String] { publishers ?? [] }

    public func isAllowedPublisher(_ publisher: String) -> Bool {
        let p = publisher.trimmingCharacters(in: .whitespaces).lowercased()
        return !p.isEmpty && allowedPublishers.contains { $0.trimmingCharacters(in: .whitespaces).lowercased() == p }
    }

    /// Adds the publisher to (or takes it off) the allowed publishers. Returns true when the list changed.
    @discardableResult
    public mutating func allowPublisher(_ publisher: String, _ allow: Bool, now: Date) -> Bool {
        let p = publisher.trimmingCharacters(in: .whitespaces)
        guard !p.isEmpty else { return false }
        let had = isAllowedPublisher(p)
        var list = allowedPublishers.filter { $0.trimmingCharacters(in: .whitespaces).lowercased() != p.lowercased() }
        if allow { list.append(p) }
        publishers = list.sorted { $0.localizedCaseInsensitiveCompare($1) == .orderedAscending }
        if setUp == nil { setUp = now.timeIntervalSince1970 }
        return had != allow
    }

    /// One of the Kodiak apps (Ted, 2026-12-20): the program (or its app) is named Kodiak AND its app's bundle identifier is a
    /// Kodiak one (app.kodiak...). A program that only calls itself Kodiak isn't let through.
    public static func isKodiakProgram(_ program: String, bundleID: String?) -> Bool {
        let parts = program.split(separator: "/").map(String.init)
        let named = parts.contains { $0.lowercased().hasPrefix("kodiak") && ($0.hasSuffix(".app") || $0 == parts.last) }
        return named && (bundleID?.lowercased().hasPrefix("app.kodiak") ?? false)
    }

    public mutating func keep(_ c: Candidate, _ keep: Bool, now: Date) {
        kept.removeAll { $0.uppercased() == c.id }
        if keep { kept.append(c.id) }
        if setUp == nil { setUp = now.timeIntervalSince1970 }
    }

    /// Keep Everything That's On. Returns how many were added.
    @discardableResult
    public mutating func keepAllOn(_ items: [Candidate], now: Date) -> Int {
        var added = 0
        for c in items where c.on && !c.isSystem && !isKept(c) {
            kept.append(c.id)
            added += 1
        }
        if setUp == nil { setUp = now.timeIntervalSince1970 }
        return added
    }

    /// What Turn Off What's Not Kept turns off: on now, not the system's own, not kept. A to Z.
    public func toTurnOff(_ items: [Candidate]) -> [Candidate] {
        items.filter { $0.on && !isKept($0) }.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }

    public func latestIndex(_ id: String) -> Int? {
        turnedOff.indices.filter { turnedOff[$0].id == id.uppercased() }.max { turnedOff[$0].turnedOff < turnedOff[$1].turnedOff }
    }

    public func latest(_ id: String) -> TurnedOff? { latestIndex(id).map { turnedOff[$0] } }

    public mutating func noteTurnedOff(_ c: Candidate, why: String, now: Date) {
        turnedOff.append(TurnedOff(kind: c.kind, key: c.key, name: c.name, program: c.program, turnedOff: now.timeIntervalSince1970, why: why))
    }

    /// Turned back on in Kodiak Cleaner: closes the record (it counts as reviewed) and, with keep, keeps it.
    public mutating func noteTurnedOn(_ c: Candidate, now: Date, keep: Bool) {
        if let i = latestIndex(c.id), turnedOff[i].isOff {
            turnedOff[i].turnedBackOn = now.timeIntervalSince1970
            turnedOff[i].turnedBackOnBy = "You"
            if turnedOff[i].reviewed == nil { turnedOff[i].reviewed = now.timeIntervalSince1970 }
        }
        if keep { self.keep(c, true, now: now) }
    }

    /// Marks records still off whose item is on again (without Kodiak Cleaner) as turned back on by something else.
    @discardableResult
    public mutating func observe(_ items: [Candidate], now: Date) -> [TurnedOff] {
        let on = Set(items.filter(\.on).map(\.id))
        var back: [TurnedOff] = []
        for i in turnedOff.indices where turnedOff[i].isOff && on.contains(turnedOff[i].id) && latestIndex(turnedOff[i].id) == i {
            turnedOff[i].turnedBackOn = now.timeIntervalSince1970
            turnedOff[i].turnedBackOnBy = KeepList.somethingElse
            turnedOff[i].reviewed = nil
            back.append(turnedOff[i])
        }
        return back
    }

    /// Still off for reviewDays days and not reviewed, or turned themselves back on and not looked at. A to Z.
    public func toReview(now: Date) -> [TurnedOff] {
        guard reviewDays > 0 else { return [] }
        let due = now.timeIntervalSince1970 - Double(reviewDays) * 86400
        return turnedOff.indices.filter { i in
            let r = turnedOff[i]
            return r.reviewed == nil && latestIndex(r.id) == i && ((r.isOff && r.turnedOff <= due) || r.cameBack)
        }.map { turnedOff[$0] }.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }

    public func mayAsk(now: Date) -> Bool {
        (askAfter.map { now.timeIntervalSince1970 >= $0 } ?? true) && !toReview(now: now).isEmpty
    }

    public mutating func askLater(now: Date) { askAfter = now.timeIntervalSince1970 + 86400 }

    public mutating func markReviewed(_ ids: [String], now: Date) {
        let wanted = Set(ids.map { $0.uppercased() })
        for i in turnedOff.indices where wanted.contains(turnedOff[i].id) && latestIndex(turnedOff[i].id) == i {
            turnedOff[i].reviewed = now.timeIntervalSince1970
        }
    }

    // MARK: Words

    static func short(_ t: Double?, year: Bool = false) -> String {
        guard let t else { return "?" }
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = year ? "MMM d, yyyy" : "MMM d"
        return f.string(from: Date(timeIntervalSince1970: t))
    }

    /// "Turned off Dec 6, 2026 · Not allowed to start" for a list row.
    public static func describe(_ r: TurnedOff) -> String {
        if r.cameBack { return "Turned off \(short(r.turnedOff)), then turned itself back on \(short(r.turnedBackOn))" }
        if r.isOff { return "Turned off \(short(r.turnedOff, year: true)) · \(r.why)" }
        return "Turned off \(short(r.turnedOff)), turned back on \(short(r.turnedBackOn))"
    }

    /// The review pop-up's heading, in Ted's words.
    public static func reviewIntro(days: Int, count: Int) -> String {
        "\(count == 1 ? "This was" : "These were") turned off in the past \(max(days, 1)) days, or turned \(count == 1 ? "itself" : "themselves") back on. "
            + "Some programs change over time and may need to start with this Mac again. Would you like to turn any back on?"
    }

    public static func reviewLabel(_ days: Int) -> String { days == 0 ? "Never" : "After \(days) Days" }

    // MARK: Launch agents

    /// A Candidate for a trigger, or nil when the Keep List doesn't cover it (only launch agents; daemons need the
    /// administrator password and stay kept, Apple's own are never touched).
    public static func candidate(_ t: Trigger) -> Candidate? {
        // Startup Guard's own agent is Never Start's engine: never listed, never turned off by Turn Off the Rest.
        guard [.userAgent, .globalAgent].contains(t.kind), t.label != StartupGuard.agentLabel, let on = t.enabled else { return nil }
        return Candidate(kind: t.kind.rawValue, key: t.label, name: t.name, program: t.program, on: on, isSystem: false)
    }

    public static func candidates(_ triggers: [Trigger], publishers: [String: Publishers.Info] = [:]) -> [Candidate] {
        triggers.compactMap(candidate).map { c in
            var c = c
            // Kodiak Cleaner's own agents (Startup Guard is already left out) are always allowed.
            if let info = publishers[c.program] { c.publisher = info.publisher; c.isKodiak = info.isKodiak }
            if c.key.lowercased().hasPrefix("app.kodiakcleaner.") { c.isKodiak = true }
            return c
        }.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }

    /// Turns candidates on or off through Triggers.change (backed up and in Triggers History; never deleted) and records each
    /// one. Returns problems ("Name: why").
    public mutating func set(_ items: [Candidate], on: Bool, why: String, triggers: [Trigger], now: Date,
                             change: ([Trigger], Triggers.Action) -> [String: String] = Triggers.change) -> [String] {
        let chosen = items.filter { on || !$0.isSystem }
        let pairs = chosen.compactMap { c in triggers.first { Self.candidate($0)?.id == c.id }.map { (c, $0) } }
        guard !pairs.isEmpty else { return [] }
        let errors = change(pairs.map(\.1), on ? .turnedOn : .turnedOff)
        var problems: [String] = []
        for (c, t) in pairs {
            if let e = errors[t.id] { problems.append("\(c.name): \(e)"); continue }
            if on { noteTurnedOn(c, now: now, keep: true) } else { noteTurnedOff(c, why: why, now: now) }
        }
        return problems
    }
}
