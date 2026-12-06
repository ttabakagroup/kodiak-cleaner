using KodiakCleaner.Core.Tools;
using Microsoft.Win32;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class RightClickMenuTests
{
    [Theory]
    [InlineData("&Open with Code", "x", "Open with Code")]
    [InlineData("Scan with  Defender", "x", "Scan with Defender")]
    [InlineData("@shell32.dll,-8506", "Open in Terminal", "Open in Terminal")]
    [InlineData(null, "7-Zip", "7-Zip")]
    [InlineData("Copy && Paste", "x", "Copy & Paste")]
    public void Tidy_makes_readable_names(string? shown, string key, string expected) => Assert.Equal(expected, RightClickMenu.Tidy(shown, key));

    [Theory]
    [InlineData("\"C:\\Program Files\\VS Code\\Code.exe\" \"%1\"", "C:\\Program Files\\VS Code\\Code.exe")]
    [InlineData("C:\\Tools\\app.exe --open %1", "C:\\Tools\\app.exe")]
    [InlineData("", "")]
    public void ProgramOf_finds_the_exe(string command, string expected) => Assert.Equal(expected, RightClickMenu.ProgramOf(command));

    [Fact]
    public void Windows_files_are_recognised()
    {
        Assert.True(RightClickMenu.IsWindowsFile(@"C:\Windows\System32\shell32.dll", @"C:\Windows"));
        Assert.True(RightClickMenu.IsWindowsFile("explorer.exe", @"C:\Windows"));
        Assert.False(RightClickMenu.IsWindowsFile(@"C:\WindowsApps2\x.dll", @"C:\Windows"));
        Assert.False(RightClickMenu.IsWindowsFile(@"C:\Program Files\7-Zip\7-zip.dll", @"C:\Windows"));
    }

    [Fact]
    public void Places_are_A_to_Z()
    {
        var names = RightClickMenu.Places.Select(p => p.Place).ToList();
        Assert.Equal(names.OrderBy(n => n, StringComparer.Ordinal), names);
    }

    [Fact]
    public void Keys_and_backups_point_at_the_right_place()
    {
        var cmd = new MenuEntry("Every File", MenuEntryKind.Command, "Open with Code", "VSCode", "*", RegistryHive.LocalMachine, "", "", false, false);
        Assert.Equal(@"SOFTWARE\Classes\*\shell\VSCode", cmd.SubKey);
        Assert.True(cmd.NeedsAdmin);
        var addon = cmd with { Kind = MenuEntryKind.AddOn, KeyName = "7-Zip", Hive = RegistryHive.CurrentUser, ClassKey = "Directory" };
        Assert.Equal(@"Software\Classes\Directory\shellex\ContextMenuHandlers\7-Zip", addon.SubKey);
        Assert.False(addon.NeedsAdmin);
        var text = RightClickMenu.BackupText(cmd, @"HKEY_LOCAL_MACHINE\" + cmd.SubKey, "LegacyDisable", null);
        Assert.Contains(@"[HKEY_LOCAL_MACHINE\SOFTWARE\Classes\*\shell\VSCode]", text);
        Assert.Contains("\"LegacyDisable\"=-", text);
    }
}
