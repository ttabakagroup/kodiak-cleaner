using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace KodiakCleaner.Core.Tools;

/// <summary>How one Network Test check went.</summary>
public enum NetworkCheckState { Passed, Warning, Failed, Skipped }

/// <summary>One check of the Network Test, in plain words.</summary>
public sealed record NetworkCheck(string Key, string Title, NetworkCheckState State, string Detail)
{
    public string StateText => State switch
    {
        NetworkCheckState.Passed => "Passed",
        NetworkCheckState.Warning => "Worth a Look",
        NetworkCheckState.Failed => "Failed",
        _ => "Skipped",
    };
}

/// <summary>
/// Network Test (Ted, 2026-12-15: "do a full network test before running the network repair"): checks the connection step by step
/// (adapter, address, router, DNS server, website names, the internet, proxy) so Repair the Network says what was wrong and whether it
/// was fixed. It pings the router, the DNS server and two public addresses (Cloudflare 1.1.1.1, Google 8.8.8.8) and looks up the name
/// Windows itself uses for its connection check; nothing else is sent (PRIVACY.md, When Kodiak Cleaner Goes Online).
/// The same checks, titles and words as Linux core/network_test.py and Mac NetworkTest.swift.
/// </summary>
public static class NetworkTest
{
    /// <summary>The name looked up: Windows' own connection check host, which Windows contacts by itself anyway.</summary>
    public const string LookupName = "www.msftconnecttest.com";
    public static readonly IReadOnlyList<string> InternetAddresses = ["1.1.1.1", "8.8.8.8"];

    public static readonly IReadOnlyList<(string Key, string Title)> Checks =
    [
        ("adapter", "Connected to a Network"),
        ("address", "Address from the Router"),
        ("router", "Router Answers"),
        ("dnsserver", "DNS Server Answers"),
        ("names", "Website Names Work"),
        ("internet", "Internet Reachable"),
        ("proxy", "No Proxy in the Way"),
    ];

    private static string Title(string key) => Checks.First(c => c.Key == key).Title;
    private static NetworkCheck C(string key, NetworkCheckState state, string detail) => new(key, Title(key), state, detail);

    /// <summary>True for an address a network gives itself when no router answered (169.254.x.x).</summary>
    public static bool IsSelfAssigned(string address) => address.StartsWith("169.254.", StringComparison.Ordinal);

    /// <summary>Runs every check with the given probes (so tests need no network).</summary>
    /// <param name="ping">Milliseconds for a reply from the address, or null when none came.</param>
    /// <param name="lookup">The addresses a name resolves to (empty when it doesn't).</param>
    /// <param name="proxy">The proxy this account uses, or "" for none.</param>
    public static List<NetworkCheck> Run(IReadOnlyList<NetworkAdapterInfo> adapters, Func<string, long?> ping, Func<string, IReadOnlyList<string>> lookup, string proxy)
    {
        var list = new List<NetworkCheck>();
        var up = adapters.Where(a => a.IsUp).ToList();
        if (up.Count == 0)
        {
            list.Add(C("adapter", NetworkCheckState.Failed, "No network adapter is connected: the cable is out, Wi-Fi is off or not joined, or Airplane Mode is on."));
            list.AddRange(Checks.Skip(1).Select(c => new NetworkCheck(c.Key, c.Title, NetworkCheckState.Skipped, "Needs a connected network first.")));
            return list;
        }
        list.Add(C("adapter", NetworkCheckState.Passed, string.Join(", ", up.Select(a => $"{a.Name} ({a.Kind})"))));

        var v4 = up.SelectMany(a => Split(a.Addresses)).Where(a => IPAddress.TryParse(a, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork).ToList();
        var good = v4.Where(a => !IsSelfAssigned(a)).ToList();
        list.Add(good.Count > 0 ? C("address", NetworkCheckState.Passed, string.Join(", ", good))
            : v4.Count > 0 ? C("address", NetworkCheckState.Failed, $"Only {v4[0]}, an address Windows gives itself when the router doesn't answer. Get a New Address usually fixes it.")
            : C("address", NetworkCheckState.Failed, "No address at all. Get a New Address usually fixes it."));

        var gateway = up.SelectMany(a => Split(a.Gateway)).FirstOrDefault(g => IPAddress.TryParse(g, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
                      ?? up.SelectMany(a => Split(a.Gateway)).FirstOrDefault();
        if (gateway is null) list.Add(C("router", NetworkCheckState.Failed, "No router address. Get a New Address usually fixes it; if not, restart the router."));
        else list.Add(ping(gateway) is { } ms ? C("router", NetworkCheckState.Passed, $"{gateway} answered in {ms} ms.")
            : C("router", NetworkCheckState.Failed, $"{gateway} didn't answer. Restart the router (unplug it for 30 seconds), then Repair the Network."));

        var dns = up.SelectMany(a => Split(a.DnsServers)).FirstOrDefault(d => IPAddress.TryParse(d, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
                  ?? up.SelectMany(a => Split(a.DnsServers)).FirstOrDefault();
        if (dns is null) list.Add(C("dnsserver", NetworkCheckState.Failed, "No DNS server is set, so website names can't be looked up. Get a New Address and Reset TCP/IP fix it."));
        else list.Add(ping(dns) is { } ms ? C("dnsserver", NetworkCheckState.Passed, $"{dns} answered in {ms} ms.")
            : C("dnsserver", NetworkCheckState.Warning, $"{dns} didn't answer a ping. Many DNS servers don't, so this only matters if website names fail too."));

        var found = lookup(LookupName);
        var namesOk = found.Count > 0;
        list.Add(namesOk ? C("names", NetworkCheckState.Passed, $"{LookupName} is {found[0]}.")
            : C("names", NetworkCheckState.Failed, "Website names can't be looked up. Clear the DNS Cache and Reset TCP/IP usually fix it."));

        var answered = InternetAddresses.Select(a => (a, ping(a))).FirstOrDefault(p => p.Item2 is not null);
        list.Add(answered.a is not null ? C("internet", NetworkCheckState.Passed, $"{answered.a} answered in {answered.Item2} ms.")
            : namesOk ? C("internet", NetworkCheckState.Warning, "Public addresses didn't answer a ping, but website names work, so the network may just block pings.")
            : C("internet", NetworkCheckState.Failed, "Nothing past the router answers. The internet provider or the router may be down: restart the router, or call the provider if it stays down."));

        list.Add(proxy.Length == 0 ? C("proxy", NetworkCheckState.Passed, "No proxy is set for this account.")
            : C("proxy", NetworkCheckState.Warning, $"Web traffic goes through {proxy}. If you didn't set it up, Turn Off Proxy Settings (Advanced) removes it."));
        return list;
    }

    private static IEnumerable<string> Split(string text) => text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool AllPassed(IEnumerable<NetworkCheck> checks) => checks.All(c => c.State is NetworkCheckState.Passed or NetworkCheckState.Warning);

    /// <summary>One sentence: what's wrong (the first check that failed) and whether Repair the Network can help.</summary>
    public static string Verdict(IReadOnlyList<NetworkCheck> checks)
    {
        var failed = checks.FirstOrDefault(c => c.State == NetworkCheckState.Failed);
        if (failed is null)
            return checks.Any(c => c.State == NetworkCheckState.Warning)
                ? "The network works. One thing is worth a look; see the test."
                : "The network works: every check passed.";
        return failed.Key switch
        {
            "adapter" => "Not connected to any network. Plug in the cable or join a Wi-Fi network first; a repair can't fix that.",
            "address" or "router" => "The router isn't giving this computer a working connection. Repair the Network gets a new address; if it still fails, restart the router.",
            "dnsserver" or "names" => "Connected, but website names don't work. Repair the Network fixes this most of the time.",
            "internet" => "This computer reaches the router but nothing past it. The router or internet provider may be down; restart the router.",
            _ => failed.Detail,
        };
    }

    /// <summary>"Fixed: Website Names Work." from a test before and after a repair ("" when nothing changed).</summary>
    public static string Compare(IReadOnlyList<NetworkCheck> before, IReadOnlyList<NetworkCheck> after)
    {
        bool Bad(NetworkCheck c) => c.State == NetworkCheckState.Failed;
        var fixedNow = before.Where(Bad).Where(b => after.FirstOrDefault(a => a.Key == b.Key) is { } a && !Bad(a)).Select(b => b.Title).ToList();
        var still = after.Where(Bad).Select(a => a.Title).ToList();
        var parts = new List<string>();
        if (fixedNow.Count > 0) parts.Add("Fixed: " + string.Join(", ", fixedNow) + ".");
        if (still.Count > 0) parts.Add("Still failing: " + string.Join(", ", still) + ".");
        return string.Join(" ", parts);
    }

    /// <summary>The sentence after a repair: what the second test shows, and that a restart may finish the rest.</summary>
    public static string AfterRepair(IReadOnlyList<NetworkCheck> before, IReadOnlyList<NetworkCheck> after, bool restartNeeded)
    {
        var change = Compare(before, after);
        if (AllPassed(after)) return change.Length > 0 ? change + " The test passes now." : "The test passes.";
        var rest = restartNeeded ? " Some fixes only take effect after a restart, so restart the PC, then Test the Network again." : "";
        return (change.Length > 0 ? change : "The test still finds the same problem.") + rest;
    }

    /// <summary>A test's part of a report: a heading, the verdict, then one line per check.</summary>
    public static List<string> ReportLines(string heading, IReadOnlyList<NetworkCheck> checks)
    {
        var lines = new List<string> { heading, Verdict(checks) };
        lines.AddRange(checks.Select(c => $"  {c.Title}: {c.StateText}. {c.Detail}"));
        lines.Add("");
        return lines;
    }

    /// <summary>The adapters' part of a report.</summary>
    public static List<string> AdapterLines(IEnumerable<NetworkAdapterInfo> adapters)
    {
        var lines = new List<string> { "Network Adapters" };
        foreach (var a in adapters)
            lines.Add($"  {a.Name} ({a.Kind}, {a.Status})" + (a.Addresses.Length > 0 ? $": {a.Addresses}" : "") +
                      (a.Gateway.Length > 0 ? $"; router {a.Gateway}" : "") + (a.DnsServers.Length > 0 ? $"; DNS {a.DnsServers}" : ""));
        lines.Add("");
        return lines;
    }

    // The real probes: one ping (2 s) and Windows' own name lookup.

    public static long? Ping(string address)
    {
        try
        {
            using var p = new Ping();
            var reply = p.Send(address, 2000);
            return reply.Status == IPStatus.Success ? reply.RoundtripTime : null;
        }
        catch (Exception e) when (e is PingException or InvalidOperationException or ArgumentException or SocketException) { return null; }
    }

    /// <summary>Runs the whole test on this PC: adapters, pings, one name lookup and this account's proxy.</summary>
    public static List<NetworkCheck> RunHere() => Run(NetworkRepair.Adapters(), Ping, Lookup, UserProxy());

    /// <summary>This account's proxy from Internet Options ("" when it's off), a set-up script counting as one.</summary>
    public static string UserProxy()
    {
        if (!OperatingSystem.IsWindows()) return "";
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
            if (key is null) return "";
            if (key.GetValue("AutoConfigURL") is string script && script.Trim().Length > 0) return "the set-up script " + script.Trim();
            return key.GetValue("ProxyEnable") is int on && on != 0 && key.GetValue("ProxyServer") is string server && server.Trim().Length > 0 ? server.Trim() : "";
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return ""; }
    }

    public static IReadOnlyList<string> Lookup(string name)
    {
        try { return Dns.GetHostAddresses(name).Select(a => a.ToString()).ToList(); }
        catch (Exception e) when (e is SocketException or ArgumentException) { return []; }
    }
}
