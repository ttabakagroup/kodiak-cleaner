import Foundation
import XCTest
@testable import KodiakCore

/// A pretend bsdtar: archives are folders of files on disk ("/x/a.zip" -> its contents folder), so the editor's
/// open, unpack, save and check steps run without bsdtar or hdiutil.
final class FakeArchiver: @unchecked Sendable {
    var contents: [String: String] = [:]   // archive path -> folder that holds what's in it
    var calls: [[String]] = []
    let lock = NSLock()

    func listing(_ folder: String) -> String {
        let fm = FileManager.default
        return ((try? fm.subpathsOfDirectory(atPath: folder)) ?? []).sorted().map { rel in
            var isDir: ObjCBool = false
            fm.fileExists(atPath: folder + "/" + rel, isDirectory: &isDir)
            let size = ((try? fm.attributesOfItem(atPath: folder + "/" + rel))?[.size] as? NSNumber)?.int64Value ?? 0
            return (isDir.boolValue ? "drwxr-xr-x" : "-rw-r--r--") + "  0 you staff \(isDir.boolValue ? 0 : size) Dec  6 10:00 \(rel)\(isDir.boolValue ? "/" : "")"
        }.joined(separator: "\n")
    }

    var runner: ArchiveEditor.Runner {
        { [self] program, args in
            lock.lock(); defer { lock.unlock() }
            calls.append([program] + args)
            let fm = FileManager.default
            // An archive file holds the key of its contents, so a renamed file still finds them.
            let key = { (path: String) in (try? String(contentsOfFile: path, encoding: .utf8)).flatMap { self.contents[$0] } ?? self.contents[path] }
            if args.first == "-tvf" { return key(args[1]).map { (0, listing($0)) } ?? (1, "bsdtar: Unrecognized archive format") }
            if args.first == "-xf", let from = key(args[1]) {
                let to = args[3]
                for rel in (try? fm.subpathsOfDirectory(atPath: from)) ?? [] {
                    var isDir: ObjCBool = false
                    fm.fileExists(atPath: from + "/" + rel, isDirectory: &isDir)
                    if isDir.boolValue { try? fm.createDirectory(atPath: to + "/" + rel, withIntermediateDirectories: true) }
                    else { try? fm.createDirectory(atPath: (to + "/" + rel as NSString).deletingLastPathComponent, withIntermediateDirectories: true); try? fm.copyItem(atPath: from + "/" + rel, toPath: to + "/" + rel) }
                }
                return (0, "")
            }
            // Packing: copy the stage into a new folder that stands for the new archive.
            guard let c = args.firstIndex(of: "-C") ?? (program.hasSuffix("hdiutil") ? args.count - 2 : nil) else { return (1, "?") }
            let stage = program.hasSuffix("hdiutil") ? args[args.count - 1] : args[c + 1]
            let temp = program.hasSuffix("hdiutil") ? args[args.count - 2] : args[args.firstIndex { $0.hasSuffix("f") && $0.hasPrefix("-c") || $0 == "-cf" }! + 1]
            let copy = NSTemporaryDirectory() + "fake-\(UUID().uuidString)"
            try? fm.copyItem(atPath: stage, toPath: copy)
            fm.createFile(atPath: temp, contents: Data(copy.utf8))
            contents[copy] = copy
            return (0, "")
        }
    }
}

final class ArchiveEditorTests: XCTestCase {
    var root = ""
    let fake = FakeArchiver()

    override func setUp() {
        root = NSTemporaryDirectory() + "kc-edit-\(UUID().uuidString)"
        let fm = FileManager.default
        for (rel, text) in [("Photos/Beach.jpg", "beach"), ("Photos/2025/Party.png", "party!"), ("README.txt", "hello")] {
            try? fm.createDirectory(atPath: (root + "/inside/" + rel as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
            try? text.write(toFile: root + "/inside/" + rel, atomically: true, encoding: .utf8)
        }
        fm.createFile(atPath: root + "/Backup.zip", contents: Data("zip".utf8))
        fake.contents[root + "/Backup.zip"] = root + "/inside"
    }

    override func tearDown() { try? FileManager.default.removeItem(atPath: root) }

    func testOpenTreeAndChildren() throws {
        let s = try ArchiveSession(open: root + "/Backup.zip", run: fake.runner)
        XCTAssertEqual(s.title, "Backup.zip")
        XCTAssertEqual(s.formatText, "ZIP")
        XCTAssertEqual(s.children().map(\.name), ["Photos", "README.txt"])
        XCTAssertEqual(s.folders().map(\.path), ["Photos", "Photos/2025"])
        XCTAssertEqual(s.folders().map(\.depth), [0, 1])
        XCTAssertEqual(s.fileCount, 3)
        XCTAssertEqual(s.total(["Photos"]), 11)
        XCTAssertEqual(ArchiveEditor.typeText(s.items["README.txt"]!), "TXT File")
        XCTAssertFalse(s.dirty)
    }

    func testEditAndSaveInPlace() throws {
        let s = try ArchiveSession(open: root + "/Backup.zip", run: fake.runner)
        try "new".write(toFile: root + "/Notes.txt", atomically: true, encoding: .utf8)
        XCTAssertEqual(s.add([root + "/Notes.txt"], to: "Photos"), 1)
        XCTAssertEqual(s.items["Photos/Notes.txt"]?.status, "Added")
        XCTAssertEqual(s.newFolder(), "New Folder")
        XCTAssertEqual(s.newFolder(), "New Folder (2)")
        XCTAssertEqual(try s.rename("Photos", to: "Pictures"), "Pictures")
        XCTAssertEqual(s.items["Pictures/2025/Party.png"]?.status, "Renamed")
        XCTAssertThrowsError(try s.rename("Pictures", to: "README.txt"))
        XCTAssertThrowsError(try s.rename("Pictures", to: "a/b"))
        XCTAssertEqual(s.delete(["New Folder (2)"]), 1)
        XCTAssertTrue(s.dirty)
        XCTAssertEqual(try s.save(), 4)
        XCTAssertFalse(s.dirty)
        XCTAssertEqual(s.items["Pictures/Notes.txt"]?.status, "")
        XCTAssertEqual(s.items["Pictures/Notes.txt"]?.size, 3)
        let zipCall = fake.calls.first { $0.contains("zip") && $0.contains("--format") }!
        XCTAssertEqual(Array(zipCall.suffix(3)), ["New Folder", "Pictures", "README.txt"])
        XCTAssertFalse(try FileManager.default.contentsOfDirectory(atPath: root).contains { $0.hasPrefix(".kodiak-save-") })
    }

    func testExtractReplaceAndTempCopy() throws {
        let s = try ArchiveSession(open: root + "/Backup.zip", run: fake.runner)
        let out = root + "/out"
        var r = try s.extract(["Photos/2025"], to: out, base: "Photos")
        XCTAssertEqual(r.written, 1)
        XCTAssertEqual(try String(contentsOfFile: out + "/2025/Party.png", encoding: .utf8), "party!")
        r = try s.extract(nil, to: out)
        XCTAssertEqual(r.written, 3)
        r = try s.extract(nil, to: out)
        XCTAssertEqual(r.kept, 3)
        let copy = try s.tempCopy("README.txt")
        try "changed text".write(toFile: copy, atomically: true, encoding: .utf8)
        s.replace("README.txt", with: copy)
        XCTAssertEqual(s.items["README.txt"]?.status, "Changed")
        XCTAssertEqual(s.items["README.txt"]?.size, 12)
    }

    func testNewSaveAsAndFailures() throws {
        let s = ArchiveSession(new: "tar.gz", run: fake.runner)
        XCTAssertEqual(s.title, "New TAR.GZ")
        XCTAssertThrowsError(try s.save())
        XCTAssertThrowsError(try s.save(to: root + "/x.tar.gz"))   // empty
        s.add([root + "/inside/Photos"])
        XCTAssertEqual(s.fileCount, 2)
        XCTAssertEqual(try s.save(to: root + "/Photos.tar.gz"), 2)
        XCTAssertEqual(s.title, "Photos.tar.gz")
        XCTAssertTrue(fake.calls.contains { $0.contains("-czf") })
        XCTAssertThrowsError(try s.save(to: root + "/x.7z", as: "7z"))
        XCTAssertThrowsError(try ArchiveSession(open: root + "/nothing.txt", run: fake.runner))
        XCTAssertEqual(ArchiveEditor.saveAsName(s, "zip"), "Photos.zip")
        XCTAssertEqual(ArchiveEditor.formats.map(\.label), ArchiveEditor.formats.map(\.label).sorted())
        XCTAssertTrue(ArchiveEditor.fitText(350 * 1024 * 1024, ArchiveEditor.discs[0]).contains("50% full"))
        XCTAssertTrue(ArchiveEditor.fitText(800 * 1024 * 1024, ArchiveEditor.discs[0]).contains("won't fit on a CD"))
        XCTAssertNil(ArchiveEditor.cleanPath("../evil"))
        XCTAssertNil(ArchiveEditor.cleanPath("/etc/passwd"))
        XCTAssertEqual(ArchiveEditor.cleanPath("./a//b/"), "a/b")
    }

    func testIsoUsesHdiutilAndSkipsCheck() throws {
        let s = ArchiveSession(new: "iso", run: fake.runner)
        s.add([root + "/inside/README.txt"])
        XCTAssertEqual(try s.save(to: root + "/My Disc.iso"), 1)
        let call = fake.calls.first { $0[0].hasSuffix("hdiutil") }!
        XCTAssertTrue(call.contains("MY DISC"))
        XCTAssertTrue(call.contains("-joliet"))
    }

    func testPackedFromZipinfo() {
        let text = "Archive:  a.zip\nZip file size: 300 bytes, number of entries: 2\n-rw-r--r--  3.0 unx     2400 tx       32 defN 25-Dec-06 21:18 docs/read me.txt\n2 files, 2400 bytes uncompressed\n"
        XCTAssertEqual(ArchiveEditor.parsePacked(text), ["docs/read me.txt": 32])
    }
}
