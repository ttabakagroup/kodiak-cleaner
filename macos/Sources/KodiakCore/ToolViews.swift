import Foundation

/// Simple and Advanced views (Ted, 2026-12-06; the Windows edition's one-click audit, ToolViews.cs, and the Linux edition's
/// tool_views). Tools with many settings open in Simple (one main button, safe picks) or Advanced (every setting, starting from
/// Simple's picks). Settings > Tools > Open Tools In picks Simple, Advanced or the view each tool was last left in
/// (AppSettings.openToolsIn and toolViews). Also the rules behind Mass Rename's Simple choices, Check My Mac's Fix What It Can,
/// Duplicate Finder's Keep Original and Every Drive, and Drive Wiper's Erase a Drive to Give Away.
public enum ToolViews {
    /// The tools with the switch (page keys). Drive Health keeps driveHealthAdvanced as its last view.
    public static let keys = ["drivehealth", "duplicates", "rename", "resources", "troubleshoot", "usbwriter", "wiper"]
    /// Last Used or Recommended (= Simple; Ted, 2026-12-06: "keep it simple"). An older "advanced" reads as Last Used.
    public static let openInChoices = [("last", "Last Used"), ("simple", "Recommended")]

    public static func normalizeOpenIn(_ text: String) -> String {
        let t = text.lowercased()
        return openInChoices.contains { $0.0 == t } ? t : "last"
    }

    /// The line under each tool's Simple/Advanced switch: what's recommended and what was used last time.
    public static func hint(_ key: String, last: [String: Bool]) -> String {
        guard let simple = last[key] else { return "Recommended: Simple" }
        return "Recommended: Simple · Last used: \(simple ? "Simple" : "Advanced")"
    }

    /// True when the tool should open in Simple. A tool never opened yet starts in Simple.
    public static func startsSimple(_ key: String, openIn: String, last: [String: Bool]) -> Bool {
        switch normalizeOpenIn(openIn) {
        case "simple": return true
        default: return last[key] ?? true
        }
    }

    // MARK: Mass Rename's Simple choices (the Windows edition's RenamePresets)

    public static let presets = [("number", "Number Them"), ("taken", "Name by Date Taken"), ("tidy", "Tidy the Names")]

    /// Number Them: "Holiday 001", "Holiday 002" in name order, with the folder's name when no name is typed. Name by Date
    /// Taken: "2026-07-04 001" (a picture's date taken, else date modified), numbered in date-modified order. Tidy the Names:
    /// underscores and dots become spaces, doubled spaces go, and every word starts with a capital.
    public static func renameRules(_ preset: String, baseName: String = "") -> MassRename.Rules {
        var rules = MassRename.Rules()
        switch preset {
        case "taken":
            rules.pattern = "{taken} {num:3}"
            rules.order = "modified"
        case "tidy":
            rules.pattern = "{name}"
            rules.find = "[_.]+"
            rules.replace = " "
            rules.useRegex = true
            rules.letterCase = "title"
            rules.tidySpaces = true
        default:
            let name = String(baseName.filter { $0 != "{" && $0 != "}" }).trimmingCharacters(in: .whitespaces)
            rules.pattern = (name.isEmpty ? "{folder}" : name) + " {num:3}"
            rules.order = "name"
        }
        return rules
    }

    // MARK: Check My Mac: Fix What It Can (the Windows edition's PcCheckup.Fixes)

    public enum Fix: String, Sendable { case emptyTrash, clean }

    /// The safe fixes for what Check My Mac found, in the order they run (the cleaning last, because it opens the Cleaner with
    /// the person's own ticks). Free space, startup programs, restarts and the battery need a person's choice.
    public static func fixes(_ results: [CheckResult]) -> [Fix] {
        let titles = Set(results.filter { $0.level != .good }.map(\.title))
        var found: [Fix] = []
        if titles.contains("Trash") { found.append(.emptyTrash) }
        if titles.contains("Last Cleaning") { found.append(.clean) }
        return found
    }

    /// Full Tune-Up (the Windows edition's PcCheckup.TuneUpSteps): what one click does, in order. The Keep List step runs
    /// only once the Keep List has been set up (it would otherwise turn off every launch agent).
    public static func tuneUpSteps(trashSuggested: Bool, keepListSetUp: Bool) -> [String] {
        var steps = [keepListSetUp ? "Turn off launch agents that aren't allowed to start (never deleted)"
                                   : "Startup is left alone until you choose what may start (Triggers > Choose What Starts)"]
        if trashSuggested { steps.append("Empty the Trash, as Check My Mac suggests") }
        steps.append("Run the Cleaner with the items ticked on its page")
        return steps
    }

    public static func tuneUpText(trashSuggested: Bool, keepListSetUp: Bool) -> String {
        tuneUpSteps(trashSuggested: trashSuggested, keepListSetUp: keepListSetUp).map { "• " + $0 }.joined(separator: "\n")
            + "\n\nIt can take a while; you can keep using your Mac."
    }

    public static func fixesText(_ fixes: [Fix]) -> String {
        fixes.map { "• " + ($0 == .emptyTrash ? "Empty the Trash" : "Run the Cleaner with the items ticked on its page") }
            .joined(separator: "\n")
    }
}

// MARK: Duplicate Finder: Keep Original and Every Drive

extension FileTools {
    static let copyMarks = [#"^copy( \(\d+\))? of\s+"#, #"\s*-\s*copy(\s*\(\d+\))?$"#, #"\s*[\(\[]\d{1,3}[\)\]]$"#,
                            #"[\s_.-]+copy$"#]

    /// True for names such as "beach (1).jpg", "report - Copy.pdf", "Copy of notes.txt" or "notes_copy.txt".
    public static func hasCopyMark(_ name: String) -> Bool {
        let stem = ((name as NSString).deletingPathExtension).lowercased().trimmingCharacters(in: .whitespaces)
        return copyMarks.contains { stem.range(of: $0, options: .regularExpression) != nil }
    }

    static func inPassingFolder(_ path: String) -> Bool {
        let parts = (path as NSString).pathComponents.dropLast().map { $0.lowercased() }
        return parts.contains { ["downloads", "temp", "tmp"].contains($0) }
    }

    /// The copy Keep Original keeps in a set (as the Windows and Linux editions): no "Copy" or (1) in its name, outside
    /// Downloads and temporary folders, the oldest, then the shortest path.
    public static func suggestKeep(_ files: [FoundFile]) -> FoundFile? {
        files.min { a, b in
            let ka = (hasCopyMark(a.name) ? 1 : 0, inPassingFolder(a.path) ? 1 : 0)
            let kb = (hasCopyMark(b.name) ? 1 : 0, inPassingFolder(b.path) ? 1 : 0)
            if ka != kb { return ka < kb }
            if a.modified != b.modified { return a.modified < b.modified }
            if a.path.count != b.path.count { return a.path.count < b.path.count }
            return a.path.lowercased() < b.path.lowercased()
        }
    }

    /// Every copy except the one suggestKeep keeps, for each set.
    public static func keepOriginal(_ groups: [DuplicateGroup]) -> [String] {
        groups.flatMap { group -> [String] in
            guard let keep = suggestKeep(group.files) else { return [] }
            return group.files.filter { $0.path != keep.path }.map(\.path)
        }
    }

    /// Every Drive: your home folder and each other drive under /Volumes you can read. The startup disk's own entry there is
    /// a link to / and is skipped (home already covers your files on it).
    public static func everyDriveRoots(volumes: String = "/Volumes") -> [String] {
        let fm = FileManager.default
        var roots = [Paths.home]
        for name in ((try? fm.contentsOfDirectory(atPath: volumes)) ?? []).sorted() where !name.hasPrefix(".") {
            let path = (volumes as NSString).appendingPathComponent(name)
            if (try? fm.destinationOfSymbolicLink(atPath: path)) != nil { continue }
            var isDir: ObjCBool = false
            if fm.fileExists(atPath: path, isDirectory: &isDir), isDir.boolValue, fm.isReadableFile(atPath: path) { roots.append(path) }
        }
        return roots
    }

}

// MARK: Drive Wiper: Erase a Drive to Give Away

extension WipeMethods {
    /// The Wipe Type for drives that are given away or sold (the Windows edition's GiveAwayLevel): Thorough when every drive is
    /// an SSD, otherwise Secure (hard drives, flash drives and drives of unknown type).
    public static func giveAwayLevel(_ kinds: [MediaKind]) -> WipeLevel {
        !kinds.isEmpty && kinds.allSatisfy { $0 == .ssd } ? .thorough : .secure
    }

    /// Simple's Erase a Drive to Give Away, in one paragraph above the Wipe button.
    public static func giveAwayPlan(_ level: WipeLevel, kinds: [MediaKind], format: DiskFormat?) -> String {
        if kinds.isEmpty {
            return "Tick the drive to erase. Kodiak Cleaner picks the erase that suits its type and sets it up ready to use."
        }
        let how = level == .thorough ? "one pass of random data over every sector"
            : level == .secure ? "the DoD 3-pass overwrite" : "a quick erase"
        let setup = format.map { "set up as \($0.partitionStyle) with \($0.fileSystem.label), named \($0.diskutilName)" } ?? "left uninitialized"
        return "Erases with \(how), then the drive is \(setup), ready for its next owner."
    }
}
