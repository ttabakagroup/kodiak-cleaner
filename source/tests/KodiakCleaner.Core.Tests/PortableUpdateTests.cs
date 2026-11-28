using System.IO.Compression;
using System.Text;
using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Updates;

namespace KodiakCleaner.Core.Tests;

/// <summary>Portable copies updating themselves (Ted, 2026-11-28).</summary>
public sealed class PortableUpdateTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kodiak-portable-" + Guid.NewGuid().ToString("N"));
    private string Folder => Path.Combine(_root, "Kodiak Cleaner");

    public PortableUpdateTests() => Directory.CreateDirectory(Folder);
    public void Dispose() { try { Directory.Delete(_root, recursive: true); } catch (IOException) { } }

    private void Put(string rel, string text)
    {
        var p = Path.Combine(Folder, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
    }

    private string Read(string rel) => File.ReadAllText(Path.Combine(Folder, rel));

    private string Zip(params (string Name, string Text)[] files)
    {
        var path = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in files)
        {
            using var w = new StreamWriter(zip.CreateEntry(name).Open(), Encoding.UTF8);
            w.Write(text);
        }
        return path;
    }

    private void OldCopy()
    {
        Put("KodiakCleaner.exe", "old exe");
        Put("KodiakCleaner.ini", "[General]\nmine=1");
        Put("0.9.14.txt", "old version");
        Put("Docs/ReadMe.txt", "old readme");
        Put("Backups/Registry/a.reg", "backup");
        Put("Logs/2026-11.log", "log");
    }

    private string NewZip() => Zip(("KodiakCleaner.exe", "new exe"), ("0.9.15.txt", "new version"), ("Docs/", ""),
        ("Docs/ReadMe.txt", "new readme"), ("Docs/License.txt", "license"), ("Download Kodiak Cleaner.url", "url"));

    [Fact]
    public void Replaces_the_program_and_docs_and_keeps_settings_and_history()
    {
        OldCopy();
        var written = PortableUpdate.Apply(NewZip(), Folder);

        Assert.Contains("KodiakCleaner.exe", written);
        Assert.Equal("new exe", Read("KodiakCleaner.exe"));
        Assert.Equal("new readme", Read("Docs/ReadMe.txt"));
        Assert.Equal("license", Read("Docs/License.txt"));
        Assert.Equal("new version", Read("0.9.15.txt"));
        Assert.Equal("[General]\nmine=1", Read("KodiakCleaner.ini"));
        Assert.Equal("backup", Read("Backups/Registry/a.reg"));
        Assert.Equal("log", Read("Logs/2026-11.log"));
        // The old version file is gone; the replaced files wait as .kodiak-old for the next start.
        Assert.False(File.Exists(Path.Combine(Folder, "0.9.14.txt")));
        Assert.Equal("old exe", Read("KodiakCleaner.exe" + PortableUpdate.OldSuffix));
        Assert.False(Directory.Exists(Path.Combine(Folder, PortableUpdate.StagingName)));

        Assert.Equal(0, PortableUpdate.CleanUp(Folder));
        Assert.Empty(Directory.GetFiles(Folder, "*" + PortableUpdate.OldSuffix, SearchOption.AllDirectories));
        Assert.Equal("new exe", Read("KodiakCleaner.exe"));
        Assert.Equal("[General]\nmine=1", Read("KodiakCleaner.ini"));
    }

    [Fact]
    public void Never_writes_settings_other_folders_or_paths_outside_the_folder()
    {
        OldCopy();
        var zip = Zip(("KodiakCleaner.exe", "new exe"), ("KodiakCleaner.ini", "[General]\nreset=1"), ("../evil.txt", "x"),
            ("Backups/Registry/a.reg", "replaced"), ("Docs/../../evil2.txt", "x"), ("Docs/Sub/deep.txt", "x"), ("C:/x.txt", "x"));
        var written = PortableUpdate.Apply(zip, Folder);

        Assert.Equal(["KodiakCleaner.exe"], written);
        Assert.Equal("[General]\nmine=1", Read("KodiakCleaner.ini"));
        Assert.Equal("backup", Read("Backups/Registry/a.reg"));
        Assert.False(File.Exists(Path.Combine(_root, "evil.txt")));
        Assert.False(File.Exists(Path.Combine(_root, "evil2.txt")));
        Assert.False(Directory.Exists(Path.Combine(Folder, "Docs", "Sub")));
    }

    [Fact]
    public void A_zip_without_the_program_changes_nothing()
    {
        OldCopy();
        var zip = Zip(("Docs/ReadMe.txt", "new readme"));
        Assert.Throws<InvalidDataException>(() => PortableUpdate.Apply(zip, Folder));
        Assert.Equal("old exe", Read("KodiakCleaner.exe"));
        Assert.Equal("old readme", Read("Docs/ReadMe.txt"));
        Assert.Empty(Directory.GetFiles(Folder, "*" + PortableUpdate.OldSuffix, SearchOption.AllDirectories));
    }

    [Fact]
    public void A_failure_part_way_puts_everything_back()
    {
        OldCopy();
        // A folder where a new file should go makes that move fail after the exe was already swapped.
        Directory.CreateDirectory(Path.Combine(Folder, "Download Kodiak Cleaner.url"));
        Assert.ThrowsAny<IOException>(() => PortableUpdate.Apply(NewZip(), Folder));

        Assert.Equal("old exe", Read("KodiakCleaner.exe"));
        Assert.Equal("old readme", Read("Docs/ReadMe.txt"));
        Assert.Equal("old version", Read("0.9.14.txt"));
        Assert.False(File.Exists(Path.Combine(Folder, "0.9.15.txt")));
        Assert.False(File.Exists(Path.Combine(Folder, "Docs", "License.txt")));
        Assert.Empty(Directory.GetFiles(Folder, "*" + PortableUpdate.OldSuffix, SearchOption.AllDirectories));
        Assert.False(Directory.Exists(Path.Combine(Folder, PortableUpdate.StagingName)));
    }

    [Fact]
    public void A_leftover_old_file_from_an_earlier_update_is_replaced()
    {
        OldCopy();
        Put("KodiakCleaner.exe" + PortableUpdate.OldSuffix, "older still");
        PortableUpdate.Apply(NewZip(), Folder);
        Assert.Equal("old exe", Read("KodiakCleaner.exe" + PortableUpdate.OldSuffix));
    }

    [Fact]
    public void Can_write_a_normal_folder()
    {
        Assert.True(PortableUpdate.CanWrite(Folder));
        Assert.False(PortableUpdate.CanWrite(Path.Combine(_root, "missing")));
        Assert.Empty(Directory.GetFileSystemEntries(Folder));
    }

    [Theory]
    [InlineData("0.9.13.txt", true)]
    [InlineData("0.9.13.1.txt", true)]
    [InlineData("ReadMe.txt", false)]
    [InlineData("0.9.txt", false)]
    public void Knows_the_version_named_file(string name, bool expected) => Assert.Equal(expected, PortableUpdate.IsVersionFile(name));

    private const string Sha = "e2c561a0beafde8eaa055231fdb17ec77f79121b096b847a38716f6e58c100cf";

    [Fact]
    public void The_update_file_names_the_portable_zip()
    {
        var info = UpdateManifest.Parse($$"""
            { "channel": "beta", "version": "0.9.15",
              "msi": { "url": "https://www.kodiakcleaner.app/download/KodiakCleaner-Installer.msi", "sha256": "{{Sha}}" },
              "portable": { "url": "https://www.kodiakcleaner.app/download/KodiakCleanerPortable.zip", "sha256": "{{Sha}}" } }
            """, ReleaseChannel.Beta);
        Assert.NotNull(info);
        Assert.Equal("https://www.kodiakcleaner.app/download/KodiakCleanerPortable.zip", info!.PortableUrl);
        Assert.Equal(Sha.ToUpperInvariant(), info.PortableSha256);
    }

    [Theory]
    [InlineData("")]
    [InlineData(""", "portable": { "url": "https://evil.example/KodiakCleanerPortable.zip", "sha256": "SHA" }""")]
    [InlineData(""", "portable": { "url": "http://www.kodiakcleaner.app/download/KodiakCleanerPortable.zip", "sha256": "SHA" }""")]
    [InlineData(""", "portable": { "url": "https://www.kodiakcleaner.app/download/KodiakCleaner.exe", "sha256": "SHA" }""")]
    [InlineData(""", "portable": { "url": "https://www.kodiakcleaner.app/download/KodiakCleanerPortable.zip", "sha256": "nothex" }""")]
    public void A_missing_or_bad_portable_entry_still_leaves_the_installer_update(string portable)
    {
        var json = $$"""
            { "channel": "beta", "version": "0.9.15",
              "msi": { "url": "https://www.kodiakcleaner.app/download/KodiakCleaner-Installer.msi", "sha256": "{{Sha}}" }{{portable.Replace("SHA", Sha)}} }
            """;
        var info = UpdateManifest.Parse(json, ReleaseChannel.Beta);
        Assert.NotNull(info);
        Assert.Null(info!.PortableUrl);
        Assert.Null(info.PortableSha256);
    }
}
