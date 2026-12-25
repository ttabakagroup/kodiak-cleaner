import KodiakCore
import SwiftUI

/// The update banner along the top of the page (Windows 0.9.61, Ted 2026-12-10): a thin progress bar along its top while it
/// checks, downloads or checks the download, the words in full, and its buttons (Download Update, Try Again or Open the Update)
/// beside Dismiss. Dismiss only hides it; a download carries on and the banner comes back when it's ready.
struct UpdateBannerView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @Environment(\.motion) private var motion

    var body: some View {
        VStack(spacing: 0) {
            bar.frame(height: 3).clipped()
            HStack(spacing: 12) {
                if model.updateStage == .checked {
                    NoticeBadge(kind: model.updateResultKind)   // the check's answer (Windows 0.9.65)
                } else {
                    Image(systemName: "arrow.triangle.2.circlepath").foregroundStyle(theme.accentText).accessibilityHidden(true)
                }
                Text(model.updateText).font(theme.body(13)).foregroundStyle(theme.text)
                    .fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: 8)
                switch model.updateStage {
                case .available:
                    Button(model.installsUpdatesInApp ? "Download Update" : "Open Download Page") {
                        if let info = model.updateInfo { model.installUpdate(info) }
                    }.kcButton(.primary)
                case .failed:
                    Button("Try Again") { if let info = model.updateInfo { model.installUpdate(info) } }.kcButton(.secondary)
                case .ready:
                    Button(model.canSelfUpdate ? "Restart to Update" : "Open the Update") { model.openUpdate() }.kcButton(.primary)
                default:
                    EmptyView()
                }
                Button("Dismiss") { model.updateDismissed = true }.kcButton(.link)
                    .help("Hide this. A download carries on, and this comes back when the update is ready.")
            }
            .padding(.horizontal, 14).padding(.top, 6).padding(.bottom, 8)
        }
        .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.accentTint))
        .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(theme.line, lineWidth: 1))
        .clipShape(RoundedRectangle(cornerRadius: theme.radius))
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Kodiak Cleaner Update")
    }

    /// Its room is kept when there's nothing to show, so the words never move.
    @ViewBuilder private var bar: some View {
        if UpdateBanner.showsBar(model.updateStage) {
            if UpdateBanner.barMoves(model.updateStage, total: model.updateTotal) {
                MovingStripe(color: theme.accent, running: motion)
            } else {
                GeometryReader { g in
                    Rectangle().fill(theme.accent).frame(width: g.size.width * model.updateProgress)
                        .animation(motion ? .easeOut(duration: 0.25) : nil, value: model.updateProgress)
                }
            }
        } else {
            Color.clear
        }
    }
}

/// A short stripe sliding across while there's no percentage yet (checking the website, checking the download).
private struct MovingStripe: View {
    var color: Color
    var running: Bool
    @State private var at = false

    var body: some View {
        GeometryReader { g in
            Rectangle().fill(color).frame(width: g.size.width * 0.3)
                .offset(x: running ? (at ? g.size.width : -g.size.width * 0.3) : g.size.width * 0.35)
                .onAppear {
                    guard running else { return }
                    withAnimation(.easeInOut(duration: 1.2).repeatForever(autoreverses: false)) { at = true }
                }
        }
    }
}

/// Check for Updates on About and Settings > Updates (Windows 0.9.61): one button that follows every update however it was
/// started. While an update downloads it says "Downloading 42%", a light keeps sweeping across it and its own fill grows with
/// the download; once it's ready it says Open the Update. Still with animations off (only the fill and the words change then).
struct UpdateButtonView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @Environment(\.motion) private var motion
    @State private var sweep = false

    var body: some View {
        Button(model.updateButtonText) { model.updateButtonTapped() }
            .kcButton(.primary)
            .overlay {
                if model.updateDownloading {
                    GeometryReader { g in
                        ZStack(alignment: .leading) {
                            // How far the download has got, as a soft fill.
                            Rectangle().fill(theme.onPrimary.opacity(0.18)).frame(width: g.size.width * model.updateProgress)
                            if motion {
                                LinearGradient(colors: [.clear, theme.onPrimary.opacity(0.28), .clear], startPoint: .leading, endPoint: .trailing)
                                    .frame(width: g.size.width * 0.35)
                                    .offset(x: sweep ? g.size.width : -g.size.width * 0.35)
                                    .onAppear { withAnimation(.easeInOut(duration: 1.4).repeatForever(autoreverses: false)) { sweep = true } }
                                    .onDisappear { sweep = false }
                            }
                        }
                    }
                    .allowsHitTesting(false)
                    .clipShape(RoundedRectangle(cornerRadius: theme.radius))
                }
            }
            .disabled(model.checkingForUpdates && !model.updateDownloading)
            .accessibilityLabel(model.updateButtonText)
    }
}
