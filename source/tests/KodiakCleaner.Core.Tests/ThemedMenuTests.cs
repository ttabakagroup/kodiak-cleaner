using System.Text.RegularExpressions;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Every menu in the scheme (Ted, 2026-12-06): the tray icons' menus, text boxes' Cut/Copy/Paste menu and the title bar's window menu
/// were Windows' own plain menus. They now follow the color scheme like every other right-click menu.
/// </summary>
public class ThemedMenuTests
{
    private static IEnumerable<string> Sources(string pattern) =>
        Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App"), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                        && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));

    [Fact]
    public void Tray_menus_are_made_by_TrayMenu()
    {
        // A plain ContextMenuStrip is drawn in Windows' gray style; TrayMenu.Create gives it the scheme's colors, Fredoka and icons.
        foreach (var file in Sources("*.cs").Where(f => Path.GetFileName(f) != "TrayMenu.cs"))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotMatch(@"new\s+(WinForms\.|System\.Windows\.Forms\.)?ContextMenuStrip\s*\(", text);
            Assert.DoesNotMatch(@"ContextMenuStrip\.Items\.Add\(", text);
        }
        foreach (var name in new[] { "TrayIcon.cs", "TaskManagerTray.cs", "WorkingIcon.cs" })
            Assert.Contains("TrayMenu.Create(", Repo.Read("src", "KodiakCleaner.App", name));
    }

    [Fact]
    public void Text_boxes_use_the_themed_text_menu()
    {
        // Windows' built-in text box menu isn't a styled ContextMenu, so every TextBox style must set TextMenu.
        foreach (var file in Sources("*.xaml"))
        {
            var xaml = File.ReadAllText(file);
            foreach (Match style in Regex.Matches(xaml, @"<Style\b[^>]*TargetType=""(\{x:Type )?TextBox\}?""[^>]*>(.*?)</Style>", RegexOptions.Singleline))
            {
                if (style.Value.Contains("BasedOn=")) continue; // gets it from the style it's based on
                Assert.True(style.Groups[2].Value.Contains("Property=\"ContextMenu\""), $"{Path.GetFileName(file)}: a TextBox style without the themed text menu");
            }
        }
        var controls = Repo.Read("src", "KodiakCleaner.App", "Themes", "Controls.xaml");
        Assert.Contains("<ContextMenu x:Key=\"TextMenu\" x:Shared=\"False\">", controls);
    }

    [Fact]
    public void Every_window_gets_the_themed_window_menu()
    {
        Assert.Contains("WindowMenu.Register();", Repo.Read("src", "KodiakCleaner.App", "App.xaml.cs"));
    }

    [Fact]
    public void The_tray_icon_shows_the_whole_time_by_default()
    {
        // Ted (2026-12-06): a tray icon that stays while Kodiak Cleaner runs, on by default, with a switch to turn it off.
        Assert.Contains("public bool AlwaysShowTrayIcon { get; set; } = true;", Repo.Read("src", "KodiakCleaner.App", "Settings.cs"));
        Assert.Contains("IsChecked=\"{Binding AlwaysShowTrayIcon}\"", Repo.Read("src", "KodiakCleaner.App", "Views", "SettingsView.xaml"));
        Assert.Contains("SyncWithSetting();", Repo.Read("src", "KodiakCleaner.App", "TrayIcon.cs"));
    }

    [Fact]
    public void Tray_settings_turn_on_starting_in_the_tray()
    {
        // Ted (2026-12-07): starting in the system tray at sign-in is turned on with Close or Minimize to System Tray.
        var vm = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "SettingsViewModel.cs");
        Assert.Contains("public bool StartInTray", vm);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(vm, @"if \(value\) StartInTray = true;").Count);
        // Settings tidy (2026-12-09): one Start Kodiak Cleaner When Windows Starts switch with Open As When Windows Starts (In the System
        // Tray unless changed) right under it, in place of a second switch that did the same thing.
        var view = System.Text.RegularExpressions.Regex.Replace(Repo.Read("src", "KodiakCleaner.App", "Views", "SettingsView.xaml"), @"\s+", " ");
        Assert.Matches(@"IsChecked=""\{Binding StartWithWindows\}"".{0,1600}SubSettingRow\}"" IsEnabled=""\{Binding StartWithWindows\}"".{0,400}SelectedValue=""\{Binding StartAs\}""", view);
    }
}
