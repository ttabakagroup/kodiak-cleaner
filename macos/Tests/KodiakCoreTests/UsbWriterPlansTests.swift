import Foundation
import XCTest
@testable import KodiakCore

final class UsbWriterPlansTests: XCTestCase {
    private func iso(_ folder: String, _ name: String, volume: String, hybrid: Bool) -> String {
        var data = [UInt8](repeating: 0, count: 18 * 2048)
        if hybrid { data[446 + 4] = 0x83; data[510] = 0x55; data[511] = 0xAA }
        let pvd = 16 * 2048
        for (i, b) in "CD001".utf8.enumerated() { data[pvd + 1 + i] = b }
        for (i, b) in volume.padding(toLength: 32, withPad: " ", startingAt: 0).utf8.enumerated() { data[pvd + 40 + i] = b }
        let path = folder + "/" + name
        FileManager.default.createFile(atPath: path, contents: Data(data))
        return path
    }

    func testInspectAndPlan() throws {
        let folder = NSTemporaryDirectory() + "usbplans-" + UUID().uuidString
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(atPath: folder) }
        let win = iso(folder, "Win11_24H2_English_x64.iso", volume: "CCCOMA_X64FRE_EN-US_DV9", hybrid: false)
        let info = UsbWriter.inspect(win)
        XCTAssertEqual(info.kind, "windows")
        XCTAssertEqual(UsbWriter.plan(info).mode, .boot)
        XCTAssertEqual(UsbWriter.defaultLabel(win, info), "CCCOMA_X64F")
        XCTAssertEqual(UsbWriter.plan(UsbWriter.inspect(iso(folder, "ubuntu.iso", volume: "Ubuntu 24.04", hybrid: true))).mode, .flash)
        XCTAssertEqual(UsbWriter.inspect(iso(folder, "tools.iso", volume: "TOOLS", hybrid: false)).kind, "other")
        XCTAssertEqual(UsbWriter.inspect(iso(folder, "CPBA.iso", volume: "CPBA_A64FRE_EN-US", hybrid: false)).arch, "arm64")
        XCTAssertEqual(UsbWriter.plan(UsbWriterPlansTests.blank()).mode, .flash)
    }

    static func blank() -> UsbImageInfo { UsbImageInfo() }

    func testAutounattendMatchesWindows() {
        XCTAssertEqual(UsbWriter.autounattend([]), "")
        let xml = UsbWriter.autounattend(["skip_hardware", "skip_online"], arch: "arm64", account: "Ted <x>")
        XCTAssertTrue(xml.hasPrefix("<?xml"))
        XCTAssertTrue(xml.contains("BypassTPMCheck"))
        XCTAssertTrue(xml.contains("Skip the TPM check"))
        XCTAssertTrue(xml.contains("BypassNRO"))
        XCTAssertTrue(xml.contains("processorArchitecture=\"arm64\""))
        XCTAssertTrue(xml.contains("<Name>Ted x</Name>"))
        XCTAssertFalse(xml.contains("PreventDeviceEncryption"))
    }

    func testScripts() {
        let boot = UsbWriter.bootScript(image: "/Users/you/Win 11.iso", disk: "disk4", label: "win11", gpt: true,
                                        unattend: "<?xml it's?>", verify: true, log: "/tmp/l", stopFile: "/tmp/s")
        XCTAssertTrue(boot.contains("eraseDisk 'MS-DOS FAT32' 'WIN11' GPT /dev/disk4"))
        XCTAssertTrue(boot.contains("/dev/disk4s2"))
        XCTAssertTrue(boot.contains("'<?xml it'\\''s?>'"))
        XCTAssertTrue(boot.contains("split"))
        XCTAssertTrue(boot.contains("VERIFY-EXIT"))
        XCTAssertTrue(UsbWriter.bootScript(image: "/a.iso", disk: "disk4", label: "", gpt: false, unattend: "", verify: false,
                                           log: "/l", stopFile: "/s").contains("/dev/disk4s1"))
        let save = UsbWriter.saveScript(disk: "disk4", target: "/Users/you/d.img", owner: "501:20", log: "/l", stopFile: "/s")
        XCTAssertTrue(save.contains("if='/dev/rdisk4' of='/Users/you/d.img'"))
        XCTAssertTrue(save.contains("chown 501:20"))
        XCTAssertFalse(save.contains("unmountDisk"))
        let clone = UsbWriter.cloneScript(source: "disk4", target: "disk5", size: 9, verify: true, log: "/l", stopFile: "/s")
        XCTAssertTrue(clone.contains("unmountDisk force /dev/disk5"))
        XCTAssertTrue(clone.contains("cmp -n 9 '/dev/rdisk4' '/dev/rdisk5'"))
        let disk = WipeDisk(id: "disk4", mediaName: "Stick", size: 16_000_000_000, kind: .flashDrive, isInternal: false, isRemovable: true)
        XCTAssertTrue(UsbWriter.factoryScript(disk: disk, log: "/l").script.contains("eraseDisk"))
        XCTAssertEqual(UsbWriter.stageText("STAGE:format\nSTAGE:copy\n"), "Copying the image's files…")
        XCTAssertFalse(UsbWriter.bootOutcome("NEEDS-WIMLIB\nWRITE-EXIT:6\n", UsbWriter.readLog("WRITE-EXIT:6\n"), verify: true, adminError: "").ok)
        XCTAssertTrue(UsbWriter.bootOutcome("", UsbWriter.readLog("WRITE-EXIT:0\nVERIFY-EXIT:0\n"), verify: true, adminError: "").ok)
    }

    func testHistoryAndNames() {
        let folder = NSTemporaryDirectory() + "usbhist-" + UUID().uuidString
        defer { try? FileManager.default.removeItem(atPath: folder) }
        let path = folder + "/h.json"
        UsbWriter.record(UsbJob(when: 0, job: "Flash an Image", image: "a.iso", drive: "disk4", seconds: 75, result: "Done"), path: path)
        UsbWriter.record(UsbJob(when: 0, job: "Clone Drive", image: "=cmd", drive: "disk5", seconds: 5, result: "Done"), path: path)
        XCTAssertEqual(UsbWriter.history(path).count, 2)
        XCTAssertTrue(UsbWriter.historyCSV(UsbWriter.history(path)).contains("'=cmd"))
        XCTAssertEqual(UsbWriter.timeText(75), "1 min 15 s")
        UsbWriter.removeHistory([0], path: path)
        XCTAssertEqual(UsbWriter.history(path).map(\.job), ["Clone Drive"])
        UsbWriter.clearHistory(path: path)
        XCTAssertEqual(UsbWriter.history(path), [])
        let names = folder + "/n.json"
        for n in ["ONE", "TWO", "one"] { UsbWriter.rememberName(n, path: names) }
        XCTAssertEqual(UsbWriter.usedNames(names), ["one", "TWO"])
        XCTAssertTrue(UsbWriter.labelWarning("A very long drive name").contains("11 characters"))
        XCTAssertEqual(UsbWriter.labelWarning("USB"), "")
        XCTAssertEqual(UsbWriter.linuxDownloads.map(\.name), UsbWriter.linuxDownloads.map(\.name).sorted { $0.lowercased() < $1.lowercased() })
    }
}
