using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// One step of Network Repair (Ted, 2026-12-15): what it does, in plain words, and the Windows tools from System32 it runs. Steps run in
/// the order of <see cref="NetworkRepair.Steps"/> (a stated priority, lightest first), never A to Z.
/// </summary>
/// <param name="Key">Stable name, also the command line's /steps: word.</param>
/// <param name="Commands">Each command: the System32 program and its arguments.</param>
/// <param name="Recommended">Ticked out of the box: Repair the Network runs these.</param>
/// <param name="Restart">Windows only finishes it after a restart.</param>
/// <param name="Caution">Said before it runs (connection drops, settings go back to Windows' defaults); "" for none.</param>
public sealed record NetworkStep(string Key, string Title, string Explain, bool NeedsAdmin, bool Recommended, bool Restart,
    string Caution, IReadOnlyList<(string Exe, string[] Args)> Commands);

/// <summary>A network adapter as Windows reports it: read-only, nothing is looked up online.</summary>
public sealed record NetworkAdapterInfo(string Name, string Kind, string Status, string Addresses, string Gateway, string DnsServers, bool IsUp)
{
    public string StatusText => Status;
}

/// <summary>Network Repair's plan and the read-only adapter list. Every step is one of Windows' own tools; nothing goes online.</summary>
public static class NetworkRepair
{
    /// <summary>Every step, in the order they run.</summary>
    public static readonly IReadOnlyList<NetworkStep> Steps =
    [
        new("dns", "Clear the DNS Cache",
            "Forgets the addresses Windows remembered for websites, so a site that moved or an old wrong answer is looked up fresh.",
            NeedsAdmin: false, Recommended: true, Restart: false, "",
            [("ipconfig.exe", ["/flushdns"])]),
        new("renew", "Get a New Address",
            "Lets go of this PC's network address and asks the router for one again, which fixes most \"connected, no internet\" problems.",
            NeedsAdmin: true, Recommended: true, Restart: false, "The connection drops for a few seconds.",
            [("ipconfig.exe", ["/release"]), ("ipconfig.exe", ["/renew"])]),
        new("winsock", "Reset Winsock",
            "Puts Windows' network sockets back to how Windows set them up, removing anything a program wedged in between (some VPNs and old security programs do).",
            NeedsAdmin: true, Recommended: true, Restart: true, "Finishes after a restart. A VPN program may need to be repaired or set up again afterwards.",
            [("netsh.exe", ["winsock", "reset"])]),
        new("tcpip", "Reset TCP/IP",
            "Puts the internet settings of every adapter back to Windows' defaults (addresses from the router, Windows' own settings).",
            NeedsAdmin: true, Recommended: true, Restart: true, "Finishes after a restart. An address you typed in by hand goes back to automatic.",
            [("netsh.exe", ["int", "ip", "reset"]), ("netsh.exe", ["int", "ipv6", "reset"])]),
        new("proxy", "Turn Off Proxy Settings",
            "Turns off a proxy server set for this account and for Windows' own services. Unwanted programs sometimes set one to watch your browsing.",
            NeedsAdmin: true, Recommended: false, Restart: false, "Only for a proxy you didn't set up: work and school networks may need theirs.",
            [("netsh.exe", ["winhttp", "reset", "proxy"])]),
        new("adapters", "Restart Network Adapters",
            "Turns every network adapter off and on again, like unplugging the cable or turning Wi-Fi off and on.",
            NeedsAdmin: true, Recommended: false, Restart: false, "The connection drops for a few seconds.",
            [("WindowsPowerShell\\v1.0\\powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", "Get-NetAdapter -Physical | Restart-NetAdapter -Confirm:$false"])]),
        new("full", "Full Network Reset",
            "Windows' own Network Reset: removes every network adapter and puts it back with Windows' default settings, as Settings' Network Reset does.",
            NeedsAdmin: true, Recommended: false, Restart: true, "Saved Wi-Fi networks stay, but VPN adapters and virtual switches have to be set up again. Finishes after a restart.",
            [("netcfg.exe", ["-d"])]),
    ];

    /// <summary>The steps one click runs.</summary>
    public static IEnumerable<NetworkStep> Recommended => Steps.Where(s => s.Recommended);

    /// <summary>The steps for these keys, in running order (unknown keys are left out).</summary>
    public static IReadOnlyList<NetworkStep> Plan(IEnumerable<string> keys)
    {
        var set = keys.Select(k => k.Trim().ToLowerInvariant()).ToHashSet();
        return Steps.Where(s => set.Contains(s.Key)).ToList();
    }

    /// <summary>The ticked set's name on the Repair button (Ted, 2026-12-16).</summary>
    public static string SetName(IEnumerable<string> keys) =>
        Util.TickedSet.Name(Plan(keys).Select(s => s.Key).ToList(), Steps.Select(s => s.Key).ToList(), Recommended.Select(s => s.Key));

    /// <summary>The Repair button's tooltip.</summary>
    public static string SetTip(IEnumerable<string> keys)
    {
        var list = keys.ToList();
        return Util.TickedSet.Tip(SetName(list), "Tests the network", Plan(list).Select(s => s.Title).ToList());
    }

    /// <summary>The ticks to remember. Full Network Reset is never remembered: it removes every adapter, so it's ticked again each time.</summary>
    public static List<string> ToSave(IEnumerable<string> keys) => Plan(keys).Select(s => s.Key).Where(k => k != "full").ToList();

    /// <summary>True when any of these steps only finishes after a restart.</summary>
    public static bool NeedsRestart(IEnumerable<NetworkStep> steps) => steps.Any(s => s.Restart);

    /// <summary>The keys Windows' own reset steps change (backed up to a .reg file before Winsock, TCP/IP or the proxy are reset).</summary>
    public static readonly IReadOnlyList<(bool Machine, string SubKey)> BackupKeys =
    [
        (true, @"SYSTEM\CurrentControlSet\Services\WinSock2\Parameters"),
        (true, @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters"),
        (true, @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters"),
        (true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Internet Settings\Connections"),
        (false, @"Software\Microsoft\Windows\CurrentVersion\Internet Settings"),
    ];

    /// <summary>Every adapter Windows reports, connected ones first, then A to Z. Loopback and tunnel adapters are left out.</summary>
    public static List<NetworkAdapterInfo> Adapters()
    {
        var list = new List<NetworkAdapterInfo>();
        NetworkInterface[] all;
        try { all = NetworkInterface.GetAllNetworkInterfaces(); }
        catch (NetworkInformationException) { return list; }
        foreach (var n in all)
        {
            if (n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            if (IsFilter(n.Name)) continue;
            string addresses = "", gateway = "", dns = "";
            try
            {
                var p = n.GetIPProperties();
                addresses = string.Join(", ", p.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork
                    || a.Address.AddressFamily == AddressFamily.InterNetworkV6 && !a.Address.IsIPv6LinkLocal).Select(a => a.Address.ToString()));
                gateway = string.Join(", ", p.GatewayAddresses.Select(g => g.Address.ToString()).Where(g => g != "0.0.0.0"));
                dns = string.Join(", ", p.DnsAddresses.Where(a => !a.IsIPv6SiteLocal).Select(a => a.ToString()));
            }
            catch (NetworkInformationException) { }
            bool up = n.OperationalStatus == OperationalStatus.Up;
            list.Add(new NetworkAdapterInfo(n.Name, KindOf(n), up ? "Connected" : n.OperationalStatus == OperationalStatus.Down ? "Not Connected" : n.OperationalStatus.ToString(),
                addresses, gateway, dns, up));
        }
        return list.OrderByDescending(a => a.IsUp).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>A driver layered on an adapter ("Ethernet-QoS Packet Scheduler-0000"), which Windows reports as if it were one more adapter.</summary>
    internal static bool IsFilter(string name) => System.Text.RegularExpressions.Regex.IsMatch(name, @"-\d{4}$");

    private static string KindOf(NetworkInterface n) => n.NetworkInterfaceType switch
    {
        NetworkInterfaceType.Wireless80211 => "Wi-Fi",
        NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx => "Ethernet",
        NetworkInterfaceType.Ppp => "Dial-Up or VPN",
        NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => "Mobile Broadband",
        _ => "Other",
    };

    /// <summary>A one-line verdict on the adapters: whether anything is connected and has a router to talk to.</summary>
    public static string Summary(IReadOnlyList<NetworkAdapterInfo> adapters)
    {
        var up = adapters.Where(a => a.IsUp).ToList();
        if (up.Count == 0) return "No network adapter is connected. Check the cable or Wi-Fi first; Repair the Network can still reset Windows' settings.";
        var withGateway = up.Where(a => a.Gateway.Length > 0).ToList();
        if (withGateway.Count == 0)
            return $"{string.Join(", ", up.Select(a => a.Name))} {(up.Count == 1 ? "is" : "are")} connected but has no router address. Get a New Address usually fixes that.";
        return $"{string.Join(", ", withGateway.Select(a => a.Name))} {(withGateway.Count == 1 ? "is" : "are")} connected with a router. If sites still don't open, Repair the Network resets Windows' side.";
    }
}
