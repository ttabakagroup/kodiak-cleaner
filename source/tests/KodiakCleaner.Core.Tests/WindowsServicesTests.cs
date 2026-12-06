using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class WindowsServicesTests
{
    [Theory]
    [InlineData("Auto", false, ServiceStart.Automatic)]
    [InlineData("Auto", true, ServiceStart.AutomaticDelayed)]
    [InlineData("Manual", false, ServiceStart.Manual)]
    [InlineData("Disabled", false, ServiceStart.Disabled)]
    [InlineData("Boot", false, ServiceStart.Unknown)]
    public void ParseStart_reads_wmi(string mode, bool delayed, ServiceStart expected) => Assert.Equal(expected, WindowsServices.ParseStart(mode, delayed));

    [Fact]
    public void ScArgs_use_scs_words()
    {
        Assert.Equal(new[] { "config", "Foo", "start=", "demand" }, WindowsServices.ScArgs("Foo", ServiceStart.Manual));
        Assert.Equal("delayed-auto", WindowsServices.ScArgs("Foo", ServiceStart.AutomaticDelayed)![3]);
        Assert.Null(WindowsServices.ScArgs("Foo", ServiceStart.Unknown));
    }

    [Fact]
    public void Protected_and_driver_services_are_refused()
    {
        var rpc = new ServiceInfo("RpcSs", "Remote Procedure Call (RPC)", "", ServiceStart.Automatic, "Running", "", true);
        Assert.NotNull(WindowsServices.Refusal(rpc, ServiceStart.Manual));
        var other = new ServiceInfo("FooUpdater", "Foo Updater", "", ServiceStart.Automatic, "Running", @"C:\Foo\up.exe", false);
        Assert.Null(WindowsServices.Refusal(other, ServiceStart.Manual));
        Assert.NotNull(WindowsServices.Refusal(other with { Start = ServiceStart.Unknown }, ServiceStart.Manual));
    }

    [Fact]
    public void Windows_paths_are_recognised()
    {
        Assert.True(WindowsServices.IsWindowsPath(@"C:\WINDOWS\system32\svchost.exe -k netsvcs -p", @"C:\Windows"));
        Assert.False(WindowsServices.IsWindowsPath("\"C:\\Program Files\\Foo\\svc.exe\" /run", @"C:\Windows"));
    }

    [Fact]
    public void Backup_puts_start_back_and_removes_a_new_delayed_flag()
    {
        var text = WindowsServices.Backup([("Foo", 2, null)]);
        Assert.Contains(@"[HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Foo]", text);
        Assert.Contains("\"Start\"=dword:00000002", text);
        Assert.Contains("\"DelayedAutostart\"=-", text);
    }
}
