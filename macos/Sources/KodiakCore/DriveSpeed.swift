import Foundation
#if canImport(Darwin)
import Darwin
#else
import Glibc
#endif

/// Drive Speed Test (the Windows edition's Drive Health Speed Test, audit 2026-12-16): writes one test file of random bytes into a
/// drive's free space past the cache (F_NOCACHE), reads it back, times 4 KB reads at random places for 3 seconds, then deletes the
/// file. Nothing else on the drive is touched.
public enum DriveSpeed {
    public struct Result: Equatable {
        public var write: Double
        public var read: Double
        public var random: Double
        public var bytes: Int64
        public init(write: Double, read: Double, random: Double, bytes: Int64) {
            self.write = write; self.read = read; self.random = random; self.bytes = bytes
        }
    }

    public struct Stopped: Error {}

    public static let fileName = "Kodiak Cleaner Speed Test.tmp"
    static let chunk = 4 << 20
    static let small = 4096
    public static let randomSeconds = 3.0

    /// 1 GB, or a quarter of the free space when that's less; 0 when the drive is too full (under 256 MB free).
    public static func size(forFree free: Int64) -> Int64 {
        var size = min(Int64(1) << 30, free / 4)
        size -= size % Int64(chunk)
        return size < Int64(64 << 20) ? 0 : size
    }

    public static func rate(_ mbps: Double) -> String {
        if mbps <= 0 { return "–" }
        return mbps >= 100 ? "\(Int(mbps.rounded())) MB/s" : String(format: "%.1f MB/s", mbps)
    }

    public static func verdict(_ r: Result) -> String {
        let like = r.read >= 1500 ? "a fast SSD" : r.read >= 700 ? "an SSD" : r.read >= 300 ? "a SATA SSD"
            : r.read >= 80 ? "a hard drive or a fast USB drive" : r.read >= 25 ? "a USB 2 stick or a slow card" : "a very slow drive"
        let extra = r.random >= 20 ? " Small random reads are quick, so macOS and apps start fast from it."
            : (r.random > 0 && r.random < 2) ? " Small random reads are slow, which is normal for a hard drive and makes starting macOS and apps from it slow."
            : ""
        return "Read \(rate(r.read)), write \(rate(r.write)): typical of \(like).\(extra)"
    }

    public static func reportLines(drive: String, folder: String, _ r: Result) -> [String] {
        ["Drive: \(drive)", "Test file in: \(folder)", "Test file size: \(DriveHealth.sizeText(r.bytes))",
         "Sequential write: \(rate(r.write))", "Sequential read: \(rate(r.read))", "Random 4 KB reads: \(rate(r.random))", "", verdict(r)]
    }

    /// "disk3" from "/dev/disk3s1s1" or "disk3s1".
    public static func wholeDisk(_ device: String) -> String {
        var name = device.hasPrefix("/dev/") ? String(device.dropFirst(5)) : device
        if name.hasPrefix("r") { name.removeFirst() }
        guard name.hasPrefix("disk") else { return name }
        let rest = name.dropFirst(4)
        let digits = rest.prefix { $0.isNumber }
        return "disk" + digits
    }

    /// A folder on the drive `device` (/dev/diskN) you can write to: your home folder when the startup volume lives there, else
    /// the first writable volume on it. APFS volumes are traced to their physical disk through diskutil. nil when there's none.
    public static func place(for device: String) -> String? {
        #if canImport(Darwin)
        let target = wholeDisk(device)
        var mounts: UnsafeMutablePointer<statfs>?
        let count = getmntinfo(&mounts, MNT_NOWAIT)
        guard count > 0, let mounts else { return nil }
        var points: [String] = []
        var stores: [String: [String]] = [:]
        for i in 0..<Int(count) {
            var m = mounts[i]
            let from = withUnsafePointer(to: &m.f_mntfromname) { String(cString: UnsafeRawPointer($0).assumingMemoryBound(to: CChar.self)) }
            let on = withUnsafePointer(to: &m.f_mntonname) { String(cString: UnsafeRawPointer($0).assumingMemoryBound(to: CChar.self)) }
            guard from.hasPrefix("/dev/disk") else { continue }
            let disk = wholeDisk(from)
            if stores[disk] == nil { stores[disk] = physicalStores(disk) }
            if disk == target || stores[disk]!.contains(target) { points.append(on) }
        }
        if points.contains("/") || points.contains("/System/Volumes/Data") { return Paths.home }
        return points.sorted { $0.count < $1.count }.first { FileManager.default.isWritableFile(atPath: $0) }
        #else
        return nil
        #endif
    }

    /// The physical disks an APFS container sits on ("disk0"), from diskutil; [] for anything else.
    static func physicalStores(_ disk: String) -> [String] {
        let out = Run.program("/usr/sbin/diskutil", ["info", "-plist", disk]).output
        guard let data = out.data(using: .utf8),
              let plist = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any],
              let list = plist["APFSPhysicalStores"] as? [[String: Any]] else { return [] }
        return list.compactMap { ($0["APFSPhysicalStore"] as? String).map(wholeDisk) }
    }

    /// Runs the test with a `size`-byte file (a multiple of 4 MB) in `folder`. The file is always deleted.
    public static func run(folder: String, size: Int64, progress: ((String, Double) -> Void)? = nil,
                           stop: (() -> Bool)? = nil) throws -> Result {
        precondition(size >= Int64(chunk) && size % Int64(chunk) == 0)
        let path = (folder as NSString).appendingPathComponent(fileName)
        var raw: UnsafeMutableRawPointer?
        guard posix_memalign(&raw, small, chunk) == 0, let buffer = raw else { throw POSIXError(.ENOMEM) }
        defer { free(buffer); unlink(path) }
        let bytes = buffer.bindMemory(to: UInt8.self, capacity: chunk)
        for i in 0..<chunk { bytes[i] = UInt8.random(in: 0...255) }   // random, so compression can't flatter the drive

        func check() throws { if stop?() == true { throw Stopped() } }
        func open(_ flags: Int32) throws -> Int32 {
            let fd = Foundation.open(path, flags, 0o600)
            if fd < 0 { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
            #if canImport(Darwin)
            _ = fcntl(fd, F_NOCACHE, 1)
            #endif
            return fd
        }

        var fd = try open(O_WRONLY | O_CREAT | O_TRUNC)
        var start = Date()
        var at: Int64 = 0
        do {
            while at < size {
                try check()
                if pwrite(fd, buffer, chunk, off_t(at)) != chunk { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
                at += Int64(chunk)
                progress?("Writing", Double(at) / Double(size))
            }
            #if canImport(Darwin)
            _ = fcntl(fd, F_FULLFSYNC)
            #else
            fsync(fd)
            #endif
        } catch { close(fd); throw error }
        close(fd)
        let write = mb(size, Date().timeIntervalSince(start))

        fd = try open(O_RDONLY)
        start = Date()
        at = 0
        do {
            while at < size {
                try check()
                _ = pread(fd, buffer, chunk, off_t(at))
                at += Int64(chunk)
                progress?("Reading", Double(at) / Double(size))
            }
        } catch { close(fd); throw error }
        close(fd)
        let read = mb(size, Date().timeIntervalSince(start))

        fd = try open(O_RDONLY)
        let blocks = size / Int64(small)
        var reads: Int64 = 0
        start = Date()
        do {
            while Date().timeIntervalSince(start) < randomSeconds {
                try check()
                _ = pread(fd, buffer, small, off_t(Int64.random(in: 0..<blocks) * Int64(small)))
                reads += 1
                if reads % 64 == 0 { progress?("Random Reads", Date().timeIntervalSince(start) / randomSeconds) }
            }
        } catch { close(fd); throw error }
        close(fd)
        let random = mb(reads * Int64(small), Date().timeIntervalSince(start))
        return Result(write: write, read: read, random: random, bytes: size)
    }

    static func mb(_ n: Int64, _ seconds: Double) -> Double { seconds <= 0 ? 0 : Double(n) / 1048576 / seconds }
}
