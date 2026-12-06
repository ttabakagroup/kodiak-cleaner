import Foundation

/// USB Writer (Ted, 2026-12-06; the Windows edition's USB Writer and the Linux edition's usb_writer.py): writes an ISO or
/// disk image onto an external drive or memory card, byte for byte, so a computer can start from it, then compares it with
/// the image. Only drives Drive Wiper's Entire Drive would allow (external, not the startup disk) can be picked. The write
/// runs as the administrator through one password prompt: unmount, dd to the raw disk, cmp, eject. Stop ends dd.
public enum UsbWriter {
    public static let imageTypes = ["iso", "img", "raw", "bin", "dmg"]

    public static func isImage(_ path: String) -> Bool {
        imageTypes.contains((path as NSString).pathExtension.lowercased())
    }

    /// The external disks, each with why it can't be written to (nil when it can).
    public static func candidates(_ disks: [WipeDisk]) -> [WipeDisk] {
        disks.filter { !$0.isInternal }
    }

    public static func refusal(_ disk: WipeDisk, imageSize: Int64) -> String? {
        if let reason = disk.reason { return reason }
        if imageSize > 0 && imageSize > disk.size { return "Too small for this image (\(DriveHealth.sizeText(imageSize)))." }
        return nil
    }

    /// The administrator script. Markers in the log: WRITE-EXIT:n, VERIFY-EXIT:n, STOPPED. dd's progress lines
    /// ("N bytes transferred …") go to the same log.
    public static func script(image: String, disk: String, size: Int64, verify: Bool, log: String, stopFile: String) -> String {
        precondition(WipeDisks.isWholeDisk(disk), "Not a whole disk: \(disk)")
        let q = DiskEraser.shellQuote
        let out = ">> \(q(log)) 2>&1"
        var lines = [
            "/usr/sbin/diskutil unmountDisk force /dev/\(disk) \(out) || { echo WRITE-EXIT:1 \(out); exit 1; }",
            "/bin/dd if=\(q(image)) of=/dev/r\(disk) bs=4m status=progress \(out) & pid=$!",
            "while kill -0 $pid 2>/dev/null; do if [ -e \(q(stopFile)) ]; then kill $pid; echo STOPPED \(out); fi; sleep 1; done",
            "wait $pid; code=$?; /bin/sync; echo WRITE-EXIT:$code \(out)",
            "[ -e \(q(stopFile)) ] && exit 1",
            "[ $code -ne 0 ] && exit $code",
        ]
        if verify {
            lines.append("/usr/bin/cmp -n \(size) \(q(image)) /dev/r\(disk) \(out); echo VERIFY-EXIT:$? \(out)")
        }
        lines.append("/usr/sbin/diskutil eject /dev/\(disk) \(out)")
        lines.append("exit 0")
        return lines.joined(separator: "\n")
    }

    public struct LogState: Equatable, Sendable {
        public var written: Int64 = 0
        public var writeExit: Int32?
        public var verifyExit: Int32?
        public var stopped = false
    }

    public static func readLog(_ text: String) -> LogState {
        var state = LogState()
        let bytes = try! NSRegularExpression(pattern: #"(\d+) bytes"#)
        // dd separates its progress lines with carriage returns.
        for raw in text.replacingOccurrences(of: "\r", with: "\n").split(separator: "\n") {
            let line = String(raw)
            if line.hasPrefix("WRITE-EXIT:") { state.writeExit = Int32(line.dropFirst(11)) }
            else if line.hasPrefix("VERIFY-EXIT:") { state.verifyExit = Int32(line.dropFirst(12)) }
            else if line == "STOPPED" { state.stopped = true }
            else if let m = bytes.firstMatch(in: line, range: NSRange(line.startIndex..., in: line)),
                    let r = Range(m.range(at: 1), in: line), let n = Int64(line[r]) {
                state.written = max(state.written, n)
            }
        }
        return state
    }

    /// What happened, in one sentence, and whether it worked.
    public static func outcome(_ state: LogState, verify: Bool, adminCode: Int32, adminError: String) -> (ok: Bool, message: String) {
        if state.writeExit == nil {
            if adminError == "Cancelled" { return (false, "The administrator password prompt was cancelled, so nothing was written.") }
            return (false, adminError.isEmpty ? "macOS didn't run the write as the administrator." : adminError)
        }
        if state.stopped { return (false, "Stopped. The drive holds part of the image; write it again or erase it with Drive Wiper.") }
        if state.writeExit != 0 { return (false, "The write failed (dd exit \(state.writeExit!)). The drive may be failing or was unplugged.") }
        if verify {
            if state.verifyExit == 0 { return (true, "Written and checked. The drive is ready and has been ejected.") }
            return (false, "Written, but it didn't read back the same. The drive may be failing.")
        }
        return (true, "Written. The drive is ready and has been ejected.")
    }
}
