import Foundation
#if canImport(Darwin)
import Darwin
#else
import Glibc
#endif

/// Network Test (Ted, 2026-12-15: "do a full network test before running the network repair"; the Windows edition's Core
/// Tools/NetworkTest.cs, Linux core/network_test.py): checks the connection step by step (adapter, address, router, DNS
/// server, website names, the internet, proxy) so Repair the Network says what was wrong and whether it was fixed. It pings
/// the router, the DNS server and two public addresses (Cloudflare 1.1.1.1, Google 8.8.8.8) and looks up the name macOS
/// itself uses for its connection check; nothing else is sent (PRIVACY.md). The same checks, titles and words on all three.
public enum NetworkTest {
    public enum State: String, Sendable { case passed, warning, failed, skipped }

    public struct Check: Equatable, Sendable {
        public let key, title: String
        public let state: State
        public let detail: String
        public var stateText: String {
            switch state {
            case .passed: return "Passed"
            case .warning: return "Worth a Look"
            case .failed: return "Failed"
            case .skipped: return "Skipped"
            }
        }
    }

    public static let lookupName = "captive.apple.com"
    public static let internetAddresses = ["1.1.1.1", "8.8.8.8"]
    public static let checks: [(key: String, title: String)] = [
        (key: "adapter", title: "Connected to a Network"),
        (key: "address", title: "Address from the Router"),
        (key: "router", title: "Router Answers"),
        (key: "dnsserver", title: "DNS Server Answers"),
        (key: "names", title: "Website Names Work"),
        (key: "internet", title: "Internet Reachable"),
        (key: "proxy", title: "No Proxy in the Way"),
    ]

    static func c(_ key: String, _ state: State, _ detail: String) -> Check {
        Check(key: key, title: checks.first { $0.key == key }?.title ?? key, state: state, detail: detail)
    }

    static func isV4(_ text: String) -> Bool {
        let parts = text.split(separator: ".", omittingEmptySubsequences: false)
        return parts.count == 4 && parts.allSatisfy { UInt8($0) != nil }
    }

    public static func isSelfAssigned(_ address: String) -> Bool { address.hasPrefix("169.254.") }

    /// Every check with the given probes (so tests need no network). ping: milliseconds or nil; lookup: addresses; proxy: "" for none.
    public static func run(_ adapters: [NetworkRepair.Adapter], ping: (String) -> Int?, lookup: (String) -> [String], proxy: String) -> [Check] {
        let up = adapters.filter { !$0.addresses.isEmpty }
        guard !up.isEmpty else {
            return [c("adapter", .failed, "No network adapter is connected: the cable is out, Wi-Fi is off or not joined, or Airplane Mode is on.")]
                + checks.dropFirst().map { c($0.key, .skipped, "Needs a connected network first.") }
        }
        var list = [c("adapter", .passed, up.map { "\($0.service) (\($0.kind))" }.joined(separator: ", "))]

        let v4 = up.flatMap(\.addresses).filter(isV4)
        let good = v4.filter { !isSelfAssigned($0) }
        if !good.isEmpty { list.append(c("address", .passed, good.joined(separator: ", "))) }
        else if let first = v4.first { list.append(c("address", .failed, "Only \(first), an address the Mac gives itself when the router doesn't answer. Get a New Address usually fixes it.")) }
        else { list.append(c("address", .failed, "No address at all. Get a New Address usually fixes it.")) }

        let routers = up.map(\.router).filter { !$0.isEmpty }
        if let gateway = routers.first(where: isV4) ?? routers.first {
            if let ms = ping(gateway) { list.append(c("router", .passed, "\(gateway) answered in \(ms) ms.")) }
            else { list.append(c("router", .failed, "\(gateway) didn't answer. Restart the router (unplug it for 30 seconds), then Repair the Network.")) }
        } else {
            list.append(c("router", .failed, "No router address. Get a New Address usually fixes it; if not, restart the router."))
        }

        let servers = up.flatMap(\.dns)
        if let dns = servers.first(where: isV4) ?? servers.first {
            if let ms = ping(dns) { list.append(c("dnsserver", .passed, "\(dns) answered in \(ms) ms.")) }
            else { list.append(c("dnsserver", .warning, "\(dns) didn't answer a ping. Many DNS servers don't, so this only matters if website names fail too.")) }
        } else {
            list.append(c("dnsserver", .failed, "No DNS server is set, so website names can't be looked up. Get a New Address usually fixes it."))
        }

        let found = lookup(lookupName)
        let namesOK = !found.isEmpty
        list.append(namesOK ? c("names", .passed, "\(lookupName) is \(found[0]).")
                    : c("names", .failed, "Website names can't be looked up. Clear the DNS Cache and Get a New Address usually fix it."))

        var answered: (String, Int)?
        for address in internetAddresses { if let ms = ping(address) { answered = (address, ms); break } }
        if let (address, ms) = answered { list.append(c("internet", .passed, "\(address) answered in \(ms) ms.")) }
        else if namesOK { list.append(c("internet", .warning, "Public addresses didn't answer a ping, but website names work, so the network may just block pings.")) }
        else { list.append(c("internet", .failed, "Nothing past the router answers. The internet provider or the router may be down: restart the router, or call the provider if it stays down.")) }

        list.append(proxy.isEmpty ? c("proxy", .passed, "No proxy is set for this account.")
                    : c("proxy", .warning, "Web traffic goes through \(proxy). If you didn't set it up, Clear the Proxy (Advanced) removes it."))
        return list
    }

    public static func allPassed(_ checks: [Check]) -> Bool { checks.allSatisfy { $0.state == .passed || $0.state == .warning } }

    /// One sentence: what's wrong (the first check that failed) and whether Repair the Network can help.
    public static func verdict(_ checks: [Check]) -> String {
        guard let failed = checks.first(where: { $0.state == .failed }) else {
            return checks.contains { $0.state == .warning } ? "The network works. One thing is worth a look; see the test."
                                                             : "The network works: every check passed."
        }
        switch failed.key {
        case "adapter": return "Not connected to any network. Plug in the cable or join a Wi-Fi network first; a repair can't fix that."
        case "address", "router": return "The router isn't giving this computer a working connection. Repair the Network gets a new address; if it still fails, restart the router."
        case "dnsserver", "names": return "Connected, but website names don't work. Repair the Network fixes this most of the time."
        case "internet": return "This computer reaches the router but nothing past it. The router or internet provider may be down; restart the router."
        default: return failed.detail
        }
    }

    /// "Fixed: Website Names Work." from a test before and after a repair ("" when nothing changed).
    public static func compare(_ before: [Check], _ after: [Check]) -> String {
        let fixed = before.filter { b in b.state == .failed && after.contains { $0.key == b.key && $0.state != .failed } }.map(\.title)
        let still = after.filter { $0.state == .failed }.map(\.title)
        var parts: [String] = []
        if !fixed.isEmpty { parts.append("Fixed: " + fixed.joined(separator: ", ") + ".") }
        if !still.isEmpty { parts.append("Still failing: " + still.joined(separator: ", ") + ".") }
        return parts.joined(separator: " ")
    }

    /// The sentence after a repair: what the second test shows.
    public static func afterRepair(_ before: [Check], _ after: [Check]) -> String {
        let change = compare(before, after)
        if allPassed(after) { return change.isEmpty ? "The test passes." : change + " The test passes now." }
        return change.isEmpty ? "The test still finds the same problem." : change
    }

    /// `ping` output -> milliseconds ("time=12.4 ms" -> 12).
    public static func parsePingTime(_ text: String) -> Int? {
        guard let r = text.range(of: "time=") ?? text.range(of: "time<") else { return nil }
        let number = text[r.upperBound...].prefix { $0.isNumber || $0 == "." }
        return Double(number).map { Int($0.rounded()) }
    }

    /// `scutil --proxy` -> the proxy in use ("" for none).
    public static func parseProxy(_ text: String) -> String {
        var values: [String: String] = [:]
        for line in text.split(separator: "\n") {
            let parts = line.split(separator: ":", maxSplits: 1).map { $0.trimmingCharacters(in: .whitespaces) }
            if parts.count == 2 { values[parts[0]] = parts[1] }
        }
        if values["ProxyAutoConfigEnable"] == "1" { return "the set-up script " + (values["ProxyAutoConfigURLString"] ?? "") }
        for kind in ["HTTPS", "HTTP", "SOCKS"] where values["\(kind)Enable"] == "1" {
            let host = values["\(kind)Proxy"] ?? ""
            return host.isEmpty ? "a proxy" : host + (values["\(kind)Port"].map { ":" + $0 } ?? "")
        }
        return ""
    }

    // The real probes: one ping (2 s), the system's own name lookup and this Mac's proxy settings.

    public static func ping(_ address: String) -> Int? {
        let r = Run.program("/sbin/ping", ["-c", "1", "-t", "2", "-n", address], timeout: 5)
        return r.code == 0 ? (parsePingTime(r.output) ?? 0) : nil
    }

    public static func lookup(_ name: String) -> [String] {
        var hints = addrinfo()
        hints.ai_family = AF_UNSPEC
        #if canImport(Darwin)
        hints.ai_socktype = SOCK_STREAM
        #else
        hints.ai_socktype = Int32(SOCK_STREAM.rawValue)
        #endif
        var result: UnsafeMutablePointer<addrinfo>?
        guard getaddrinfo(name, nil, &hints, &result) == 0, let first = result else { return [] }
        defer { freeaddrinfo(first) }
        var found: [String] = []
        var item: UnsafeMutablePointer<addrinfo>? = first
        while let info = item {
            var host = [CChar](repeating: 0, count: Int(NI_MAXHOST))
            if getnameinfo(info.pointee.ai_addr, info.pointee.ai_addrlen, &host, socklen_t(host.count), nil, 0, NI_NUMERICHOST) == 0 {
                let text = String(cString: host)
                if !found.contains(text) { found.append(text) }
            }
            item = info.pointee.ai_next
        }
        return found
    }

    public static func userProxy() -> String { parseProxy(Run.program("/usr/sbin/scutil", ["--proxy"]).output) }

    /// The whole test on this Mac.
    public static func runHere() -> [Check] {
        run(NetworkRepair.adapters(), ping: ping, lookup: lookup, proxy: userProxy())
    }
}
