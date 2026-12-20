import SwiftUI

/// Motion matches the Windows edition (0.9.52): smooth, never bouncing or overshooting; every curve is a quartic ease-out.
/// Pages fade in (240 ms) while they drift up 6 pt (320 ms), the first 8 cards follow 30 + 30*i ms later by 4 pt,
/// pop-ups grow in from 98%, buttons press in, switch knobs slide in 220 ms. Off when Animations is off,
/// when macOS Reduce Motion is on, and in screenshot runs.
private struct MotionKey: EnvironmentKey { static let defaultValue = true }

extension EnvironmentValues {
    var motion: Bool {
        get { self[MotionKey.self] }
        set { self[MotionKey.self] = newValue }
    }
}

enum Motion {
    static let still = CommandLine.arguments.contains("--screenshots") || CommandLine.arguments.contains("--self-test")
    /// Animation Speed (Settings > Appearance): 0.7 fast, 1 medium, 1.5 slow; every time below is scaled by it.
    nonisolated(unsafe) static var speed = 1.0
    static func glide(_ seconds: Double) -> Animation { Animation.timingCurve(0.25, 1, 0.5, 1, duration: seconds * speed) }
    static var pressIn: Animation { glide(0.09) }
    static var pressOut: Animation { glide(0.2) }
    static var knob: Animation { glide(0.22) }
    static var rise: Animation { glide(0.32) }
    static var fade: Animation { glide(0.24) }
    static var pop: Animation { glide(0.26) }
    static var dot: Animation { glide(0.22) }
    /// The sidebar: the highlight cross-fades and the accent bar glides to the new tool.
    static var sidebar: Animation { glide(0.26) }

    /// When the shown page last changed, and how many cards have entered since.
    @MainActor static var pageEntered = Date.distantPast
    @MainActor static var cardsEntered = 0

    @MainActor static func pageChanged() {
        pageEntered = Date()
        cardsEntered = 0
    }

    /// The order of a card that appears with its page (0 to 7), or nil if it should just be there.
    @MainActor static func nextCard() -> Int? {
        guard Date().timeIntervalSince(pageEntered) < 0.4, cardsEntered < 8 else { return nil }
        cardsEntered += 1
        return cardsEntered - 1
    }
}

/// Rises a view in by `distance` points while it fades in.
struct EnterMotion: ViewModifier {
    var distance: CGFloat = 6
    var page = false
    @Environment(\.motion) private var motion
    @State private var risen = true
    @State private var faded = true

    func body(content: Content) -> some View {
        content
            .opacity(faded ? 1 : 0)
            .offset(y: risen ? 0 : distance)
            .onAppear(perform: start)
    }

    @MainActor private func start() {
        if page { Motion.pageChanged() }
        guard motion else { return }
        var delay = 0.0
        if !page {
            guard let index = Motion.nextCard() else { return }
            delay = (0.03 + 0.03 * Double(index)) * Motion.speed
        }
        var still = Transaction()
        still.disablesAnimations = true
        withTransaction(still) { risen = false; faded = false }
        DispatchQueue.main.async {
            withAnimation(Motion.rise.delay(delay)) { risen = true }
            withAnimation(Motion.fade.delay(delay)) { faded = true }
        }
    }
}

/// Grows a pop-up in from 97% while it fades in.
struct PopMotion: ViewModifier {
    @Environment(\.motion) private var motion
    @State private var shown = true

    func body(content: Content) -> some View {
        content
            .scaleEffect(shown ? 1 : 0.98)
            .opacity(shown ? 1 : 0)
            .onAppear {
                guard motion else { return }
                var still = Transaction()
                still.disablesAnimations = true
                withTransaction(still) { shown = false }
                DispatchQueue.main.async { withAnimation(Motion.pop) { shown = true } }
            }
    }
}

extension View {
    func enterMotion(page: Bool = false, distance: CGFloat = 6) -> some View {
        modifier(EnterMotion(distance: distance, page: page))
    }

    func popMotion() -> some View { modifier(PopMotion()) }
}

/// The one line every delete prompt and danger banner ends with (Windows 0.9.52's DangerText.Standard).
enum DangerText {
    static let standard = "This may delete information you can't get back, and it can limit what some programs or macOS can do afterwards."
}

private struct SettingsFocusKey: EnvironmentKey { static let defaultValue: String? = nil }

extension EnvironmentValues {
    /// The card or switch Search Settings found (SettingsView sets it while it's marked).
    var settingsFocus: String? {
        get { self[SettingsFocusKey.self] }
        set { self[SettingsFocusKey.self] = newValue }
    }
}

private struct SettingsShownKey: EnvironmentKey { static let defaultValue: Set<String>? = nil }
private struct SettingsFilterNoteKey: EnvironmentKey { static var defaultValue: SettingsFilterNote? { nil } }

private struct SettingsChangedKey: EnvironmentKey { static var defaultValue: ((String) -> Void)? { nil } }
private struct SettingsCardTitleKey: EnvironmentKey { static let defaultValue: String? = nil }

extension EnvironmentValues {
    /// On a Settings page: called with a setting's name when it's changed by hand, for the search's Most Changed.
    var settingsChanged: ((String) -> Void)? {
        get { self[SettingsChangedKey.self] }
        set { self[SettingsChangedKey.self] = newValue }
    }
    /// The card or row a choice control sits in, so a change to it counts for that setting.
    var settingsCardTitle: String? {
        get { self[SettingsCardTitleKey.self] }
        set { self[SettingsCardTitleKey.self] = newValue }
    }
}

/// What a filtered Settings page is showing, for the note under its title (as the Windows edition).
struct SettingsFilterNote {
    let words: String
    let showAll: () -> Void
}

extension EnvironmentValues {
    /// While Search Settings filters the page: the cards and switches that stay (nil = everything shows).
    var settingsShown: Set<String>? {
        get { self[SettingsShownKey.self] }
        set { self[SettingsShownKey.self] = newValue }
    }
    var settingsFilterNote: SettingsFilterNote? {
        get { self[SettingsFilterNoteKey.self] }
        set { self[SettingsFilterNoteKey.self] = newValue }
    }
}

/// Gives a card or switch an id Search Settings can scroll to, and marks it while it's the one found.
private struct SearchMark: ViewModifier {
    let title: String
    @Environment(\.settingsFocus) private var focus
    @Environment(\.theme) private var theme

    func body(content: Content) -> some View {
        content
            .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.accentTint)
                .opacity(!title.isEmpty && focus == title ? 1 : 0).padding(-6))
            .animation(Motion.glide(0.4), value: focus)
            .id("setting-" + title)
    }
}

extension View {
    func searchMark(_ title: String) -> some View { modifier(SearchMark(title: title)) }
}
