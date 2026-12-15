using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Network Test (Ted, 2026-12-15): the checks with fake probes, so no network is used.</summary>
public class NetworkTestTests
{
    private static readonly NetworkAdapterInfo Wifi = new("Wi-Fi", "Wi-Fi", "Connected", "192.168.1.20, fe80::1", "192.168.1.1", "192.168.1.1", true);
    private static readonly NetworkAdapterInfo Off = new("Ethernet", "Ethernet", "Disconnected", "", "", "", false);

    private static long? AllAnswer(string _) => 5;
    private static long? NoneAnswer(string _) => null;
    private static IReadOnlyList<string> Resolves(string _) => ["13.107.4.52"];
    private static IReadOnlyList<string> NoNames(string _) => [];

    private static NetworkCheckState State(List<NetworkCheck> list, string key) => list.Single(c => c.Key == key).State;

    [Fact]
    public void A_working_network_passes_every_check_in_order()
    {
        var list = NetworkTest.Run([Wifi, Off], AllAnswer, Resolves, "");
        Assert.Equal(NetworkTest.Checks.Select(c => c.Key), list.Select(c => c.Key));
        Assert.All(list, c => Assert.Equal(NetworkCheckState.Passed, c.State));
        Assert.True(NetworkTest.AllPassed(list));
        Assert.Equal("The network works: every check passed.", NetworkTest.Verdict(list));
    }

    [Fact]
    public void No_connected_adapter_fails_first_and_skips_the_rest()
    {
        var list = NetworkTest.Run([Off], AllAnswer, Resolves, "");
        Assert.Equal(NetworkCheckState.Failed, State(list, "adapter"));
        Assert.All(list.Skip(1), c => Assert.Equal(NetworkCheckState.Skipped, c.State));
        Assert.StartsWith("Not connected to any network", NetworkTest.Verdict(list));
    }

    [Fact]
    public void A_self_assigned_address_fails()
    {
        var bad = Wifi with { Addresses = "169.254.10.4", Gateway = "" };
        var list = NetworkTest.Run([bad], AllAnswer, Resolves, "");
        Assert.Equal(NetworkCheckState.Failed, State(list, "address"));
        Assert.Equal(NetworkCheckState.Failed, State(list, "router"));
        Assert.Contains("169.254.10.4", list.Single(c => c.Key == "address").Detail);
    }

    [Fact]
    public void Names_failing_is_the_verdict_a_repair_fixes()
    {
        var list = NetworkTest.Run([Wifi], AllAnswer, NoNames, "");
        Assert.Equal(NetworkCheckState.Failed, State(list, "names"));
        Assert.Equal(NetworkCheckState.Passed, State(list, "internet"));
        Assert.StartsWith("Connected, but website names don't work", NetworkTest.Verdict(list));
    }

    [Fact]
    public void Pings_blocked_but_names_working_is_only_worth_a_look()
    {
        long? RouterOnly(string a) => a == "192.168.1.1" ? 3 : null;
        var list = NetworkTest.Run([Wifi with { DnsServers = "9.9.9.9" }], RouterOnly, Resolves, "");
        Assert.Equal(NetworkCheckState.Warning, State(list, "dnsserver"));
        Assert.Equal(NetworkCheckState.Warning, State(list, "internet"));
        Assert.True(NetworkTest.AllPassed(list));
        Assert.Equal("Worth a Look", list.Single(c => c.Key == "internet").StateText);
    }

    [Fact]
    public void Nothing_past_the_router_fails_the_internet()
    {
        var list = NetworkTest.Run([Wifi], NoneAnswer, NoNames, "");
        Assert.Equal(NetworkCheckState.Failed, State(list, "router"));
        Assert.Equal(NetworkCheckState.Failed, State(list, "internet"));
    }

    [Fact]
    public void A_proxy_is_worth_a_look()
    {
        var list = NetworkTest.Run([Wifi], AllAnswer, Resolves, "proxy.example:8080");
        Assert.Equal(NetworkCheckState.Warning, State(list, "proxy"));
        Assert.Contains("proxy.example:8080", list.Single(c => c.Key == "proxy").Detail);
    }

    [Fact]
    public void Compare_says_what_was_fixed_and_what_still_fails()
    {
        var before = NetworkTest.Run([Wifi], NoneAnswer, NoNames, "");
        var after = NetworkTest.Run([Wifi], AllAnswer, Resolves, "");
        Assert.Equal("Fixed: Router Answers, Website Names Work, Internet Reachable.", NetworkTest.Compare(before, after));
        Assert.Equal("Fixed: Router Answers, Website Names Work, Internet Reachable. The test passes now.", NetworkTest.AfterRepair(before, after, false));
        var stillBad = NetworkTest.Run([Wifi], AllAnswer, NoNames, "");
        Assert.Contains("Still failing: Website Names Work.", NetworkTest.Compare(before, stillBad));
        Assert.Contains("restart the PC", NetworkTest.AfterRepair(before, stillBad, true));
        Assert.Equal("The test passes.", NetworkTest.AfterRepair(after, after, false));
    }

    [Fact]
    public void Every_title_is_title_case_and_every_check_has_a_title()
    {
        Assert.Equal(7, NetworkTest.Checks.Count);
        Assert.All(NetworkTest.Checks, c => Assert.True(char.IsUpper(c.Title[0])));
    }
}
