import Foundation

/// Network Repair (Ted, 2026-12-15; the Windows edition's Core Tools/NetworkRepair.cs, Linux core/network_repair.py): one
/// click runs macOS's own network fixes after saving the settings they touch: clear the DNS cache (dscacheutil and
/// mDNSResponder), get a new address (ipconfig set <port> DHCP) and turn Wi-Fi off and on. Advanced adds Clear the Proxy
/// (networksetup's web proxies off for every service). The administrator steps share one password prompt.
public enum NetworkRepair {
    public struct Step: Sendable { public let key, title, explain: String }
    public static let steps: [Step] = [
        Step(key: "dns", title: "Clear the DNS Cache", explain: "Forgets every saved web address lookup, so sites that moved are found again (dscacheutil and mDNSResponder)."),
        Step(key: "renew", title: "Get a New Address", explain: "Asks the router for a fresh address on each connected port (ipconfig set DHCP)."),
        Step(key: "restart", title: "Restart Wi-Fi", explain: "Turns Wi-Fi off and on again, the same as switching it off in the menu bar and back on."),
        Step(key: "proxy", title: "Clear the Proxy", explain: "Turns off web proxies for every network service, for when a program left one behind that no longer works."),
    ]
    public static let recommended = ["dns", "renew", "restart"]
    public static func title(_ key: String) -> String { steps.first { $0.key == key }?.title ?? key }

    public static func plan(_ keys: Set<String>) -> [String] { steps.map(\.key).filter { keys.contains($0) } }

    /// "Default", "All", "Custom", or "None" when nothing is ticked: the set the Repair button runs (Windows 0.9.77, Ted 2026-12-16).
    public static func setName(_ keys: Set<String>) -> String {
        TickedSet.name(plan(keys), all: steps.map(\.key), recommended: recommended)
    }

    /// The Repair button's help: the set in words, then exactly what will run.
    public static func setTip(_ keys: Set<String>) -> String {
        TickedSet.tip(setName(keys), before: "Tests the network", titles: plan(keys).map(title))
    }

    /// The ticks to start with: the saved ones when any is still a step, else the recommended steps.
    public static func startTicks(_ saved: [String]?) -> Set<String> {
        let known = Set(saved ?? []).intersection(steps.map(\.key))
        return known.isEmpty ? Set(recommended) : known
    }

    public struct Adapter: Equatable, Sendable {
        public var service: String
        public var port: String
        public var kind: String
        public var status: String
        public var addresses: [String]
        public var router: String
        public var dns: [String]
    }

    /// `networksetup -listnetworkserviceorder` -> [(service, port)].
    public static func parseServiceOrder(_ text: String) -> [(String, String)] {
        var found: [(String, String)] = []
        var service = ""
        for line in text.split(separator: "\n").map(String.init) {
            if line.hasPrefix("("), let close = line.firstIndex(of: ")"), !line.hasPrefix("(Hardware") {
                service = line[line.index(after: close)...].trimmingCharacters(in: .whitespaces)
                if service.hasPrefix("*") { service = "" }   // turned off
            } else if line.hasPrefix("(Hardware Port"), let r = line.range(of: "Device: ") {
                let port = String(line[r.upperBound...]).replacingOccurrences(of: ")", with: "").trimmingCharacters(in: .whitespaces)
                if !service.isEmpty && !port.isEmpty { found.append((service, port)) }
                service = ""
            }
        }
        return found
    }

    /// `networksetup -getinfo SERVICE` -> (addresses, router).
    public static func parseInfo(_ text: String) -> ([String], String) {
        var addresses: [String] = [], router = ""
        for line in text.split(separator: "\n").map(String.init) {
            let parts = line.split(separator: ":", maxSplits: 1).map { $0.trimmingCharacters(in: .whitespaces) }
            guard parts.count == 2, !parts[1].isEmpty, parts[1] != "none" else { continue }
            if parts[0] == "IP address" || parts[0] == "IPv6 IP address" { addresses.append(parts[1]) }
            if parts[0] == "Router" && router.isEmpty { router = parts[1] }
        }
        return (addresses, router)
    }

    /// `scutil --dns` -> the resolver's nameservers (first resolver only, A to Z kept in order).
    public static func parseDNS(_ text: String) -> [String] {
        var found: [String] = []
        for line in text.split(separator: "\n") where line.contains("nameserver[") {
            if let v = line.split(separator: ":", maxSplits: 1).last?.trimmingCharacters(in: .whitespaces), !found.contains(v) { found.append(v) }
        }
        return found
    }

    static func kind(_ service: String) -> String {
        let s = service.lowercased()
        if s.contains("wi-fi") || s.contains("airport") { return "Wi-Fi" }
        if s.contains("ethernet") || s.contains("lan") || s.contains("thunderbolt") { return "Wired" }
        if s.contains("vpn") { return "VPN" }
        if s.contains("bluetooth") { return "Bluetooth" }
        if s.contains("iphone") { return "iPhone" }
        return "Other"
    }

    public static func adapters() -> [Adapter] {
        let order = parseServiceOrder(Run.program("/usr/sbin/networksetup", ["-listnetworkserviceorder"]).output)
        let dns = parseDNS(Run.program("/usr/sbin/scutil", ["--dns"]).output)
        return order.map { service, port in
            let (addresses, router) = parseInfo(Run.program("/usr/sbin/networksetup", ["-getinfo", service]).output)
            let up = !addresses.filter { !$0.hasPrefix("169.254.") }.isEmpty
            return Adapter(service: service, port: port, kind: kind(service), status: up ? "Connected" : "Not Connected",
                           addresses: addresses, router: router, dns: up ? dns : [])
        }
    }

    public static func summary(_ found: [Adapter]) -> String {
        if found.isEmpty { return "No network services were found." }
        let up = found.filter { $0.status == "Connected" }
        guard let best = up.first(where: { !$0.router.isEmpty }) ?? up.first else {
            return "Not connected: no network service has an address. Check the cable or Wi-Fi, then Repair the Network."
        }
        let router = best.router.isEmpty ? " with no router (no way out to the internet)" : " through router \(best.router)"
        return "Connected on \(best.service) as \(best.addresses.first ?? "")\(router)."
    }

    public static var backupsFolder: String { Paths.backups + "/Network Repair" }

    /// Saves what the steps touch (services, addresses, DNS, proxies) to one text file. Returns its path; throws when it can't.
    public static func backUp(folder: String? = nil, now: Date = Date(),
                              run: (String, [String]) -> String = { Run.program($0, $1).output }) throws -> String {
        let folder = folder ?? backupsFolder
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        var parts: [String] = []
        for (title, tool, args) in [("Services", "/usr/sbin/networksetup", ["-listnetworkserviceorder"]),
                                    ("Addresses", "/sbin/ifconfig", [String]()),
                                    ("DNS", "/usr/sbin/scutil", ["--dns"]),
                                    ("Proxies", "/usr/sbin/scutil", ["--proxy"])] {
            parts.append("== \(title) (\(([tool] + args).joined(separator: " ")))\n\(run(tool, args).trimmingCharacters(in: .whitespacesAndNewlines))\n")
        }
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd HHmmss"
        let path = folder + "/" + f.string(from: now) + ".txt"
        try ("Network settings before Network Repair (Kodiak Cleaner)\n\n" + parts.joined(separator: "\n")).write(toFile: path, atomically: true, encoding: .utf8)
        return path
    }

    static func quote(_ s: String) -> String { "'" + s.replacingOccurrences(of: "'", with: "'\\''") + "'" }

    /// The administrator script for the steps that need it (dns, renew), with every word single-quoted.
    public static func adminScript(_ keys: [String], ports: [String]) -> String {
        var lines: [String] = []
        if keys.contains("dns") { lines += ["/usr/bin/dscacheutil -flushcache", "/usr/bin/killall -HUP mDNSResponder"] }
        if keys.contains("renew") {
            for port in ports where port.range(of: "^[a-z]+[0-9]+$", options: .regularExpression) != nil {
                lines.append("/usr/sbin/ipconfig set \(quote(port)) DHCP")
            }
        }
        return lines.joined(separator: "; ")
    }

    /// Runs the steps (the administrator ones in one prompt). Returns [(key, ok, message)].
    public static func run(_ keys: [String], found: [Adapter]) -> [(String, Bool, String)] {
        var results: [(String, Bool, String)] = []
        let admin = keys.filter { $0 == "dns" || $0 == "renew" }
        if !admin.isEmpty {
            let ports = found.filter { $0.status == "Connected" }.map(\.port)
            let script = adminScript(admin, ports: ports)
            let r = Run.program("/usr/bin/osascript", ["-e", DiskEraser.appleScript(script)], timeout: 120)
            for key in admin {
                if r.code == 0 { results.append((key, true, key == "dns" ? "DNS cache cleared." : "Got a new address.")) }
                else { results.append((key, false, r.error.contains("-128") ? "The administrator password wasn't given." : (r.error.isEmpty ? "It didn't work." : r.error))) }
            }
        }
        for key in keys where key == "restart" || key == "proxy" {
            if key == "restart" {
                guard let wifi = found.first(where: { $0.kind == "Wi-Fi" }) else { results.append((key, false, "This Mac has no Wi-Fi to restart.")); continue }
                let off = Run.program("/usr/sbin/networksetup", ["-setairportpower", wifi.port, "off"])
                Thread.sleep(forTimeInterval: 3)
                let on = Run.program("/usr/sbin/networksetup", ["-setairportpower", wifi.port, "on"])
                results.append((key, off.code == 0 && on.code == 0, on.code == 0 ? "Wi-Fi restarted." : "Wi-Fi didn't turn back on."))
            } else {
                var failed = 0
                for adapter in found {
                    for flag in ["-setwebproxystate", "-setsecurewebproxystate", "-setautoproxystate"] {
                        if Run.program("/usr/sbin/networksetup", [flag, adapter.service, "off"]).code != 0 { failed += 1 }
                    }
                }
                results.append((key, failed == 0, failed == 0 ? "Proxies turned off." : "Some proxies couldn't be changed (macOS may ask for your password in System Settings)."))
            }
        }
        let order = plan(Set(keys))
        return results.sorted { (order.firstIndex(of: $0.0) ?? 9) < (order.firstIndex(of: $1.0) ?? 9) }
    }

    public static func resultText(_ results: [(String, Bool, String)]) -> String {
        if results.isEmpty { return "Nothing was run." }
        let failed = results.filter { !$0.1 }.map { title($0.0) }
        if failed.isEmpty { return "Done: \(results.map { title($0.0) }.joined(separator: ", ")). Try the site or program again." }
        return "Finished, but \(failed.joined(separator: ", ")) didn't work. See each step for why."
    }
}
