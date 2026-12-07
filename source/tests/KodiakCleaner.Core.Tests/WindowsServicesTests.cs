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

    [Fact]
    public void StateFromQuery_reads_sc_query()
    {
        const string running = "\r\nSERVICE_NAME: Spooler \r\n        TYPE               : 110  WIN32_OWN_PROCESS  (interactive)\r\n        STATE              : 4  RUNNING \r\n                                (STOPPABLE, NOT_PAUSABLE, IGNORES_SHUTDOWN)\r\n";
        Assert.Equal("RUNNING", WindowsServices.StateFromQuery(running));
        Assert.Equal("STOPPED", WindowsServices.StateFromQuery("        STATE              : 1  STOPPED \r\n"));
        Assert.Equal("STOP_PENDING", WindowsServices.StateFromQuery("STATE : 3  STOP_PENDING"));
        Assert.Equal("", WindowsServices.StateFromQuery("[SC] OpenService FAILED 1060:"));
        Assert.Equal("", WindowsServices.StateFromQuery(null));
    }

    [Theory]
    [InlineData(0, "start", true)]
    [InlineData(1056, "start", true)]
    [InlineData(1062, "start", false)]
    [InlineData(1062, "stop", true)]
    [InlineData(1056, "stop", false)]
    [InlineData(5, "stop", false)]
    public void IsDone_accepts_already_there(int code, string verb, bool done) => Assert.Equal(done, WindowsServices.IsDone(code, verb));

    [Fact]
    public void Every_settable_start_type_is_explained()
    {
        foreach (var s in new[] { ServiceStart.Automatic, ServiceStart.AutomaticDelayed, ServiceStart.Manual, ServiceStart.Disabled })
            Assert.EndsWith(".", WindowsServices.StartHelp(s));
    }
}
