import AppKit
import SwiftUI

/// A table that selects like the Windows and Linux editions' lists (Ted, 2026-12-06: "the ability to select multiple
/// rows, use right-click"): click picks a row, Command-click adds or removes one, Shift-click picks a range, Command-A
/// picks every row, and the right-click menu acts on every selected row when the clicked one is among them (else on that
/// row). The first column with width 0 takes the room left.
struct KCTable: View {
    var columns: [(String, CGFloat)]
    var rows: [(String, [String])]
    var empty: String
    @Binding var selection: Set<String>
    /// Right-click items for the rows it acts on: (label, enabled, action).
    var menu: (([String]) -> [(String, Bool, () -> Void)])? = nil
    /// Double-click (Archives opens a folder or file, as Windows).
    var activate: ((String) -> Void)? = nil
    /// The Windows edition's empty list (audit 2026-12-15): a centred title above the note and the page's main action under it.
    var emptyTitle: String? = nil
    var emptyAction: (label: String, action: () -> Void)? = nil
    @State private var anchor: String?
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 0) { ForEach(columns.indices, id: \.self) { i in cell(columns[i].0, i, header: true) } }
                .padding(.horizontal, 10).padding(.vertical, 7).background(theme.rowAlt)
            ScrollView {
                LazyVStack(spacing: 0) {
                    ForEach(Array(rows.enumerated()), id: \.element.0) { index, row in
                        let on = selection.contains(row.0)
                        HStack(spacing: 0) { ForEach(row.1.indices, id: \.self) { i in cell(row.1[i], i, header: false) } }
                            .padding(.horizontal, 10).padding(.vertical, 6)
                            .background(on ? theme.accentTint : index % 2 == 1 ? theme.rowAlt : Color.clear)
                            .contentShape(Rectangle())
                            .onTapGesture { click(row.0) }
                            .simultaneousGesture(TapGesture(count: 2).onEnded { activate?(row.0) })
                            .contextMenu {
                                if let items = menu?(menuKeys(row.0)) {
                                    ForEach(items.indices, id: \.self) { i in
                                        Button(items[i].0) { items[i].2() }.disabled(!items[i].1)
                                    }
                                }
                            }
                            .accessibilityElement(children: .combine)
                            .accessibilityAddTraits(on ? .isSelected : [])
                            .accessibilityAction { click(row.0) }  // VoiceOver can pick a row as a click does (WCAG 2.1.1)
                    }
                    if rows.isEmpty {
                        if emptyTitle != nil || emptyAction != nil {
                            VStack(spacing: 8) {
                                if let emptyTitle { Text(emptyTitle).font(theme.body(15, weight: .semibold)).foregroundStyle(theme.text) }
                                Text(empty).font(theme.body(13)).foregroundStyle(theme.muted).multilineTextAlignment(.center).frame(maxWidth: 460)
                                if let emptyAction { Button(emptyAction.label, action: emptyAction.action).kcButton(.secondary) }
                            }
                            .padding(.vertical, 40).padding(.horizontal, 14).frame(maxWidth: .infinity)
                        } else {
                            Caption(empty).padding(14).frame(maxWidth: .infinity, alignment: .leading)
                        }
                    }
                }
            }
        }
        .background(RoundedRectangle(cornerRadius: theme.radiusCard).fill(theme.surface))
        .overlay(RoundedRectangle(cornerRadius: theme.radiusCard).strokeBorder(theme.line, lineWidth: 1))
        .clipShape(RoundedRectangle(cornerRadius: theme.radiusCard))
        .background(Button("Select All") { selection = Set(rows.map(\.0)) }.keyboardShortcut("a").opacity(0).accessibilityHidden(true))
    }

    private func menuKeys(_ key: String) -> [String] {
        selection.contains(key) ? rows.map(\.0).filter { selection.contains($0) } : [key]
    }

    private func click(_ key: String) {
        let flags = NSEvent.modifierFlags
        if flags.contains(.shift), let anchor, let a = rows.firstIndex(where: { $0.0 == anchor }),
           let b = rows.firstIndex(where: { $0.0 == key }) {
            selection = Set(rows[min(a, b)...max(a, b)].map(\.0))
            return
        }
        if flags.contains(.command) {
            if selection.contains(key) { selection.remove(key) } else { selection.insert(key) }
        } else {
            selection = [key]
        }
        anchor = key
    }

    @ViewBuilder private func cell(_ text: String, _ i: Int, header: Bool) -> some View {
        let t = Text(text).font(theme.body(12, weight: header ? .semibold : .regular))
            .foregroundStyle(header ? theme.muted : theme.text).lineLimit(1)
        if columns[i].1 == 0 { t.frame(maxWidth: .infinity, alignment: .leading) } else { t.frame(width: columns[i].1, alignment: .leading) }
    }
}
