using KodiakCleaner.Core.Programs;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Built-In Apps (0.9.43).</summary>
public class BuiltInAppsTests
{
    [Fact]
    public void ParsesOneOrManyAndNamesThem()
    {
        const string many = "[{\"Name\":\"Microsoft.BingWeather\",\"PackageFullName\":\"Microsoft.BingWeather_4.53.1_x64__8wekyb3d8bbwe\",\"PackageFamilyName\":\"Microsoft.BingWeather_8wekyb3d8bbwe\",\"Version\":\"4.53.1.0\",\"Publisher\":\"CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond\"}," +
                            "{\"Name\":\"5319275A.WhatsAppDesktop\",\"PackageFullName\":\"5319275A.WhatsAppDesktop_2.24_x64__cv1g1gvanyjgm\",\"PackageFamilyName\":\"5319275A.WhatsAppDesktop_cv1g1gvanyjgm\",\"Version\":\"2.24\",\"Publisher\":\"CN=24803D75-212C-471A-BC57-9EF86AB91435\"}]";
        var apps = BuiltInApps.Parse(many);
        Assert.Equal(new[] { "Weather", "WhatsAppDesktop" }, apps.Select(a => a.Title));
        Assert.Equal("Microsoft Corporation", apps[0].Publisher);
        Assert.False(apps[0].Keep);
        Assert.Single(BuiltInApps.Parse("{\"Name\":\"Microsoft.WindowsStore\",\"PackageFullName\":\"x\",\"PackageFamilyName\":\"y\",\"Version\":\"1\",\"Publisher\":\"CN=Microsoft Corporation\"}"));
        Assert.True(BuiltInApps.Parse("{\"Name\":\"Microsoft.WindowsStore\",\"PackageFullName\":\"x\",\"PackageFamilyName\":\"y\",\"Version\":\"1\",\"Publisher\":\"\"}")[0].Keep);
        Assert.Empty(BuiltInApps.Parse(""));
    }

    [Theory]
    [InlineData("Clipchamp.Clipchamp", "Clipchamp")]
    [InlineData("5319275A.WhatsAppDesktop", "WhatsAppDesktop")]
    [InlineData("Contoso.Viewer.2.8", "Viewer 2.8")]
    [InlineData("Plain", "Plain")]
    [InlineData("1.2", "1.2")]
    public void Tidy_never_leaves_only_a_number(string name, string expected) => Assert.Equal(expected, BuiltInApps.Tidy(name));

    [Theory]
    [InlineData("Microsoft.WinAppRuntime.DDLM.8000.616.304.0-x6")]
    [InlineData("MicrosoftCorporationII.WinAppRuntime.Main.1.8")]
    [InlineData("Microsoft.WindowsAppRuntime.1.6")]
    [InlineData("Microsoft.VCLibs.140.00.UWPDesktop")]
    [InlineData("Microsoft.UI.Xaml.2.8")]
    [InlineData("Microsoft.NET.Native.Runtime.2.2")]
    public void Runtime_pieces_are_never_listed(string name)
    {
        Assert.True(BuiltInApps.IsSupportPackage(name));
        Assert.Empty(BuiltInApps.Parse($"{{\"Name\":\"{name}\",\"PackageFullName\":\"x\",\"PackageFamilyName\":\"y\",\"Version\":\"1\",\"Publisher\":\"CN=Microsoft Corporation\"}}"));
        Assert.False(BuiltInApps.IsSupportPackage("Microsoft.WindowsCalculator"));
    }

    [Fact]
    public void ScriptsQuoteNames()
    {
        Assert.Equal("Remove-AppxPackage -Package 'a''b'", BuiltInApps.RemoveScript("a'b"));
        Assert.Equal("ms-windows-store://pdp/?PFN=Microsoft.BingWeather_8wekyb3d8bbwe", BuiltInApps.StoreLink("Microsoft.BingWeather_8wekyb3d8bbwe"));
    }

    [Fact]
    public void KnownAppsAreAToZ()
    {
        var keys = BuiltInApps.Known.Keys.ToList();
        Assert.Equal(keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase), keys);
    }
}
