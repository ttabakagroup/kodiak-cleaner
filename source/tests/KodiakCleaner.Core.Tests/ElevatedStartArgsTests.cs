using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Kodiak Cleaner asked for administrator rights at every sign-in even with Skip UAC on (Ted, 2026-12-14): the sign-in entry's
/// --startup made it skip the no-prompt task. Window-opening arguments now reach the elevated copy through a file; nothing else may.
/// </summary>
public class ElevatedStartArgsTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
    private static string App(params string[] path) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", .. path]));

    [Theory]
    [InlineData("--startup", true)]
    [InlineData("--STARTUP", true)]
    [InlineData("--tray", true)]
    [InlineData("/minimized", true)]
    [InlineData("--activate", true)]
    [InlineData("--updated", true)]
    [InlineData("--restarted", true)]
    [InlineData("--page=startup", true)]
    [InlineData("--page=", false)]
    [InlineData("--page=../x", false)]
    [InlineData("--page=a b", false)]
    [InlineData("/clean", false)]
    [InlineData("/autoclean", false)]
    [InlineData("/schedule:abc", false)]
    [InlineData("/wiper", false)]
    [InlineData(@"C:\Files\image.iso", false)]
    [InlineData("--uninstall-system", false)]
    public void Only_window_opening_arguments_go_through_the_task(string arg, bool safe) =>
        Assert.Equal(safe, ElevatedStartArgs.IsSafe(arg));

    [Fact]
    public void Arguments_come_back_as_written()
    {
        var text = ElevatedStartArgs.Format(["--startup", "--page=cleaner"], Now);
        Assert.Equal(new[] { "--startup", "--page=cleaner" }, ElevatedStartArgs.Parse(text, Now.AddSeconds(3)));
    }

    [Fact]
    public void Old_damaged_or_unsafe_files_give_nothing()
    {
        var text = ElevatedStartArgs.Format(["--startup"], Now);
        Assert.Empty(ElevatedStartArgs.Parse(text, Now + ElevatedStartArgs.MaxAge + TimeSpan.FromSeconds(1)));
        Assert.Empty(ElevatedStartArgs.Parse(text, Now.AddMinutes(-5)));
        Assert.Empty(ElevatedStartArgs.Parse("not a time\n--startup", Now));
        Assert.Empty(ElevatedStartArgs.Parse(Now.Ticks + "\n--startup\n/clean", Now));
        Assert.Empty(ElevatedStartArgs.Parse(Now.Ticks + "\r\n--startup\r\n/clean", Now));
        Assert.Empty(ElevatedStartArgs.Parse("", Now));
        Assert.Empty(ElevatedStartArgs.Parse(null, Now));
    }

    [Fact]
    public void File_is_read_once_and_a_plain_start_clears_it()
    {
        var dir = Directory.CreateTempSubdirectory("kc-start-");
        try
        {
            var file = Path.Combine(dir.FullName, "start.txt");
            ElevatedStartArgs.Write(file, ["--startup"], Now);
            Assert.Equal(new[] { "--startup" }, ElevatedStartArgs.Take(file, Now));
            Assert.False(File.Exists(file));
            Assert.Empty(ElevatedStartArgs.Take(file, Now));
            ElevatedStartArgs.Write(file, ["--startup"], Now);
            ElevatedStartArgs.Write(file, [], Now);
            Assert.False(File.Exists(file));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Sign_in_start_uses_the_task_and_never_asks_first()
    {
        var start = App("App.xaml.cs");
        int task = start.IndexOf("Integration.TryLaunchViaTask(args)", StringComparison.Ordinal);
        int ask = start.IndexOf("Elevation.TryStartElevated(args)", StringComparison.Ordinal);
        Assert.True(task > 0 && task < ask, "the no-prompt task must be tried before Windows' prompt");
        Assert.Contains("ElevatedStartArgs.AllSafe(args)", start);
        Assert.Contains("Settings.Current.StartAsAdminAtSignIn", start);
        Assert.Contains("Integration.TakeTaskStartArgs()", start);
    }

    [Fact]
    public void Switch_sits_under_the_start_option_with_its_warning()
    {
        var xaml = App("Views", "SettingsView.xaml");
        int start = xaml.IndexOf("Text=\"Start Kodiak Cleaner When Windows Starts\"", StringComparison.Ordinal);
        int openAs = xaml.IndexOf("Text=\"Open As When Windows Starts\"", StringComparison.Ordinal);
        int admin = xaml.IndexOf("Text=\"Start as Administrator Without Asking\"", StringComparison.Ordinal);
        Assert.True(start > 0 && openAs > start && admin > openAs);
        Assert.Contains("StartAsAdminWarningText", xaml);
        Assert.Contains("start as administrator automatically", App("ViewModels", "SettingsViewModel.cs"));
    }
}
