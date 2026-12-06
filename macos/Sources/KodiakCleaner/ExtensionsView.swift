import AppKit
import KodiakCore
import SwiftUI

/// Browser Extensions (as the Windows and Linux editions): every extension in each browser profile, read-only.
/// Logic in KodiakCore/Extensions.swift.
@MainActor
final class ExtensionsState: ObservableObject {
    static let shared = ExtensionsState()
    @Published var found: [BrowserExtension] = []
    @Published var search = ""
    @Published var offOnly = false
    @Published var loaded = false
    @Published var working = false

    func load() {
        working = true
        Task.detached(priority: .userInitiated) {
            let found = Extensions.scan()
            await MainActor.run {
                let state = ExtensionsState.shared
                state.found = found
                state.loaded = true
                state.working = false
            }
        }
    }

    var visible: [BrowserExtension] {
        found.filter { (!offOnly || $0.state == Extensions.off) && Extensions.matches($0, search) }
    }
}

struct ExtensionsView: View {
    @ObservedObject var state = ExtensionsState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let shown = state.visible
        let profiles = Extensions.showsProfiles(state.found)
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Browser Extensions",
                       subtitle: "The extensions in each browser on this Mac, with their versions and whether they're on, so you can spot ones you don't recognize.")
            HStack(spacing: 10) {
                SearchField(text: $state.search, focusRequest: model.findRequest)
                Button("Turned Off Only") { state.offOnly.toggle() }.kcButton(state.offOnly ? .accent : .secondary)
                    .accessibilityAddTraits(state.offOnly ? .isSelected : [])
                Spacer()
                Button("Refresh") { state.load() }.kcButton(.secondary).disabled(state.working)
            }
            HStack(spacing: 0) {
                Text("Name").frame(maxWidth: .infinity, alignment: .leading).padding(.leading, 42)
                Text("Browser").frame(width: 140, alignment: .leading)
                if profiles { Text("Profile").frame(width: 120, alignment: .leading) }
                Text("Version").frame(width: 100, alignment: .leading)
                Text("State").frame(width: 80, alignment: .leading).padding(.trailing, 36)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted)
            ListBox {
                ForEach(Array(shown.enumerated()), id: \.element.id) { index, ext in
                    row(ext, profiles: profiles, alternate: index % 2 == 1)
                }
                if shown.isEmpty {
                    Caption(state.working || !state.loaded ? "Looking for extensions…"
                            : state.found.isEmpty ? "No browser extensions found." : "Nothing matches. Clear the search or the filter.")
                        .padding(20)
                }
            }
            HStack(spacing: 10) {
                Caption("Kodiak Cleaner only reads this list. To turn an extension off or remove it, use the browser's own Extensions page, so your browser's sync stays right. Safari's extensions are in Safari > Settings > Extensions.")
                Spacer()
                Text("\(plural(shown.count, "extension")) in \(plural(Set(shown.map(\.browser)).count, "browser")), \(shown.filter { $0.state == Extensions.off }.count) turned off")
                    .font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).fixedSize()
            }
        }
        .padding(28)
        .onAppear { if !state.loaded { state.load() } }
    }

    private func copy(_ text: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
        model.showNotice("Copied.")
    }

    private func icon(_ ext: BrowserExtension) -> some View {
        Group {
            if !ext.icon.isEmpty, let image = NSImage(contentsOfFile: ext.icon) {
                Image(nsImage: image).resizable()
            } else {
                Image(systemName: "puzzlepiece.extension").resizable().scaledToFit().foregroundStyle(theme.muted)
            }
        }
        .frame(width: 20, height: 20).accessibilityHidden(true)
    }

    private func row(_ ext: BrowserExtension, profiles: Bool, alternate: Bool) -> some View {
        HStack(spacing: 10) {
            icon(ext)
            VStack(alignment: .leading, spacing: 1) {
                Text(ext.name).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).lineLimit(1)
                Text(ext.extensionID).font(theme.body(11)).foregroundStyle(theme.muted).lineLimit(1).truncationMode(.middle)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            Text(ext.browser).font(theme.body(12)).foregroundStyle(theme.text).lineLimit(1).frame(width: 140, alignment: .leading)
            if profiles { Text(ext.profile).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).frame(width: 120, alignment: .leading) }
            Text(ext.version).font(theme.body(12)).foregroundStyle(theme.text).lineLimit(1).frame(width: 100, alignment: .leading)
            Label(ext.state, systemImage: ext.state == Extensions.on ? "checkmark.circle" : ext.state == Extensions.off ? "minus.circle" : "questionmark.circle")
                .font(theme.body(12)).foregroundStyle(ext.state == Extensions.on ? theme.text : theme.muted)
                .frame(width: 80, alignment: .leading)
            Button { model.reveal(ext.folder) } label: { Image(systemName: "magnifyingglass.circle") }
                .buttonStyle(.plain).foregroundStyle(theme.muted).help("Show in Finder").accessibilityLabel("Show \(ext.name) in Finder")
        }
        .padding(.horizontal, 12).padding(.vertical, 6)
        .background(alternate ? theme.rowAlt : Color.clear)
        .contentShape(Rectangle())
        .help(ext.description.isEmpty ? ext.name : "\(ext.name)\n\(ext.description)")
        .contextMenu {
            Button("Show in Finder") { model.reveal(ext.folder) }
            Button("Copy ID") { copy(ext.extensionID) }
            Button("Copy Manage Address") { copy(Extensions.manageAddress(ext)) }
        }
    }
}
