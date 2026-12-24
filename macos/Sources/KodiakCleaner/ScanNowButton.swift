import SwiftUI
import KodiakCore

// The big glass Scan Now (Ted, 2026-12-24 "Do all of it": every scan tool laid out as the Troubleshooter), shared like the Windows
// Views/ScanNowButton and Linux ui/scan_now.py: the glass button with a gradient outline, the drawn magnifier, and the ring around
// it that fills as the scan runs, with the percentage on the button. Changes to the button or ring go here, not into a page.

/// The button and its ring. percent: 0 to 100 while busy, or nil when the job can't count (the button says Working…).
struct ScanNowButton: View {
    var label = "Scan Now"
    var help: String
    var busy: Bool
    var percent: Int?
    var action: () -> Void
    @Environment(\.theme) private var theme
    @State private var shown = 0

    var body: some View {
        ZStack {
            ScanRing(percent: busy ? (percent ?? 0) : shown, busy: busy)
            Button { if !busy { action() } } label: {
                VStack(spacing: 6) {
                    ScanMagnifier(busy: busy)
                    Text(busy ? (percent.map { "\($0)%" } ?? "Working…") : label)
                        .font(theme.body(13, weight: .semibold)).multilineTextAlignment(.center).monospacedDigit()
                        .frame(maxWidth: 100)
                }
                .foregroundStyle(theme.dangerFg)
                .frame(width: 116, height: 116)
                .background(GlassFace(look: theme.scanLook))
                .padding(6)
                .background(GlassOutline(look: theme.scanLook))
                .contentShape(Circle())
            }
            .buttonStyle(BigRoundPress())
            .help(help)
            .accessibilityLabel(label)
            .accessibilityValue(busy ? (percent.map { "\($0) percent" } ?? "Working") : "")
        }
        .frame(width: 156, height: 156)
        // The ring fills to the end as the scan finishes, then fades.
        .onChange(of: busy) { _, now in shown = now ? 0 : 100 }
    }
}

/// The top card of a scan tool, as the Troubleshooter: the question, the short answer, any rows the tool needs, a divider, the big
/// Scan Now, then what sits under it (a second one-click button, Cancel). One centered column.
struct ScanCard<Middle: View, Under: View>: View {
    var question: String
    var headline: String
    var button: ScanNowButton
    @ViewBuilder var middle: () -> Middle
    @ViewBuilder var under: () -> Under
    @Environment(\.theme) private var theme

    var body: some View {
        Card {
            VStack(spacing: 12) {
                Text(question).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Text(headline).font(theme.body(14)).foregroundStyle(theme.text).multilineTextAlignment(.center)
                    .frame(maxWidth: 720).fixedSize(horizontal: false, vertical: true)
                middle()
                Divider().frame(width: 360).padding(.vertical, 8)
                button
                under()
            }
            .frame(maxWidth: .infinity)
        }
    }
}

extension ScanCard where Middle == EmptyView {
    init(question: String, headline: String, button: ScanNowButton, @ViewBuilder under: @escaping () -> Under) {
        self.init(question: question, headline: headline, button: button, middle: { EmptyView() }, under: under)
    }
}

extension ScanCard where Middle == EmptyView, Under == EmptyView {
    init(question: String, headline: String, button: ScanNowButton) {
        self.init(question: question, headline: headline, button: button, middle: { EmptyView() }, under: { EmptyView() })
    }
}

/// The pressed look of the big round button: a slight shrink, as Windows.
/// Glass with a gradient outline (Ted, 2026-12-23 22:43Z): the face lighter at the top with a sheen across it (KodiakCore
/// ScanButtonLook, as Windows and Linux).
struct GlassFace: View {
    let look: ScanButtonLook.Look
    var body: some View {
        ZStack(alignment: .top) {
            Circle().fill(LinearGradient(stops: [.init(color: Theme.color(look.face[0]), location: 0), .init(color: Theme.color(look.face[1]), location: 0.55),
                                                 .init(color: Theme.color(look.face[2]), location: 1)], startPoint: .top, endPoint: .bottom))
            Ellipse().fill(LinearGradient(colors: [Theme.color(look.sheen[0]), Theme.color(look.sheen[1])], startPoint: .top, endPoint: .bottom))
                .frame(width: 76, height: 46).padding(.top, 4)
        }
    }
}

/// The outline: a halo, the gradient ring, and a gap of the card's color between the ring and the face.
struct GlassOutline: View {
    let look: ScanButtonLook.Look
    @Environment(\.theme) private var theme
    var body: some View {
        ZStack {
            Circle().fill(Theme.color(look.halo)).padding(-4)
            Circle().fill(LinearGradient(stops: [.init(color: Theme.color(look.ring[0]), location: 0), .init(color: Theme.color(look.ring[1]), location: 0.3),
                                                 .init(color: Theme.color(look.ring[2]), location: 0.6), .init(color: Theme.color(look.ring[3]), location: 1)],
                                         startPoint: .topLeading, endPoint: .bottomTrailing))
            Circle().fill(theme.surface).padding(3)
        }
    }
}

struct BigRoundPress: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.scaleEffect(configuration.isPressed ? 0.96 : 1)
    }
}

/// The Scan Now magnifier, drawn on a 48-unit grid like Windows and Linux (Ted, 2026-12-24 03:46Z: "center the magnifying glass
/// and make it look a little thicker"): lens centre 19.5, radius 13 (4.5 thick), handle 28.7 to 41 (5.5 thick), round ends,
/// so the whole shape sits dead center. Takes the foreground style (dangerFg).
struct ScanMagnifier: View {
    /// While a scan runs it circles about 3 pt around its place, as if looking; a small pop when it finishes.
    var busy = false
    @Environment(\.motion) private var motion
    @State private var pop = false
    private let size: CGFloat = 44
    var body: some View {
        let k = size / 48
        TimelineView(.animation(paused: !(busy && motion))) { context in
            let t = context.date.timeIntervalSinceReferenceDate * 2 * .pi / 1.2
            ZStack {
                MagnifierLens().stroke(style: StrokeStyle(lineWidth: 4.5 * k, lineCap: .round))
                MagnifierHandle().stroke(style: StrokeStyle(lineWidth: 5.5 * k, lineCap: .round))
            }
            .frame(width: size, height: size)
            .offset(x: busy && motion ? 3 * cos(t) : 0, y: busy && motion ? 3 * sin(t) : 0)
        }
        .scaleEffect(pop ? 1.12 : 1)
        .animation(motion ? Motion.glide(0.2) : nil, value: pop)
        .onChange(of: busy) { _, now in
            guard !now, motion else { return }
            pop = true
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.18) { pop = false }
        }
        .accessibilityHidden(true)
    }
}

/// The ring around Scan Now (Ted, 2026-12-24 04:18Z, as Windows ScanRing): a faint track and an arc that fills clockwise from
/// the top as the scan reads, gliding to each value; it fades in when a scan starts and out half a second after it ends.
/// With Animations off it jumps.
struct ScanRing: View {
    var percent: Int
    var busy: Bool
    @Environment(\.motion) private var motion
    @Environment(\.theme) private var theme
    var body: some View {
        ZStack {
            Circle().stroke(theme.dangerBg.opacity(0.2), lineWidth: 4)
            Circle().trim(from: 0, to: CGFloat(min(100, max(0, percent))) / 100)
                .stroke(theme.dangerBg, style: StrokeStyle(lineWidth: 4, lineCap: .round))
                .rotationEffect(.degrees(-90))
                .animation(motion && percent > 0 ? Motion.glide(0.32) : nil, value: percent)
        }
        .padding(2)
        .opacity(busy ? 1 : 0)
        .animation(motion ? (busy ? Motion.fade : Motion.glide(0.42).delay(0.5)) : nil, value: busy)
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }
}

private struct MagnifierLens: Shape {
    func path(in rect: CGRect) -> Path {
        let k = rect.width / 48
        return Path(ellipseIn: CGRect(x: 6.5 * k, y: 6.5 * k, width: 26 * k, height: 26 * k))
    }
}

private struct MagnifierHandle: Shape {
    func path(in rect: CGRect) -> Path {
        let k = rect.width / 48
        var path = Path()
        path.move(to: CGPoint(x: 28.7 * k, y: 28.7 * k))
        path.addLine(to: CGPoint(x: 41 * k, y: 41 * k))
        return path
    }
}
