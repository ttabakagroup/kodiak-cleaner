import AppKit
import KodiakCore

/// A command for every tool (Ted, 2026-12-06, as the Windows edition's tool commands and the Linux edition's tool_cli):
/// `KodiakCleaner --KEY [action] [targets] [--options]`, KEY being the tool's page key. With no action a tool only lists or
/// reports and changes nothing; changes are words typed after the key and follow the page's own rules (backups first,
/// macOS's own entries left alone, the Trash for files). --json prints a list as JSON. The Cleaner, Scheduled Cleaning and
/// Drive Health keep their own options (--clean-now, --run-schedule, --drive-health).
///
/// Exit status, as on Windows and Linux: 0 done, 1 done with some problems (or something needs a look), 2 a wrong option
/// or nothing found by that name.
enum ToolCommand {
    static let ok: Int32 = 0, partly: Int32 = 1, badArgs: Int32 = 2

    struct Args {
        var key: String
        var words: [String]
        var options: [String: String]
        func has(_ name: String) -> Bool { options[name] != nil }
        func value(_ name: String) -> String? { options[name].flatMap { $0.isEmpty ? nil : $0 } }
        var json: Bool { has("json") }
        func action(_ fallback: String, _ actions: [String]) -> String {
            if let first = words.first?.lowercased(), actions.contains(first) { return first }
            return fallback
        }
        func targets(_ action: String) -> [String] { words.first?.lowercased() == action ? Array(words.dropFirst()) : words }
        func number(_ name: String, _ fallback: Int, _ low: Int, _ high: Int) -> Int? {
            guard let raw = value(name) else { return fallback }
            guard let n = Int(raw), (low...high).contains(n) else { return nil }
            return n
        }
    }

    static func parse(_ argv: [String]) -> Args? {
        let args = Array(argv.dropFirst())
        for (i, arg) in args.enumerated() where arg.hasPrefix("--") && !arg.contains("=") && tools[String(arg.dropFirst(2))] != nil {
            var words: [String] = [], options: [String: String] = [:]
            for rest in args[(i + 1)...] {
                if rest.hasPrefix("--") {
                    let parts = rest.dropFirst(2).split(separator: "=", maxSplits: 1, omittingEmptySubsequences: false)
                    options[String(parts[0])] = parts.count > 1 ? String(parts[1]) : ""
                } else {
                    words.append(rest)
                }
            }
            return Args(key: String(arg.dropFirst(2)), words: words, options: options)
        }
        return nil
    }

    static func wants(_ argv: [String]) -> Bool { argv.contains("--help-tools") || parse(argv) != nil }

    static func fail(_ message: String, _ code: Int32 = badArgs) -> Int32 {
        FileHandle.standardError.write(Data((message + "\n").utf8))
        return code
    }

    // MARK: Output

    static func table(_ a: Args, _ headers: [String], _ rows: [[String]], empty: String, footer: String? = nil) -> Int32 {
        if a.json {
            let keys = headers.map { h in h.lowercased().replacingOccurrences(of: " ", with: "_").filter { $0.isLetter || $0.isNumber || $0 == "_" } }
            let list = rows.map { Dictionary(uniqueKeysWithValues: zip(keys, $0)) }
            if let data = try? JSONSerialization.data(withJSONObject: list, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]) {
                print(String(decoding: data, as: UTF8.self))
            }
            return ok
        }
        if rows.isEmpty { print(empty); return ok }
        var widths = headers.map(\.count)
        for row in rows { for (i, cell) in row.enumerated() where i < widths.count - 1 { widths[i] = min(48, max(widths[i], cell.count)) } }
        func line(_ cells: [String]) -> String {
            cells.enumerated().map { i, c in
                i == cells.count - 1 ? c : (c.count > widths[i] ? String(c.prefix(widths[i] - 1)) + "…" : c.padding(toLength: widths[i], withPad: " ", startingAt: 0))
            }.joined(separator: "  ")
        }
        print(line(headers))
        rows.forEach { print(line($0)) }
        if let footer { print(footer) }
        return ok
    }

    static func size(_ text: String?, _ fallback: Int64) -> Int64? {
        guard let text = text?.uppercased().replacingOccurrences(of: " ", with: "") else { return fallback }
        let units: [(String, Double)] = [("TB", 1e12), ("GB", 1e9), ("MB", 1e6), ("KB", 1e3), ("B", 1)]
        for (unit, factor) in units where text.hasSuffix(unit) {
            return Double(text.dropLast(unit.count)).map { Int64($0 * factor) }
        }
        return Double(text).map { Int64($0 * 1e6) }
    }

    static func folder(_ a: Args) -> String? {
        let path = Paths.expandTilde(a.words.first ?? Paths.home)
        var dir: ObjCBool = false
        guard FileManager.default.fileExists(atPath: path, isDirectory: &dir), dir.boolValue else { return nil }
        return (path as NSString).standardizingPath
    }

    static func trash(_ paths: [String], what: String) -> Int32 {
        let (moved, failed) = FileTools.moveToTrash(paths)
        print("Moved \(moved) \(what)\(moved == 1 ? "" : "s") to the Trash." + (failed.isEmpty ? "" : " \(failed.count) couldn't be moved."))
        return failed.isEmpty ? ok : partly
    }

    // MARK: Tools

    static func checkup(_ a: Args) -> Int32 {
        let results = AppModel.checkup(history: AppSettings.load().cleanerHistory)
        let levels: [CheckLevel: String] = [.good: "Good", .notice: "Worth a Look", .warning: "Needs Attention"]
        let code = table(a, ["Check", "Result", "Details"], results.map { [$0.title, levels[$0.level] ?? "", $0.detail] }, empty: "Nothing to check.")
        return results.contains { $0.level == .warning } ? partly : code
    }

    static func sysinfo(_ a: Args) -> Int32 {
        let sections = SystemInfo.sections()
        if a.json {
            return table(a, ["Section", "Name", "Value"], sections.flatMap { s in s.rows.map { [s.title, $0.0, $0.1] } }, empty: "")
        }
        print(SystemInfo.asText(sections))
        return ok
    }

    static func extensions(_ a: Args) -> Int32 {
        var found = Extensions.scan()
        if let browser = a.value("browser")?.lowercased() { found = found.filter { $0.browser.lowercased().contains(browser) } }
        return table(a, ["Browser", "Profile", "Extension", "Version", "State", "ID"],
                     found.map { [$0.browser, $0.profile, $0.name, $0.version, $0.state, $0.extensionID] },
                     empty: "No browser extensions found.")
    }

    static func disk(_ a: Args) -> Int32 {
        guard let root = folder(a), let top = a.number("top", 20, 1, 1000) else { return fail("Name a folder that exists, and --top from 1 to 1000.") }
        let report = FileTools.analyzeDisk(root)
        return table(a, ["Size", "Share", "Files", "Name"],
                     report.entries.prefix(top).map { [Bytes.format($0.size), FileTools.share($0.size, of: report.total), "\($0.files)", $0.name + ($0.isFolder ? "/" : "")] },
                     empty: "Nothing in \(Paths.display(root)).", footer: "\(Bytes.format(report.total)) in \(report.files) files in \(Paths.display(root)).")
    }

    static func large(_ a: Args) -> Int32 {
        guard let root = folder(a), let min = size(a.value("min"), 100_000_000), let top = a.number("top", 50, 1, 10000) else {
            return fail("Name a folder that exists, a size such as --min=500MB, and --top from 1 to 10000.")
        }
        let files = Array(FileTools.findLargeFiles(root, minSize: min).prefix(top))
        if a.has("trash") { return trash(files.map(\.path), what: "file") }
        return table(a, ["Size", "File"], files.map { [Bytes.format($0.size), Paths.display($0.path)] }, empty: "No files that big.")
    }

    static func empty(_ a: Args) -> Int32 {
        guard let root = folder(a) else { return fail("Name a folder that exists.") }
        if let problem = FileTools.emptySearchProblem(root) { return fail(problem) }
        let found = FileTools.findEmptyFolders(root).filter { FileTools.canOfferEmpty($0.path) }
        if a.has("trash") { return trash(found.map(\.path).filter(FileTools.stillEmpty), what: "folder") }
        return table(a, ["Folder", "Empty Folders Inside"], found.map { [Paths.display($0.path), "\($0.nested)"] }, empty: "No empty folders.")
    }

    static func duplicates(_ a: Args) -> Int32 {
        guard let root = folder(a), let min = size(a.value("min"), 1_000_000) else { return fail("Name a folder that exists and a size such as --min=1MB.") }
        let groups = FileTools.findDuplicates(root, minSize: min, skipHidden: !a.has("hidden"))
        if a.has("trash") {
            return trash(FileTools.allButOne(groups, keep: a.has("keep-oldest") ? "oldest" : "newest"), what: "copy")
        }
        var rows: [[String]] = []
        for (n, g) in groups.enumerated() { for f in g.files { rows.append(["\(n + 1)", Bytes.format(g.size), Paths.display(f.path)]) } }
        return table(a, ["Set", "Size", "File"], rows, empty: "No duplicates.",
                     footer: "\(groups.count) sets; \(Bytes.format(groups.reduce(0) { $0 + $1.wasted })) could be freed.")
    }

    static func hash(_ a: Args) -> Int32 {
        guard !a.words.isEmpty else { return fail("Name at least one file.") }
        let kind = (a.value("algorithm") ?? "sha256").lowercased()
        guard kind == "all" || HashChecker.kinds.contains(kind) else { return fail("--algorithm is md5, sha1, sha256, sha384, sha512 or all.") }
        var expected: [HashChecker.Expected] = []
        var listFolder: String?
        if let verify = a.value("verify") {
            let path = Paths.expandTilde(verify)
            if let text = try? String(contentsOfFile: path, encoding: .utf8) {
                expected = HashChecker.parseList(text)
                listFolder = (path as NSString).deletingLastPathComponent
            } else {
                expected = HashChecker.parseList(verify)
            }
            if expected.isEmpty { return fail("--verify needs a hash or a checksum file.") }
        }
        var rows: [[String]] = [], code = ok
        for word in a.words {
            let path = Paths.expandTilde(word)
            guard let f = HashChecker.compute(path) else {
                rows.append(expected.isEmpty ? [word, "", "Couldn't read it"] : [word, "", "", "Couldn't read it"]); code = partly; continue
            }
            let kinds = kind == "all" ? HashChecker.kinds : [kind]
            var verdict = ""
            if !expected.isEmpty {
                let c = HashChecker.check(f, expected, listFolder: listFolder)
                verdict = HashChecker.verdictText[c.verdict] ?? ""
                if c.verdict != .verified { code = partly }
            }
            for k in kinds {
                let row = [word, HashChecker.names[k] ?? k, f.hashes[k] ?? ""]
                rows.append(expected.isEmpty ? row : row + [verdict])
                if a.has("save"), let digest = f.hashes[k] { _ = try? HashChecker.writeHashFile(path, kind: k, digest: digest) }
            }
        }
        _ = table(a, expected.isEmpty ? ["File", "Kind", "Hash"] : ["File", "Kind", "Hash", "Result"], rows, empty: "")
        return code
    }

    static func rename(_ a: Args) -> Int32 {
        if a.words.first?.lowercased() == "undo" {
            guard let journal = MassRename.loadJournal() else { return fail("No renaming to undo.", partly) }
            let outcome = MassRename.undo(journal, path: MassRename.journalPath)
            print("Put back \(outcome.done.count) names." + (outcome.failed.isEmpty ? "" : " \(outcome.failed.count) couldn't be."))
            return outcome.failed.isEmpty ? ok : partly
        }
        guard let root = folder(a) else { return fail("Name the folder to rename in.") }
        if let problem = MassRename.folderProblem(root) { return fail(problem) }
        var rules = MassRename.Rules()
        rules.pattern = a.value("pattern") ?? rules.pattern
        rules.find = a.value("find") ?? ""
        rules.replace = a.options["replace"] ?? ""
        rules.useRegex = a.has("regex")
        rules.letterCase = a.value("case") ?? "asis"
        rules.order = a.value("order") ?? "name"
        guard let start = a.number("start", 1, 0, 1_000_000), let digits = a.number("digits", 1, 1, 9) else { return fail("--start and --digits must be numbers.") }
        rules.start = start
        rules.digits = digits
        let (files, existing) = MassRename.collect(root, deep: a.has("subfolders"), patterns: MassRename.filterPatterns(a.value("filter") ?? ""))
        let plan = MassRename.plan(files, rules, existing: existing)
        if a.has("apply") {
            let moves = plan.filter { $0.state == .ready }.map { MassRename.Move(from: $0.file.path, to: $0.newPath) }
            let outcome = MassRename.rename(moves, journal: MassRename.journalPath)
            print("Renamed \(outcome.done.count) files." + (outcome.failed.isEmpty ? "" : " \(outcome.failed.count) couldn't be.") + " KodiakCleaner --rename undo puts them back.")
            return outcome.failed.isEmpty ? ok : partly
        }
        return table(a, ["Now", "New Name", "State"], plan.map { [$0.file.name, $0.newName, $0.state.rawValue + ($0.note.isEmpty ? "" : ": " + $0.note)] },
                     empty: "No files to rename.", footer: "Nothing changed. Add --apply to rename.")
    }

    static func fonts(_ a: Args) -> Int32 {
        let all = Fonts.sorted(Fonts.scan(includeSystem: a.has("system")))
        if a.action("list", ["list", "remove"]) == "remove" {
            let names = a.targets("remove")
            let chosen = all.filter { f in f.removable && names.contains { $0.caseInsensitiveCompare(f.name) == .orderedSame || $0 == f.path } }
            guard !chosen.isEmpty else { return fail("None of your own fonts has that name. Fonts for everyone and macOS's stay.") }
            return trash(chosen.map(\.path), what: "font")
        }
        return table(a, ["Font", "For", "Size", "File"], all.map { [$0.name, $0.owner, Bytes.format($0.size), Paths.display($0.path)] }, empty: "You haven't added any fonts.")
    }

    static func hosts(_ a: Args) -> Int32 {
        guard let text = HostsFile.read() else { return fail("Couldn't read /etc/hosts.", partly) }
        let action = a.action("list", ["list", "block", "add", "on", "off", "remove"])
        let entries = HostsFile.parse(text)
        if action == "list" {
            return table(a, ["Address", "Names", "On", "What", "Note"], entries.map { [$0.address, $0.hosts, $0.isOn ? "Yes" : "No", $0.what, $0.comment] }, empty: "No entries.")
        }
        let targets = a.targets(action)
        var newText = text
        switch action {
        case "block", "add":
            let (address, names) = action == "block" ? ("0.0.0.0", targets.joined(separator: " ")) : (targets.first ?? "", targets.dropFirst().joined(separator: " "))
            let problem = HostsFile.problem(address: address, hosts: names)
            guard problem.isEmpty else { return fail(problem) }
            newText = HostsFile.add(text, address: address, hosts: names)
        default:
            let chosen = entries.filter { e in !e.isSystem && targets.contains { t in e.hosts.split(separator: " ").contains { $0.caseInsensitiveCompare(t) == .orderedSame } } }
            guard !chosen.isEmpty else { return fail("No entry for that name (macOS's own lines never change).") }
            newText = action == "remove" ? HostsFile.remove(text, chosen) : HostsFile.setOn(text, chosen, action == "on")
        }
        let (saved, message) = HostsFile.save(newText, old: text)
        print(saved ? "Saved /etc/hosts (the old one is in Backups/Hosts File)." : message)
        return saved ? ok : partly
    }

    static func programs(_ a: Args) -> Int32 {
        table(a, ["App", "Version", "From", "Path"], Programs.scan().map { [$0.name, $0.version, $0.source, $0.path] }, empty: "No apps found.")
    }

    /// --startup: Triggers limited to what starts at login (launch agents), as the Startup page.
    static func startup(_ a: Args) -> Int32 { listTriggers(a, startupOnly: true) }

    // No default parameter: a function with one isn't (Args) -> Int32, and the tools table then crashes the compiler.
    static func triggers(_ a: Args) -> Int32 { listTriggers(a, startupOnly: false) }

    static func listTriggers(_ a: Args, startupOnly: Bool) -> Int32 {
        let found = Triggers.list(includeSystem: a.has("system") || startupOnly, includeApple: false)
        let all = startupOnly ? found.filter { [.userAgent, .globalAgent].contains($0.kind) } : found
        let action = a.action("list", ["list", "on", "off"])
        if action == "list" {
            return table(a, ["Name", "Kind", "On", "Notes", "Path"],
                         all.map { [$0.name, $0.group, $0.enabled.map { $0 ? "Yes" : "No" } ?? "", $0.notes.map(\.text).joined(separator: "; "), Paths.display($0.path)] },
                         empty: "Nothing starts by itself.")
        }
        let names = a.targets(action)
        let chosen = all.filter { t in t.canToggle && names.contains { $0.caseInsensitiveCompare(t.name) == .orderedSame || $0 == t.label } }
        guard !chosen.isEmpty else { return fail("No trigger that can be turned on or off has that name.") }
        let problems = Triggers.change(chosen, to: action == "on" ? .turnedOn : .turnedOff)
        print("Turned \(action) \(chosen.count - problems.count) of \(chosen.count)." + problems.values.map { " " + $0 }.joined())
        return problems.isEmpty ? ok : partly
    }

    static func wiper(_ a: Args) -> Int32 {
        table(a, ["Volume", "Type", "Free", "Wipeable", "Folder"],
              WipeDisks.volumes().map { [$0.name, $0.kindName, Bytes.format($0.free), Bytes.format($0.wipeable), Paths.display($0.folder)] },
              empty: "No volumes found.", footer: a.json ? nil : "Wiping free space or a whole drive stays in the window, where it asks you to confirm.")
    }

    static func taskmanager(_ a: Args) -> Int32 {
        let all = Processes.sorted(Processes.snapshot(), by: "memory")
        if a.action("list", ["list", "end"]) == "end" {
            let targets = a.targets("end")
            let chosen = all.filter { p in targets.contains { Int32($0) == p.pid || $0.caseInsensitiveCompare(p.name) == .orderedSame } }
            guard !chosen.isEmpty else { return fail("No running program has that name or number.") }
            var code = ok
            for p in chosen {
                if let why = Processes.whyNotEnd(p) ?? Processes.end(p, force: a.has("force")) { print("\(p.name) (\(p.pid)): \(why)"); code = partly }
                else { print("Asked \(p.name) (\(p.pid)) to \(a.has("force") ? "stop" : "close").") }
            }
            return code
        }
        guard let top = a.number("top", 30, 1, 10000) else { return fail("--top is a number.") }
        return table(a, ["PID", "Program", "Memory", "CPU %", "User"],
                     all.prefix(top).map { ["\($0.pid)", $0.name, Bytes.format($0.memory), String(format: "%.1f", $0.cpu), $0.user] }, empty: "Nothing running.")
    }

    static func resources(_ a: Args) -> Int32 {
        guard let seconds = a.number("seconds", 5, 1, 3600), let top = a.number("top", 15, 1, 1000) else { return fail("--seconds and --top are numbers.") }
        var acc = ResourceWatch.Accumulator()
        let start = Date()
        while Date().timeIntervalSince(start) < Double(seconds) {
            acc.add(ResourceWatch.samples(Processes.snapshot()), now: Date().timeIntervalSince1970)
            Thread.sleep(forTimeInterval: 1)
        }
        let found = ResourceWatch.summarize(Double(seconds), extra: acc.current)
        return table(a, ["Program", "Processor Time", "Peak Memory"],
                     ResourceWatch.busiest(found, order: a.value("sort") == "memory" ? "memory" : "cpu").prefix(top).map {
                         [$0.1.name, ResourceWatch.durationText($0.1.cpuSeconds), Bytes.format($0.1.memoryPeak)]
                     }, empty: "Nothing used the processor.")
    }

    static func privacyswitches(_ a: Args) -> Int32 {
        let actions = ["list", "on", "off", "all-on", "all-off"]
        let action = a.action("list", actions)
        if action == "list" {
            if let first = a.words.first, first.lowercased() != "list" { return fail("Unknown action \(first). Use one of: \(actions.joined(separator: ", ")).") }
            return table(a, ["ID", "Switch", "State"], PrivacySwitches.all.map { [$0.id, $0.title, PrivacySwitches.isOn($0) ? "On" : "Off"] }, empty: "No switches.")
        }
        var chosen = PrivacySwitches.all
        if action == "on" || action == "off" {
            let wanted = Set(a.targets(action).map { $0.lowercased() })
            guard !wanted.isEmpty else { return fail("Name the switch: --privacyswitches \(action) ID (--privacyswitches lists them).") }
            chosen = PrivacySwitches.all.filter { wanted.contains($0.id) }
            guard chosen.count == wanted.count else { return fail("No switch by that ID (--privacyswitches lists them).") }
        }
        let on = action == "on" || action == "all-on"
        let answers = chosen.map { ($0, PrivacySwitches.set($0, on: on)) }
        for (s, problem) in answers where problem.isEmpty { GuardState.recordPrivacy(s.id, on: on) }   // the choice Privacy Guard keeps
        let problems = answers.map(\.1).filter { !$0.isEmpty }
        PrivacySwitches.restarts(chosen).forEach(PrivacySwitches.restart)
        for s in chosen { print("\(s.title): \(on ? "On" : "Off (default back)")") }
        problems.forEach { FileHandle.standardError.write(Data(($0 + "\n").utf8)) }
        return problems.isEmpty ? ok : partly
    }

    static func programupdates(_ a: Args) -> Int32 {
        guard AppSettings.load().programUpdatesAllowed || a.has("online") else {
            return fail("Program Updates is off: Homebrew, mas and Software Update look versions up online. Turn it on in the window, or add --online.")
        }
        let action = a.action("list", ["list", "update", "update-all"])
        var found = ProgramUpdates.check()
        if action == "list" {
            return table(a, ["Program", "From", "ID", "Installed", "New Version"], found.map { [$0.name, $0.source.rawValue, $0.key, $0.version, $0.available] }, empty: "Everything is up to date.")
        }
        if action == "update" {
            let wanted = Set(a.targets(action).map { $0.lowercased() })
            guard !wanted.isEmpty else { return fail("Name the program: --programupdates update ID (--programupdates lists them).") }
            found = found.filter { wanted.contains($0.key.lowercased()) || wanted.contains($0.name.lowercased()) }
            guard !found.isEmpty else { return fail("No update for that program.") }
        }
        found = found.filter { $0.source != .macOS }
        guard !found.isEmpty else { print("Nothing to update here (macOS updates install through Software Update)."); return ok }
        let problems = ProgramUpdates.update(found)
        problems.forEach { FileHandle.standardError.write(Data(($0 + "\n").utf8)) }
        print(problems.isEmpty ? "Updated \(found.count)." : "Some didn't update.")
        return problems.isEmpty ? ok : partly
    }

    static func integrity(_ a: Args) -> Int32 {
        let found = IntegrityCheck.check(asAdministrator: a.has("admin"))
        let shown = a.has("all") ? found : found.filter { $0.status != .ok }
        let code = table(a, ["Name", "Kind", "Result", "Details"], shown.map { [$0.name, $0.kind, $0.status.rawValue, $0.detail] },
                         empty: "No problems found.", footer: IntegrityCheck.summary(found))
        return code != ok ? code : (found.contains { $0.status == .problem } ? partly : ok)
    }

    static func archives(_ a: Args) -> Int32 {
        let action = a.action("list", ["list", "extract", "create"])
        let targets = a.targets(action).map { URL(fileURLWithPath: ($0 as NSString).expandingTildeInPath).standardizedFileURL.path }
        do {
            switch action {
            case "create":
                guard targets.count >= 2 else { return fail("Name the new archive and what goes in it: --archives create NEW.zip FILE-OR-FOLDER [...]") }
                try Archives.create(targets[0], Array(targets.dropFirst()))
                print("Created \(targets[0]).")
                return ok
            case "extract":
                guard targets.count == 1 else { return fail("Name one archive: --archives extract FILE") }
                let to = a.value("to").map { ($0 as NSString).expandingTildeInPath }
                print("Extracted to \(try Archives.extract(targets[0], to: to, overwrite: a.has("overwrite"))).")
                return ok
            default:
                guard targets.count == 1 else { return fail("Name one archive: --archives list FILE") }
                let found = try Archives.entries(targets[0])
                return table(a, ["Name", "Size", "Folder"], found.map { [$0.name, $0.folder ? "" : formatBytes($0.size), $0.folder ? "Yes" : ""] },
                             empty: "It's empty.", footer: Archives.summary(found))
            }
        } catch {
            return fail((error as? ArchiveError)?.message ?? error.localizedDescription, partly)
        }
    }

    static func usbwriter(_ a: Args) -> Int32 {
        let disks = UsbWriter.candidates(WipeDisks.list(protectedPaths: WipeDisks.defaultProtectedPaths(appPath: Bundle.main.bundlePath)).disks)
        return table(a, ["Drive", "Identifier", "Size", "Type", "Can It Be Used?"],
                     disks.map { [$0.mediaName, $0.id, formatBytes($0.size), $0.kindName, UsbWriter.refusal($0, imageSize: 0) ?? "Yes"] },
                     empty: "No external drives or memory cards are plugged in.",
                     footer: "Writing asks three questions and the administrator password, so it's done in the window.")
    }

    static func virtualdrives(_ a: Args) -> Int32 {
        let action = a.action("list", ["list", "open", "eject"])
        if action == "list" {
            return table(a, ["Image", "Device", "Opened At"], VirtualDrives.opened().map { [$0.image, $0.device, $0.mountPoints.joined(separator: ", ")] }, empty: "No images are open.")
        }
        let targets = a.targets(action)
        guard !targets.isEmpty else { return fail("Name the image: --virtualdrives \(action) FILE") }
        var problems: [String] = []
        if action == "open" {
            for t in targets {
                let path = URL(fileURLWithPath: (t as NSString).expandingTildeInPath).standardizedFileURL.path
                let p = VirtualDrives.open(path)
                if p.isEmpty { print("\(t): opened") } else { problems.append("\(t): \(p)") }
            }
        } else {
            let open = VirtualDrives.opened()
            for t in targets {
                let path = URL(fileURLWithPath: (t as NSString).expandingTildeInPath).standardizedFileURL.path
                let match = open.filter { $0.device == t || $0.image == path || $0.name == t }
                if match.isEmpty { problems.append("\(t): not open") }
                for m in match {
                    let p = VirtualDrives.eject(m)
                    if p.isEmpty { print("\(m.name): ejected") } else { problems.append("\(m.name): \(p)") }
                }
            }
        }
        problems.forEach { FileHandle.standardError.write(Data(($0 + "\n").utf8)) }
        return problems.isEmpty ? ok : partly
    }

    static func rightclick(_ a: Args) -> Int32 {
        let action = a.action("list", ["list", "on", "off"])
        let found = RightClickMenu.scan()
        if action == "list" {
            let shown = found.filter { $0.canChange || a.has("everyone") }
            return table(a, ["Entry", "Kind", "From", "On", "ID"], shown.map { [$0.name, $0.kind.rawValue, $0.from, $0.on ? "Yes" : "No", $0.key] },
                         empty: "No right-click entries of yours (--everyone lists Apple's and everyone's).")
        }
        let wanted = Set(a.targets(action).map { $0.lowercased() })
        guard !wanted.isEmpty else { return fail("Name the entry: --rightclick \(action) \"Name\" (--rightclick lists them).") }
        let chosen = found.filter { $0.canChange && (wanted.contains($0.name.lowercased()) || wanted.contains($0.key.lowercased())) }
        guard !chosen.isEmpty else { return fail("None of your own right-click entries has that name. Apple's and everyone's aren't changed.") }
        let problems = RightClickMenu.set(chosen, on: action == "on")
        for e in chosen { print("\(e.name): \(action == "on" ? "On" : "Off")") }
        problems.forEach { FileHandle.standardError.write(Data(($0 + "\n").utf8)) }
        return problems.isEmpty ? ok : partly
    }

    static func updatehistory(_ a: Args) -> Int32 {
        guard let days = a.number("days", 0, 0, 36500) else { return fail("--days is a number.") }
        let since = days > 0 ? Date().addingTimeInterval(-Double(days) * 86400) : nil
        let entries = UpdateHistory.read().filter { UpdateHistory.matches($0, query: a.value("search") ?? "", since: since) }
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd HH:mm"
        return table(a, ["When", "Name", "Version", "From"], entries.map { [f.string(from: $0.date), $0.name, $0.version, $0.source] }, empty: "No updates found.")
    }

    // Windows 0.9.76's new tools (Ted 2026-12-15): read-only here except movepc make, which writes the kit file it's told to.
    static func boottimer(_ a: Args) -> Int32 {
        let (times, started) = BootTimer.read()
        guard let t = times else { return fail("macOS didn't say when this Mac started.", partly) }
        BootTimer.remember(t)
        return table(a, ["Program", "Started After", "Kind"], started.map { [$0.name, BootTimer.secondsText($0.seconds), $0.yours ? "Yours" : "System"] },
                     empty: "No programs from the first 3 minutes are still running.",
                     footer: "Login window ready after \(BootTimer.secondsText(t.loginWindow)); desktop ready after \(BootTimer.secondsText(t.desktop)).")
    }

    static func crashwake(_ a: Args) -> Int32 {
        guard let days = a.number("days", 30, 1, 365) else { return fail("--days is 1 to 365.") }
        let events = CrashHistory.read(days: days).sorted { $0.when > $1.when }
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd HH:mm"
        _ = table(a, ["When", "What", "Cause", "What to Try"], events.map { [f.string(from: $0.when), $0.what, $0.cause, $0.whatToTry] },
                  empty: "Nothing in the last \(days) days.", footer: CrashHistory.summary(events))
        return events.contains { $0.what == CrashHistory.crash || $0.what == CrashHistory.shutdown } ? partly : ok
    }

    /// Troubleshooter (as Windows /troubleshoot and Linux --troubleshoot): the same answer as Find the Cause; exit 1 when a likely cause was found.
    static func troubleshoot(_ a: Args) -> Int32 {
        guard let days = a.number("days", 7, 1, 365) else { return fail("--days is 1 to 365.") }
        let symptom = ["sleep": "wont_sleep", "network": "network", "crashes": "crashes"][a.action("", ["sleep", "network", "crashes"])] ?? "not_sure"
        let result = Troubleshooter.run(since: Date().addingTimeInterval(-Double(days) * 86400), symptom: symptom)
        let lines = Troubleshooter.reportLines(result, routine: a.has("all"))
        print(lines.joined(separator: "\n"))
        ToolReport.save("Troubleshooter", "Find the Cause (command line)", lines)
        return result.findings.contains { $0.score >= 10 } ? partly : ok
    }

    /// make: a ZIP, a folder (dated name, older kits beyond --keep deleted) or, with neither, Save Kits To. --scheduled is the
    /// automatic kit's launch agent (Ted 2026-12-17): Save Kits To only, Last Automatic Kit saved, quiet unless it fails.
    static func movepc(_ a: Args) -> Int32 {
        let action = a.action("make", ["make", "open"])
        var settings = AppSettings.load()
        let given = a.targets(action).first.map(Paths.expandTilde)
        if action == "open" {
            guard let target = given else { return fail("Name the kit: --movepc open FILE.zip") }
            guard let kit = MoveKit.read(zip: target) else { return fail("That ZIP isn't a Move to a New PC kit.", partly) }
            return table(a, ["Kind", "Name", "Detail"], kit.wifi.map { ["Wi-Fi", $0.name, $0.security] } + kit.programs.map { ["Program", $0.name, $0.version] },
                         empty: "The kit is empty.", footer: "Kit from \(kit.computer), made \(kit.made.prefix(10))."
                            + (kit.hasRecord ? " Holds Everything on This PC." : "") + (kit.hasSettings || kit.backupFiles > 0 ? " Holds Kodiak Cleaner's settings and \(kit.backupFiles) backup files." : ""))
        }
        let scheduled = a.has("scheduled")
        guard let keep = a.number("keep", settings.moveKitKeep, 1, 20) else { return fail("--keep is 1 to 20.") }
        guard let target = scheduled ? (settings.moveKitFolder.isEmpty ? nil : settings.moveKitFolder) : (given ?? (settings.moveKitFolder.isEmpty ? nil : settings.moveKitFolder)) else {
            return fail("Name the ZIP or folder to save to: --movepc make FILE.zip, or choose Save Kits To on the Move to a New PC page.")
        }
        let kodiak = settings.moveKitKodiak && !a.has("nokodiak")
        let made: MoveKit.Made
        do {
            if target.lowercased().hasSuffix(".zip") { made = try MoveKit.build(target, includeKodiak: kodiak) }
            else { made = try MoveKit.buildInFolder(target, keep: keep, includeKodiak: kodiak) }
        } catch {
            ActivityLog.log("Move to a New PC", "The kit couldn't be saved: \(error.localizedDescription)")
            return fail("Couldn't save the kit: \(error.localizedDescription)", partly)
        }
        ToolReport.save("Move to a New PC", scheduled ? "Automatic Kit" : "Make a Move Kit", made.reportLines(scheduled ? "automatically" : "from the command line"))
        ActivityLog.log("Move to a New PC", made.summary)
        if scheduled {
            let f = DateFormatter()
            f.locale = Locale(identifier: "en_US_POSIX")
            f.dateFormat = "yyyy-MM-dd HH:mm"
            settings.moveKitLast = f.string(from: Date())
            settings.save()
        }
        if !a.has("silent") { print(made.summary) }
        return made.missing.isEmpty ? ok : partly
    }

    static func network(_ a: Args) -> Int32 {
        let found = NetworkRepair.adapters()
        return table(a, ["Adapter", "Kind", "Status", "Addresses", "Router", "DNS Servers"],
                     found.map { [$0.service, $0.kind, $0.status, $0.addresses.joined(separator: ", "), $0.router, $0.dns.joined(separator: ", ")] },
                     empty: "No network services were found.", footer: NetworkRepair.summary(found) + " Repair the Network runs in the window.")
    }

    static func shredder(_ a: Args) -> Int32 {
        guard !a.words.isEmpty else { return fail("Name the files or folders: --shredder preview FILE [FILE...]") }
        var rows: [[String]] = [], code = ok
        for word in a.targets("preview") {
            let path = (Paths.expandTilde(word) as NSString).standardizingPath
            let why = FileShredder.refusal(path)
            if !why.isEmpty { rows.append([path, "", why]); code = partly; continue }
            let files = FileShredder.filesIn(path)
            rows.append([path, "\(files.count)", Bytes.format(FileShredder.sizeOf(files))])
        }
        _ = table(a, ["Path", "Files", "Size or Why Not"], rows, empty: "", footer: "Nothing was shredded: shredding is done in the window, after its question.")
        return code
    }

    static let tools: [String: ((Args) -> Int32, [String], String)] = [
        "boottimer": (boottimer, ["KodiakCleaner --boottimer"], "Boot Timer: how long the last start took to the login window and the desktop, and the programs that started with the Mac."),
        "crashwake": (crashwake, ["KodiakCleaner --crashwake [--days=N]"], "Crash and Wake History: kernel panics, sudden shutdowns, app crashes, sleeps and wakes (30 days unless --days says). Exit status 1 when a panic or sudden shutdown is found."),
        "movepc": (movepc, ["KodiakCleaner --movepc make [FILE.zip or FOLDER] [--nokodiak] [--keep=N]", "KodiakCleaner --movepc open FILE.zip"], "Move to a New PC: make saves one ZIP with the full record of this Mac (Everything on This PC), your Wi-Fi network names, your apps and Kodiak Cleaner's settings and backups, into a folder (or Save Kits To) keeping the newest few; open lists what a kit holds."),
        "network": (network, ["KodiakCleaner --network"], "Network Repair: each network service with its addresses, router and DNS servers. The repair itself runs in the window."),
        "troubleshoot": (troubleshoot, ["KodiakCleaner --troubleshoot [sleep|network|crashes] [--days=N] [--all]"], "Troubleshooter: reads macOS's logs from the last 7 days (or --days) and says whether the trouble is sleep and power, the network, the graphics or the hardware, with the entries behind each cause, and whether the Mac really sleeps. sleep, network or crashes puts that area first; --all adds routine entries to the timeline. Exit status 1 when a likely cause was found."),
        "shredder": (shredder, ["KodiakCleaner --shredder preview FILE-OR-FOLDER [...]"], "File Shredder: what would be shredded and why anything can't be. Nothing is shredded from the command line."),
        "checkup": (checkup, ["KodiakCleaner --checkup"], "Check My Mac: free space, the last cleaning, startup programs, the Trash, restarts and the battery. Nothing is changed; exit status 1 when something needs attention."),
        "disk": (disk, ["KodiakCleaner --disk [FOLDER] [--top=N]"], "Disk Analyzer: what takes the space in a folder (your home folder unless you name one)."),
        "duplicates": (duplicates, ["KodiakCleaner --duplicates [FOLDER] [--min=SIZE] [--hidden] [--keep-oldest] [--trash]"], "Duplicate Finder: files with exactly the same contents, in sets. --trash sends every copy but the newest (or --keep-oldest) to the Trash; one of each set always stays."),
        "empty": (empty, ["KodiakCleaner --empty [FOLDER] [--trash]"], "Empty Folders: folders with nothing in them. --trash sends them to the Trash. Your own folders, your Library and system folders are never offered."),
        "extensions": (extensions, ["KodiakCleaner --extensions [--browser=NAME]"], "Browser Extensions: every extension in each browser and profile. Remove them from the browser's own Extensions page."),
        "fonts": (fonts, ["KodiakCleaner --fonts [list] [--system]", "KodiakCleaner --fonts remove \"Font Name\""], "Fonts: the fonts you added (--system lists everyone's too). remove sends one of yours to the Trash."),
        "hash": (hash, ["KodiakCleaner --hash FILE [FILE...] [--algorithm=md5|sha1|sha256|sha384|sha512|all] [--verify=HASH-OR-LIST-FILE] [--save]"], "Hash Checker: the SHA-256 (or the kind asked for) of each file; --verify checks against a hash or a checksum file (exit status 1 when one doesn't match); --save writes a .sha256 file beside each."),
        "hosts": (hosts, ["KodiakCleaner --hosts [list]", "KodiakCleaner --hosts block SITE", "KodiakCleaner --hosts add ADDRESS SITE", "KodiakCleaner --hosts on|off|remove SITE"], "Hosts File: the entries in /etc/hosts. Changes back up the old file first and ask for the administrator password; macOS's own lines are never changed."),
        "large": (large, ["KodiakCleaner --large [FOLDER] [--min=SIZE] [--top=N] [--trash]"], "Large Files: the biggest files in a folder (your home folder unless you name one), 100 MB and up unless --min says."),
        "integrity": (integrity, ["KodiakCleaner --integrity [--all] [--admin]"], "Integrity Check: System Integrity Protection, the sealed system volume, the startup disk (diskutil verifyVolume; --admin asks for the administrator password) and every app's signature. Lists problems (--all lists everything); exit status 1 when one is found. Changes nothing."),
        "archives": (archives, ["KodiakCleaner --archives list FILE", "KodiakCleaner --archives extract FILE [--to=FOLDER] [--overwrite]", "KodiakCleaner --archives create NEW-FILE FILE-OR-FOLDER [...]"], "Archives: list shows what's inside a ZIP, TAR, 7Z, RAR or ISO; extract copies everything out (into a folder named after the file, beside it, unless --to says where; files already there are kept unless --overwrite). create makes a ZIP, TAR or TAR.GZ (from the new file's ending)."),
        "usbwriter": (usbwriter, ["KodiakCleaner --usbwriter [list]"], "USB Writer: the external drives and memory cards an image could be written to, and why any can't. Writing is done in the window (three checks and the administrator password)."),
        "virtualdrives": (virtualdrives, ["KodiakCleaner --virtualdrives [list]", "KodiakCleaner --virtualdrives open|eject FILE [FILE...]"], "Virtual Drives: open a disk image read-only as a drive (hdiutil), list open ones, eject."),
        "rightclick": (rightclick, ["KodiakCleaner --rightclick [list] [--everyone]", "KodiakCleaner --rightclick on|off \"Name\""], "Right-Click Menu Cleanup: Finder extensions and Quick Actions. off switches an extension off (pluginkit) or moves one of your Quick Actions into Backups/Right-Click Menus; on puts it back. Apple's and everyone's are only listed."),
        "privacyswitches": (privacyswitches, ["KodiakCleaner --privacyswitches [list]", "KodiakCleaner --privacyswitches on|off ID [ID...]", "KodiakCleaner --privacyswitches all-on|all-off"], "Privacy Switches: macOS's privacy choices for your account. on makes the private choice; off puts macOS's default back; all-on is Make Everything Private."),
        "programupdates": (programupdates, ["KodiakCleaner --programupdates [list] [--online]", "KodiakCleaner --programupdates update ID [ID...]", "KodiakCleaner --programupdates update-all"], "Program Updates: programs with a newer version (Homebrew, App Store through mas, Software Update). Off until turned on in the window (or --online), because they look versions up online. macOS updates install through Software Update."),
        "programs": (programs, ["KodiakCleaner --programs"], "Programs: every app with its version and where it came from (App Store, Downloaded or Apple)."),
        "rename": (rename, ["KodiakCleaner --rename FOLDER [--pattern=TEXT] [--find=TEXT] [--replace=TEXT] [--regex] [--case=lower|upper|title|sentence] [--start=N] [--digits=N] [--order=name|modified|created|size] [--filter=jpg,png] [--subfolders] [--apply]", "KodiakCleaner --rename undo"], "Mass Rename: shows the new names; nothing changes until --apply. undo puts the last renaming back."),
        "resources": (resources, ["KodiakCleaner --resources [--seconds=N] [--top=N] [--sort=cpu|memory]"], "Resource Watch: watches for a few seconds (5 unless --seconds says) and lists the busiest programs."),
        "startup": (startup, ["KodiakCleaner --startup [list]", "KodiakCleaner --startup on|off \"Name\""], "Startup: the programs that start when you log in (your launch agents and everyone's). on and off change one, with a backup and a History entry."),
        "sysinfo": (sysinfo, ["KodiakCleaner --sysinfo"], "System Information: this Mac's hardware, drives and macOS details."),
        "taskmanager": (taskmanager, ["KodiakCleaner --taskmanager [list] [--top=N]", "KodiakCleaner --taskmanager end NAME|PID [--force]"], "Task Manager: running programs by memory. end asks a program to close (--force stops it at once); macOS's own processes and other users' are never ended."),
        "triggers": (triggers, ["KodiakCleaner --triggers [list] [--system]", "KodiakCleaner --triggers on|off \"Name\""], "Triggers: what starts by itself (launch agents and daemons, cron). on and off change one, with a backup and a History entry."),
        "updatehistory": (updatehistory, ["KodiakCleaner --updatehistory [--search=TEXT] [--days=N]"], "Update History: macOS updates, App Store apps and installers, newest first."),
        "wiper": (wiper, ["KodiakCleaner --wiper [list]"], "Drive Wiper: the volumes whose free space can be wiped, with how much. Wiping stays in the window."),
    ]

    static func helpText() -> String {
        var lines = ["Tools (on its own a command only lists or reports; add --json for JSON):", ""]
        for key in tools.keys.sorted() {
            let (_, usages, text) = tools[key]!
            lines += usages.map { "  " + $0 }
            lines.append("      " + text)
        }
        lines += ["", "Also: KodiakCleaner --clean-now, --run-schedule ID, --drive-health (see the README)."]
        return lines.joined(separator: "\n")
    }

    static func run(_ argv: [String]) -> Int32 {
        if argv.contains("--help-tools") { print(helpText()); return ok }
        guard let a = parse(argv), let tool = tools[a.key] else { return fail("No tool named. Run KodiakCleaner --help-tools.") }
        // Kodiak Lock (Ted 2026-12-20, as Windows 0.9.78): a locked tool can only list from the command line.
        let saved = AppSettings.load()
        if KodiakLock.cliRefused(a.key, words: a.words, on: saved.lockOn, hash: saved.lockHash, locked: KodiakLock.read(saved.lockTools)) {
            return fail("\(KodiakLock.title(a.key)) is locked with Kodiak Lock, so it can only list from the command line. Open it in Kodiak Cleaner's window and type your PIN.")
        }
        return MainActor.assumeIsolated { tool.0(a) }
    }
}
