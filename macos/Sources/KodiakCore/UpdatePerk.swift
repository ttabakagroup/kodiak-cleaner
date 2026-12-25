import Foundation

/// Updates inside the app are a Supporter perk (Ted 2026-12-25, as Windows and Linux: "removing the auto-update functionality
/// unless you're a supporter"; card answer "Limit all in-app updates"). Every copy still checks kodiakcleaner.app and says when a
/// new version is out; only a copy with a Supporter code downloads it and replaces itself. Without a code, Install Update becomes
/// Open Download Page.
public enum UpdatePerk {
    public static let chip = "Supporter Perk"

    /// Whether this copy may download and install updates itself.
    public static func installsInApp(isSupporter: Bool) -> Bool { isSupporter }

    public static func freeNote(_ app: String) -> String {
        "Updates that download and install inside \(app) come with a Supporter code. Without one, \(app) still checks and tells you when a new version is out, and you download it from the website."
    }

    /// The new-version pop-up's words for a free copy.
    public static func freeOffer(_ app: String, have: String) -> String {
        "You have \(have). Updates that install inside \(app) come with a Supporter code, so Open Download Page opens the website, where you can download the new version."
    }

    /// The update banner's words for a free copy.
    public static func freeAvailable(_ found: String, app: String) -> String { "\(found) Download it from the \(app) website." }
}
