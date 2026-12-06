import XCTest
@testable import KodiakCore

final class ToolViewsTests: XCTestCase {
    func testStartsSimple() {
        XCTAssertTrue(ToolViews.startsSimple("wiper", openIn: "last", last: [:]))
        XCTAssertFalse(ToolViews.startsSimple("wiper", openIn: "last", last: ["wiper": false]))
        XCTAssertTrue(ToolViews.startsSimple("wiper", openIn: "simple", last: ["wiper": false]))
        XCTAssertTrue(ToolViews.startsSimple("wiper", openIn: "advanced", last: [:]))  // old Advanced = Last Used
        XCTAssertFalse(ToolViews.startsSimple("wiper", openIn: "advanced", last: ["wiper": false]))
        XCTAssertEqual(ToolViews.openInChoices.map(\.1), ["Last Used", "Recommended"])
        XCTAssertEqual(ToolViews.hint("wiper", last: [:]), "Recommended: Simple")
        XCTAssertEqual(ToolViews.hint("wiper", last: ["wiper": false]), "Recommended: Simple · Last used: Advanced")
        XCTAssertEqual(ToolViews.tuneUpSteps(trashSuggested: true, keepListSetUp: true).count, 3)
        XCTAssertTrue(ToolViews.tuneUpSteps(trashSuggested: false, keepListSetUp: false)[0].contains("left alone"))
        XCTAssertEqual(ToolViews.normalizeOpenIn("Nonsense"), "last")
    }

    func testRenamePresets() {
        XCTAssertEqual(ToolViews.renameRules("number", baseName: "Trip {x}").pattern, "Trip x {num:3}")
        XCTAssertEqual(ToolViews.renameRules("number", baseName: "  ").pattern, "{folder} {num:3}")
        let tidy = ToolViews.renameRules("tidy")
        XCTAssertTrue(tidy.useRegex)
        XCTAssertEqual(tidy.letterCase, "title")
        XCTAssertEqual(ToolViews.renameRules("taken").order, "modified")
    }

    func testFixes() {
        let results = [CheckResult("Trash", "", .notice), CheckResult("Last Cleaning", "", .notice), CheckResult("Battery", "", .warning)]
        XCTAssertEqual(ToolViews.fixes(results), [.emptyTrash, .clean])
        XCTAssertEqual(ToolViews.fixes([CheckResult("Trash", "", .good)]), [])
        XCTAssertTrue(ToolViews.fixesText([.emptyTrash]).contains("Empty the Trash"))
    }

    func testKeepOriginal() {
        XCTAssertTrue(FileTools.hasCopyMark("beach (1).jpg"))
        XCTAssertTrue(FileTools.hasCopyMark("Copy of notes.txt"))
        XCTAssertFalse(FileTools.hasCopyMark("beach.jpg"))
        let files = [FoundFile(path: "/u/Downloads/beach.jpg", size: 1, modified: 1),
                     FoundFile(path: "/u/Pictures/beach (1).jpg", size: 1, modified: 0),
                     FoundFile(path: "/u/Pictures/beach.jpg", size: 1, modified: 5)]
        XCTAssertEqual(FileTools.suggestKeep(files)?.path, "/u/Pictures/beach.jpg")
        let group = DuplicateGroup(size: 1, digest: "x", files: files)
        XCTAssertEqual(Set(FileTools.keepOriginal([group])), ["/u/Downloads/beach.jpg", "/u/Pictures/beach (1).jpg"])
    }

    func testDuplicatesAcrossFolders() throws {
        let base = NSTemporaryDirectory() + "kc-dup-\(UUID().uuidString)"
        let a = base + "/a", b = base + "/b"
        try FileManager.default.createDirectory(atPath: a, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(atPath: b, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(atPath: base) }
        let data = Data(repeating: 7, count: 4096)
        try data.write(to: URL(fileURLWithPath: a + "/one.bin"))
        try data.write(to: URL(fileURLWithPath: b + "/two.bin"))
        XCTAssertTrue(FileTools.findDuplicates(a, minSize: 1, skipHidden: false).isEmpty)
        let groups = FileTools.findDuplicates(roots: [a, b, a], minSize: 1, skipHidden: false)
        XCTAssertEqual(groups.count, 1)
        XCTAssertEqual(groups.first?.files.count, 2)
    }

    func testGiveAway() {
        XCTAssertEqual(WipeMethods.giveAwayLevel([.ssd]), .thorough)
        XCTAssertEqual(WipeMethods.giveAwayLevel([.ssd, .flashDrive]), .secure)
        XCTAssertEqual(WipeMethods.giveAwayLevel([]), .secure)
        XCTAssertTrue(WipeMethods.giveAwayPlan(.secure, kinds: [], format: nil).hasPrefix("Tick the drive"))
        XCTAssertTrue(WipeMethods.giveAwayPlan(.secure, kinds: [.hardDrive], format: nil).contains("left uninitialized"))
    }
}
