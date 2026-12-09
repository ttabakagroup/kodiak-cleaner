using System.Xml.Linq;
using KodiakCleaner.Core.Updates;

namespace KodiakCleaner.Core.Tests;

/// <summary>Size, disk and network review (Ted, 2026-12-09).</summary>
public sealed class SizeReviewTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kodiak-unpacked-" + Guid.NewGuid().ToString("N"));
    private string App => Path.Combine(_root, ".net", "KodiakCleaner");

    public SizeReviewTests() => Directory.CreateDirectory(App);
    public void Dispose() { try { Directory.Delete(_root, recursive: true); } catch (IOException) { } }

    private string Copy(string name, DateTime written)
    {
        var dir = Path.Combine(App, name);
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "wpfgfx_cor3.dll");
        File.WriteAllBytes(file, new byte[1000]);
        File.SetLastWriteTimeUtc(file, written);
        Directory.SetLastWriteTimeUtc(dir, written);
        return dir;
    }

    [Fact]
    public void Old_unpacked_copies_go_and_the_running_one_stays()
    {
        var old = DateTime.UtcNow.AddDays(-3);
        var a = Copy("aaa111", old);
        var b = Copy("bbb222", old);
        var current = Copy("ccc333", old);
        var (folders, bytes) = UnpackedCopies.CleanUp(App, current, DateTime.UtcNow);
        Assert.Equal(2, folders);
        Assert.Equal(2000, bytes);
        Assert.False(Directory.Exists(a));
        Assert.False(Directory.Exists(b));
        Assert.True(Directory.Exists(current));
    }

    [Fact]
    public void Nothing_is_deleted_without_a_running_copy_or_while_one_is_new()
    {
        var old = Copy("aaa111", DateTime.UtcNow.AddDays(-3));
        Assert.Equal((0, 0L), UnpackedCopies.CleanUp(App, null, DateTime.UtcNow));
        Assert.True(Directory.Exists(old));

        var fresh = Copy("bbb222", DateTime.UtcNow.AddMinutes(-1));
        var current = Copy("ccc333", DateTime.UtcNow);
        Assert.Equal(1, UnpackedCopies.CleanUp(App, current, DateTime.UtcNow).Folders);
        Assert.True(Directory.Exists(fresh));
    }

    [Fact]
    public void The_running_copy_is_found_among_the_native_search_folders()
    {
        var current = Path.Combine(App, "ccc333");
        var search = string.Join(Path.PathSeparator, Path.Combine(_root, "elsewhere"), current + Path.DirectorySeparatorChar, "");
        Assert.Equal(current, UnpackedCopies.CurrentFolder(App, search));
        Assert.Null(UnpackedCopies.CurrentFolder(App, Path.Combine(_root, "elsewhere")));
        Assert.Null(UnpackedCopies.CurrentFolder(App, null));
        // A folder deeper inside isn't an unpacked copy of its own.
        Assert.Null(UnpackedCopies.CurrentFolder(App, Path.Combine(App, "ccc333", "sub")));
    }

    [Fact]
    public void Release_build_leaves_out_other_languages_and_debugger_parts()
    {
        var csproj = XDocument.Load(Repo.File("src", "KodiakCleaner.App", "KodiakCleaner.App.csproj"));
        Assert.Equal("en", csproj.Descendants("SatelliteResourceLanguages").Single().Value);
        var remove = csproj.Descendants("ResolvedFileToPublish").Single().Attribute("Condition")!.Value;
        foreach (var part in new[] { "mscordbi", "mscordaccore", "Microsoft.DiaSymReader.Native.amd64", "clrgc", "clrgcexp" })
            Assert.Contains($"'{part}'", remove);
    }

    [Fact]
    public void Windows_Forms_stays_out()
    {
        // The tray icons were the only reason Windows Forms (about 9 MB of the download) shipped; they now use Shell_NotifyIcon.
        var csproj = XDocument.Load(Repo.File("src", "KodiakCleaner.App", "KodiakCleaner.App.csproj"));
        Assert.Empty(csproj.Descendants("UseWindowsForms"));
        Assert.Contains("Shell_NotifyIcon", Repo.Read("src", "KodiakCleaner.App", "NativeTrayIcon.cs"));
    }
}
