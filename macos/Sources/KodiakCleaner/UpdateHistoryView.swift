import AppKit
import KodiakCore
import SwiftUI
import UniformTypeIdentifiers

/// Update History (as the Windows and Linux editions): every macOS update, App Store app and installer package, newest first.
/// Logic in KodiakCore/UpdateHistory.swift.
@MainActor
final class UpdateHistoryState: ObservableObject {
    static let shared = UpdateHistoryState()
    static let periods: [(String, String, Double?)] = [("all", "All Time", nil), ("week", "Last 7 Days", 7), ("month", "Last 30 Days", 30), ("year", "Last Year", 365)]
    @Published var entries: [UpdateEntry] = []
    @Published var search = ""
    @Published var source = "all"
    @Published var period = "all"
    @Published var loaded = false

    func load() {
        Task.detached(priority: .userInitiated) {
            let found = UpdateHistory.read()
            await MainActor.run {
                UpdateHistoryState.shared.entries = found
                UpdateHistoryState.shared.loaded = true
            }
        }
    }

    var visible: [UpdateEntry] {
        let days = UpdateHistoryState.periods.first { $0.0 == period }?.2 ?? nil
        let since = days.map { Date().addingTimeInterval(-$0 * 86400) }
        return entries.filter { UpdateHistory.matches($0, query: search, source: source == "all" ? nil : source, since: since) }
    }

    func save() {
        let shown = visible
        guard !shown.isEmpty else { return }
        let panel = NSSavePanel()
        panel.nameFieldStringValue = "Update History.csv"
        panel.allowedContentTypes = [.commaSeparatedText]
        guard panel.runModal() == .OK, let url = panel.url else { return }
        do { try UpdateHistory.csv(shown).write(to: url, atomically: true, encoding: .utf8) }
        catch { AppModel.shared.tell("Couldn't Save", error.localizedDescription) }
    }
}

struct UpdateHistoryView: View {
    @ObservedObject var state = UpdateHistoryState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let shown = state.visible
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Update History", subtitle: "Every macOS update, App Store app and installer package this Mac installed, newest first, so you can see what changed before a problem started.")
            HStack(spacing: 10) {
                SearchField(text: $state.search, focusRequest: model.findRequest)
                Picker("Source", selection: $state.source) {
                    Text("All Sources").tag("all")
                    ForEach(UpdateHistory.sources, id: \.self) { Text($0).tag($0) }
                }
                .font(theme.body(13)).fixedSize()
                Picker("When", selection: $state.period) {
                    ForEach(UpdateHistoryState.periods, id: \.0) { key, label, _ in Text(label).tag(key) }
                }
                .font(theme.body(13)).fixedSize()
                Spacer()
                Button("Save as CSV…") { state.save() }.kcButton(.secondary).disabled(shown.isEmpty)
                Button("Refresh") { state.load() }.kcButton(.secondary)
            }
            HStack(spacing: 0) {
                Text("When").frame(width: 150, alignment: .leading)
                Text("Name").frame(maxWidth: .infinity, alignment: .leading)
                Text("Version").frame(width: 140, alignment: .leading)
                Text("Source").frame(width: 120, alignment: .leading)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                ForEach(Array(shown.prefix(2000).enumerated()), id: \.element.id) { index, e in
                    HStack(spacing: 0) {
                        Text(e.date.formatted(date: .numeric, time: .shortened)).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 150, alignment: .leading)
                        Text(e.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
                        Text(e.version).font(theme.body(12)).foregroundStyle(theme.text).lineLimit(1).frame(width: 140, alignment: .leading)
                        Text(e.source).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 120, alignment: .leading)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(([e.name, e.version, e.source] + e.packages).filter { !$0.isEmpty }.joined(separator: "\n"))
                    .accessibilityElement(children: .combine)
                    .contextMenu {
                        Button("Copy Name") {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(e.name, forType: .string)
                        }
                        Button("Show Only This Name") { state.search = e.name }
                    }
                }
                if shown.isEmpty {
                    Caption(!state.loaded ? "Reading this Mac's install history…" : state.entries.isEmpty
                            ? "macOS hasn't recorded any installs here yet." : "Nothing matches. Clear the search or pick All Sources and All Time.")
                        .padding(20)
                }
            }
            Caption("\(plural(shown.count, "install")) shown of \(state.entries.count.formatted())." + (shown.count > 2000 ? " The newest 2,000 are listed; Save as CSV has them all." : "")
                    + " Homebrew and apps you dragged in yourself aren't recorded by macOS.")
        }
        .padding(28)
        .onAppear { if !state.loaded { state.load() } }
    }
}
