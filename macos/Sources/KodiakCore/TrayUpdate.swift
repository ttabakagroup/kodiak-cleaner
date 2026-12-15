import Foundation

/// Check for Updates in the menu bar icon's menu (Windows 0.9.62 TrayUpdate, Ted 2026-12-10: "checks for and installs
/// updates"). One click checks, downloads with the banner showing its progress, checks the download and opens it; a Mac app
/// can't replace itself while it runs, so the last step is dragging the new copy to Applications.
public enum TrayUpdate {
    public enum Step: Equatable { case checkAndInstall, openUpdate, wait }

    public static func step(_ stage: UpdateBanner.Stage) -> Step {
        switch stage {
        case .ready: return .openUpdate
        case .checking, .downloading, .verifying: return .wait
        default: return .checkAndInstall
        }
    }

    /// The item's words, following the update banner.
    public static func label(_ stage: UpdateBanner.Stage, progress: Double, selfInstall: Bool = false) -> String {
        switch stage {
        case .checking: return "Checking for Updates…"
        case .downloading:
            guard progress > 0, progress < 1 else { return "Downloading Update…" }
            return "Downloading Update (\(max(0, min(99, Int(progress * 100))))%)…"
        case .verifying: return "Checking the Download…"
        case .ready: return selfInstall ? "Restart to Update" : "Open the Update"
        default: return "Check for Updates"
        }
    }

    /// The heading of the pop-up that answers the menu bar menu's Check for Updates (Windows 0.9.64, Ted 2026-12-10: "a pop-up
    /// appears with the green check mark").
    public static func resultTitle(_ kind: NoticeKind) -> String {
        switch kind {
        case .good: return "You're Up to Date"
        case .warning: return "Couldn't Update"
        case .info: return "Kodiak Cleaner Update"
        }
    }

    /// Said when the download starts.
    public static func downloading(_ app: String, _ version: String) -> String {
        "Downloading \(app) \(version). When it's ready, it opens so you can drag it to Applications."
    }
}
