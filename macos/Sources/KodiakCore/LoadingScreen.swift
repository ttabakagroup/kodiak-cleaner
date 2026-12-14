import Foundation

/// The loading screen (as Windows 0.9.75, Ted 2026-12-14: "It seems to flash white when it loads. Is it possible to have it
/// immediately say loading with the accent color instead of white?"). A window in the accent color with the icon,
/// "Kodiak Cleaner" and "Loading" shows straight away while the main window gets ready, and goes once the window is up.
public enum LoadingScreen {
    public static let text = "Loading"
    public static let dotEvery = 0.4
    /// The loading screen never stays longer than this (seconds), whatever happens to the main window.
    public static let longest = 60.0

    /// The dots after `text` at this tick: none, one, two, three, then again. With motion off: always three.
    public static func dots(_ tick: Int, motion: Bool) -> String {
        motion ? String(repeating: ".", count: ((tick % 4) + 4) % 4) : "..."
    }

    /// The text color on the accent (as Windows' LoadingScreen.TextOn): see Themes.textOnAccent.
    public static func textOn(_ accent: String, _ first: String, _ second: String) -> String {
        Themes.textOnAccent(accent, first, second)
    }
}
