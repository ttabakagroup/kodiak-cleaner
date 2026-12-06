import XCTest
@testable import KodiakCore

/// The same cases as the Linux edition's tests/test_hashes.py.
final class HashCheckerTests: XCTestCase {
    // Known answers for "abc" (FIPS 180-2 and RFC 1321 test vectors).
    let md5 = "900150983cd24fb0d6963f7d28e17f72"
    let sha1 = "a9993e364706816aba3e25717850c26c9cd0d89d"
    let sha256 = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"
    let sha384 = "cb00753f45a35e8bb5a03d699ac65007272c32ab0eded1631a8b605a43ff5bed8086072ba1e7cc2358baeca134c825a7"
    let sha512 = "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f"

    func abc(_ path: String = "abc.txt") -> HashChecker.FileHashes {
        HashChecker.FileHashes(path: path, size: 3, hashes: ["md5": md5, "sha1": sha1, "sha256": sha256, "sha384": sha384, "sha512": sha512])
    }

    #if canImport(CryptoKit)
    func testEveryKindInOneRead() throws {
        let path = NSTemporaryDirectory() + "kc-abc-\(UUID().uuidString).txt"
        try "abc".write(toFile: path, atomically: true, encoding: .utf8)
        defer { try? FileManager.default.removeItem(atPath: path) }
        XCTAssertEqual(HashChecker.compute(path)?.hashes, abc().hashes)
    }
    #endif

    func testReadsEveryListFormat() {
        var spacedParts: [String] = []
        var index = sha384.startIndex
        while index < sha384.endIndex {
            let next = sha384.index(index, offsetBy: 2)
            spacedParts.append(String(sha384[index..<next]))
            index = next
        }
        let text = [
            "# made by shasum",
            "\(sha256)  abc.txt",
            "\(sha1) *folder/abc.txt",
            "MD5 (abc.txt) = \(md5)",
            "SHA512 (two words.txt) = \(sha512)",
            "SHA384 hash of abc.txt:",
            spacedParts.joined(separator: " "),
            "CertUtil: -hashfile command completed successfully.",
            "SHA256          \(sha256.uppercased())       C:\\Downloads\\abc.txt",
            "Hash      : \(sha1.uppercased())",
            "Path      : C:\\Downloads\\abc.txt",
            "abc.txt: \(md5)",
            "; a comment",
            "deadbeef  crc32-is-not-a-kind.txt",
            "",
        ].joined(separator: "\n")
        let found = HashChecker.parseList(text).map { "\($0.kind)|\($0.hash)|\($0.name ?? "-")" }
        XCTAssertEqual(found, [
            "sha256|\(sha256)|abc.txt",
            "sha1|\(sha1)|folder/abc.txt",
            "md5|\(md5)|abc.txt",
            "sha512|\(sha512)|two words.txt",
            "sha384|\(sha384)|abc.txt",
            "sha256|\(sha256)|C:\\Downloads\\abc.txt",
            "sha1|\(sha1)|C:\\Downloads\\abc.txt",
            "md5|\(md5)|abc.txt",
        ])
    }

    func testVerdicts() {
        let file = abc("/Users/ted/Downloads/abc.txt")
        XCTAssertEqual(HashChecker.check(file, []).verdict, .noList)
        XCTAssertEqual(HashChecker.check(file, HashChecker.parseList("\(sha256)  abc.txt")).verdict, .verified)
        // The list names this file with a different hash: Doesn't Match, even though a bare line matches.
        let zeros = String(repeating: "0", count: 64), ones = String(repeating: "1", count: 64)
        XCTAssertEqual(HashChecker.check(file, HashChecker.parseList("\(zeros)  abc.txt\n\(sha256)")).verdict, .mismatch)
        XCTAssertEqual(HashChecker.check(file, HashChecker.parseList("\(ones)  other.txt")).verdict, .notInList)
    }

    func testBareAndRenamedHashesVerify() {
        XCTAssertEqual(HashChecker.check(abc(), HashChecker.parseList(md5.uppercased())).verdict, .verified)
        let renamed = HashChecker.check(abc(), HashChecker.parseList("\(sha512)  setup-1.0.dmg"))
        XCTAssertEqual(renamed.verdict, .verified)
        XCTAssertEqual(renamed.kind, "sha512")
        XCTAssertEqual(renamed.entry?.name, "setup-1.0.dmg")
    }

    func testNamesRelativeToTheList() {
        let entry = HashChecker.Expected(kind: "sha256", hash: sha256, name: "sub/abc.txt", line: 1)
        XCTAssertTrue(HashChecker.nameMatches(entry, "/data/sub/abc.txt", listFolder: "/data"))
        XCTAssertTrue(HashChecker.nameMatches(entry, "/data/elsewhere/abc.txt", listFolder: "/data"))
        XCTAssertFalse(HashChecker.nameMatches(entry, "/data/sub/abd.txt", listFolder: "/data"))
        XCTAssertFalse(HashChecker.nameMatches(HashChecker.Expected(kind: "sha256", hash: sha256, name: nil, line: 1),
                                               "/data/sub/abc.txt", listFolder: "/data"))
    }

    func testListFilesAndHelpers() {
        for (name, expected) in [("game.iso.sha256", true), ("SHA256SUMS", true), ("sha512sums.txt", true), ("files.MD5", true),
                                 ("setup.dmg", false), ("checksums-are-here.iso", false)] {
            XCTAssertEqual(HashChecker.isListFile(name), expected, name)
        }
        XCTAssertEqual(HashChecker.normalize(" AB:12-cd \t"), "ab12cd")
        XCTAssertEqual(HashChecker.checksumLine(sha256, "abc.txt"), "\(sha256) *abc.txt")
        XCTAssertTrue(HashChecker.matchesSearch(abc(), "ABC"))
        XCTAssertTrue(HashChecker.matchesSearch(abc(), "ba78 16bf"))
        XCTAssertFalse(HashChecker.matchesSearch(abc(), "zzz"))
        XCTAssertEqual(HashChecker.names["sha1"], "SHA-1")
    }

    func testHashFileRoundTrip() throws {
        let folder = Paths.real(NSTemporaryDirectory()) + "/kc-hash-\(UUID().uuidString)"
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(atPath: folder) }
        let path = folder + "/abc.txt"
        try "abc".write(toFile: path, atomically: true, encoding: .utf8)
        let target = try HashChecker.writeHashFile(path, kind: "sha256", digest: sha256)
        XCTAssertEqual((target as NSString).lastPathComponent, "abc.txt.sha256")
        let listed = HashChecker.parseList(try String(contentsOfFile: target, encoding: .utf8))
        XCTAssertEqual(HashChecker.check(abc(path), listed, listFolder: folder).verdict, .verified)
        XCTAssertEqual(HashChecker.listedFiles(listed, listFolder: folder), [path])
        XCTAssertEqual(HashChecker.files(in: folder), [path, target].sorted())
    }
}
