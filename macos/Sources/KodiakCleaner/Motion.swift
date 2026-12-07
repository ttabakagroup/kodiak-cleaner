import SwiftUI

/// Motion matches the Windows edition (0.9.50): pages rise in, the first cards follow one after another,
/// pop-ups grow in from 97%, buttons press in, switch knobs spring. Off when Animations is off,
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
    static let pressIn = Animation.easeIn(duration: 0.09)
    static let pressOut = Animation.easeOut(duration: 0.22)
    static let knob = Animation.spring(response: 0.3, dampingFraction: 0.72)
    static let rise = Animation.spring(response: 0.38, dampingFraction: 0.74)
    static let fade = Animation.easeOut(duration: 0.22)
    static let pop = Animation.easeOut(duration: 0.26)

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
    var distance: CGFloat = 10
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
            delay = 0.04 + 0.045 * Double(index)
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
            .scaleEffect(shown ? 1 : 0.97)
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
    func enterMotion(page: Bool = false, distance: CGFloat = 10) -> some View {
        modifier(EnterMotion(distance: distance, page: page))
    }

    func popMotion() -> some View { modifier(PopMotion()) }
}
