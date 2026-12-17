import Foundation

/// A main button runs what's ticked and says which set that is (Ted, 2026-12-16; the Windows edition's Util/TickedSet.cs).
public enum TickedSet {
    /// Default, All, Custom, or None when nothing is ticked.
    public static func name(_ ticked: [String], all: [String], recommended: [String]) -> String {
        if ticked.isEmpty { return "None" }
        if ticked.count == all.count { return "All" }
        return Set(ticked) == Set(recommended) ? "Default" : "Custom"
    }

    /// The button's help: the set in words, then exactly what will run.
    public static func tip(_ name: String, before: String, titles: [String]) -> String {
        var text: String
        switch name {
        case "None": text = "None: no steps are ticked. Tick some under Advanced."
        case "All": text = "All: every step."
        case "Default": text = "Default: the recommended steps."
        default: text = "Custom: the steps you ticked under Advanced."
        }
        guard !titles.isEmpty else { return text }
        var lines: [String] = []
        for (i, t) in titles.enumerated() { lines.append("\(i + 1). \(t)") }
        text += "\n\n\(before), then runs:\n" + lines.joined(separator: "\n") + "\n\nIt asks before it starts."
        return text
    }
}
