import AppKit
import KodiakCore
import SwiftUI

/// The loading screen (as Windows 0.9.75 and Linux, Ted 2026-12-14): a borderless window in the scheme's accent color with the
/// icon, "Kodiak Cleaner" and "Loading" with moving dots, put up as Kodiak Cleaner starts launching and taken down once the main
/// window is on screen. Never for --screenshots or --self-test runs, or a login start that waits in the menu bar.
@MainActor
final class LoadingSplash {
    static let shared = LoadingSplash()
    private var window: NSWindow?

    func show() {
        guard window == nil, !Motion.still, let screen = NSScreen.main else { return }
        let model = AppModel.shared
        let dark = NSApp.effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
        let theme = model.theme(dark: dark)
        guard let accent = theme.tokens["accent"], let bg = theme.tokens["bg"], let text = theme.tokens["text"] else { return }
        let fore = LoadingScreen.textOn(accent, bg, text)
        let size = NSSize(width: 1180, height: 760)   // the main window's default size
        let area = screen.visibleFrame
        let frame = NSRect(x: area.midX - size.width / 2, y: area.midY - size.height / 2, width: size.width, height: size.height)
        let splash = NSWindow(contentRect: frame, styleMask: [.borderless], backing: .buffered, defer: false)
        splash.isReleasedWhenClosed = false
        splash.backgroundColor = .clear
        splash.isOpaque = false
        splash.hasShadow = true
        let motion = model.settings.animations && !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        let host = NSHostingView(rootView: LoadingView(theme: theme, fore: Theme.color(fore), motion: motion))
        host.wantsLayer = true
        host.layer?.cornerRadius = 10
        host.layer?.masksToBounds = true
        splash.contentView = host
        splash.orderFront(nil)
        window = splash
        DispatchQueue.main.asyncAfter(deadline: .now() + LoadingScreen.longest) { [weak self] in self?.done() }
    }

    /// The main window is up: the loading screen goes.
    func done() {
        window?.orderOut(nil)
        window?.close()
        window = nil
    }
}

private struct LoadingView: View {
    let theme: Theme
    let fore: Color
    let motion: Bool
    @State private var tick = 0
    private let timer = Timer.publish(every: LoadingScreen.dotEvery, on: .main, in: .common).autoconnect()

    var body: some View {
        VStack(spacing: 10) {
            if let path = Resources.path("logo.png"), let image = NSImage(contentsOfFile: path) {
                Image(nsImage: image).resizable().interpolation(.high).frame(width: 96, height: 96)
            }
            Text(AppInfo.shortName).font(theme.display(30))
            // "Loading" stays still; only the dots after it come and go.
            HStack(spacing: 0) {
                Text("...").hidden()
                Text(LoadingScreen.text)
                ZStack(alignment: .leading) {
                    Text("...").hidden()
                    Text(LoadingScreen.dots(tick, motion: motion))
                }
            }
            .font(theme.body(19))
        }
        .foregroundStyle(fore)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(theme.accent)
        .accessibilityElement(children: .combine)
        .accessibilityLabel("\(AppInfo.shortName) \(LoadingScreen.text)")
        .onReceive(timer) { _ in if motion { tick += 1 } }
    }
}
