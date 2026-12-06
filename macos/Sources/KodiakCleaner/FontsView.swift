import AppKit
import CoreText
import KodiakCore
import SwiftUI

/// Fonts (as the Windows and Linux editions): every font on this Mac, each shown in its own letters. Your own fonts
/// (~/Library/Fonts) can go to the Trash; everyone's and macOS's are only listed. Logic in KodiakCore/Fonts.swift.
@MainActor
final class FontsState: ObservableObject {
    static let shared = FontsState()
    @Published var fonts: [FontFile] = []
    @Published var search = ""
    @Published var showAll = false { didSet { load() } }
    @Published var loaded = false
    @Published private(set) var ticked = Set<String>()
    /// Running total of the ticked fonts' sizes (never re-added on each tick).
    @Published private(set) var tickedBytes: Int64 = 0

    func load() {
        let all = showAll
        Task.detached(priority: .userInitiated) {
            let found = Fonts.scan(includeSystem: all).map(FontsState.named)
            await MainActor.run {
                let state = FontsState.shared
                state.fonts = Fonts.sorted(found)
                state.ticked = []
                state.tickedBytes = 0
                state.loaded = true
            }
        }
    }

    /// The font's own name and PostScript name, read with Core Text (the file name when it can't be read).
    nonisolated static func named(_ font: FontFile) -> FontFile {
        var f = font
        let url = URL(fileURLWithPath: font.path) as CFURL
        if let list = CTFontManagerCreateFontDescriptorsFromURL(url) as? [CTFontDescriptor], let first = list.first {
            if let full = CTFontDescriptorCopyAttribute(first, kCTFontDisplayNameAttribute) as? String, !full.isEmpty { f.name = full }
            if let ps = CTFontDescriptorCopyAttribute(first, kCTFontNameAttribute) as? String { f.postScript = ps }
        }
        return f
    }

    var visible: [FontFile] { fonts.filter { Fonts.matches($0, query: search) } }

    func isTicked(_ font: FontFile) -> Bool { ticked.contains(font.path) }

    func tick(_ font: FontFile, _ on: Bool) {
        guard font.removable else { AppModel.shared.tell("Can't Remove This Font", Fonts.whyNot(font)); return }
        if on, ticked.insert(font.path).inserted { tickedBytes += font.size }
        if !on, ticked.remove(font.path) != nil { tickedBytes -= font.size }
    }

    var allTicked: Bool {
        let mine = visible.filter(\.removable)
        return !mine.isEmpty && mine.allSatisfy { ticked.contains($0.path) }
    }

    func selectAll(_ on: Bool) {
        var set = ticked
        var bytes = tickedBytes
        for f in visible where f.removable {
            if on, set.insert(f.path).inserted { bytes += f.size }
            if !on, set.remove(f.path) != nil { bytes -= f.size }
        }
        ticked = set
        tickedBytes = bytes
    }

    func remove() {
        let paths = fonts.filter { ticked.contains($0.path) }.map(\.path)
        confirmTrash(paths, bytes: tickedBytes, what: "font") { gone in
            let state = FontsState.shared
            state.fonts.removeAll { gone.contains($0.path) }
            for p in gone { state.ticked.remove(p) }
            state.tickedBytes = state.fonts.filter { state.ticked.contains($0.path) }.reduce(0) { $0 + $1.size }
        }
    }
}

struct FontsView: View {
    @ObservedObject var state = FontsState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    static let sample = "The quick brown fox jumps over the lazy dog"

    var body: some View {
        let shown = state.visible
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Fonts", subtitle: "The fonts on this Mac, each shown in its own letters. Fonts you added and don't use can go to the Trash; fonts that came with macOS stay.")
            HStack(spacing: 10) {
                SearchField(text: $state.search, focusRequest: model.findRequest)
                Button("Show Fonts for Everyone") { state.showAll.toggle() }.kcButton(state.showAll ? .accent : .secondary)
                    .accessibilityAddTraits(state.showAll ? .isSelected : [])
                    .help("Also list the fonts in /Library/Fonts and the ones that came with macOS (they can't be removed here)")
                Spacer()
                Button("Open Fonts Folder") {
                    let folder = Fonts.userFolder()
                    try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
                    NSWorkspace.shared.open(URL(fileURLWithPath: folder))
                }.kcButton(.secondary)
                Button("Refresh") { state.load() }.kcButton(.secondary)
            }
            HStack(spacing: 0) {
                Toggle("Select All", isOn: Binding(get: { state.allTicked }, set: { state.selectAll($0) }))
                    .toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 30, alignment: .leading)
                Text("Font").frame(width: 220, alignment: .leading)
                Text("Preview").frame(maxWidth: .infinity, alignment: .leading)
                Text("For").frame(width: 90, alignment: .leading)
                Text("Size").frame(width: 80, alignment: .trailing)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                ForEach(Array(shown.prefix(3000).enumerated()), id: \.element.id) { index, f in
                    HStack(spacing: 0) {
                        Toggle(f.name, isOn: Binding(get: { state.isTicked(f) }, set: { state.tick(f, $0) }))
                            .toggleStyle(KCCheckboxStyle()).labelsHidden().disabled(!f.removable).frame(width: 30, alignment: .leading)
                        Text(f.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(width: 220, alignment: .leading)
                        Text(Self.sample).font(f.postScript.isEmpty ? theme.body(15) : .custom(f.postScript, size: 16))
                            .foregroundStyle(theme.text).lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
                        Text(f.owner).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 90, alignment: .leading)
                        Text(formatBytes(f.size)).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 80, alignment: .trailing)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(f.removable ? Paths.display(f.path) : Paths.display(f.path) + "\n" + Fonts.whyNot(f))
                    .accessibilityElement(children: .combine)
                    .contextMenu {
                        Button("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: f.path)]) }
                        Button("Copy Name") {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(f.name, forType: .string)
                        }
                        if f.removable { Button("Move to Trash") { state.tick(f, true); state.remove() } }
                    }
                }
                if shown.isEmpty {
                    Caption(!state.loaded ? "Reading the fonts…" : state.fonts.isEmpty
                            ? "You haven't added any fonts. Turn on Show Fonts for Everyone to see the rest." : "Nothing matches. Clear the search.")
                        .padding(20)
                }
            }
            HStack(spacing: 10) {
                Button("Move to Trash") { state.remove() }.kcButton(.danger).disabled(state.ticked.isEmpty)
                Spacer()
                Caption("\(plural(state.fonts.filter(\.removable).count, "font")) you added"
                        + (state.ticked.isEmpty ? "" : ", \(plural(state.ticked.count, "font")) ticked (\(formatBytes(state.tickedBytes)))") + ".")
            }
        }
        .padding(28)
        .onAppear { if !state.loaded { state.load() } }
    }
}
