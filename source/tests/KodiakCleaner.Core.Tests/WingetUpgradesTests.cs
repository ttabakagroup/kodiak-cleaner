using KodiakCleaner.Core.Programs;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Program Updates (0.9.43): reading winget upgrade's table.</summary>
public class WingetUpgradesTests
{
    private const string Output =
        "   - \r   \\ \r\r" +
        "Name                       Id                       Version       Available     Source\n" +
        "------------------------------------------------------------------------------------------\n" +
        "Mozilla Firefox (x64 en-US) Mozilla.Firefox         132.0         133.0.3       winget\n" +
        "7-Zip 24.07 (x64)          7zip.7zip                24.07         24.09         winget\n" +
        "Notepad++ (64-bit x64)     Notepad++.Notepad++      Unknown       8.7.4         winget\n" +
        "3 upgrades available.\n" +
        "\n" +
        "1 package(s) have version numbers that cannot be determined. Use --include-unknown to see all results.\n";

    [Fact]
    public void ReadsEveryRow()
    {
        var list = WingetUpgrades.Parse(Output);
        Assert.Equal(3, list.Count);
        Assert.Equal(new ProgramUpgrade("Mozilla Firefox (x64 en-US)", "Mozilla.Firefox", "132.0", "133.0.3", "winget"), list[0]);
        Assert.Equal("7zip.7zip", list[1].Id);
        Assert.Equal("Unknown", list[2].Version);
    }

    [Fact]
    public void NothingToUpdate()
    {
        Assert.Empty(WingetUpgrades.Parse("No installed package found matching input criteria.\n"));
        Assert.Empty(WingetUpgrades.Parse(""));
    }

    [Fact]
    public void UpgradeArgsNameOneProgramExactly() =>
        Assert.Equal("upgrade --id \"7zip.7zip\" --exact --silent --accept-source-agreements --accept-package-agreements --disable-interactivity",
            WingetUpgrades.UpgradeArgs("7zip.7zip"));
}
