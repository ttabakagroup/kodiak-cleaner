import AppKit
import KodiakCore
import SwiftUI

/// Error reports (Ted, 2026-12-20, as Windows 0.9.78's ErrorReports + ErrorReportsWindow and Linux 0.8.52's ui/error_reports.py).
/// Rules in KodiakCore/ErrorLog.swift. Here: start-up wiring (Objective-C exceptions, macOS crash reports since the last look, the
/// "closed unexpectedly" offer), the error pop-up's buttons (Send Error Report after the preview, Copy Error Report, Save as ZIP,
/// Close) and the Error Reports list. Nothing is ever sent on its own.
@MainActor
enum ErrorReports {
    static func install(_ model: AppModel) {
        NSSetUncaughtExceptionHandler { exception in
            ErrorLog.recordReported(kind: ErrorLog.crash, what: "An Objective-C exception ended Kodiak Cleaner",
                                    message: "\(exception.name.rawValue): \(exception.reason ?? "")",
                                    where: ErrorLog.codeFrames(exception.callStackSymbols))
        }
        DispatchQueue.global(qos: .utility).asyncAfter(deadline: .now() + 8) {
            ErrorLog.readCrashReports()
            let closings = ErrorLog.unseenClosings()
            guard !closings.isEmpty else {
                // No crash report, but the last start never got going: Safe Mode alone is offered (Ted 2026-12-20).
                DispatchQueue.main.async { SafeModeApp.offerAfterStartingCrash(model) }
                return
            }
            DispatchQueue.main.async { offerWhenFree(model, closings) }
        }
    }

    /// Waits until no other pop-up shows (macOS can't stack two sheets), then offers the report once.
    static func offerWhenFree(_ model: AppModel, _ closings: [ErrorLog.Record], tries: Int = 0) {
        if model.sheet != nil || model.dialog != nil {
            if tries < 120 { DispatchQueue.main.asyncAfter(deadline: .now() + 5) { offerWhenFree(model, closings, tries: tries + 1) } }
            return
        }
        ErrorLog.markSeen(closings)
        let message = closings.count == 1
            ? "Kodiak Cleaner closed unexpectedly on \(ErrorLog.local(closings[0].whenUtc)). Nothing else was changed."
            : "Kodiak Cleaner closed unexpectedly \(closings.count) times since you last used it. Nothing else was changed."
        model.sheet = .errorOffer(title: closedTitle, message: message, ids: closings.map(\.id))
    }

    static let closedTitle = "Kodiak Cleaner Closed Unexpectedly"

    static func records(_ ids: [String]) -> [ErrorLog.Record] {
        let all = ErrorLog.loadAll()
        return ids.isEmpty ? all : all.filter { ids.contains($0.id) }
    }

    static func copy(_ records: [ErrorLog.Record]) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(ErrorLog.reportText(records), forType: .string)
        ActivityLog.log("Feedback", "Error report copied (\(records.count) error(s)).")
    }

    /// Saves the report as a ZIP on the Desktop and shows it in Finder. Returns its name, or why it failed.
    static func saveZip(_ records: [ErrorLog.Record]) -> String {
        let desktop = FileManager.default.urls(for: .desktopDirectory, in: .userDomainMask).first?.path ?? NSHomeDirectory()
        let path = desktop + "/" + ErrorLog.zipName("Kodiak Cleaner")
        do {
            try ErrorLog.saveZip(to: path, text: ErrorLog.reportText(records), records: records)
            ActivityLog.log("Feedback", "Error report saved as a ZIP (\(records.count) error(s)).")
            NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: path)])
            return "Saved \((path as NSString).lastPathComponent) on your Desktop."
        } catch {
            return "The error report couldn't be saved: \(error.localizedDescription)"
        }
    }

    static func summary(_ records: [ErrorLog.Record]) -> String {
        records.count == 1 ? "\(records[0].tool.isEmpty ? "Kodiak Cleaner" : records[0].tool): \(records[0].summary)" : "\(records.count) errors"
    }
}

/// Every error pop-up: what happened, then Send Error Report (accent), Copy Error Report, Save as ZIP and Close, as on Windows.
struct ErrorOfferView: View {
    var title: String
    var message: String
    var ids: [String]
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var status = ""
    private var offerSafeMode: Bool { title == ErrorReports.closedTitle && !SafeMode.active }

    var body: some View {
        let records = ErrorReports.records(ids)
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 12) {
                LogoView(size: 40)
                Text(title).font(theme.display(20)).foregroundStyle(theme.text)
            }
            Text(message).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            Text("An error report was saved on this Mac. It holds only what's needed to fix it, never your files, folder names, user name or computer name. Send Error Report shows you every word, then sends it to Ted when you press Send. Copy Error Report puts it on the clipboard for the Contact Us form, and Save as ZIP makes a file you can attach.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            // After a crash (Ted 2026-12-20, as Windows 0.9.78): Restart in Safe Mode comes first, for one run with the risky settings paused.
            if offerSafeMode {
                Text(SafeModeApp.offerLine).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            }
            Text(status).font(theme.body(12)).foregroundStyle(theme.text).frame(height: 18, alignment: .leading)
            HStack(spacing: 12) {
                if offerSafeMode {
                    Button("Restart with Safe Start") { model.sheet = nil; SafeModeApp.restartInSafeMode() }.kcButton(.secondary)
                }
                Spacer()
                Button("Close") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button("Save as ZIP") { status = ErrorReports.saveZip(records) }.kcButton(.secondary)
                Button("Copy Error Report") { ErrorReports.copy(records); status = "Copied. Paste it into the Contact Us form at www.kodiakcleaner.app/contact or an email." }
                    .kcButton(.secondary)
                Button("Send Error Report") {
                    model.sheet = .errorReport(text: ErrorLog.reportText(records), summary: ErrorReports.summary(records))
                }
                .kcButton(.primary).keyboardShortcut(.defaultAction)
            }
        }
        .padding(24)
        .frame(width: 600)
        .background(theme.bg)
    }
}

/// Settings > Contact and Feedback > Open Error Reports: every recorded error, newest first, and the report for the highlighted rows
/// (or all of them). Save as ZIP is the one-touch button; Copy, Send and Delete sit beside it and on the right-click menu.
struct ErrorReportsView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var records: [ErrorLog.Record] = []
    @State private var selection: Set<String> = []
    @State private var status = ""

    private var chosen: [ErrorLog.Record] {
        let picked = records.filter { selection.contains($0.id) }
        return picked.isEmpty ? records : picked
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("Error Reports").font(theme.display(20)).foregroundStyle(theme.text)
            Text(records.isEmpty ? "No errors recorded. If something goes wrong, it shows up here."
                 : records.count == 1 ? "One error recorded. Save as ZIP makes a report you can attach to an email or the Contact Us form."
                 : "\(records.count) errors recorded, newest first. Highlight the ones you want (Cmd-click or drag), or leave none highlighted for all of them.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            Caption("Each report holds only what's needed to fix the error: when, which tool, the error and where in the code, and the last few pages you opened. Your files, folder names, user name and computer name are removed. It stays on this Mac until you copy, save or send it.")
            KCTable(columns: [("When", 160), ("Tool", 160), ("Type", 160), ("Error", 0), ("Times", 60)],
                    rows: records.map { ($0.id, [ErrorLog.local($0.lastUtc), $0.tool.isEmpty ? "Kodiak Cleaner" : $0.tool, $0.kindName, $0.summary, "\($0.times)"]) },
                    empty: "If something goes wrong inside Kodiak Cleaner or one of its tools, it shows here with a report you can copy, save or send.",
                    selection: $selection,
                    menu: { _ in [("Copy Error Report", true, copy), ("Save as ZIP", true, save), ("Send Error Report", true, send), ("Delete", true, { askDelete() })] },
                    emptyTitle: "No Errors Recorded")
                .frame(minHeight: 180)
            ScrollView {
                Text(chosen.isEmpty ? "" : ErrorLog.reportText(chosen)).font(.system(size: 12, design: .monospaced)).foregroundStyle(theme.text)
                    .textSelection(.enabled).padding(10).frame(maxWidth: .infinity, alignment: .leading)
            }
            .frame(minHeight: 160)
            .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.surfaceAlt))
            .accessibilityLabel("The Error Report")
            Text(status).font(theme.body(12)).foregroundStyle(theme.text).frame(height: 18, alignment: .leading)
            HStack(spacing: 12) {
                Button("Copy Error Report", action: copy).kcButton(.secondary).disabled(chosen.isEmpty)
                Button("Send Error Report", action: send).kcButton(.secondary).disabled(chosen.isEmpty)
                Button("Delete") { askDelete() }.kcButton(.danger).disabled(chosen.isEmpty)
                Button("Open Folder") {
                    try? FileManager.default.createDirectory(atPath: ErrorLog.folder, withIntermediateDirectories: true)
                    NSWorkspace.shared.open(URL(fileURLWithPath: ErrorLog.folder))
                }.kcButton(.secondary)
                Spacer()
                Button("Close") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button("Save as ZIP", action: save).kcButton(.primary).disabled(chosen.isEmpty).keyboardShortcut(.defaultAction)
            }
        }
        .padding(24)
        .frame(width: 900, height: 720)
        .background(theme.bg)
        .onAppear(perform: reload)
    }

    private func reload() {
        records = ErrorLog.loadAll()
        ErrorLog.markSeen(records.filter { !$0.seen })
    }

    private func copy() {
        ErrorReports.copy(chosen)
        status = "Copied. Paste it into the Contact Us form at www.kodiakcleaner.app/contact or an email."
    }

    private func save() { status = ErrorReports.saveZip(chosen) }

    private func askDelete() {
        let picked = chosen
        guard !picked.isEmpty else { return }
        let what = selection.isEmpty ? "all \(picked.count) recorded errors" : "\(picked.count) recorded error(s)"
        model.ask(DialogRequest(title: "Delete Errors?", message: "Delete \(what) from this Mac? Their reports can't be made again afterwards.",
                                confirm: "Delete", danger: true) {
            let n = ErrorLog.delete(picked)
            ActivityLog.log("Feedback", "Deleted \(n) recorded error(s).")
            selection = []
            reload()
            status = "Deleted \(n) error(s)."
        })
    }

    private func send() {
        let picked = chosen
        model.sheet = .errorReport(text: ErrorLog.reportText(picked), summary: ErrorReports.summary(picked))
    }
}
