import AppKit
import KodiakCore
import SwiftUI

/// Open Reports for a tool's own folder in Reports (Ted, 2026-12-15, as Windows ToolReports.Open and Linux
/// widgets.open_reports_button).
struct OpenReportsButton: View {
    let tool: String
    var help = "Every run saves a report here"
    var body: some View {
        Button("Open Reports") {
            let path = ToolReport.folder(tool)
            try? FileManager.default.createDirectory(atPath: path, withIntermediateDirectories: true)
            NSWorkspace.shared.open(URL(fileURLWithPath: path))
        }
        .kcButton(.secondary)
        .help(help)
    }
}

// Shared building blocks. Every color comes from the theme; every setting is a switch, and checkmarks are only for
// batch choices (Cleaner items, Triggers rows).

enum ButtonKind: Equatable {
    case primary, secondary, danger, accent, nav(selected: Bool), link
}

struct KCButtonStyle: ButtonStyle {
    var kind: ButtonKind = .secondary
    var fullWidth = false
    var step = false

    func makeBody(configuration: Configuration) -> some View {
        KCButtonBody(configuration: configuration, kind: kind, fullWidth: fullWidth, step: step)
    }
}

private struct KCButtonBody: View {
    let configuration: ButtonStyleConfiguration
    let kind: ButtonKind
    let fullWidth: Bool
    var step = false
    @Environment(\.theme) private var theme
    @Environment(\.isFocused) private var focused
    @Environment(\.isEnabled) private var enabled
    @Environment(\.motion) private var motion
    @State private var hover = false

    var body: some View {
        let colors = palette
        configuration.label
            .font(theme.body(step ? 15 : 13, weight: kind == .link ? .regular : .medium))
            .lineLimit(1)
            .padding(.horizontal, isNav ? 10 : (kind == .link ? 0 : 14))
            .padding(.vertical, isNav ? 7 : (kind == .link ? 2 : 6))
            // Links get a 24 pt tall click area like every other button (WCAG 2.2 Target Size, audit 2026-12-24).
            .frame(minWidth: step ? 170 : nil, minHeight: step ? 44 : (kind == .link ? 24 : nil))
            .frame(maxWidth: fullWidth || isNav ? .infinity : nil, alignment: isNav ? .leading : .center)
            .foregroundStyle(colors.fg)
            .background(RoundedRectangle(cornerRadius: theme.radius).fill(glassFill ?? AnyShapeStyle(colors.bg)))
            .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(colors.border, lineWidth: colors.border == .clear || glassFill != nil ? 0 : 1))
            .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(theme.glassRim, lineWidth: glassFill != nil ? 1.5 : 0))
            .overlay(FocusRing(radius: theme.radius, shown: focused))
            .opacity(enabled ? (configuration.isPressed ? 0.82 : 1) : 0.45)
            .scaleEffect(configuration.isPressed && motion && kind != .link ? 0.97 : 1)
            .animation(motion ? (configuration.isPressed ? Motion.pressIn : Motion.pressOut) : nil, value: configuration.isPressed)
            .contentShape(RoundedRectangle(cornerRadius: theme.radius))
            .onHover { hover = $0 }
            .underline(kind == .link && hover)
    }

    private var isNav: Bool { if case .nav = kind { return true } else { return false } }

    /// Liquid Glass Accent (Windows 0.9.78): filled and plain buttons as glass; danger, accent, nav and links keep their look.
    private var glassFill: AnyShapeStyle? {
        guard let glass = theme.glass else { return nil }
        switch kind {
        case .primary: return Theme.glassFill(glass.primary)
        case .secondary: return Theme.glassFill(glass.clear, at: [0, 0.65, 1])
        default: return nil
        }
    }

    private var palette: (bg: Color, fg: Color, border: Color) {
        switch kind {
        case .primary: return (theme.primary, theme.onPrimary, theme.primary)
        case .secondary: return (hover ? theme.surfaceAlt : theme.surface, theme.text, theme.controlBorder)
        case .danger: return (theme.dangerBg, theme.dangerFg, theme.dangerBorder)
        case .accent: return (theme.accentTint, theme.accentText, theme.accent)
        case .nav(let selected): return (selected ? theme.accentTint : (hover ? theme.rowHover : .clear), theme.text, .clear)
        case .link: return (.clear, theme.link, .clear)
        }
    }
}

/// The keyboard focus ring, in the theme's own focus color.
struct FocusRing: View {
    var radius: CGFloat
    var shown: Bool
    @Environment(\.theme) private var theme

    var body: some View {
        RoundedRectangle(cornerRadius: radius + 3)
            .strokeBorder(theme.focusRing, lineWidth: 2)
            .padding(-3)
            .opacity(shown ? 1 : 0)
            .allowsHitTesting(false)
    }
}

extension View {
    func kcButton(_ kind: ButtonKind = .secondary, fullWidth: Bool = false) -> some View {
        buttonStyle(KCButtonStyle(kind: kind, fullWidth: fullWidth)).focusEffectDisabled()
    }

    /// The big button that runs a tool's step (Scan, Deep Scan, Flash): one size everywhere, like Windows 0.9.50.
    func kcStepButton(_ kind: ButtonKind = .primary) -> some View {
        buttonStyle(KCButtonStyle(kind: kind, step: true)).focusEffectDisabled()
    }
}

/// A switch: the only control for settings.
struct KCSwitchStyle: ToggleStyle {
    func makeBody(configuration: Configuration) -> some View { KCSwitch(configuration: configuration) }
}

private struct KCSwitch: View {
    let configuration: ToggleStyleConfiguration
    @Environment(\.theme) private var theme
    @Environment(\.motion) private var motion
    @Environment(\.isFocused) private var focused
    @Environment(\.isEnabled) private var enabled

    var body: some View {
        let on = configuration.isOn
        Button { configuration.isOn.toggle() } label: {
            ZStack(alignment: on ? .trailing : .leading) {
                if on, let glass = theme.glass {
                    // Liquid Glass Accent (Windows 0.9.78): tinted glass track, lit rim and a pearly knob.
                    Capsule().fill(Theme.glassFill(glass.toggle))
                    Capsule().strokeBorder(theme.glassRim, lineWidth: 1.5)
                    Circle().fill(LinearGradient(stops: zip(glass.knob + [glass.knob[0]], glass.knob.count > 1 ? [CGFloat(0), 0.45, 0.75, 1] : [CGFloat(0), 1])
                                    .map { Gradient.Stop(color: Theme.color($0), location: $1) }, startPoint: .topLeading, endPoint: .bottomTrailing))
                        .frame(width: 16, height: 16).padding(3)
                } else {
                    Capsule().fill(on ? theme.toggleOn : theme.surfaceAlt)
                    Capsule().strokeBorder(on ? theme.toggleOn : theme.controlBorder, lineWidth: 1.5)
                    Circle().fill(on ? theme.surface : theme.controlBorder).frame(width: 16, height: 16).padding(3)
                }
            }
            .frame(width: 40, height: 22)
            .animation(motion ? Motion.knob : nil, value: on)
            .overlay(FocusRing(radius: 11, shown: focused))
        }
        .buttonStyle(.plain)
        .focusEffectDisabled()
        .opacity(enabled ? 1 : 0.45)
        .accessibilityRepresentation { Toggle(isOn: configuration.$isOn) { configuration.label } }
    }
}

/// A checkmark box for batch choices. Shows only the box; the label is for VoiceOver.
struct KCCheckboxStyle: ToggleStyle {
    func makeBody(configuration: Configuration) -> some View { KCCheckbox(configuration: configuration) }
}

private struct KCCheckbox: View {
    let configuration: ToggleStyleConfiguration
    @Environment(\.theme) private var theme
    @Environment(\.isFocused) private var focused

    var body: some View {
        Button { configuration.isOn.toggle() } label: {
            // The label is spoken by VoiceOver only; every checkbox sits in a narrow column beside its row's name.
            ZStack {
                RoundedRectangle(cornerRadius: 4).fill(configuration.isOn ? theme.primary : theme.surface)
                RoundedRectangle(cornerRadius: 4).strokeBorder(configuration.isOn ? theme.primary : theme.controlBorder, lineWidth: 1.5)
                if configuration.isOn {
                    Image(systemName: "checkmark").font(.system(size: 10, weight: .bold)).foregroundStyle(theme.onPrimary)
                }
            }
            .frame(width: 17, height: 17)
            .overlay(FocusRing(radius: 4, shown: focused))
            // A 24 pt click area round the 17 pt box (WCAG 2.2 Target Size, audit 2026-12-24); the box looks the same.
            .frame(width: 24, height: 24)
            .contentShape(Rectangle())
            .padding(-3.5)
        }
        .buttonStyle(.plain)
        .focusEffectDisabled()
        .accessibilityRepresentation { Toggle(isOn: configuration.$isOn) { configuration.label } }
    }
}

/// A checkbox with its name shown beside it (KCCheckboxStyle alone shows only the box). Clicking the name ticks it too.
struct LabeledCheckbox: View {
    var title: String
    @Binding var isOn: Bool
    @Environment(\.theme) private var theme
    @Environment(\.isEnabled) private var enabled

    var body: some View {
        HStack(spacing: 7) {
            Toggle(title, isOn: $isOn).toggleStyle(KCCheckboxStyle()).labelsHidden()
            Text(title).font(theme.body(13)).foregroundStyle(enabled ? theme.text : theme.muted).fixedSize()
                .onTapGesture { if enabled { isOn.toggle() } }
                .accessibilityHidden(true)
        }
    }
}

/// A switch with its name shown before it, for a page's toolbar.
struct LabeledSwitch: View {
    var title: String
    @Binding var isOn: Bool
    @Environment(\.theme) private var theme
    @Environment(\.isEnabled) private var enabled

    var body: some View {
        HStack(spacing: 8) {
            Text(title).font(theme.body(13)).foregroundStyle(enabled ? theme.text : theme.muted).fixedSize().accessibilityHidden(true)
            Toggle(title, isOn: $isOn).toggleStyle(KCSwitchStyle()).labelsHidden()
        }
    }
}

struct SwitchRow: View {
    var title: String
    var help: String? = nil
    @Binding var isOn: Bool
    @Environment(\.settingsChanged) private var changed
    @Environment(\.theme) private var theme
    @Environment(\.isEnabled) private var enabled
    @Environment(\.settingsShown) private var shown

    var body: some View {
        if shown == nil || shown!.contains(title) { row }
    }

    private var row: some View {
        HStack(alignment: .center, spacing: 16) {
            VStack(alignment: .leading, spacing: 2) {
                // A switch that can't be changed yet is greyed out, its name included.
                Text(title).font(theme.body(13, weight: .semibold)).foregroundStyle(enabled ? theme.text : theme.muted)
                if let help { Text(help).font(theme.body(12)).foregroundStyle(theme.muted).fixedSize(horizontal: false, vertical: true) }
            }
            Spacer(minLength: 12)
            Toggle(title, isOn: Binding(get: { isOn }, set: { isOn = $0; changed?(title) })).toggleStyle(KCSwitchStyle()).labelsHidden()
        }
        .padding(.vertical, 4)
        .searchMark(title)
    }
}

/// A setting with a control other than a switch at the right (a drop-down), hidden like SwitchRow by Search Settings.
extension View {
    /// A setting that only works when the one above it is on (Windows 0.9.57's SubSettingRow): set in under it, and
    /// half-faded while it can't be used. A small arrow (↳) leads into it from the setting above (Windows 0.9.62, Ted
    /// 2026-12-10), so the two read as one; a plain list set in under a heading leaves it out.
    func subSetting(arrow: Bool = true) -> some View { modifier(SubSetting(arrow: arrow)) }
}

private struct SubSetting: ViewModifier {
    var arrow: Bool
    @Environment(\.isEnabled) private var enabled
    @Environment(\.theme) private var theme
    func body(content: Content) -> some View {
        HStack(alignment: .top, spacing: 0) {
            if arrow {
                SubSettingArrow().stroke(theme.muted, style: StrokeStyle(lineWidth: 1.5, lineCap: .round, lineJoin: .round))
                    .frame(width: 20, height: 14)
                    .accessibilityHidden(true)
            }
            content
        }
        .padding(.leading, arrow ? 8 : 28)
        .opacity(enabled ? 1 : 0.5)
    }
}

/// The arrow's line: down from the setting above, round the corner and into the sub-setting's title (as Windows' Path).
struct SubSettingArrow: Shape {
    func path(in rect: CGRect) -> Path {
        var p = Path()
        p.move(to: CGPoint(x: 5, y: -9))
        p.addLine(to: CGPoint(x: 5, y: 6))
        p.addQuadCurve(to: CGPoint(x: 9.5, y: 10.5), control: CGPoint(x: 5, y: 10.5))
        p.addLine(to: CGPoint(x: 15, y: 10.5))
        p.move(to: CGPoint(x: 12, y: 7.5))
        p.addLine(to: CGPoint(x: 15, y: 10.5))
        p.addLine(to: CGPoint(x: 12, y: 13.5))
        return p
    }
}

struct PickerRow<Control: View>: View {
    var title: String
    var help: String? = nil
    @ViewBuilder var control: Control
    @Environment(\.theme) private var theme
    @Environment(\.settingsShown) private var shown
    @Environment(\.isEnabled) private var enabled

    var body: some View {
        if shown == nil || shown!.contains(title) {
            HStack(alignment: .center, spacing: 16) {
                VStack(alignment: .leading, spacing: 2) {
                    // As SwitchRow: a setting that can't be changed yet is greyed out, its name included.
                    Text(title).font(theme.body(13, weight: .semibold)).foregroundStyle(enabled ? theme.text : theme.muted)
                    if let help { Text(help).font(theme.body(12)).foregroundStyle(theme.muted).fixedSize(horizontal: false, vertical: true) }
                }
                Spacer(minLength: 12)
                control.environment(\.settingsCardTitle, title)
            }
            .padding(.vertical, 4)
            .searchMark(title)
        }
    }
}

struct Card<Content: View>: View {
    var title: String? = nil
    var subtitle: String? = nil
    /// A button at the right of the title, e.g. Backups, Logs and Reports' Open Folder (as Windows, Ted 2026-12-14).
    var titleButton: (label: String, action: () -> Void)? = nil
    @ViewBuilder var content: Content
    @Environment(\.theme) private var theme
    @Environment(\.settingsShown) private var shown
    @State private var hover: CGPoint?

    var body: some View {
        // Search Settings shows only the cards that hold the words (a card without a title always shows).
        if let title, let shown, !shown.contains(title) { EmptyView() } else { card }
    }

    private var card: some View {
        VStack(alignment: .leading, spacing: 10) {
            if let title {
                HStack(alignment: .center, spacing: 10) {
                    Text(title).font(theme.display(17)).foregroundStyle(theme.text)
                    if let titleButton {
                        Spacer()
                        Button(titleButton.label, action: titleButton.action).kcButton(.secondary)
                    }
                }
            }
            if let subtitle { Caption(subtitle) }
            content.environment(\.settingsCardTitle, title)
        }
        .padding(18)
        .frame(maxWidth: .infinity, alignment: .leading)
        // Window Style (Windows 0.9.78): the card's fill and edge follow the style; Liquid Glass adds a soft light under the pointer.
        .background(CardBackground(hover: hover))
        .overlay(RoundedRectangle(cornerRadius: theme.radiusCard).strokeBorder(theme.cardBorder, lineWidth: theme.glass == nil ? 1 : 0))
        // Liquid Glass Accent (Windows 0.9.78): a pearly rim, lit at the top left.
        .overlay(RoundedRectangle(cornerRadius: theme.radiusCard).strokeBorder(theme.glassRim, lineWidth: theme.glass == nil ? 0 : 1.5))
        .onContinuousHover { phase in
            guard theme.look.pointerLight != nil else { if hover != nil { hover = nil }; return }
            switch phase {
            case .active(let point): hover = point
            case .ended: hover = nil
            }
        }
        .searchMark(title ?? "")
        .enterMotion(distance: 4)
    }
}

/// One of several choices as a card of the same size (Windows 0.9.50's ChoiceCard): a radio dot, the title, a
/// one-line caption and, when given, a control that stays in its card, grayed out until the card is picked, never hidden.
struct ChoiceCard<Extra: View>: View {
    let title: String
    let caption: String
    let picked: Bool
    let pick: () -> Void
    @ViewBuilder var extra: Extra
    @Environment(\.theme) private var theme
    @Environment(\.motion) private var motion

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Button(action: pick) {
                HStack(alignment: .top, spacing: 12) {
                    ZStack {
                        Circle().strokeBorder(picked ? theme.accent : theme.controlBorder, lineWidth: 1.5)
                        if picked { Circle().fill(theme.accent).padding(4).transition(.scale(scale: 0.4)) }
                    }
                    .animation(motion ? Motion.dot : nil, value: picked)
                    .frame(width: 16, height: 16).padding(.top, 1)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(title).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                        Caption(caption)
                    }
                    Spacer(minLength: 0)
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityLabel(title)
            .accessibilityAddTraits(picked ? [.isSelected] : [])
            extra.padding(.leading, 28).disabled(!picked)
        }
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RoundedRectangle(cornerRadius: theme.radius).fill(picked ? theme.surfaceAlt : theme.surface))
        .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(picked ? theme.accent : theme.line, lineWidth: picked ? 1.5 : 1))
    }
}

extension ChoiceCard where Extra == EmptyView {
    init(title: String, caption: String, picked: Bool, pick: @escaping () -> Void) {
        self.init(title: title, caption: caption, picked: picked, pick: pick) { EmptyView() }
    }
}

/// Status messages for VoiceOver (WCAG 2.1 4.1.3, audit Ted 2026-12-22; as Windows' Views/Announce.cs and the Linux edition's
/// widgets.announce_changes). A result line or notice shows up without taking focus, so VoiceOver never read it. say() reads the
/// newest message once nothing newer has come for a moment, so a line that counts up during a scan is read once, at the end.
enum Announcer {
    private static var latest = 0

    static func say(_ text: String) {
        let message = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !message.isEmpty else { return }
        Task { @MainActor in
            latest += 1
            let mine = latest
            try? await Task.sleep(nanoseconds: 1_500_000_000)
            guard mine == latest else { return }
            AccessibilityNotification.Announcement(message).post()
        }
    }
}

/// Help text and status lines. An empty one takes no room at all, so it never leaves a blank gap between the items around it
/// (Ted, 2026-12-20: no overlaps, even spacing; as Windows' Gaps.HideWhenEmpty and the Linux labels).
struct Caption: View {
    var text: String
    init(_ text: String) { self.text = text }
    @Environment(\.theme) private var theme

    var body: some View {
        if !text.isEmpty {
            Text(text).font(theme.body(12)).foregroundStyle(theme.muted).fixedSize(horizontal: false, vertical: true)
        }
    }
}

struct PageHeader: View {
    var title: String
    var subtitle: String
    @Environment(\.theme) private var theme
    @Environment(\.settingsFilterNote) private var note

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title).font(theme.display(26)).foregroundStyle(theme.text)
            Text(subtitle).font(theme.body(13)).foregroundStyle(theme.muted)
        }
        .padding(.bottom, 4)
        // A Settings page Search Settings filtered: what it shows, with Show All (as the Windows edition).
        if let note {
            HStack(spacing: 10) {
                Image(systemName: "magnifyingglass").foregroundStyle(theme.muted)
                Text("Showing only the settings that match \u{201C}\(note.words)\u{201D}.").font(theme.body(13)).foregroundStyle(theme.text)
                Spacer(minLength: 12)
                Button("Show All", action: note.showAll).kcButton(.secondary)
            }
            .padding(.horizontal, 14).padding(.vertical, 10)
            .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.surface))
            .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(theme.line, lineWidth: 1))
        }
    }
}

struct Chip: View {
    var text: String
    var icon: String? = nil
    @Environment(\.theme) private var theme

    var body: some View {
        HStack(spacing: 4) {
            if let icon { Image(systemName: icon).font(.system(size: 10, weight: .semibold)) }
            Text(text).font(theme.body(11, weight: .semibold))
        }
        .foregroundStyle(theme.chipText)
        .padding(.horizontal, 8).padding(.vertical, 3)
        .background(Capsule().fill(theme.glass.map { Theme.glassFill($0.chip, at: [0, 1]) } ?? AnyShapeStyle(theme.chipBg)))
    }
}

/// A caution: always an icon and words, never color alone.
struct WarnBox: View {
    var text: String
    var icon = "exclamationmark.triangle.fill"
    @Environment(\.theme) private var theme

    var body: some View {
        HStack(alignment: .top, spacing: 10) {
            Image(systemName: icon).foregroundStyle(theme.warnText)
            Text(text).font(theme.body(13)).foregroundStyle(theme.warnText).fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 0)
        }
        .padding(12)
        .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.warnBg))
        .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(theme.warnBorder, lineWidth: 1))
    }
}

/// One-of-several choices (Light or Dark, Sort By, Developer preview).
struct Segmented: View {
    var options: [(String, String)]
    @Binding var selection: String
    @Environment(\.theme) private var theme
    @Environment(\.settingsChanged) private var changed
    @Environment(\.settingsCardTitle) private var setting

    var body: some View {
        HStack(spacing: 6) {
            ForEach(options, id: \.0) { key, label in
                Button(label) {
                    if selection != key, let setting { changed?(setting) }
                    selection = key
                }
                    .kcButton(selection == key ? .primary : .secondary)
                    .accessibilityAddTraits(selection == key ? .isSelected : [])
            }
        }
    }
}

struct LogoView: View {
    var size: CGFloat
    var body: some View {
        if let path = Resources.path("logo.png"), let image = NSImage(contentsOfFile: path) {
            Image(nsImage: image).resizable().interpolation(.high).frame(width: size, height: size)
                .accessibilityLabel("Kodiak Cleaner logo")
        }
    }
}

/// The two-tone name, bigger than any other text.
struct Wordmark: View {
    var size: CGFloat
    var withEdition = false
    @Environment(\.theme) private var theme

    var body: some View {
        HStack(spacing: size * 0.25) {
            Text("Kodiak").foregroundStyle(theme.brand1)
            Text("Cleaner").foregroundStyle(theme.brand2)
            if withEdition { Text("for Mac").foregroundStyle(theme.muted) }
        }
        .font(theme.display(size))
        .accessibilityElement(children: .combine)
    }
}

/// A page that scrolls, with the content kept to a readable width.
struct PageScroll<Content: View>: View {
    @ViewBuilder var content: Content
    @Environment(\.theme) private var theme

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) { content }
                .padding(theme.pagePadding)
                .frame(maxWidth: 1000, alignment: .leading)
                .frame(maxWidth: .infinity, alignment: .leading)
        }
        .scrollContentBackground(.hidden)
        .background(theme.bg)
    }
}

/// Simple Markdown for the Changelog, Privacy Policy and Terms of Use: headings, bullets, paragraphs, bold, code and links.
struct MarkdownView: View {
    var text: String
    var skipTitle = true
    @Environment(\.theme) private var theme

    private enum Block: Hashable { case h1(String), h2(String), h3(String), bullet(String), paragraph(String) }

    private var blocks: [Block] {
        var blocks: [Block] = []
        var paragraph: [String] = []
        func flush() {
            if !paragraph.isEmpty { blocks.append(.paragraph(paragraph.joined(separator: " "))) }
            paragraph = []
        }
        for raw in text.components(separatedBy: "\n") {
            let line = raw.trimmingCharacters(in: .whitespaces)
            if line.hasPrefix("<!--") { continue }
            if line.hasPrefix("# ") { flush(); if !skipTitle { blocks.append(.h1(String(line.dropFirst(2)))) } }
            else if line.hasPrefix("## ") { flush(); blocks.append(.h2(String(line.dropFirst(3)))) }
            else if line.hasPrefix("### ") { flush(); blocks.append(.h3(String(line.dropFirst(4)))) }
            else if line.hasPrefix("- ") || line.hasPrefix("* ") { flush(); blocks.append(.bullet(String(line.dropFirst(2)))) }
            else if line.isEmpty { flush() }
            else if case .bullet(let previous)? = blocks.last, paragraph.isEmpty, raw.hasPrefix("  ") {
                blocks[blocks.count - 1] = .bullet(previous + " " + line)
            } else { paragraph.append(line) }
        }
        flush()
        return blocks
    }

    private func inline(_ text: String) -> AttributedString {
        var result = (try? AttributedString(markdown: text, options: .init(interpretedSyntax: .inlineOnlyPreservingWhitespace)))
            ?? AttributedString(text)
        let links = result.runs.filter { $0.link != nil }.map(\.range)
        for range in links {
            result[range].foregroundColor = theme.link
            result[range].underlineStyle = .single
        }
        return result
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            ForEach(Array(blocks.enumerated()), id: \.offset) { _, block in
                switch block {
                case .h1(let t): Text(inline(t)).font(theme.display(22)).foregroundStyle(theme.text)
                case .h2(let t): Text(inline(t)).font(theme.display(18)).foregroundStyle(theme.text).padding(.top, 8)
                case .h3(let t): Text(inline(t)).font(theme.body(14, weight: .semibold)).foregroundStyle(theme.accentText).padding(.top, 4)
                case .bullet(let t):
                    HStack(alignment: .firstTextBaseline, spacing: 8) {
                        Text("•").foregroundStyle(theme.muted)
                        Text(inline(t)).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
                    }
                case .paragraph(let t):
                    Text(inline(t)).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
                }
            }
        }
        .textSelection(.enabled)
        .tint(theme.link)
    }
}

/// Opens a web page in the person's own browser.
@MainActor
func openLink(_ url: URL?) {
    if let url { NSWorkspace.shared.open(url) }
}

func formatBytes(_ bytes: Int64) -> String {
    ByteCountFormatter.string(fromByteCount: bytes, countStyle: .file)
}

/// Drag over tick boxes (Ted, 2026-10-23, as in the Windows and Linux editions): press on a row and drag up or down,
/// and every row the accent outline passes gets the same tick, the opposite of the row the drag started on. Rows report
/// where they are with `tickDragRow`; the list shows the outline with `tickDragOutline`. Ticks are applied in one step
/// for each new row reached, never by re-reading the whole list.
@MainActor
final class TickDrag: ObservableObject {
    static let space = "tick-rows"
    /// Each drawn row's place in the list (not published: moving rows never redraws the page).
    var frames: [String: CGRect] = [:]
    @Published var outline: CGRect?
    private var value = true
    private var painted: Set<String> = []

    func changed(from id: String, start: CGPoint, to point: CGPoint, isTicked: (String) -> Bool,
                 apply: ([String], Bool) -> Void) {
        if outline == nil {
            value = !isTicked(id)
            painted = []
        }
        let width = frames[id]?.width ?? 0
        let top = min(start.y, point.y), bottom = max(start.y, point.y)
        outline = CGRect(x: 4, y: top, width: max(width - 8, 0), height: max(bottom - top, 1))
        let reached = frames.filter { $0.value.maxY > top && $0.value.minY < bottom && !painted.contains($0.key) }
            .sorted { $0.value.minY < $1.value.minY }.map(\.key)
        guard !reached.isEmpty else { return }
        painted.formUnion(reached)
        apply(reached, value)
    }

    func ended() {
        outline = nil
        painted = []
    }
}

extension View {
    /// A row the drag can tick: remembers where it is and starts a drag when pressed.
    func tickDragRow(_ id: String, drag: TickDrag, isTicked: @escaping (String) -> Bool,
                     apply: @escaping ([String], Bool) -> Void) -> some View {
        self
            .onGeometryChange(for: CGRect.self) { $0.frame(in: .named(TickDrag.space)) } action: { drag.frames[id] = $0 }
            .onDisappear { drag.frames[id] = nil }
            .simultaneousGesture(
                DragGesture(minimumDistance: 6, coordinateSpace: .named(TickDrag.space))
                    .onChanged { gesture in
                        drag.changed(from: id, start: gesture.startLocation, to: gesture.location, isTicked: isTicked, apply: apply)
                    }
                    .onEnded { _ in drag.ended() })
    }

    /// The list the rows sit in: names the space they measure in and draws the accent outline above them.
    func tickDragOutline(_ drag: TickDrag, theme: Theme) -> some View {
        self
            .coordinateSpace(.named(TickDrag.space))
            .overlay(alignment: .topLeading) {
                if let box = drag.outline {
                    RoundedRectangle(cornerRadius: 3).fill(theme.accentTint)
                        .overlay(RoundedRectangle(cornerRadius: 3).strokeBorder(theme.accent, lineWidth: 1))
                        .frame(width: box.width, height: box.height)
                        .offset(x: box.minX, y: box.minY)
                        .allowsHitTesting(false)
                }
            }
    }
}

// MARK: Danger cues (as the Windows edition's 0.9.42)

/// A thin black-and-yellow striped bar.
struct HazardStripe: View {
    @Environment(\.theme) private var theme

    var body: some View {
        Canvas { context, size in
            context.fill(Path(CGRect(origin: .zero, size: size)), with: .color(theme.hazardYellow))
            var x: CGFloat = -size.height
            while x < size.width + size.height {
                var band = Path()
                band.move(to: CGPoint(x: x, y: size.height))
                band.addLine(to: CGPoint(x: x + size.height, y: 0))
                band.addLine(to: CGPoint(x: x + size.height + 10, y: 0))
                band.addLine(to: CGPoint(x: x + 10, y: size.height))
                band.closeSubpath()
                context.fill(band, with: .color(theme.hazardBlack))
                x += 20
            }
        }
        .frame(height: 10)
        .clipShape(RoundedRectangle(cornerRadius: 4))
        .accessibilityHidden(true)
    }
}

/// A red-framed warning with a red X: the title in red, the reason under it.
/// The one in-page warning for anything that deletes or erases (Windows 0.9.52's DangerBanner): a warning background,
/// a 2 pt red border, a black-and-yellow stripe across the top (with Strong Danger Warnings on, or always), a red X,
/// the tool's own text in bold and the standard line under it.
struct DangerBanner: View {
    var text: String
    var always = false
    @ObservedObject private var model = AppModel.shared
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(spacing: 0) {
            if always || model.settings.strongDangerWarnings { HazardStripe() }
            HStack(alignment: .top, spacing: 12) {
                DangerMark()
                VStack(alignment: .leading, spacing: 4) {
                    Text(text).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.warnText)
                    Text(DangerText.standard).font(theme.body(12)).foregroundStyle(theme.warnText)
                }
                .fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: 0)
            }
            .padding(12)
        }
        .background(theme.warnBg)
        .clipShape(RoundedRectangle(cornerRadius: theme.radius))
        .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(theme.danger, lineWidth: 2))
        .accessibilityElement(children: .combine)
    }
}

/// The red circle with an X that marks every danger banner and delete prompt.
struct DangerMark: View {
    @Environment(\.theme) private var theme

    var body: some View {
        Image(systemName: "xmark").font(.system(size: 12, weight: .bold)).foregroundStyle(theme.dangerFg)
            .frame(width: 26, height: 26).background(Circle().fill(theme.dangerBg))
            .accessibilityHidden(true)
    }
}

/// A red frame, used around Drive Wiper's Entire Drive (always) and Advanced Cleaning (with Strong Danger Warnings).
struct DangerFrame: ViewModifier {
    var on: Bool
    @Environment(\.theme) private var theme

    func body(content: Content) -> some View {
        content
            .padding(on ? 12 : 0)
            .overlay(RoundedRectangle(cornerRadius: theme.radiusCard).strokeBorder(on ? theme.danger : Color.clear, lineWidth: 2))
    }
}

extension View {
    func dangerFrame(_ on: Bool = true) -> some View { modifier(DangerFrame(on: on)) }
}


/// A page header with Simple and Advanced at its right (ToolViews). Switching remembers the view for Open Tools In: Last Used.
struct SimpleHeader: View {
    var title: String
    var subtitle: String
    var key: String
    @Binding var simple: Bool

    var body: some View {
        HStack(alignment: .top) {
            PageHeader(title: title, subtitle: subtitle)
            Spacer()
            VStack(alignment: .trailing, spacing: 4) {
                Segmented(options: [("simple", "Simple"), ("advanced", "Advanced")],
                          selection: Binding(get: { simple ? "simple" : "advanced" },
                                             set: { simple = $0 == "simple"; AppModel.shared.rememberView(key, simple: simple) }))
                Caption(ToolViews.hint(key, last: AppModel.shared.settings.toolViews))
            }
        }
    }
}

/// The Advanced part of a one-touch tool (Ted's rule, 2026-12-06; Windows' AdvancedExpander, Linux's advanced_section):
/// closed at first, the details inside.
struct AdvancedSection<Content: View>: View {
    @ViewBuilder var content: Content
    @State private var open = false
    @Environment(\.theme) private var theme

    // The Windows pill button with its arrow after the word, and the details in a card under it (audit 2026-12-15).
    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Button { open.toggle() } label: {
                HStack(spacing: 8) {
                    Text("Advanced")
                    Image(systemName: open ? "chevron.up" : "chevron.down").font(.system(size: 10, weight: .semibold))
                }
            }
            .kcButton(.secondary)
            .accessibilityLabel("Advanced")
            .accessibilityValue(open ? "Open" : "Closed")
            if open { Card { VStack(alignment: .leading, spacing: 12) { content } } }
        }
    }
}


/// A card's background in the Window Style (Windows 0.9.78, Ted 2026-12-19): its fill, and with Liquid Glass a soft light that follows
/// the pointer, drawn under the card's content so text stays as readable as on the card itself.
struct CardBackground: View {
    let hover: CGPoint?
    @Environment(\.theme) private var theme

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: theme.radiusCard)
        ZStack {
            shape.fill(theme.cardFill)
            if let hover, let light = theme.look.pointerLight {
                Circle()
                    .fill(RadialGradient(colors: [Theme.color(light), Theme.color(light).opacity(0)], center: .center, startRadius: 0, endRadius: 260))
                    .frame(width: 520, height: 520)
                    .position(hover)
                    .allowsHitTesting(false)
            }
        }
        .clipShape(shape)
    }
}
