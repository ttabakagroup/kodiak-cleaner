using KodiakCleaner.Core.Tools.Archives;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Ted, 2026-11-27: right-click › Edit a file inside an archive. The app copies it out (ExtractToTemp), the person changes and
/// saves it, and the changed copy goes back in with Add into the same folder, replacing the old entry on Save.
/// </summary>
// Windows' image builder (IMAPI) keeps one stash file per process, so two ISOs built at once fail with "Cannot initialize
// file-system stash file". Every test class that builds an ISO shares this collection, so they run one at a time.
[Collection("Windows Image Builder")]
public sealed class ArchiveEditTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kc-edit-" + Guid.NewGuid().ToString("N"));

    public ArchiveEditTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string P(params string[] parts) => Path.Combine(new[] { _dir }.Concat(parts).ToArray());

    private string MakeArchive(ArchiveFormat format, string name)
    {
        var root = P("src", "tree");
        Directory.CreateDirectory(Path.Combine(root, "docs"));
        File.WriteAllText(Path.Combine(root, "readme.txt"), "first line");
        File.WriteAllText(Path.Combine(root, "docs", "notes.ini"), "[a]\nkey=1");
        var content = new ArchiveContent();
        content.AddFromDisk(root, "");
        var target = P(name);
        ArchiveWriter.Write(format, target, content, null, CancellationToken.None);
        return target;
    }

    private static string ReadEntry(string archive, string entry, string scratch)
    {
        using var reader = ArchiveReader.Open(archive);
        var item = reader.Items.Single(i => string.Equals(i.Path, entry, StringComparison.OrdinalIgnoreCase));
        return File.ReadAllText(reader.ExtractToTemp(item, CancellationToken.None));
    }

    [Theory]
    [InlineData(ArchiveFormat.Zip, "e.zip")]
    [InlineData(ArchiveFormat.Tar, "e.tar")]
    [InlineData(ArchiveFormat.TarGz, "e.tar.gz")]
    [InlineData(ArchiveFormat.Iso, "e.iso")]
    public void An_edited_copy_replaces_the_file_and_saves_in_every_writable_format(ArchiveFormat format, string name)
    {
        var archive = MakeArchive(format, name);
        using var session = ArchiveSession.Open(archive);
        var item = session.Items.Single(i => i.Path.EndsWith("docs/notes.ini", StringComparison.OrdinalIgnoreCase));

        var temp = session.Reader!.ExtractToTemp(item, CancellationToken.None);
        Assert.Equal(item.Name, Path.GetFileName(temp));
        File.WriteAllText(temp, "[a]\nkey=2");
        session.Add(new[] { temp }, item.Parent);

        // Still one entry with that name, now marked as changed.
        var now = Assert.Single(session.Items, i => string.Equals(i.Path, item.Path, StringComparison.OrdinalIgnoreCase));
        Assert.True(now.IsAdded);
        Assert.True(now.IsReplacement); // shown as "Changed, Not Saved"
        Assert.Equal(2, session.Items.Count(i => !i.IsFolder));
        Assert.True(session.IsDirty);

        session.SaveAs(archive, format, keepBoot: false, null, CancellationToken.None);
        Assert.False(session.IsDirty);
        Assert.Equal("[a]\nkey=2", ReadEntry(archive, item.Path, _dir));
        Assert.Equal("first line", ReadEntry(archive, item.Parent[..item.Parent.LastIndexOf('/')] + "/readme.txt", _dir));

        // A second save from the editor goes in too.
        File.WriteAllText(temp, "[a]\nkey=3");
        session.Add(new[] { temp }, item.Parent);
        session.SaveAs(archive, format, keepBoot: false, null, CancellationToken.None);
        Assert.Equal("[a]\nkey=3", ReadEntry(archive, item.Path, _dir));
    }

    [Fact]
    public void Editing_a_file_added_but_not_saved_yet_replaces_the_added_one()
    {
        var archive = MakeArchive(ArchiveFormat.Zip, "a.zip");
        var mine = P("mine.txt");
        File.WriteAllText(mine, "on my disk");
        using var session = ArchiveSession.Open(archive);
        session.Add(new[] { mine }, "tree");

        // The view model edits a copy with the same name in its own folder, never the person's file.
        var copyFolder = P("edit-copy");
        Directory.CreateDirectory(copyFolder);
        var copy = Path.Combine(copyFolder, "mine.txt");
        File.Copy(mine, copy);
        File.WriteAllText(copy, "edited copy");
        session.Add(new[] { copy }, "tree");

        Assert.False(Assert.Single(session.Items, i => i.Path == "tree/mine.txt").IsReplacement); // still new to the archive
        session.SaveAs(archive, ArchiveFormat.Zip, keepBoot: false, null, CancellationToken.None);
        Assert.Equal("edited copy", ReadEntry(archive, "tree/mine.txt", _dir));
        Assert.Equal("on my disk", File.ReadAllText(mine));
    }

    [Fact]
    public void An_edit_after_its_folder_was_renamed_goes_into_the_new_folder()
    {
        var archive = MakeArchive(ArchiveFormat.Zip, "r.zip");
        using var session = ArchiveSession.Open(archive);
        var item = session.Items.Single(i => i.Path == "tree/docs/notes.ini");
        var temp = session.Reader!.ExtractToTemp(item, CancellationToken.None);
        Assert.Equal("tree/Papers", session.Rename(session.Items.Single(i => i.Path == "tree/docs"), "Papers"));
        File.WriteAllText(temp, "changed");
        session.Add(new[] { temp }, "tree/Papers");
        Assert.Single(session.Items, i => i.Name == "notes.ini");
        session.SaveAs(archive, ArchiveFormat.Zip, keepBoot: false, null, CancellationToken.None);
        Assert.Equal("changed", ReadEntry(archive, "tree/Papers/notes.ini", _dir));
    }

    [Fact]
    public void Read_only_formats_refuse_an_edit()
    {
        var gz = P("one.txt.gz");
        using (var fs = File.Create(gz))
        using (var z = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Optimal)) z.Write("x"u8);
        using var session = ArchiveSession.Open(gz);
        var temp = session.Reader!.ExtractToTemp(session.Items.Single(), CancellationToken.None);
        Assert.Throws<ArchiveException>(() => session.Add(new[] { temp }, ""));
    }
}

/// <summary>Ted, 2026-11-27 (05:26Z): the four-part version, wheel scrolling, the one-line tab strip, Virtual Drives on Refresh, Edit.</summary>
public class ArchivesRoundFourTests
{
    [Fact]
    public void Review_builds_show_the_fourth_number_and_releases_dont()
    {
        Assert.Equal("0.9.10.8 Beta", KodiakCleaner.Core.About.ReleaseChannels.VersionName(new Version(0, 9, 10), KodiakCleaner.Core.About.ReleaseChannel.Beta, null, 8));
        Assert.Equal("0.9.10 Beta", KodiakCleaner.Core.About.ReleaseChannels.VersionName(new Version(0, 9, 10), KodiakCleaner.Core.About.ReleaseChannel.Beta, null));
    }

    [Fact]
    public void The_wheel_scrolls_the_page_when_nothing_under_it_can()
    {
        var host = Repo.Read("src", "KodiakCleaner.App", "Views", "PageHost.cs");
        Assert.Contains("PreviewMouseWheel", host);
        Assert.Contains("ScrollToVerticalOffset", host);
    }

    [Fact]
    public void Each_disc_tool_is_its_own_page_and_virtual_drives_wait_for_refresh()
    {
        // Ted, 0.9.37: each tool stays separate, so Archives and Discs has no tabs; Burn, Write to USB and Mount open the other tools.
        var view = Repo.Read("src", "KodiakCleaner.App", "Views", "ArchivesView.xaml");
        Assert.DoesNotContain("GroupName=\"ArchivesTab\"", view);
        var main = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "MainViewModel.cs");
        foreach (var key in new[] { "burner", "sectors", "usbwriter", "virtualdrives", "windowsimage" })
            Assert.Contains($"key: \"{key}\"", main);
        // Set up when Archives is first made (pages are made when used, 2026-12-22).
        var archives = main[main.IndexOf("private ArchivesViewModel MakeArchives()", StringComparison.Ordinal)..];
        Assert.Contains("a.BurnImage =", archives);
        Assert.Contains("a.WriteToUsb =", archives);
        Assert.Contains("a.MountImage =", archives);
        var drives = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "DiscToolsViewModels.cs");
        Assert.DoesNotContain("ILoadOnFirstVisit", drives[drives.IndexOf("class VirtualDrivesViewModel", StringComparison.Ordinal)..]);
    }

    [Fact]
    public void Edit_is_offered_on_right_click_and_never_runs_the_file()
    {
        var view = Repo.Read("src", "KodiakCleaner.App", "Views", "ArchivesView.xaml");
        Assert.Contains("<MenuItem Header=\"Edit\" Command=\"{Binding EditCommand}\"", view);
        // A to Z: Delete, Edit, Extract…, Open, Rename.
        int I(string h) => view.IndexOf($"<MenuItem Header=\"{h}\"", StringComparison.Ordinal);
        Assert.True(I("Delete") < I("Edit") && I("Edit") < I("Extract…") && I("Extract…") < I("Open") && I("Open") < I("Rename"));
        var shell = Repo.Read("src", "KodiakCleaner.App", "Elevation.cs");
        Assert.Contains("Verb = \"edit\"", shell);
        Assert.Contains("\".bat\"", shell); // scripts open in Notepad, never run
    }

    [Fact]
    public void Closing_asks_about_unsaved_archives_and_files_still_open_to_edit()
    {
        var tasks = Repo.Read("src", "KodiakCleaner.App", "BackgroundTasks.cs");
        Assert.Contains("AddPendingSource", tasks);
        Assert.Contains("question.DefaultButton, question.CancelButton", tasks); // Keep Running / Keep Open is the default (ClosePrompt)
        var vm = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "ArchivesViewModel.cs");
        Assert.Contains("BackgroundTasks.AddPendingSource(PendingWork)", vm);
        Assert.Contains("aren't saved", vm);
        Assert.Contains("is still open to edit in", vm);
    }
}
