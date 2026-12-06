using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class HostsFileTests
{
    private const string Sample =
        "# Copyright (c) 1993-2009 Microsoft Corp.\r\n#\r\n#      102.54.94.97     rhino.acme.com          # source server\r\n" +
        "# localhost name resolution is handled within DNS itself.\r\n#\t127.0.0.1       localhost\r\n" +
        "0.0.0.0 ads.example.com tracker.example.com # no ads\r\n192.168.1.20\tnas.local\r\n";

    [Fact]
    public void Parse_finds_entries_and_skips_prose_and_examples()
    {
        var e = HostsFile.Parse(Sample);
        Assert.Equal(2, e.Count);
        Assert.Equal("ads.example.com tracker.example.com", e[0].Hosts);
        Assert.Equal("This PC", new HostsEntry(0, "127.0.0.1", "localhost", "", true).What);
        Assert.Equal("no ads", e[0].Comment);
        Assert.True(e[0].Blocks);
        Assert.Equal("Goes to 192.168.1.20", e[1].What);
    }

    [Fact]
    public void Turning_off_and_on_only_changes_that_line()
    {
        var e = HostsFile.Parse(Sample);
        var off = HostsFile.SetOn(Sample, [e[0]], false);
        Assert.Contains("# 0.0.0.0 ads.example.com", off);
        Assert.False(HostsFile.Parse(off)[0].IsOn);
        var on = HostsFile.SetOn(off, [HostsFile.Parse(off)[0]], true);
        Assert.Equal(Sample, on);
    }

    [Fact]
    public void Add_and_remove_keep_the_rest()
    {
        var added = HostsFile.Add(Sample, "0.0.0.0", "a.example.com, b.example.com", "test");
        Assert.EndsWith("0.0.0.0\ta.example.com b.example.com\t# test\r\n", added);
        var e = HostsFile.Parse(added);
        Assert.Equal(3, e.Count);
        Assert.Equal(Sample, HostsFile.Remove(added, [e[2]]));
    }

    [Theory]
    [InlineData("0.0.0.0", "ads.example.com", true)]
    [InlineData("::1", "a.b", true)]
    [InlineData("999.1.1.1", "a.b", false)]
    [InlineData("0.0.0.0", "", false)]
    [InlineData("0.0.0.0", "bad name!", false)]
    public void Problem_checks_input(string addr, string hosts, bool ok) => Assert.Equal(ok, HostsFile.Problem(addr, hosts) is null);
}
