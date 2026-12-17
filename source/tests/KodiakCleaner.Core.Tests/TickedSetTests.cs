using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.Core.Tests;

public class TickedSetTests
{
    [Fact]
    public void Network_repair_names_the_ticked_set_and_never_remembers_the_full_reset()
    {
        Assert.Equal("Default", NetworkRepair.SetName(NetworkRepair.Recommended.Select(s => s.Key)));
        Assert.Equal("All", NetworkRepair.SetName(NetworkRepair.Steps.Select(s => s.Key)));
        Assert.Equal("Custom", NetworkRepair.SetName(new[] { "dns" }));
        Assert.Equal("None", NetworkRepair.SetName(Array.Empty<string>()));
        Assert.Contains("1. Clear the DNS Cache", NetworkRepair.SetTip(new[] { "dns" }));
        Assert.Equal(new[] { "dns", "proxy" }, NetworkRepair.ToSave(new[] { "full", "proxy", "dns" }));
    }

    [Fact]
    public void Drivers_layered_on_an_adapter_are_not_listed_as_adapters()
    {
        Assert.True(NetworkRepair.IsFilter("Ethernet-QoS Packet Scheduler-0000"));
        Assert.False(NetworkRepair.IsFilter("Ethernet"));
        Assert.False(NetworkRepair.IsFilter("VMware Network Adapter VMnet8"));
    }
}
