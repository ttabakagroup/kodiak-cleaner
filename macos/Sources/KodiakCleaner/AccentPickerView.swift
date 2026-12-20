import KodiakCore
import SwiftUI

/// Add a Color: the + after the accent swatches (Windows 0.9.78 AccentPickerWindow, Ted 2026-12-20: "a plus button at the end of
/// the accent color to let users create a swatch of any desired color"). Hue, Strength and Brightness sliders or a Color Code, a
/// live preview of a button, a switch and a link in the current scheme, then Add Color. Same labels and layout as Windows.
struct AccentPickerView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var hue = 174.0
    @State private var strength = 84.0
    @State private var brightness = 32.0
    @State private var code = ""
    @State private var started = false

    private var picked: String { CustomAccents.fromHSL(hue, strength, brightness) }
    private var shades: [String: String] {
        Themes.tokensFor(model.scheme, dark: theme.dark, accent: picked, medium: theme.medium)
    }

    var body: some View {
        let s = shades
        VStack(alignment: .leading, spacing: 12) {
            Text("Add a Color").font(theme.body(18, weight: .semibold)).foregroundStyle(theme.text)
            Text("Pick any color for buttons, switches, links and highlights. It's added as a swatch of its own.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            HStack(spacing: 16) {
                Circle().fill(Theme.color(picked)).frame(width: 56, height: 56)
                    .overlay(Circle().strokeBorder(theme.controlBorder, lineWidth: 1))
                Text("Button").font(theme.body(13, weight: .semibold)).foregroundStyle(Theme.color(s["on_primary"]!))
                    .padding(.horizontal, 16).padding(.vertical, 8)
                    .background(RoundedRectangle(cornerRadius: 8).fill(Theme.color(s["primary"]!)))
                Capsule().fill(Theme.color(s["accent"]!)).frame(width: 40, height: 22)
                    .overlay(Circle().fill(theme.surface).frame(width: 14, height: 14).padding(.trailing, 4), alignment: .trailing)
                Text("A Link").underline().font(theme.body(13)).foregroundStyle(Theme.color(s["accent_text"]!))
            }
            Text(CustomAccents.adjustNote(picked, shades: s)).font(theme.body(12)).foregroundStyle(theme.muted)
                .fixedSize(horizontal: false, vertical: true)
            slider("Hue", value: $hue, range: 0...360,
                   colors: (0...6).map { CustomAccents.fromHSL(Double($0) * 60, max(strength, 40), 50) })
            slider("Strength", value: $strength, range: 0...100,
                   colors: [CustomAccents.fromHSL(hue, 0, brightness), CustomAccents.fromHSL(hue, 100, brightness)])
            slider("Brightness", value: $brightness, range: 5...95,
                   colors: [CustomAccents.fromHSL(hue, strength, 5), CustomAccents.fromHSL(hue, strength, 50), CustomAccents.fromHSL(hue, strength, 95)])
            Text("Color Code").font(theme.body(13)).foregroundStyle(theme.text)
            TextField("Color Code", text: $code)
                .frame(width: 120)
                .accessibilityLabel("Color Code")
                .onChange(of: code) { _, text in
                    guard let hex = CustomAccents.normalize(text), hex != picked else { return }
                    (hue, strength, brightness) = CustomAccents.toHSL(hex)
                    brightness = min(max(brightness, 5), 95)
                }
            HStack(spacing: 12) {
                Spacer()
                Button("Cancel") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button("Add Color") { add() }.kcButton(.primary).keyboardShortcut(.defaultAction)
                    .disabled(!code.isEmpty && CustomAccents.normalize(code) == nil)
            }
        }
        .padding(24)
        .frame(width: 460)
        .onAppear {
            guard !started else { return }
            started = true
            let start = CustomAccents.isCustom(model.settings.accent) ? model.settings.accent : (theme.tokens["accent"] ?? picked)
            (hue, strength, brightness) = CustomAccents.toHSL(start)
            brightness = min(max(brightness, 5), 95)
            code = picked
        }
        .onChange(of: picked) { _, hex in if CustomAccents.normalize(code) != hex { code = hex } }
    }

    private func slider(_ name: String, value: Binding<Double>, range: ClosedRange<Double>, colors: [String]) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(name).font(theme.body(13)).foregroundStyle(theme.text)
            ZStack {
                Capsule().fill(LinearGradient(colors: colors.map(Theme.color), startPoint: .leading, endPoint: .trailing))
                    .frame(height: 12)
                    .overlay(Capsule().strokeBorder(theme.controlBorder, lineWidth: 1))
                Slider(value: value, in: range).tint(.clear).accessibilityLabel(name)
            }
        }
    }

    private func add() {
        let (colors, color) = CustomAccents.add(model.settings.customAccents, CustomAccents.normalize(code) ?? picked)
        guard let color else { return }
        model.settings.customAccents = colors
        model.settings.accent = color
        ActivityLog.log("Settings", "Accent Color: added your own color \(color).")
        model.sheet = nil
    }
}
