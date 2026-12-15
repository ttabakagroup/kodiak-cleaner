import Foundation

/// Settings > Appearance > Size (the Windows edition's 0.9.61 AppSizes, Ted 2026-12-10: "shrink the app size a bit more... a
/// more compact setup", with "sufficient spacing between elements"). Compact draws everything a little smaller (on top of Text
/// Size) with tighter page edges, keeping the spacing between things, so every tool fits a small screen; Medium is the size every
/// page was laid out for (the default); Large grows everything with the window, so a big or full-screen window is filled.
public enum AppSize {
    public static let sizes: [(String, String)] = [("compact", "Compact"), ("medium", "Medium"), ("large", "Large")]
    public static let defaultSize = "medium"
    public static let compactScale = 0.88
    /// Large is never below largeMin, so it is always clearly bigger than Medium (Ted 2026-12-10: "medium and large take up the
    /// same space"), and grows past largeBase (1280 by 800 = 100%) up to largeMax, as the Windows edition.
    public static let largeMin = 1.15
    public static let largeMax = 1.5
    public static let largeBase = (width: 1280.0, height: 800.0)
    public static let largeStep = 0.05

    public static let help: [String: String] = [
        "compact": "Compact draws everything a little smaller, with tighter page edges and the same spacing between things, so every tool fits a smaller window or screen.",
        "medium": "Medium is the size every tool was laid out at. Compact fits more on a small screen; Large grows with the window.",
        "large": "Large draws everything at least 15% bigger than Medium, and more as the window grows: make the window bigger or fill the screen and everything gets bigger to fill it, up to 150%.",
    ]

    /// A saved value read back: compact, medium or large (any case); medium for anything else.
    public static func parse(_ value: String?) -> String {
        let text = (value ?? "").trimmingCharacters(in: .whitespaces).lowercased()
        return sizes.contains { $0.0 == text } ? text : defaultSize
    }

    /// The fixed part of the size, multiplied into Text Size: smaller for Compact, 1 otherwise.
    public static func scale(_ size: String) -> Double { parse(size) == "compact" ? compactScale : 1 }

    /// Large's extra scale from the window's size: never below 115%, growing with whichever side has less room past largeBase,
    /// in 5% steps, up to 150%.
    public static func largeScale(width: Double, height: Double) -> Double {
        guard width.isFinite, height.isFinite, width > 0, height > 0 else { return largeMin }
        let fit = min(width / largeBase.width, height / largeBase.height)
        let stepped = (fit / largeStep + 1e-9).rounded(.down) * largeStep
        return (min(largeMax, max(largeMin, stepped)) * 100).rounded() / 100
    }

    /// Page edge padding: tighter for Compact.
    public static func pagePadding(_ size: String) -> Double { parse(size) == "compact" ? 16 : 28 }
}

/// The update banner's words (the Windows edition's 0.9.61 UpdateBanner, Ted 2026-12-10: "display the current action, such as
/// downloading, with a small progress bar at the top and the full text").
public enum UpdateBanner {
    /// checked (Windows 0.9.65, Ted 2026-12-11: the banner "briefly appears and then disappears"): a check that found nothing keeps
    /// its answer, "You have the latest version" with the green checkmark, until Dismiss or the Notifications time.
    public enum Stage: String { case none, checking, available, downloading, verifying, ready, failed, checked }

    public static func sizeText(_ bytes: Int64) -> String {
        var n = Double(max(0, bytes))
        for unit in ["B", "KB", "MB", "GB"] {
            if n < 1024 || unit == "GB" { return unit == "B" ? "\(Int(n)) B" : String(format: "%.1f %@", n, unit) }
            n /= 1024
        }
        return String(format: "%.1f GB", n)
    }

    public static func checking(_ app: String) -> String { "Checking the \(app) website for a new version…" }

    public static func available(_ found: String, app: String) -> String {
        "\(found) Click Download Update to get it now."
    }

    public static func percent(_ done: Int64, _ total: Int64) -> Int {
        guard total > 0 else { return 0 }
        if done >= total { return 100 }
        return max(0, min(99, Int(done * 100 / total)))
    }

    public static func downloading(_ app: String, _ version: String, done: Int64, total: Int64) -> String {
        let head = "Downloading \(app) \(version): "
        guard total > 0 else { return head + "\(sizeText(done)) so far." }
        return head + "\(sizeText(min(max(done, 0), total))) of \(sizeText(total)) (\(percent(done, total))%)."
    }

    public static func verifying(_ app: String, _ version: String) -> String {
        "Checking the \(app) \(version) download against its published checksum…"
    }

    /// With `selfInstall` (SelfUpdate.canReplace) Restart to Update closes Kodiak Cleaner, swaps in the new copy and opens it
    /// (Windows 0.9.76); otherwise the DMG is in Downloads and Open the Update opens it.
    public static func ready(_ app: String, _ version: String, selfInstall: Bool = false) -> String {
        selfInstall
            ? "\(app) \(version) is downloaded and checked. Click Restart to Update: \(app) closes, updates itself and opens again."
            : "\(app) \(version) is downloaded and checked, and saved in your Downloads folder. Click Open the Update, drag Kodiak Cleaner to Applications to replace this copy, then open it again."
    }

    public static func failed(_ app: String, _ version: String, why: String) -> String {
        let reason = why.trimmingCharacters(in: .whitespacesAndNewlines).trimmingCharacters(in: CharacterSet(charactersIn: "."))
        return "\(app) \(version) couldn't be downloaded: \(reason). Click Try Again, or download it from the website."
    }

    /// Whether the banner shows: something to say, not dismissed, and not on a page with its own Check for Updates button.
    public static func shows(_ stage: Stage, dismissed: Bool, onUpdatePage: Bool) -> Bool {
        stage != .none && !dismissed && !onUpdatePage
    }

    public static func showsBar(_ stage: Stage) -> Bool { [.checking, .downloading, .verifying].contains(stage) }
    public static func barMoves(_ stage: Stage, total: Int64) -> Bool {
        stage == .checking || stage == .verifying || (stage == .downloading && total <= 0)
    }
}
