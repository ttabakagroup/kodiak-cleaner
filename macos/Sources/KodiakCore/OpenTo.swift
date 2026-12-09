import Foundation

/// Open To and Running Tasks (Ted, 2026-12-09, as the Windows edition 0.9.56's OpenToPage): the page Kodiak Cleaner shows
/// when it starts and each time it's opened again from the menu bar. `openTo` holds a page key ("cleaner" at first) or
/// `lastPage` ("last" = Last Page Used). With Show Running Tasks First on and something still running, the Running Tasks
/// window lists each job with its progress and an Open button to its page.
public enum OpenTo {
    public static let lastPage = "last"
    public static let defaultPage = "cleaner"

    /// A saved choice, or the Cleaner when it's missing or names a page that isn't there any more.
    public static func normalize(_ saved: String?, pages: [String]) -> String {
        let key = (saved ?? "").trimmingCharacters(in: .whitespaces).lowercased()
        if key == lastPage { return lastPage }
        return pages.contains(key) ? key : defaultPage
    }

    /// The page to open (nil = stay where it is) and whether Running Tasks shows.
    public static func decide(_ openTo: String, lastUsed: String?, running: Int, showRunningFirst: Bool) -> (page: String?, showRunning: Bool) {
        let page: String?
        if openTo == lastPage {
            let last = (lastUsed ?? "").trimmingCharacters(in: .whitespaces).lowercased()
            page = last.isEmpty ? nil : last
        } else {
            page = openTo
        }
        return (page, showRunningFirst && running > 0)
    }

    public static func heading(running: Int) -> String {
        running == 1 ? "1 Task Is Running" : running > 1 ? "\(running) Tasks Are Running" : "Everything Has Finished"
    }

    public static func intro(running: Int, openToTitle: String) -> String {
        running > 0
            ? "Still working in the background. Open a task to see it on its page, or close this to carry on with \(openToTitle)."
            : "Nothing is running now. Close this to carry on with \(openToTitle)."
    }

    /// "1:05 elapsed" for a task's time line.
    public static func elapsed(_ seconds: TimeInterval) -> String {
        let s = max(0, Int(seconds))
        return s >= 3600 ? String(format: "%d:%02d:%02d elapsed", s / 3600, s / 60 % 60, s % 60)
                         : String(format: "%d:%02d elapsed", s / 60, s % 60)
    }
}
