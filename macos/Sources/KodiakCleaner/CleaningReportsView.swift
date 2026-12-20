import AppKit
import KodiakCore
import SwiftUI

/// Cleaning Reports (as Windows' Cleaning Reports and Linux 0.8.50, Ted 2026-12-15): every cleaning from the Cleaner page,
/// Scheduled Cleaning, Clean When You Sign In and the command line, what it removed, anything that couldn't be removed, and
/// item by item changes against an earlier cleaning. Logic in KodiakCore/CleaningReports.swift; records from BigCleaning.
struct CleaningReportsView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var records = BigCleaning.load()
    @State private var selection = Set<String>()
    @State private var view = "items"

    private var chosen: [BigCleaning.Record] {
        records.filter { selection.contains($0.started) }.sorted { $0.started > $1.started }
    }

    var body: some View {
        let rows = CleaningReports.rows(records)
        let numbers = Dictionary(records.sorted { $0.started < $1.started }.enumerated().map { ($1.started, $0 + 1) }, uniquingKeysWith: { a, _ in a })
        VStack(alignment: .leading, spacing: 12) {
            HStack(alignment: .top, spacing: 12) {
                VStack(alignment: .leading, spacing: 4) {
                    Text("Cleaning Reports").font(theme.display(22)).foregroundStyle(theme.text)
                    Caption("Every cleaning, from the Cleaner page, schedules, Clean When You Sign In and the command line: when it ran and what it removed.")
                }
                Spacer()
                Button("Open Reports") {
                    NSWorkspace.shared.open(URL(fileURLWithPath: (BigCleaning.recordsFile as NSString).deletingLastPathComponent))
                }.kcButton(.secondary).help("Opens Cleaning Records, where every cleaning is kept.")
                Button("Refresh") { records = BigCleaning.load() }.kcButton(.secondary)
            }
            Text("Cleanings").font(theme.display(17)).foregroundStyle(theme.text)
            KCTable(columns: [("Cleaning", 80), ("When", 180), ("Started From", 150), ("Freed", 90), ("Items", 60), ("Compared with Usual", 160), ("Result", 0)],
                    rows: rows.map { r in (r.record.started, ["\(numbers[r.record.started] ?? 0)", CleaningReports.whenText(r.record.started),
                                                               CleaningReports.sourceText(r.record), CleaningReports.freedText(r.record),
                                                               "\(r.record.items.count)", r.label, CleaningReports.resultText(r.record)]) },
                    empty: "Each cleaning shows here once it has run: from the Cleaner page, a schedule, Clean When You Sign In or the command line.",
                    selection: $selection,
                    menu: { keys in
                        [("Compare", keys.count <= 2, { selection = Set(keys); view = "compare" }),
                         ("Copy Details", true, { copy(records.filter { keys.contains($0.started) }) })]
                    })
                .frame(minHeight: 200, maxHeight: 260)
            Caption(CleaningReports.summary(records))
            HStack {
                Text(view == "items" ? "What Was Cleaned" : "Compare").font(theme.display(17)).foregroundStyle(theme.text)
                Spacer()
                Segmented(options: [("items", "What Was Cleaned"), ("compare", "Compare")], selection: $view)
            }
            if view == "items" {
                let items = chosen.first.map(CleaningReports.items) ?? []
                KCTable(columns: [("Item", 0), ("Group", 170), ("Size", 90), ("Result", 200)],
                        rows: items.enumerated().map { i, item in ("\(i)", [item.name, item.group, formatBytes(item.bytes), CleaningReports.itemResult(item)]) },
                        empty: "The items of the cleaning chosen above show here, biggest first.", selection: .constant([]))
            } else {
                let picked = chosen
                let compared: (BigCleaning.Record?, [CleaningReports.Change]) = picked.isEmpty ? (nil, []) : CleaningReports.compare(records, picked[0], other: picked.count > 1 ? picked[1] : nil)
                let earlier = compared.0, changes = compared.1
                KCTable(columns: [("Item", 0), ("Group", 150), ("Earlier Cleaning", 120), ("This Cleaning", 110), ("Change", 100)],
                        rows: changes.enumerated().map { i, c in ("\(i)", [c.name, c.group, formatBytes(c.earlier), formatBytes(c.now), CleaningReports.changeText(c.earlier, c.now)]) },
                        empty: earlier == nil ? "Item by item changes show here: choose a cleaning that has an earlier one, or Command-click two cleanings above."
                            : "Nothing changed between these two cleanings.",
                        selection: .constant([]))
            }
            HStack {
                Spacer()
                Button("Close") { model.sheet = nil }.kcButton(.primary).keyboardShortcut(.defaultAction)
            }
        }
        .padding(24)
        .frame(width: 980, height: 700)
        .background(theme.bg)
        .onAppear { if selection.isEmpty, let newest = rows.first { selection = [newest.record.started] } }
    }

    private func copy(_ list: [BigCleaning.Record]) {
        let text = list.map { r in
            "\(CleaningReports.whenText(r.started)), \(CleaningReports.sourceText(r)): \(CleaningReports.freedText(r)), \(CleaningReports.resultText(r))\n"
                + CleaningReports.items(r).map { "  \($0.group) \($0.name): \(formatBytes($0.bytes)), \(CleaningReports.itemResult($0))" }.joined(separator: "\n")
        }.joined(separator: "\n\n")
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
    }
}
