import XCTest
@testable import KodiakCore

/// The missing-settings audit (Ted 2026-12-19, as Windows 0.9.78 and Linux 0.8.52).
final class MissingSettingsTests: XCTestCase {
    var root = ""
    var savedHome = ""

    override func setUp() {
        savedHome = Paths.home
        root = Paths.real(NSTemporaryDirectory()) + "/kc-missing-\(UUID().uuidString)"
        try? FileManager.default.createDirectory(atPath: root, withIntermediateDirectories: true)
        Paths.home = root
        OwnFolders.alsoClean = []
        OwnFolders.neverClean = []
        KeepRecent.days = 1
        KeepRecent.keepTrash = false
    }

    override func tearDown() {
        Paths.home = savedHome
        OwnFolders.alsoClean = []
        OwnFolders.neverClean = []
        KeepRecent.days = 1
        KeepRecent.keepTrash = false
        Paths.dataOverride = nil
        try? FileManager.default.removeItem(atPath: root)
    }

    func write(_ path: String, ageDays: Double = 0) {
        try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        FileManager.default.createFile(atPath: path, contents: Data("x".utf8))
        if ageDays > 0 {
            let then = Date().addingTimeInterval(-ageDays * 86400)
            try? FileManager.default.setAttributes([.modificationDate: then], ofItemAtPath: path)
        }
    }

    func testOwnFolderIdsAndNames() {
        let a = OwnFolder(path: "/Users/x/Logs", pattern: "*.log")
        XCTAssertNotEqual(OwnFolders.id(a), OwnFolders.id(OwnFolder(path: "/Users/x/Logs")))
        XCTAssertEqual(OwnFolders.id(OwnFolder(path: "/Users/x/Old/")), OwnFolders.id(OwnFolder(path: "/Users/x/Old", pattern: "")))
        XCTAssertEqual(OwnFolders.name(a), "Logs (*.log)")
        XCTAssertEqual(OwnFolders.adding(a, to: [a]).count, 1)
    }

    func testRefusals() {
        XCTAssertEqual(OwnFolders.refusal(root + "/Projects/Build"), "")
        XCTAssertFalse(OwnFolders.refusal("Projects").isEmpty)
        XCTAssertFalse(OwnFolders.refusal("/Library/Old").isEmpty)
        XCTAssertFalse(OwnFolders.refusal(root).isEmpty)
    }

    func testAlsoCleanWithPatternAndNeverClean() {
        let folder = root + "/Work/Build"
        write(folder + "/a.log")
        write(folder + "/deep/b.log")
        write(folder + "/keep.txt")
        write(folder + "/safe/c.log")
        OwnFolders.alsoClean = [OwnFolder(path: folder, pattern: "*.log")]
        OwnFolders.neverClean = [folder + "/safe"]
        let targets = Cleaner.catalog().filter { $0.group == OwnFolders.group }
        XCTAssertEqual(targets.count, 1)
        guard targets.count == 1 else { return }
        XCTAssertTrue(targets[0].enabledByDefault)
        let finding = Cleaner.find(targets[0], keepRecent: true, running: nil)
        XCTAssertEqual(finding.files.map { ($0 as NSString).lastPathComponent }.sorted(), ["a.log", "b.log"])
        let groups = Cleaner.ordered(Cleaner.catalog()).map(\.group)
        XCTAssertEqual(Array(NSOrderedSet(array: groups).array.suffix(2)) as? [String], [OwnFolders.group, Cleaner.advancedGroup])
    }

    func testKeepRecentChoices() {
        XCTAssertEqual(KeepRecent.choices.map(KeepRecent.label), ["1 Day", "1 Week", "1 Month"])
        XCTAssertEqual(KeepRecent.normalize(5), 1)
        let temp = CleanTarget(id: "t", group: "g", name: "n", description: "d", minAgeDays: 1)
        KeepRecent.days = 7
        XCTAssertEqual(Cleaner.minAge(temp, keepRecent: true), 7 * 86400)
        XCTAssertEqual(Cleaner.minAge(temp, keepRecent: false), 0)
    }

    func testBackupsPruneKeepsNewest() {
        let backups = root + "/Backups"
        write(backups + "/Settings/a.json", ageDays: 100)
        write(backups + "/Settings/b.json", ageDays: 60)
        write(backups + "/Hosts File/only.txt", ageDays: 400)
        write(backups + "/Hosts File/new.txt", ageDays: 1)
        XCTAssertEqual(BackupRetention.prune(backups, days: 0), 0)
        XCTAssertEqual(BackupRetention.prune(backups, days: 30), 2)
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: backups + "/Settings"), ["b.json"])
        XCTAssertEqual(BackupRetention.choices.map(BackupRetention.label), ["Forever", "30 Days", "90 Days", "1 Year"])
    }

    func testDataFolderMove() {
        let old = root + "/Support"
        write(old + "/Logs/2026-12.log")
        write(old + "/Settings.json")
        let target = root + "/Elsewhere/Kodiak Cleaner"
        try? FileManager.default.createDirectory(atPath: root + "/Elsewhere", withIntermediateDirectories: true)
        XCTAssertEqual(DataFolder.moveRefusal(from: old, to: target), "")
        XCTAssertFalse(DataFolder.moveRefusal(from: old, to: old + "/Logs").isEmpty)
        let result = DataFolder.moveAll(from: old, to: target, only: Paths.dataFolders)
        XCTAssertEqual(result.moved, 1)
        XCTAssertTrue(FileManager.default.fileExists(atPath: target + "/Logs/2026-12.log"))
        XCTAssertTrue(FileManager.default.fileExists(atPath: old + "/Settings.json"), "settings stay in Application Support")
        Paths.dataOverride = Paths.usableDataFolder(target)
        XCTAssertEqual(Paths.backups, target + "/Backups")
        XCTAssertNil(Paths.usableDataFolder(root + "/missing"))
    }

    func testUpdateEvery() {
        let now = 10_000_000.0
        XCTAssertFalse(UpdateEvery.isDue(enabled: true, every: "daily", lastCheck: now - 7200, atStart: true, now: now))
        XCTAssertTrue(UpdateEvery.isDue(enabled: true, every: "hour", lastCheck: now - 7200, atStart: false, now: now))
        XCTAssertTrue(UpdateEvery.isDue(enabled: true, every: "startup", lastCheck: now, atStart: true, now: now))
        XCTAssertFalse(UpdateEvery.isDue(enabled: true, every: "startup", lastCheck: 0, atStart: false, now: now))
        XCTAssertFalse(UpdateEvery.isDue(enabled: false, every: "hour", lastCheck: 0, atStart: true, now: now))
        XCTAssertEqual(UpdateEvery.choices.count, 8)
        XCTAssertEqual(UpdateSpeed.oneIn("slow"), 6)
        XCTAssertEqual(UpdateSpeed.oneIn("normal"), 2)
        XCTAssertEqual(UpdateSpeed.oneIn("fast"), 1)
        // The same four choices as Windows and Linux (Ted 2026-12-20).
        XCTAssertEqual(UpdateSpeed.choices.map { $0.1 }, ["Every Second", "Every 2 Seconds", "Every 6 Seconds", "Paused"])
        XCTAssertEqual(LargeFileLimits.normalize(42), 1000)
    }

    func testSettingsKeepAndReset() {
        var s = AppSettings()
        s.alsoClean = [OwnFolder(path: "/Users/x/Old")]
        s.neverClean = ["/Users/x/Keep"]
        s.dataFolder = "/Volumes/Data/Kodiak Cleaner"
        s.keepRecentDays = 30
        s.toolChoices["duplicates.hidden"] = "false"
        let path = root + "/Settings.json"
        s.save(to: path)
        let loaded = AppSettings.load(from: path)
        XCTAssertEqual(loaded.alsoClean, s.alsoClean)
        XCTAssertEqual(loaded.keepRecentDays, 30)
        XCTAssertFalse(loaded.choice("duplicates.hidden", true))
        XCTAssertEqual(loaded.choice("missing", 7), 7)
        let fresh = loaded.reset()
        XCTAssertEqual(fresh.alsoClean, s.alsoClean)
        XCTAssertEqual(fresh.neverClean, s.neverClean)
        XCTAssertEqual(fresh.dataFolder, s.dataFolder)
        XCTAssertEqual(fresh.keepRecentDays, 1)
        var sorted = AppSettings()
        sorted.sorts["taskmanager"] = "memory"
        XCTAssertEqual(sorted.sort("taskmanager", "cpu"), "memory")
        sorted.rememberSorts = false
        XCTAssertEqual(sorted.sort("taskmanager", "cpu"), "cpu")
    }

    func testDuplicateMoverMovesAndRestores() {
        let a = root + "/Pictures/beach.jpg", b = root + "/Downloads/beach (1).jpg"
        write(a); write(b)
        let file = FoundFile(path: b, size: 1, modified: 0)
        let group = DuplicateGroup(size: 1, digest: "abc", files: [FoundFile(path: a, size: 1, modified: 0), file])
        let kept = DuplicateMover.keptCopies([group], moving: [b])
        XCTAssertEqual(kept[b]?.kept, a)
        let target = root + "/Moved"
        try? FileManager.default.createDirectory(atPath: target, withIntermediateDirectories: true)
        let (batch, failed) = DuplicateMover.move([file], to: target, kept: kept)
        XCTAssertTrue(failed.isEmpty)
        XCTAssertFalse(FileManager.default.fileExists(atPath: b))
        XCTAssertTrue(FileManager.default.fileExists(atPath: batch.folder + "/" + DuplicateMover.reportName))
        let found = DuplicateMover.batches(in: target)
        XCTAssertEqual(found.count, 1)
        guard found.count == 1 else { return }
        XCTAssertEqual(DuplicateMover.restore(found[0]).restored, 1)
        XCTAssertTrue(FileManager.default.fileExists(atPath: b))
    }
}
