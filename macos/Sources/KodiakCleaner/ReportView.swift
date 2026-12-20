import AppKit
import KodiakCore
import SwiftUI

/// Send Usage Report / Send Log Report (Ted, 2026-12-11, as Windows 0.9.67's ReportWindow and Linux 0.8.46's report_window):
/// the whole report in a read-only box, an optional note and email, Advanced for the extras, and Send. Nothing is sent until
/// Send is pressed; the rules and the sending are in KodiakCore/UsageReport.swift.
enum Reports {
    static func titleOf(_ key: String) -> String { Page(rawValue: key)?.title ?? key }

    /// Choices only, never paths, names or codes (as Windows' SendReports.SettingsList).
    static func settingsList(_ s: AppSettings) -> [(String, String)] {
        let on: (Bool) -> String = { $0 ? "On" : "Off" }
        return [
            ("Animations", on(s.animations)),
            ("Check for Updates Automatically", on(s.checkUpdatesAutomatically)),
            ("Favorites", s.favorites.map { $0.map(titleOf).joined(separator: ", ") } ?? "Default"),
            ("Hidden Tools", s.hiddenTools.isEmpty ? "None" : s.hiddenTools.map(titleOf).joined(separator: ", ")),
            ("Open To", s.openTo == OpenTo.lastPage ? "Last Page Used" : titleOf(s.openTo)),
            ("Optimized Mode", on(s.optimizedMode)),
            ("Ready Tools", on(s.readyAhead)),
            ("Snap the Window to Screen Edges", on(s.snapToEdges)),
        ]
    }

    static func usageText(_ s: AppSettings) -> String {
        ProblemReport.scrub(UsageReport.usageText(details: Feedback.details(), counts: UsageReport.load(), starts: s.launchCount,
                                                  settings: settingsList(s), titleOf: titleOf))
    }

    static func usageSummary(_ s: AppSettings) -> String {
        ProblemReport.scrub(UsageReport.usageSummary(counts: UsageReport.load(), starts: s.launchCount, titleOf: titleOf))
    }

    static func logText(wholeMonth: Bool) -> String {
        ProblemReport.scrub(UsageReport.logText(details: Feedback.details(), errors: ProblemReport.recentErrors(),
                                                monthLog: wholeMonth ? UsageReport.monthLog() : nil))
    }
}

struct ReportView: View {
    var kind: String
    /// An error report (Ted, 2026-12-20): fixed text made from the chosen errors, no Advanced.
    var fixedText: String? = nil
    var fixedSummary = ""
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var text = ""
    @State private var note = ""
    @State private var email = ""
    @State private var advanced = false
    @State private var wholeMonth = false
    @State private var status = ""
    @State private var sending = false
    @State private var sent = false

    private var usage: Bool { kind == UsageReport.usage }
    private var error: Bool { fixedText != nil }
    private var title: String { usage ? "Send a Usage Report" : error ? "Send an Error Report" : "Send a Log Report" }

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 12) {
                LogoView(size: 36)
                Text(title).font(theme.display(20)).foregroundStyle(theme.text)
            }
            Text(error
                 ? "Send Ted the error report so it can be fixed: when it happened, which tool, the error and where in Kodiak Cleaner's code, and the last few pages you opened. Add what you were doing in the note if you can."
                 : usage
                 ? "Help Ted see which tools people use and how often, so Kodiak Cleaner gets better where it matters. It holds your version, system, a few settings and how many times you've opened each page and run each tool. Never your files, folders, name or anything that was found."
                 : "Send Ted the details needed to fix a problem: your version and system, and the errors Kodiak Cleaner logged in the last 14 days. Under Advanced you can add this month's whole activity log.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            Caption("Below is every word that will be sent. Nothing leaves your Mac until you press Send, and nothing is ever sent on its own. Your home folder, user name and computer name are already replaced.")
            ScrollView {
                Text(text).font(.system(size: 12, design: .monospaced)).foregroundStyle(theme.text).textSelection(.enabled)
                    .padding(10).frame(maxWidth: .infinity, alignment: .leading)
            }
            .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.surfaceAlt))
            .accessibilityLabel("The Report That Will Be Sent")
            Text("Add a Note (Optional)").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
            TextField("Add a Note", text: $note, prompt: Text("What you'd like Ted to know"), axis: .vertical)
                .lineLimit(2...5).kcField().disabled(sent)
                .onChange(of: note) { _, value in if value.count > UsageReport.maxNote { note = String(value.prefix(UsageReport.maxNote)) } }
            Text("Your Email, Only If You'd Like a Reply (Optional)").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
            TextField("Your Email for a Reply", text: $email, prompt: Text("name@example.com")).kcField().disabled(sent)
            if !error { SwitchRow(title: "Advanced", help: usage ? "Clear the usage counts." : "Add more of the log.", isOn: $advanced) }
            if advanced && !error {
                if usage {
                    HStack(spacing: 12) {
                        Caption("The counts are kept only in Usage.json on this Mac. Clear Usage Counts starts them again from zero.")
                        Spacer()
                        Button("Clear Usage Counts") { clear() }.kcButton(.secondary)
                    }
                } else {
                    LabeledCheckbox(title: "Include This Month's Whole Activity Log", isOn: $wholeMonth)
                }
            }
            Text(status).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(2).truncationMode(.tail)
                .frame(height: 36, alignment: .topLeading)
            HStack(spacing: 12) {
                Button("Copy") {
                    NSPasteboard.general.clearContents()
                    NSPasteboard.general.setString(text, forType: .string)
                    status = "The report is copied."
                }
                .kcButton(.secondary)
                Spacer()
                Button(sent ? "Close" : "Cancel") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button(sending ? "Sending…" : "Send") { send() }.kcButton(.primary).disabled(sending || sent)
            }
        }
        .padding(24)
        .frame(width: 720, height: 720)
        .background(theme.bg)
        .onAppear(perform: refresh)
        .onChange(of: wholeMonth) { _, _ in refresh() }
    }

    private func refresh() {
        if let fixedText { text = fixedText; return }
        text = usage ? Reports.usageText(model.settings) : Reports.logText(wholeMonth: wholeMonth)
    }

    private func clear() {
        // A plain confirm in this sheet (a second sheet can't stack on it): Clear is the danger choice, Cancel the default.
        let alert = NSAlert()
        alert.messageText = "Clear Usage Counts?"
        alert.informativeText = "Every count of pages opened, tools run and days used goes back to zero and starts again from now."
        alert.addButton(withTitle: "Cancel")
        alert.addButton(withTitle: "Clear Usage Counts").hasDestructiveAction = true
        guard alert.runModal() == .alertSecondButtonReturn else { return }
        UsageReport.clear()
        ActivityLog.log("Feedback", "Usage counts cleared.")
        status = "Usage counts cleared."
        refresh()
    }

    private func send() {
        let payload = UsageReport.Payload(kind: kind, version: AppInfo.versionName, os: AppInfo.osDescription,
                                          summary: usage ? Reports.usageSummary(model.settings) : fixedSummary, note: note, email: email, report: text)
        sending = true
        status = "Sending…"
        let name = usage ? "Usage" : error ? "Error" : "Log"
        Task {
            let (ok, message) = await UsageReport.send(payload)
            ActivityLog.log("Feedback", ok ? "\(name) report sent." : "\(name) report not sent: \(message)")
            sending = false
            sent = ok
            status = message
        }
    }
}
