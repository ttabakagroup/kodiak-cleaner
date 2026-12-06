import Foundation
import XCTest
@testable import KodiakCore

final class ArchivesTests: XCTestCase {
    func testParseListing() {
        let text = "-rw-r--r--  0 you    staff    1234 Dec  6 10:00 docs/read me.txt\ndrwxr-xr-x  0 you    staff       0 Dec  6 10:00 docs/\nlrwxr-xr-x  0 you staff 0 Dec  6 10:00 link -> /etc/passwd\n"
        let found = Archives.parseListing(text)
        XCTAssertEqual(found.map(\.name), ["docs/read me.txt", "docs", "link"])
        XCTAssertEqual(found[0].size, 1234)
        XCTAssertTrue(found[1].folder)
        XCTAssertEqual(Archives.summary(found).hasPrefix("2 files"), true)
    }

    func testFoldersAndArguments() throws {
        XCTAssertEqual(Archives.defaultFolder("/x/Photos.tar.gz"), "/x/Photos")
        XCTAssertEqual(Archives.defaultFolder("/x/a.zip"), "/x/a")
        XCTAssertEqual(Archives.extractArguments("/x/a.zip", to: "/y", overwrite: false), ["-xf", "/x/a.zip", "-C", "/y", "-k"])
        XCTAssertFalse(Archives.extractArguments("/x/a.zip", to: "/y", overwrite: true).contains("-k"))
        XCTAssertEqual(try Archives.createArguments("/o/new.zip", ["/a/b", "/c/d.txt"]), ["-a", "-cf", "/o/new.zip", "-C", "/a", "b", "-C", "/c", "d.txt"])
        XCTAssertThrowsError(try Archives.createArguments("/o/new.rar", ["/a"]))
        XCTAssertTrue(Archives.isArchive("/x/A.7Z"))
        XCTAssertFalse(Archives.isArchive("/x/a.txt"))
    }

    func testExtractKeepsExistingQuietly() throws {
        let folder = NSTemporaryDirectory() + "kc-arch-\(UUID().uuidString)"
        defer { try? FileManager.default.removeItem(atPath: folder) }
        XCTAssertNoThrow(try Archives.extract("/x/a.zip", to: folder) { _ in (1, "bsdtar: a.txt: Can't create 'a.txt': File exists\nbsdtar: Error exit delayed from previous errors.") })
        XCTAssertThrowsError(try Archives.extract("/x/a.zip", to: folder) { _ in (1, "bsdtar: Error opening archive: Unrecognized archive format") })
    }
}
