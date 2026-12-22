import AppKit
import KodiakCore
import LocalAuthentication
import SwiftUI

/// Guard My Choices (Ted 2026-12-20, as Windows 0.9.78's ChoiceGuard and Linux 0.8.52's ui/choice_guard.py; rules in
/// KodiakCore/Guards.swift): a minute after start and every 10 minutes while Kodiak Cleaner is open or in the menu bar.
/// Privacy Guard turns back on a privacy switch you turned on; Hosts File Guard asks Keep the Change or Put It Back; Browser
/// Guard tells you about new extensions and changed home pages, start pages and search engines.
@MainActor
final class ChoiceGuardWatch {
    static let shared = ChoiceGuardWatch()
    private var timer: Timer?
    private var checking = false
    private var askingHosts = false

    func start() {
        DispatchQueue.main.asyncAfter(deadline: .now() + ChoiceGuards.firstLook) { ChoiceGuardWatch.shared.check() }
        timer = Timer.scheduledTimer(withTimeInterval: ChoiceGuards.every, repeats: true) { _ in
            Task { @MainActor in ChoiceGuardWatch.shared.check() }
        }
    }

    private func on(_ key: String) -> Bool {
        let s = AppModel.shared.settings
        return s.guardMyChoices && !s.guardsOff.contains(key)
    }

    /// Turning a guard on (again) starts its first look fresh; privacy choices stay, they were made in Kodiak Cleaner.
    func turnedOn() {
        var state = GuardState.load()
        state.hosts = nil
        state.extensions = nil
        state.pages = [:]
        state.save()
    }

    struct Found: Sendable {
        var put: [String] = []
        var refused: [String] = []
        var browser: [String] = []
        var hostsBefore: String?
        var hostsNow: String?
        var hostsChange = ""
    }

    func check(then: (() -> Void)? = nil) {
        guard !checking, AppModel.shared.settings.guardMyChoices else { then?(); return }
        checking = true
        let privacy = on(ChoiceGuards.privacy), hosts = on(ChoiceGuards.hostsFile), browser = on(ChoiceGuards.browser)
        Task.detached(priority: .utility) {
            var state = GuardState.load()
            var found = Found()
            if privacy { ChoiceGuardWatch.checkPrivacy(&state, &found) }
            if hosts { ChoiceGuardWatch.checkHosts(&state, &found) }
            if browser { ChoiceGuardWatch.checkBrowsers(&state, &found) }
            state.save()
            let result = found
            await MainActor.run {
                ChoiceGuardWatch.shared.checking = false
                ChoiceGuardWatch.shared.show(result)
                then?()
            }
        }
    }

    nonisolated static func checkPrivacy(_ state: inout GuardState, _ found: inout Found) {
        let all = Dictionary(uniqueKeysWithValues: PrivacySwitches.all.map { ($0.id, $0) })
        guard let chosen = state.privacy else {
            state.privacy = PrivacySwitches.all.filter { PrivacySwitches.isOn($0) }.map(\.id).sorted()   // first look: what's on now
            return
        }
        let back = ChoiceGuards.turnedBack(chosen) { id in all[id].map { PrivacySwitches.isOn($0) } }
        var changed: [PrivacySwitches.Switch] = []
        for id in back {
            guard let s = all[id] else { continue }
            if PrivacySwitches.set(s, on: true).isEmpty { found.put.append(s.title); changed.append(s) } else { found.refused.append(s.title) }
        }
        PrivacySwitches.restarts(changed).forEach(PrivacySwitches.restart)
        if !found.put.isEmpty {
            ActivityLog.log("Privacy Guard", "Turned back on after something turned them off: " + found.put.joined(separator: ", "))
            ToolReport.save(ChoiceGuards.tool, "Privacy Guard",
                            ["Something turned these privacy switches off, so Privacy Guard turned them back on:"] + found.put.map { "  " + $0 })
        }
        if !found.refused.isEmpty {
            ActivityLog.log("Privacy Guard", "Turned off by something else and couldn't be put back: " + found.refused.joined(separator: ", "))
        }
    }

    nonisolated static func checkHosts(_ state: inout GuardState, _ found: inout Found) {
        guard let now = HostsFile.read() else { return }
        guard let before = state.hosts else { state.hosts = now; return }
        let change = HostsGuard.compare(before, now)
        if !change.any { state.hosts = now; return }   // only comments or spacing changed
        found.hostsBefore = before
        found.hostsNow = now
        found.hostsChange = change.describe()
        ActivityLog.log("Hosts File Guard", "The hosts file was changed by another program. " + change.describe(most: 50).replacingOccurrences(of: "\n", with: " "))
    }

    nonisolated static func checkBrowsers(_ state: inout GuardState, _ found: inout Found) {
        let extensions = Extensions.scan(), pages = BrowserGuard.findAll()
        if let seen = state.extensions {
            found.browser = BrowserGuard.compare(seenExtensions: seen, seenPages: state.pages, extensions: extensions, pages: pages).lines()
        }
        var keys = state.extensions ?? []
        let known = Set(keys.map { $0.lowercased() })
        keys += extensions.map(\.id).filter { !known.contains($0.lowercased()) }   // switched off and on again isn't new
        state.extensions = keys.sorted()
        state.pages = Dictionary(pages.map { ($0.key, $0.value) }, uniquingKeysWith: { a, _ in a })
        if !found.browser.isEmpty { ActivityLog.log("Browser Guard", found.browser.joined(separator: "; ")) }
    }

    private func tell(_ text: String, kind: NoticeKind) {
        let model = AppModel.shared
        model.showNotice(text, kind: kind, asked: false, topic: .guards)
        model.postNotification(ChoiceGuards.tool, text, kind: kind, topic: .guards)
    }

    private func show(_ found: Found) {
        if !found.put.isEmpty {
            tell("Privacy Guard turned \(ChoiceGuards.joinNames(found.put)) back on after something turned \(found.put.count == 1 ? "it" : "them") off.", kind: .good)
        }
        if !found.refused.isEmpty {
            tell("Something turned \(ChoiceGuards.joinNames(found.refused)) off and Privacy Guard couldn't turn \(found.refused.count == 1 ? "it" : "them") back on. Open Privacy Switches to look.", kind: .warning)
        }
        if let first = found.browser.first {
            let text = found.browser.count == 1 ? first + "." : "\(found.browser.count) browser changes: \(first), and more."
            tell(text + " If you didn't do this, open Browser Extensions.", kind: .warning)
        }
        if let before = found.hostsBefore, let now = found.hostsNow, !askingHosts { askHosts(before: before, now: now, change: found.hostsChange) }
    }

    private func askHosts(before: String, now: String, change: String) {
        let model = AppModel.shared
        askingHosts = true
        model.postNotification(ChoiceGuards.tool, "Another program changed the hosts file. Open Kodiak Cleaner to see what changed.", kind: .warning, topic: .guards)
        model.ask(DialogRequest(title: "The Hosts File Changed",
                                message: "Another program changed the hosts file, which decides where some website names go.\n\n\(change)\n\nPutting it back asks for your password.",
                                confirm: "Put It Back", cancel: "Not Now",
                                action: {
                                    ChoiceGuardWatch.shared.askingHosts = false
                                    Task.detached(priority: .userInitiated) {
                                        let (ok, message) = HostsFile.save(before, old: now)
                                        if ok {
                                            ActivityLog.log("Hosts File Guard", "Put back by Hosts File Guard.")
                                            ToolReport.save(ChoiceGuards.tool, "Hosts File Guard", ["Put the hosts file back after another program changed it:"] + change.components(separatedBy: "\n"))
                                        }
                                        await MainActor.run {
                                            if ok { AppModel.shared.showNotice("Hosts File Guard put the hosts file back. The changed copy is in Backups/Hosts File.", kind: .good) }
                                            else { AppModel.shared.tell("The Hosts File Wasn't Put Back", message) }
                                        }
                                    }
                                },
                                other: "Keep the Change", otherPlain: true,
                                otherAction: {
                                    ChoiceGuardWatch.shared.askingHosts = false
                                    GuardState.recordHosts(now)
                                    ActivityLog.log("Hosts File Guard", "Kept the change.")
                                }))
        // Not Now leaves it for the next look.
        DispatchQueue.main.asyncAfter(deadline: .now() + ChoiceGuards.every - 5) { ChoiceGuardWatch.shared.askingHosts = false }
    }
}

/// Kodiak Lock in the window (Ted 2026-12-20, as Windows 0.9.78's LockGate and Linux 0.8.52's ui/kodiak_lock.py): a locked tool
/// opens only after the PIN or password, or Touch ID / the Mac's own password where the Mac has them. One unlock opens every
/// locked tool until Lock Again After runs out; Right Away asks each time one opens.
@MainActor
enum LockGate {
    static var unlockedAt: Date?
    static var wrongInARow = 0
    static var waitUntil = Date.distantPast

    static var settings: AppSettings { AppModel.shared.settings }
    static var lockedTools: [String] { KodiakLock.read(settings.lockTools) }
    static var isSetUp: Bool { settings.lockOn && !settings.lockHash.isEmpty }

    static func covers(_ key: String) -> Bool {
        KodiakLock.covers(on: settings.lockOn, hash: settings.lockHash, locked: lockedTools, key: key)
    }

    static func needsPin(_ key: String) -> Bool {
        covers(key) && !KodiakLock.stillOpen(unlockedAt, relockMinutes: settings.lockRelock, now: Date())
    }

    /// Leaving a locked tool with Right Away locks it again.
    static func left(_ key: String) {
        if covers(key) && settings.lockRelock == 0 { unlockedAt = nil }
    }

    static func lockNow() {
        unlockedAt = nil
        ActivityLog.log("Kodiak Lock", "Locked again.")
    }

    static func open(_ key: String, then: @escaping () -> Void) {
        guard needsPin(key) else { then(); return }
        let title = KodiakLock.title(key)
        AppModel.shared.sheet = .kodiakLock(LockRequest(heading: "Unlock \(title)",
                                                        intro: "\(title) is locked with Kodiak Lock. Type your PIN or password to open \(title).",
                                                        why: "open \(title)", settingUp: false, then: then))
    }

    /// A change that weakens the lock asks for the PIN first (when one is set); otherwise it just happens.
    static func confirmChange(_ why: String, then: @escaping () -> Void, cancelled: (() -> Void)? = nil) {
        guard isSetUp else { then(); return }
        AppModel.shared.sheet = .kodiakLock(LockRequest(heading: "Kodiak Lock", intro: "Type your PIN or password to \(why).", why: why,
                                                        settingUp: false, then: then, cancelled: cancelled))
    }

    static func setUp(change: Bool, then: @escaping () -> Void = {}, cancelled: (() -> Void)? = nil) {
        AppModel.shared.sheet = .kodiakLock(LockRequest(
            heading: change ? "Change the PIN" : "Set Up Kodiak Lock",
            intro: change ? "Type the new PIN or password you'll use to open the locked tools."
                : "Pick a PIN or password. Kodiak Cleaner asks for it before the locked tools open.",
            why: "", settingUp: true, then: then, cancelled: cancelled))
    }
}

struct LockRequest: Identifiable, Equatable {
    let id = UUID()
    var heading: String
    var intro: String
    var why: String
    var settingUp: Bool
    var then: () -> Void
    var cancelled: (() -> Void)? = nil
    static func == (a: LockRequest, b: LockRequest) -> Bool { a.id == b.id }
}

struct LockView: View {
    var request: LockRequest
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var pin = ""
    @State private var again = ""
    @State private var problem = ""
    @FocusState private var focused: Bool

    private var canUseMac: Bool {
        LAContext().canEvaluatePolicy(.deviceOwnerAuthentication, error: nil)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 10) {
                Image(systemName: "lock.fill").font(.system(size: 20)).foregroundStyle(theme.accent)
                Text(request.heading).font(theme.display(20)).foregroundStyle(theme.text)
            }
            Text(request.intro).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            Text(request.settingUp ? "New PIN or Password" : "PIN or Password").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
            SecureField("", text: $pin).kcField().focused($focused).accessibilityLabel(request.settingUp ? "New PIN or Password" : "PIN or Password")
                .onSubmit { if !request.settingUp { ok() } }
            if request.settingUp {
                Text("Type It Again").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                SecureField("", text: $again).kcField().accessibilityLabel("Type It Again").onSubmit { ok() }
            }
            if !problem.isEmpty {
                Text(problem).font(theme.body(12, weight: .semibold)).foregroundStyle(theme.danger).fixedSize(horizontal: false, vertical: true)
            }
            Text(request.settingUp ? "At least \(KodiakLock.minLength) characters: numbers, letters or both. " + KodiakLock.honest
                 : "Forgot it? The README explains how to turn Kodiak Lock off without it.")
                .font(theme.body(12)).foregroundStyle(theme.muted).fixedSize(horizontal: false, vertical: true)
            HStack(spacing: 12) {
                if !request.settingUp && model.settings.lockUseTouchID && canUseMac {
                    Button("Use Touch ID") { useMac() }.kcButton(.secondary)
                        .help("Touch ID, or your Mac's own password where there's no Touch ID")
                }
                Spacer()
                Button("Cancel") {
                    let cancelled = request.cancelled
                    model.sheet = nil
                    cancelled?()
                }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button(request.settingUp ? "Save" : "Unlock") { ok() }.kcButton(.primary).keyboardShortcut(.defaultAction)
            }
        }
        .padding(24)
        .frame(width: 460)
        .background(theme.bg)
        .onAppear {
            focused = true
            if !request.settingUp && model.settings.lockUseTouchID && canUseMac { useMac() }
        }
    }

    private func passed(_ how: String) {
        LockGate.wrongInARow = 0
        LockGate.unlockedAt = Date()
        ActivityLog.log("Kodiak Lock", "Unlocked with \(how) to \(request.why).")
        let then = request.then
        model.sheet = nil
        DispatchQueue.main.async { then() }
    }

    private func useMac() {
        let context = LAContext()
        context.evaluatePolicy(.deviceOwnerAuthentication, localizedReason: "unlock \(request.why.isEmpty ? "Kodiak Lock" : request.why)") { ok, _ in
            Task { @MainActor in if ok { passed("Touch ID or the Mac's password") } }
        }
    }

    private func ok() {
        if request.settingUp {
            if let why = KodiakLock.problem(pin, again: again) { problem = why; return }
            model.settings.lockHash = KodiakLock.hash(pin)
            model.settings.lockOn = true
            if model.settings.lockTools == nil { model.settings.lockTools = KodiakLock.defaultTools }
            LockGate.unlockedAt = Date()
            ActivityLog.log("Kodiak Lock", "A PIN or password was set.")
            let then = request.then
            model.sheet = nil
            DispatchQueue.main.async { then() }
            return
        }
        let now = Date()
        if now < LockGate.waitUntil {
            problem = "Too many wrong tries. Try again in \(Int(LockGate.waitUntil.timeIntervalSince(now).rounded(.up))) seconds."
            return
        }
        guard KodiakLock.verify(pin, stored: model.settings.lockHash) else {
            LockGate.wrongInARow += 1
            let wait = KodiakLock.waitAfter(LockGate.wrongInARow)
            LockGate.waitUntil = now.addingTimeInterval(Double(wait))
            ActivityLog.log("Kodiak Lock", "A wrong PIN or password was typed.")
            pin = ""
            problem = wait > 0 ? "That isn't it. Too many wrong tries: wait \(wait) seconds." : "That isn't it. Try again."
            return
        }
        passed("the PIN or password")
    }
}

/// Settings > Guards and Lock (as Windows 0.9.78 and Linux 0.8.52).
struct GuardsSettings: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    private var lockSwitch: Binding<Bool> {
        Binding(get: { LockGate.isSetUp }, set: { on in
            if on && !LockGate.isSetUp {
                LockGate.setUp(change: false, then: { ActivityLog.log("Kodiak Lock", "Turned on.") })
            } else if !on && LockGate.isSetUp {
                LockGate.confirmChange("turn Kodiak Lock off") {
                    // Off forgets the PIN too, so turning it on again always starts with a new one.
                    model.settings.lockOn = false
                    model.settings.lockHash = ""
                    ActivityLog.log("Kodiak Lock", "Turned off.")
                }
            }
        })
    }

    private var lockStatus: String {
        guard LockGate.isSetUp else { return "Off. Turn it on to pick a PIN or password." }
        let names = KodiakLock.tools.filter { LockGate.lockedTools.contains($0.key) }.map(\.title)
        return "Locked: \(names.isEmpty ? "nothing yet" : ChoiceGuards.joinNames(names))."
    }

    private func guardBinding(_ key: String, _ title: String) -> Binding<Bool> {
        Binding(get: { !model.settings.guardsOff.contains(key) }, set: { on in
            var off = Set(model.settings.guardsOff)
            if on { off.remove(key) } else { off.insert(key) }
            model.settings.guardsOff = ChoiceGuards.clean(Array(off))
            if on { ChoiceGuardWatch.shared.turnedOn() }
            ActivityLog.log(ChoiceGuards.tool, "\(title) \(on ? "turned on" : "turned off").")
        })
    }

    private func toolBinding(_ tool: KodiakLock.Tool) -> Binding<Bool> {
        Binding(get: { LockGate.lockedTools.contains(tool.key) }, set: { locked in
            let save = {
                var now = Set(LockGate.lockedTools)
                if locked { now.insert(tool.key) } else { now.remove(tool.key) }
                model.settings.lockTools = KodiakLock.read(Array(now))
                ActivityLog.log("Kodiak Lock", "\(tool.title) \(locked ? "is locked now" : "is not locked any more").")
            }
            // Letting a tool open without the PIN asks for it first.
            if !locked && LockGate.isSetUp { LockGate.confirmChange("stop locking \(tool.title)", then: save) } else { save() }
        })
    }

    private var relock: Binding<Int> {
        Binding(get: { model.settings.lockRelock }, set: { value in
            let was = model.settings.lockRelock
            guard value != was else { return }
            func strength(_ m: Int) -> Int { m < 0 ? Int.max : m }
            let save = {
                model.settings.lockRelock = value
                ActivityLog.log("Kodiak Lock", "Lock Again After: \(KodiakLock.relockChoices.first { $0.minutes == value }?.label ?? "").")
            }
            // Staying open longer asks for the PIN.
            if strength(value) > strength(was) && LockGate.isSetUp { LockGate.confirmChange("keep the tools open for longer", then: save) } else { save() }
        })
    }

    private var touchID: Binding<Bool> {
        Binding(get: { model.settings.lockUseTouchID }, set: { on in
            if on { model.settings.lockUseTouchID = true } else {
                LockGate.confirmChange("stop using Touch ID") { model.settings.lockUseTouchID = false }
            }
        })
    }

    var body: some View {
        PageHeader(title: "Guards and Lock", subtitle: "Guards that put back what other programs change, and a PIN or password for the risky tools.")
        Card(title: "Guard My Choices", subtitle: "Like Startup Guard, for your other choices: when another program or a macOS update undoes something you chose in Kodiak Cleaner, a guard puts it back or tells you.") {
            HStack(spacing: 8) {
                Button("Check Now") {
                    ChoiceGuardWatch.shared.check { model.showNotice("Every guard looked. Anything one found shows as a notice and in Open Reports.") }
                }.kcButton(.secondary).help("Check Every Guard Now").disabled(!model.settings.guardMyChoices)
                OpenReportsButton(tool: ChoiceGuards.tool)
            }
            SwitchRow(title: "Guard My Choices", help: "Every guard here, while Kodiak Cleaner is open or in the menu bar. They look a minute after it starts and then every 10 minutes. Each one only acts on choices made in Kodiak Cleaner, and its first look only notes what's there.",
                      isOn: Binding(get: { model.settings.guardMyChoices }, set: { on in
                          model.settings.guardMyChoices = on
                          if on { ChoiceGuardWatch.shared.turnedOn() }
                          ActivityLog.log(ChoiceGuards.tool, on ? "Turned on." : "Turned off.")
                      }))
            ForEach(ChoiceGuards.all, id: \.key) { g in
                SubGuardRow(title: g.title, help: g.what, isOn: guardBinding(g.key, g.title))
                    .subSetting().disabled(!model.settings.guardMyChoices)
            }
        }
        Card(title: "Kodiak Lock", subtitle: "Asks for a PIN or password, or Touch ID, before the tools that erase or remove things open.") {
            SwitchRow(title: "Lock Risky Tools", help: lockStatus + " " + KodiakLock.honest, isOn: lockSwitch)
            Group {
                PickerRow(title: "Change PIN", help: "Asks for the PIN or password you use now, then a new one. Lock Now locks every tool again straight away.") {
                    HStack(spacing: 12) {
                        Button("Lock Now") { LockGate.lockNow(); model.showNotice("Kodiak Lock locked every tool again.") }.kcButton(.secondary)
                        Button("Change PIN") {
                            LockGate.confirmChange("change the PIN") {
                                LockGate.setUp(change: true) { model.showNotice("The new PIN or password is saved.") }
                            }
                        }.kcButton(.secondary).accessibilityLabel("Change the PIN or Password")
                    }
                }.subSetting()
                PickerRow(title: "Lock Again After", help: "One unlock opens every locked tool until then. Right Away asks each time you open one.") {
                    Picker("Lock Again After", selection: relock) {
                        ForEach(KodiakLock.relockChoices.map { $0.minutes }, id: \.self) { minutes in
                            Text(KodiakLock.relockChoices.first { $0.minutes == minutes }?.label ?? "").tag(minutes)
                        }
                    }.labelsHidden().frame(width: 220)
                }.subSetting()
                VStack(alignment: .leading, spacing: 6) {
                    Text("Locked Tools").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    Text("Untick a tool to let it open without the PIN; that asks for the PIN first. From the command line a locked tool can only list.")
                        .font(theme.body(12)).foregroundStyle(theme.muted).fixedSize(horizontal: false, vertical: true)
                    LazyVGrid(columns: Array(repeating: GridItem(.flexible(), alignment: .leading), count: 3), alignment: .leading, spacing: 8) {
                        ForEach(KodiakLock.tools, id: \.key) { tool in
                            Toggle(tool.title, isOn: toolBinding(tool)).toggleStyle(KCCheckboxStyle())
                        }
                    }
                }.subSetting()
                SubGuardRow(title: "Unlock with Touch ID", help: "Where the Mac has Touch ID it opens by itself when a tool is locked; without it, your Mac's own password works. The PIN or password always works too.", isOn: touchID)
                    .subSetting()
            }
            .disabled(!LockGate.isSetUp)
        }
    }
}

/// A switch set in under the one above it. Not a SwitchRow, so the A to Z check counts only the main switch of each card.
private struct SubGuardRow: View {
    var title: String
    var help: String
    @Binding var isOn: Bool
    @Environment(\.theme) private var theme
    @Environment(\.isEnabled) private var enabled

    var body: some View {
        HStack(alignment: .center, spacing: 16) {
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(theme.body(13, weight: .semibold)).foregroundStyle(enabled ? theme.text : theme.muted)
                Text(help).font(theme.body(12)).foregroundStyle(theme.muted).fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 12)
            Toggle(title, isOn: $isOn).toggleStyle(KCSwitchStyle()).labelsHidden()
        }
        .padding(.vertical, 4)
        .searchMark(title)
    }
}
