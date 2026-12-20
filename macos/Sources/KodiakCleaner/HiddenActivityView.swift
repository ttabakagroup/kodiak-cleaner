import AppKit
import KodiakCore
import SwiftUI
import UserNotifications

/// Hidden Activity (Ted, 2026-12-09; the Windows edition 0.9.56's Resource Watch > Hidden Activity, Linux's
/// ui/hidden_activity.py): the part of Resource Watch that looks for what's easy to miss, and the timer that checks 2 minutes
/// after Kodiak Cleaner starts and every 6 hours while Resource Watch records. Each check is saved as a report (Reports/Resource
/// Watch); a miner, a hidden process or unexplained use gets one notification a day. Logic in KodiakCore/HiddenActivity.swift.
@MainActor
final class HiddenActivityWatch: ObservableObject {
    static let shared = HiddenActivityWatch()
    @Published private(set) var last: HiddenActivity.Result?
    @Published private(set) var report = ""
    @Published private(set) var checking = false
    private var timer: Timer?
    private var notified: [String: String] = [:]

    func start() {
        DispatchQueue.main.asyncAfter(deadline: .now() + 120) {
            HiddenActivityWatch.shared.check(automatic: true)
            HiddenActivityWatch.shared.timer = Timer.scheduledTimer(withTimeInterval: 6 * 3600, repeats: true) { _ in
                Task { @MainActor in HiddenActivityWatch.shared.check(automatic: true) }
            }
        }
    }

    func check(automatic: Bool = false) {
        let s = AppModel.shared.settings
        let recorder = ResourceRecorder.shared
        guard !checking else { return }
        if automatic, !(s.resourceWatch && s.resourceHiddenActivity && recorder.running) { return }
        checking = true
        let days = s.resourceNewServiceDays
        let recent = Date().timeIntervalSince(recorder.lastTime) < 40 ? recorder.lastProcesses : []
        let extra = recorder.inProgress
        let own = recorder.ownUse
        Task.detached(priority: .utility) {
            let result = Self.collect(days: days, processes: recent, extra: extra, own: own)
            var path = ""
            var finished = result
            do { path = try HiddenActivity.saveReport(result) } catch { finished.problems.append("Report: \(error.localizedDescription)") }
            await MainActor.run { HiddenActivityWatch.shared.done(finished, path, automatic: automatic) }
        }
    }

    private func done(_ result: HiddenActivity.Result, _ path: String, automatic: Bool) {
        checking = false
        last = result
        report = path
        if automatic { notify(result) }
    }

    private func notify(_ r: HiddenActivity.Result) {
        guard AppModel.shared.settings.resourceUnusual, AppModel.shared.settings.notices.shows(.resourceWatch),
              Bundle.main.bundleIdentifier != nil else { return }
        let f = DateFormatter(); f.dateFormat = "yyyy-MM-dd"
        let today = f.string(from: Date())
        var lines: [String] = []
        for (key, found, text) in [("miner", !r.miners.isEmpty, "a crypto miner"), ("hidden", !r.hidden.isEmpty, "a hidden process"),
                                   ("unseen", r.unseen.warn, "processor use no program accounts for")] where found && notified[key] != today {
            notified[key] = today
            lines.append(text)
        }
        guard !lines.isEmpty else { return }
        let center = UNUserNotificationCenter.current()
        center.requestAuthorization(options: [.alert]) { granted, _ in
            guard granted else { return }
            let content = UNMutableNotificationContent()
            content.title = "Hidden Activity Found"
            content.body = "Resource Watch found " + lines.joined(separator: ", ") + ". Open Resource Watch to see Hidden Activity."
            let id = "hidden-activity-\(UUID().uuidString)"
            center.add(UNNotificationRequest(identifier: id, content: content, trigger: nil))
            Task { @MainActor in SystemNotices.takeDownLater(id, kind: .warning) }
        }
    }

    // MARK: Reading the Mac (off the main thread; every part that fails is listed under Couldn't Read)

    nonisolated static func run(_ tool: String, _ arguments: [String], errors: Bool = false) -> String {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: tool)
        process.arguments = arguments
        let pipe = Pipe()
        if errors { process.standardError = pipe; process.standardOutput = FileHandle.nullDevice } else { process.standardOutput = pipe; process.standardError = FileHandle.nullDevice }
        do { try process.run() } catch { return "" }
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        return String(decoding: data, as: UTF8.self)
    }

    nonisolated static func signer(_ path: String) -> String {
        guard path.hasPrefix("/"), FileManager.default.fileExists(atPath: path) else { return "" }
        return HiddenActivity.parseSigner(run("/usr/bin/codesign", ["-dv", "--verbose=2", path], errors: true))
    }

    nonisolated static func path(_ pid: Int32) -> String {
        var buffer = [CChar](repeating: 0, count: 4096)
        return proc_pidpath(pid, &buffer, UInt32(buffer.count)) > 0 ? String(cString: buffer) : ""
    }

    /// {pid: remote ports} of established TCP connections (the person's own processes without an administrator).
    nonisolated static func remotePorts() -> [Int32: Set<Int>] {
        var found: [Int32: Set<Int>] = [:]
        var pid: Int32?
        for line in run("/usr/sbin/lsof", ["-nP", "-iTCP", "-sTCP:ESTABLISHED", "-F", "pn"]).split(separator: "\n") {
            if line.hasPrefix("p") { pid = Int32(line.dropFirst()) }
            else if line.hasPrefix("n"), let pid, let arrow = line.range(of: "->"), let port = Int(line[arrow.upperBound...].split(separator: ":").last ?? "") {
                found[pid, default: []].insert(port)
            }
        }
        return found
    }

    nonisolated static func collect(days: Int, processes recent: [RunningProcess], extra: [ResourceWatch.Row],
                                    own: HiddenActivity.OwnUseGuard) -> HiddenActivity.Result {
        var r = HiddenActivity.Result()
        r.days = days
        r.own = own
        let now = Date()
        let processes = recent.isEmpty ? Processes.snapshot() : recent
        let byPath = Dictionary(processes.map { ($0.path, $0.pid) }, uniquingKeysWith: { a, _ in a })
        // Services: launchd daemons and agents added in the period.
        let loaded = HiddenActivity.parseLaunchctl(run("/bin/launchctl", ["list"]))
        r.newServices = HiddenActivity.newServices(days: days, now: now).map { s in
            var s = s
            s.pid = loaded[s.label].flatMap { $0 > 0 ? $0 : nil } ?? byPath[s.program] ?? 0
            s.loaded = loaded[s.label] != nil || s.pid > 0
            s.signer = signer(s.program)
            return s
        }
        // Programs that run on and off.
        r.onAndOff = HiddenActivity.onAndOff(HiddenActivity.readRuns(fromHour: Int((now.timeIntervalSince1970 - Double(days) * 86400) / 3600)),
                                             fromHour: Int((now.timeIntervalSince1970 - Double(days) * 86400) / 3600))
        // Hidden processes.
        r.hidden = HiddenActivity.findHidden(listed: { Set(Processes.snapshot().map(\.pid)) }, alive: HiddenActivity.isAlive, path: path)
        // Unexplained use: the last 16 days of hour rows plus the hour so far.
        var rows = extra
        for day in 0..<16 {
            rows += ResourceWatch.readRows(ResourceWatch.dayFile(Int((now.timeIntervalSince1970 - Double(day) * 86400) / 3600), ResourceWatch.folder))
        }
        r.unseen = HiddenActivity.summarizeUnseen(rows, now: now.timeIntervalSince1970)
        // Miners: command lines and connections; a likely (not certain) one that turns out signed is dropped.
        var commands: [Int32: String] = [:]
        for line in run("/bin/ps", ["-axww", "-o", "pid=,command="]).split(separator: "\n") {
            let trimmed = line.trimmingCharacters(in: .whitespaces)
            guard let space = trimmed.firstIndex(of: " "), let pid = Int32(trimmed[..<space]) else { continue }
            commands[pid] = String(trimmed[space...]).trimmingCharacters(in: .whitespaces)
        }
        let ports = remotePorts()
        for p in processes {
            guard var miner = HiddenActivity.judgeMiner(name: p.name, path: p.path, pid: p.pid, command: commands[p.pid] ?? "", ports: ports[p.pid] ?? [],
                                                        cpu: p.cpu / Double(Processes.cores), signed: false) else { continue }
            if !miner.certain, !signer(p.path).isEmpty { continue }
            if r.miners.contains(where: { $0.path == miner.path && !miner.path.isEmpty }) { continue }
            miner.name = miner.name.isEmpty ? p.name : miner.name
            r.miners.append(miner)
        }
        r.ai = HiddenActivity.findAI(processes.map { (name: $0.name, path: $0.path) })
        return r
    }
}

/// A read-only table in the look of the other Resource Watch lists: a header row, alternating rows, an empty note.
struct HiddenTable: View {
    var columns: [(String, CGFloat?)]
    var rows: [[String]]
    var empty: String
    var height: CGFloat = 150
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 8) {
                ForEach(Array(columns.enumerated()), id: \.offset) { _, c in cell(c.0, c.1).font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted) }
            }
            .padding(.horizontal, 12).padding(.vertical, 8)
            ListBox {
                ForEach(Array(rows.enumerated()), id: \.offset) { index, row in
                    HStack(spacing: 8) {
                        ForEach(Array(zip(columns, row).enumerated()), id: \.offset) { _, pair in
                            cell(pair.1, pair.0.1).font(theme.body(12)).foregroundStyle(theme.text)
                        }
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(row.joined(separator: "\n"))
                    .accessibilityElement(children: .combine)
                }
                if rows.isEmpty { Caption(empty).padding(20) }
            }
            .frame(height: height)
        }
    }

    @ViewBuilder private func cell(_ text: String, _ width: CGFloat?) -> some View {
        if let width { Text(text).lineLimit(1).frame(width: width, alignment: .leading) }
        else { Text(text).lineLimit(1).frame(maxWidth: .infinity, alignment: .leading) }
    }
}

/// The view inside Resource Watch: the same cards, order and labels as Windows and Linux.
struct HiddenActivityView: View {
    @ObservedObject var watch = HiddenActivityWatch.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var simple = AppModel.shared.startsSimple("resources")

    var body: some View {
        let r = watch.last
        let odd = r?.onAndOff.filter { $0.unexplained } ?? []
        VStack(alignment: .leading, spacing: 12) {
            Card {
                HStack(alignment: .top, spacing: 12) {
                    Text("Hidden Activity").font(theme.display(17)).foregroundStyle(theme.text)
                    VStack(alignment: .leading, spacing: 4) {
                        Segmented(options: [("simple", "Simple"), ("advanced", "Advanced")],
                                  selection: Binding(get: { simple ? "simple" : "advanced" }, set: { simple = $0 == "simple"; model.rememberView("resources", simple: simple) }))
                        Caption(ToolViews.hint("resources", last: model.settings.toolViews))
                    }
                    Spacer()
                    Button("Open Report") { openReport() }.kcButton(.secondary)
                    Button("Check Now") { watch.check() }.kcButton(.primary).disabled(watch.checking)
                }
                Text(watch.checking ? "Checking services, processes, miners and AI tools…" : r?.headline ?? "Not checked yet. Check Now looks for new services, hidden processes, miners and AI tools.")
                    .font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                if let r { Caption("Checked \(r.checked.formatted(date: .abbreviated, time: .shortened)) · saved in Reports/Resource Watch" + (r.problems.isEmpty ? "" : " · couldn't read: " + r.problems.map { String($0.split(separator: ":").first ?? "") }.joined(separator: ", "))) }
                if watch.checking { ProgressView().progressViewStyle(.linear) }
            }
            if !simple || !(r?.miners.isEmpty ?? true) {
                Card(title: "Crypto Miners") {
                    if !(r?.miners.isEmpty ?? true) { WarningBanner(text: HiddenActivity.minerWarning) }
                    HiddenTable(columns: [("Program", nil), ("Found", 120), ("Signs", 420), ("Process", 110)],
                                rows: (r?.miners ?? []).map { [$0.name, $0.certain ? "Crypto Miner" : "Likely Miner", $0.signs.joined(separator: "; "), "Process \($0.pid)"] },
                                empty: "Known crypto miners, and programs with mining settings or connections, show here after Check Now.")
                }
            }
            if !simple || !(r?.hidden.isEmpty ?? true) {
                Card(title: "Hidden Processes", subtitle: "Every process number is tried and compared with the process list. A running process missing from the list is hiding, which programs rarely do and malware often does.") {
                    if !(r?.hidden.isEmpty ?? true) { WarningBanner(text: HiddenActivity.hiddenWarning) }
                    HiddenTable(columns: [("Program", nil), ("Process", 120)],
                                rows: (r?.hidden ?? []).map { [$0.path.isEmpty ? "Couldn't be read" : ($0.path as NSString).lastPathComponent, "Process \($0.pid)"] },
                                empty: "Processes hiding from the process list show here. None is good news.")
                }
            }
            if !simple || (r?.unseen.warn ?? false) {
                Card(title: "Use No Program Accounts For") {
                    let u = r?.unseen ?? HiddenActivity.UnseenSummary()
                    Caption((u.warn ? "\(u.highHours) of \(u.hours) hours over 8%. " : "Within the usual range. ")
                            + String(format: "Last day: %.1f%% of the processor on average", u.lastDay)
                            + (u.usual >= 0 ? String(format: " (usual %.1f%%)", u.usual) : " (not enough history yet for the usual level)")
                            + ". A little is normal: programs that start and end between two snapshots.")
                    if u.warn { WarningBanner(text: HiddenActivity.unseenWarning) }
                }
            }
            if !simple || !odd.isEmpty {
                Card(title: "Programs That Run On and Off") {
                    Caption(!odd.isEmpty ? "\(odd.count) \(odd.count == 1 ? "program" : "programs") that nothing on this Mac explains."
                            : (r?.onAndOff.isEmpty ?? true) ? "No program started and stopped again in a pattern over several days." : "Every program that runs on and off has a reason, shown beside it.")
                    HiddenTable(columns: [("Program", nil), ("Why It Runs", 260), ("Runs", 220), ("Started By", 160)],
                                rows: (simple ? odd : r?.onAndOff ?? []).map { [$0.name, $0.reason.isEmpty ? "Nothing on this Mac explains it" : $0.reason,
                                                                                 "\($0.runs) runs in \($0.hours) hours on \($0.days) days", $0.parents.joined(separator: ", ")] },
                                empty: "Programs that start and end again within 10 minutes, in 3 different hours on 2 or more days, show here while Resource Watch records.")
                }
            }
            if !simple {
                Card {
                    HStack {
                        Text("Services Added in the Last \(model.settings.resourceNewServiceDays) Days").font(theme.display(17)).foregroundStyle(theme.text)
                        Spacer()
                        Segmented(options: HiddenActivity.dayChoices.map { (String($0), "\($0) Days") },
                                  selection: Binding(get: { String(model.settings.resourceNewServiceDays) },
                                                     set: { model.settings.resourceNewServiceDays = Int($0) ?? 30; watch.check() }))
                    }
                    Caption("Each new launchd daemon or agent, the program it runs and its process now. They start with the Mac or at sign-in and daemons run with full rights, so one you don't recognise is worth a look.")
                    HiddenTable(columns: [("Service", nil), ("Added", 110), ("Type", 110), ("State", 150), ("Signed By", 200), ("Program", 220)],
                                rows: (r?.newServices ?? []).map { [$0.label, $0.added.formatted(date: .abbreviated, time: .omitted), $0.kind,
                                                                    $0.pid > 0 ? "Running, process \($0.pid)" : $0.loaded ? "Loaded" : "Not loaded",
                                                                    $0.signer.isEmpty ? "Not signed" : $0.signer, $0.program] },
                                empty: "Services added in this period show here after Check Now.")
                }
            }
            if !simple || !(r?.ai.isEmpty ?? true) {
                Card(title: "AI Tools and Programs That Watch") {
                    if !(r?.ai.isEmpty ?? true) { WarningBanner(text: HiddenActivity.aiWarning) }
                    HiddenTable(columns: [("Program", nil), ("What It Did", 300), ("What It Can See", 320)],
                                rows: (r?.ai ?? []).map { [$0.name, $0.signs.joined(separator: "; "), HiddenActivity.seesText($0.sees)] },
                                empty: "AI tools that are running show here.")
                }
            }
            Card(title: "Kodiak Cleaner's Own Use") {
                let o = ResourceRecorder.shared.ownUse
                Caption(String(format: "Processor %.2f%% · memory %@ · history written today %@. ", o.cpuPercent, formatBytes(o.memory), formatBytes(o.written)) + o.modeText)
                if !simple {
                    HiddenTable(columns: [("Measure", nil), ("Now", 140), ("Budget and What Happens", 460)],
                                rows: [["Processor, Last 10 Minutes", String(format: "%.2f%%", o.cpuPercent), "Budget 2%; over it for 10 minutes slows snapshots to every 15 seconds"],
                                       ["Memory", formatBytes(o.memory), "Budget 500 MB, then unused memory is handed back"],
                                       ["Memory Climbing Steadily", o.growing ? "Yes" : "No", "Checked every 10 minutes over 6 hours, to catch a leak"],
                                       ["Threads", String(o.threads), ""],
                                       ["History Written Today", formatBytes(o.written), "Budget 64 MB a day; the hour so far is saved every 5 minutes"]]
                                    + o.events.map { ["Note", "", $0] },
                                empty: "Kodiak Cleaner's own use shows here while Resource Watch records.", height: 210)
                }
            }
            if !simple {
                Card(title: "Options") {
                    SwitchRow(title: "Check Automatically",
                              help: "Two minutes after Kodiak Cleaner starts and every 6 hours while Resource Watch records. Each check replaces the day's report, and a miner, hidden process or unexplained use gets one notification a day (with Warn Me About Unusual Use on).",
                              isOn: $model.settings.resourceHiddenActivity)
                }
            }
        }
        .onAppear { if watch.last == nil, !watch.checking { watch.check() } }
    }

    private func openReport() {
        let path = watch.report.isEmpty ? HiddenActivity.reportsFolder : watch.report
        try? FileManager.default.createDirectory(atPath: HiddenActivity.reportsFolder, withIntermediateDirectories: true)
        NSWorkspace.shared.open(URL(fileURLWithPath: path))
    }
}

/// A finding to act on that deletes nothing: the danger banner's look without its delete line or stripe (Windows'
/// WarningBanner).
struct WarningBanner: View {
    var text: String
    @Environment(\.theme) private var theme

    var body: some View {
        HStack(alignment: .top, spacing: 12) {
            Image(systemName: "exclamationmark").font(.system(size: 12, weight: .bold)).foregroundStyle(theme.dangerFg)
                .frame(width: 26, height: 26).background(Circle().fill(theme.dangerBg)).accessibilityHidden(true)
            Text(text).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.warnText).fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 0)
        }
        .padding(12)
        .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.warnBg))
        .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(theme.danger, lineWidth: 2))
        .accessibilityElement(children: .combine)
    }
}
