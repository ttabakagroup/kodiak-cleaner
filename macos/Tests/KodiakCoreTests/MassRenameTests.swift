import XCTest
@testable import KodiakCore

/// The same cases as the Windows edition's MassRenameTests and Linux's tests/test_mass_rename.py.
final class MassRenameTests: XCTestCase {
    var root = ""
    var savedHome = ""
    let when: Date = {
        var c = DateComponents(); c.year = 2026; c.month = 10; c.day = 12; c.hour = 9; c.minute = 30
        return Calendar.current.date(from: c)!
    }()

    override func setUp() {
        savedHome = Paths.home
        root = Paths.real(NSTemporaryDirectory()) + "/kc-rename-\(UUID().uuidString)"
        try? FileManager.default.createDirectory(atPath: root, withIntermediateDirectories: true)
        Paths.home = root
    }

    override func tearDown() {
        Paths.home = savedHome
        try? FileManager.default.removeItem(atPath: root)
    }

    func F(_ name: String, size: Int64 = 1, folder: String = "/x/Photos") -> MassRename.File {
        MassRename.File(path: folder + "/" + name, size: size, modified: when, created: when.addingTimeInterval(-86400))
    }

    func new(_ name: String, _ rules: MassRename.Rules, _ index: Int = 0) -> String {
        (try? MassRename.newName(F(name), rules, index: index)) ?? "<error>"
    }

    func rules(_ change: (inout MassRename.Rules) -> Void) -> MassRename.Rules {
        var r = MassRename.Rules(); change(&r); return r
    }

    func testPatterns() {
        let cases = [
            ("{name}", "IMG_0001.JPG", "IMG_0001.JPG"),
            ("Holiday {num:3}", "IMG_0001.JPG", "Holiday 005.JPG"),
            ("{modified} {name}", "a.txt", "2026-10-12 a.txt"),
            ("{modified:yyyy.MM} {name}", "a.txt", "2026.10 a.txt"),
            ("{modified:yyyy-MM-dd HH.mm}", "a.txt", "2026-10-12 09.30.txt"),
            ("{created}", "a.txt", "2026-10-11.txt"),
            ("{name:3}", "Report final.docx", "Rep.docx"),
            ("{name:2-4}", "Report.docx", "epo.docx"),
            ("{name:-5}", "Report final.docx", "final.docx"),
            ("{name:8-}", "Report final.docx", "final.docx"),
            ("{folder} - {name}", "a.txt", "Photos - a.txt"),
            ("{NAME}", "a.txt", "a.txt"),
            ("{name}.{ext}", "a.txt", "a.txt.txt"),
            ("{unknown} {name}", "a.txt", "{unknown} a.txt"),
            ("{name}", ".zshrc", ".zshrc"),
            ("{taken} {num:3}", "p.jpg", "2026-10-12 005.jpg"),
        ]
        for (pattern, name, expected) in cases {
            XCTAssertEqual(new(name, rules { $0.pattern = pattern }, 4), expected, pattern)
        }
    }

    func testNumbers() {
        let r = rules { $0.pattern = "{num}"; $0.start = 10; $0.step = 5; $0.digits = 4 }
        XCTAssertEqual(new("x.jpg", r, 0), "0010.jpg")
        XCTAssertEqual(new("x.jpg", r, 3), "0025.jpg")
        XCTAssertEqual(new("x.jpg", rules { $0.pattern = "{num:3}"; $0.start = 0; $0.step = -5 }, 1), "-005.jpg")
    }

    func testFindAndReplace() {
        XCTAssertEqual(new("my_photo.jpg", rules { $0.find = "_"; $0.replace = " "; $0.letterCase = "title" }), "My Photo.jpg")
        XCTAssertEqual(new("axbx.txt", rules { $0.find = "X"; $0.replace = "X" }), "aXbX.txt")
        XCTAssertEqual(new("axbX.txt", rules { $0.find = "x"; $0.replace = "x"; $0.matchCase = true }), "axbX.txt")
        XCTAssertEqual(new("Trip 2024.jpg", rules { $0.find = #"(\w+) (\d{4})"#; $0.replace = "$2-$1"; $0.useRegex = true }), "2024-Trip.jpg")
        XCTAssertEqual(new("a.b.txt", rules { $0.find = "."; $0.replace = "-" }), "a-b.txt")
        XCTAssertThrowsError(try MassRename.newName(F("a.txt"), rules { $0.find = "("; $0.useRegex = true }, index: 0))
    }

    func testCase() {
        let cases = [
            ("asis", "the QUICK fox's den", "the QUICK fox's den"),
            ("lower", "The QUICK Fox", "the quick fox"),
            ("upper", "The quick fox", "THE QUICK FOX"),
            ("title", "the QUICK fox's den-hole", "The Quick Fox's Den-Hole"),
            ("title", "sunset at the pier of the bay", "Sunset at the Pier of the Bay"),
            ("title", "2026 trip to the lake", "2026 Trip to the Lake"),
            ("title", "where it's at", "Where It's At"),
            ("sentence", "01 the QUICK Fox", "01 The quick fox"),
        ]
        for (mode, text, expected) in cases { XCTAssertEqual(MassRename.applyCase(text, mode), expected, "\(mode) \(text)") }
    }

    func testExtensionAndSpaces() {
        XCTAssertEqual(new("a.JPG", rules { $0.extensionRule = "lower" }), "a.jpg")
        XCTAssertEqual(new("a.jpg", rules { $0.extensionRule = "upper" }), "a.JPG")
        XCTAssertEqual(new("a.jpg", rules { $0.extensionRule = "changeto"; $0.newExtension = ".jpeg" }), "a.jpeg")
        XCTAssertEqual(new("a.jpg", rules { $0.extensionRule = "changeto"; $0.newExtension = "" }), "a")
        XCTAssertEqual(new("  a   b  .txt", MassRename.Rules()), "a b.txt")
    }

    func testInvalidNames() {
        XCTAssertNil(MassRename.whyInvalid("ok name.txt"))
        XCTAssertNotNil(MassRename.whyInvalid("  "))
        XCTAssertNotNil(MassRename.whyInvalid("a/b"))
        XCTAssertNotNil(MassRename.whyInvalid("a:b"))
        XCTAssertNotNil(MassRename.whyInvalid(String(repeating: "x", count: 256)))
    }

    func testNaturalOrder() {
        XCTAssertEqual(MassRename.ordered([F("file 10.txt"), F("file 2.txt"), F("File 1.txt")], "name").map(\.name),
                       ["File 1.txt", "file 2.txt", "file 10.txt"])
        XCTAssertEqual(MassRename.ordered([F("b", size: 5), F("a", size: 9)], "size").map(\.name), ["b", "a"])
    }

    func testPlan() {
        let files = [F("a.txt"), F("b.txt"), F("c.txt"), F("keep.txt"), F("Same.txt")]
        let existing = ["/x/Photos": Set(["a.txt", "b.txt", "c.txt", "keep.txt", "Same.txt"])]
        let plan = Dictionary(uniqueKeysWithValues: MassRename.plan(files, rules { $0.find = "a"; $0.replace = "b" },
                                                                    existing: existing, skipped: ["/x/Photos/keep.txt"]).map { ($0.file.name, $0) })
        XCTAssertEqual(plan["a.txt"]?.state, .problem)
        XCTAssertEqual(plan["b.txt"]?.state, .unchanged)
        XCTAssertEqual(plan["keep.txt"]?.state, .skipped)
        XCTAssertEqual(plan["Same.txt"]?.state, .ready)
        let swap = MassRename.plan([F("1.txt"), F("2.txt")], rules { $0.pattern = "{num}"; $0.start = 2; $0.step = -1 },
                                   existing: ["/x/Photos": ["1.txt", "2.txt"]])
        XCTAssertEqual(swap.map(\.state), [.ready, .ready])
        let clash = MassRename.plan([F("x1.txt"), F("x2.txt")], rules { $0.pattern = "same" }, existing: [:])
        XCTAssertEqual(Set(clash.map(\.note)), ["Another file would get the same name."])
        let caseOnly = MassRename.plan([F("abc.txt")], rules { $0.letterCase = "upper" }, existing: ["/x/Photos": ["abc.txt"]])
        XCTAssertEqual(caseOnly.first?.state, .ready)
        XCTAssertEqual(caseOnly.first?.note, "Letter case only")
    }

    func make(_ names: [String]) -> String {
        let folder = root + "/pics"
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        for name in names { FileManager.default.createFile(atPath: folder + "/" + name, contents: Data(name.utf8)) }
        return folder
    }

    func read(_ path: String) -> String { (try? String(contentsOfFile: path, encoding: .utf8)) ?? "" }

    func testRenameSwapAndUndo() {
        let folder = make(["1.txt", "2.txt", ".hidden"])
        let (files, existing) = MassRename.collect(folder, deep: false, patterns: [])
        XCTAssertEqual(files.map(\.name).sorted(), ["1.txt", "2.txt"])
        let plan = MassRename.plan(files, rules { $0.pattern = "{num}"; $0.start = 2; $0.step = -1 }, existing: existing)
        let outcome = MassRename.rename(plan.filter { $0.state == .ready }.map { .init(from: $0.file.path, to: $0.newPath) },
                                        journal: MassRename.journalPath)
        XCTAssertEqual(outcome.done.count, 2)
        XCTAssertEqual(read(folder + "/1.txt"), "2.txt")
        let journal = MassRename.loadJournal()
        XCTAssertEqual(journal?.done, true)
        let back = MassRename.undo(journal!, path: MassRename.journalPath)
        XCTAssertTrue(back.failed.isEmpty)
        XCTAssertEqual(read(folder + "/1.txt"), "1.txt")
        XCTAssertNil(MassRename.loadJournal())
    }

    func testRenameNeverOverwrites() {
        let folder = make(["a.txt", "b.txt"])
        let outcome = MassRename.rename([.init(from: folder + "/a.txt", to: folder + "/b.txt")], journal: nil)
        XCTAssertTrue(outcome.done.isEmpty)
        XCTAssertEqual(read(folder + "/a.txt"), "a.txt")
        XCTAssertEqual(read(folder + "/b.txt"), "b.txt")
    }

    func testCollectFilters() {
        let folder = make(["a.jpg", "b.PNG", "c.txt"])
        try? FileManager.default.createDirectory(atPath: folder + "/sub", withIntermediateDirectories: true)
        FileManager.default.createFile(atPath: folder + "/sub/d.jpg", contents: Data())
        try? FileManager.default.createSymbolicLink(atPath: folder + "/link.jpg", withDestinationPath: folder + "/c.txt")
        XCTAssertEqual(MassRename.collect(folder, deep: false, patterns: MassRename.filterPatterns("jpg; *.png")).files.map(\.name).sorted(),
                       ["a.jpg", "b.PNG"])
        XCTAssertEqual(MassRename.collect(folder, deep: true, patterns: ["*.jpg"]).files.map(\.name).sorted(), ["a.jpg", "d.jpg"])
    }

    func testFolderProblem() {
        try? FileManager.default.createDirectory(atPath: root + "/Pictures", withIntermediateDirectories: true)
        try? FileManager.default.createDirectory(atPath: root + "/Library/Prefs", withIntermediateDirectories: true)
        XCTAssertNil(MassRename.folderProblem(root + "/Pictures"))
        XCTAssertNil(MassRename.folderProblem(root))
        XCTAssertNotNil(MassRename.folderProblem(root + "/Library/Prefs"))
        XCTAssertNotNil(MassRename.folderProblem("/usr"))
        XCTAssertNotNil(MassRename.folderProblem(root + "/nope"))
    }
}
