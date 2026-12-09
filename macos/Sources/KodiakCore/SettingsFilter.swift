import Foundation

/// Hide what doesn't match (as the Windows edition, Ted 2026-12-09: "hide any settings that don't match the search term"):
/// after Search Settings opens a page, it shows only the cards and switches that hold every word, each switch with its card.
/// A card whose title or help matches, or a page whose name matches, keeps everything in it.
public enum SettingsFilter {
    public struct Entry: Sendable {
        public let isCard: Bool
        public let title: String
        public let text: String
        public init(isCard: Bool, title: String, text: String) {
            self.isCard = isCard
            self.title = title
            self.text = text
        }
    }

    public static func words(_ query: String) -> [String] {
        query.lowercased().split(whereSeparator: \.isWhitespace).map(String.init)
    }

    public static func matches(_ query: String, _ phrases: [String]) -> Bool {
        let text = phrases.joined(separator: "\n").lowercased()
        return words(query).allSatisfy { text.contains($0) }
    }

    /// The titles of the cards and switches on one page that stay on screen, in the page's order of entries (a card, then its
    /// switches). nil means show the whole page: no words, the page's name matches, or nothing on it matches.
    /// related (Find Similar Settings on): a setting whose own words are related to the words shows too (Settings search's
    /// Similar Settings); a related word in a card's title doesn't keep the whole card, but a card with no switches whose title
    /// is related does show.
    public static func shown(_ query: String, page: String, entries: [Entry], related: Bool = false) -> Set<String>? {
        guard !words(query).isEmpty, !matches(query, [page]) else { return nil }
        var keep = Set<String>()
        var i = 0
        while i < entries.count {
            var end = i + 1
            while end < entries.count && !entries[end].isCard { end += 1 }
            let card = entries[i].isCard ? entries[i] : nil
            let context = [page, card?.title ?? ""]
            if let card, matches(query, context + [card.text]) {
                for e in entries[i..<end] { keep.insert(e.title) }
            } else {
                var any = false
                for e in entries[i..<end] where !e.isCard && (matches(query, context + [e.title, e.text])
                    || (related && SettingsSearch.matchesRelated(query, [e.title, e.text]))) {
                    keep.insert(e.title)
                    any = true
                }
                if !any, related, end == i + 1, let card, SettingsSearch.matchesRelated(query, [card.title]) { any = true }
                if any, let card { keep.insert(card.title) }
            }
            i = end
        }
        return keep.isEmpty ? nil : keep
    }
}
