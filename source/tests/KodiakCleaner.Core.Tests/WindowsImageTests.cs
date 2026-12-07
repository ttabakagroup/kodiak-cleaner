using KodiakCleaner.Core.Tools.Archives;
using KodiakCleaner.Core.Tools.Discs;
using ManagedWimLib;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// install.wim, install.esd and split install.swm sets in Archives and Discs (Ted, 2026-11-30). The images are made here with the
/// same bundled wimlib: a two-edition LZX WIM, a one-edition solid LZMS ESD (as Microsoft's media tool makes) and the WIM split
/// into pieces (two or three: how many depends on how the OS lays out the image's metadata).
/// </summary>
public sealed class WindowsImageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kc-wim-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly byte[] _big;

    public WindowsImageTests()
    {
        WimLibrary.Ensure();
        var src = Path.Combine(_root, "src");
        Directory.CreateDirectory(Path.Combine(src, "Windows", "System32"));
        File.WriteAllText(Path.Combine(src, "Windows", "System32", "notes.txt"), "hello from System32");
        _big = new byte[2_500_000];
        new Random(7).NextBytes(_big);
        File.WriteAllBytes(Path.Combine(src, "Windows", "big.bin"), _big);
        File.WriteAllText(Path.Combine(src, "setup.txt"), "root file");
        Directory.CreateDirectory(Path.Combine(_root, "img"));
        using (var w = ManagedWimLib.Wim.CreateNewWim(CompressionType.LZX))
        {
            w.AddImage(src, "Windows 11 Home", null, AddFlags.None);
            w.AddImage(src, "Windows 11 Pro", null, AddFlags.None);
            w.Write(Wim("install.wim"), ManagedWimLib.Wim.AllImages, WriteFlags.None, 1);
        }
        using (var w = ManagedWimLib.Wim.CreateNewWim(CompressionType.LZMS))
        {
            w.AddImage(src, "Windows 11 Home", null, AddFlags.None);
            w.Write(Wim("install.esd"), ManagedWimLib.Wim.AllImages, WriteFlags.Solid, 1);
        }
        Directory.CreateDirectory(Path.Combine(_root, "split"));
        using (var w = ManagedWimLib.Wim.OpenWim(Wim("install.wim"), OpenFlags.None))
            w.Split(Path.Combine(_root, "split", "install.swm"), 1_000_000, WriteFlags.None);
    }

    private string Wim(string name) => Path.Combine(_root, "img", name);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    [Fact]
    public void Detects_and_offers_every_kind()
    {
        Assert.Equal(ArchiveFormat.WindowsImage, ArchiveFormats.Detect(Wim("install.wim")));
        Assert.Equal(ArchiveFormat.WindowsImage, ArchiveFormats.Detect(Wim("install.esd")));
        Assert.Equal(ArchiveFormat.WindowsImage, ArchiveFormats.Detect(Path.Combine(_root, "split", "install2.swm")));
        foreach (var ext in new[] { "wim", "esd", "swm" }) Assert.Contains(ext, ArchiveFormats.OpenExtensions);
        Assert.Equal(ArchiveFormats.OpenExtensions.OrderBy(e => e, StringComparer.Ordinal), ArchiveFormats.OpenExtensions);
    }

    [Fact]
    public void Several_editions_are_folders_read_when_opened()
    {
        using var s = ArchiveSession.Open(Wim("install.wim"));
        Assert.False(s.CanEdit);
        var editions = s.Children("").Select(i => i.Name).ToList();
        Assert.Equal(new[] { "1 - Windows 11 Home", "2 - Windows 11 Pro" }, editions);
        Assert.True(s.IsUnread("2 - Windows 11 Pro"));
        Assert.True(s.HasSubfolders("2 - Windows 11 Pro"));
        Assert.True(s.Children("").First().Size > 2_000_000); // the size from the image's own list, before reading
        Assert.Equal("2 editions, LZX", s.Reader!.Summary);

        Assert.True(s.NeedsRead("2 - Windows 11 Pro/Windows"));
        s.Read("2 - Windows 11 Pro/Windows");
        Assert.False(s.IsUnread("2 - Windows 11 Pro"));
        Assert.True(s.IsUnread("1 - Windows 11 Home"));
        var files = s.Children("2 - Windows 11 Pro/Windows").Select(i => (i.Name, i.Size)).ToList();
        Assert.Contains(("System32", 19L), files);
        Assert.Contains(("big.bin", 2_500_000L), files);
    }

    [Fact]
    public void One_edition_shows_its_files_at_the_top_including_solid_esd()
    {
        using var s = ArchiveSession.Open(Wim("install.esd"));
        Assert.Equal(new[] { "Windows", "setup.txt" }, s.Children("").Select(i => i.Name));
        Assert.Equal("1 edition, LZMS", s.Reader!.Summary);
        var dest = Path.Combine(_root, "out-esd");
        var big = s.Items.Single(i => i.Name == "big.bin");
        var written = s.Reader.Extract(new[] { big, s.Items.Single(i => i.Name == "notes.txt") }, dest, "Windows", overwrite: false, null, default);
        Assert.Equal(2, written.Count);
        Assert.Equal(_big, File.ReadAllBytes(Path.Combine(dest, "big.bin")));
        Assert.Equal("hello from System32", File.ReadAllText(Path.Combine(dest, "System32", "notes.txt")));
        Assert.Equal(new[] { "System32", "big.bin" }, Directory.GetFileSystemEntries(dest).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)); // temp folder gone
    }

    [Fact]
    public void Any_piece_of_a_split_set_opens_the_whole_set()
    {
        var split = Path.Combine(_root, "split");
        int pieces = Directory.GetFiles(split, "*.swm").Length;
        Assert.InRange(pieces, 2, 4);
        var set = WimParts.Find(Path.Combine(split, $"install{pieces}.swm"));
        Assert.Equal(Path.Combine(split, "install.swm"), set.First);
        Assert.Equal(pieces - 1, set.Others.Count);
        Assert.Equal(Path.Combine(split, "install*.swm"), WimParts.DismPattern(set.First));

        using var s = ArchiveSession.Open(Path.Combine(split, "install2.swm"));
        Assert.Equal($"2 editions in {pieces} pieces, LZX", s.Reader!.Summary);
        s.Read("1 - Windows 11 Home");
        var big = s.Items.Single(i => i.Path == "1 - Windows 11 Home/Windows/big.bin");
        var path = s.Reader.ExtractToTemp(big, default);
        Assert.Equal(_big, File.ReadAllBytes(path));
    }

    [Fact]
    public void A_missing_piece_is_named()
    {
        // A private copy without piece 2: moving it out of the shared folder failed on the Windows runner when another
        // reader (or the virus scanner) still had the file open.
        var split = Path.Combine(_root, "split");
        var missing = Path.Combine(_root, "missing-piece");
        Directory.CreateDirectory(missing);
        foreach (var f in Directory.GetFiles(split))
            if (!Path.GetFileName(f).Equals("install2.swm", StringComparison.OrdinalIgnoreCase))
                File.Copy(f, Path.Combine(missing, Path.GetFileName(f)), overwrite: true);
        var ex = Assert.Throws<ArchiveException>(() => ArchiveSession.Open(Path.Combine(missing, "install.swm")));
        Assert.Contains("piece 2 isn't", ex.Message);
    }

    [Fact]
    public void Extracting_an_unread_edition_reads_it_first_and_save_as_zip_takes_everything()
    {
        using var s = ArchiveSession.Open(Wim("install.wim"));
        Assert.True(s.NeedsRead("", inside: true));
        var zip = Path.Combine(_root, "copy.zip");
        s.SaveAs(zip, ArchiveFormat.Zip, keepBoot: false, null, default);
        using var z = System.IO.Compression.ZipFile.OpenRead(zip);
        Assert.Contains(z.Entries, e => e.FullName == "2 - Windows 11 Pro/Windows/big.bin" && e.Length == _big.Length);
        Assert.Contains(z.Entries, e => e.FullName == "1 - Windows 11 Home/setup.txt");
    }

    [Fact]
    public void Edition_folder_names_are_safe()
    {
        Assert.Equal("3 - Windows 11 Pro N", WimParts.EditionFolder(3, "Windows 11 Pro N"));
        Assert.Equal("4 - a_b c", WimParts.EditionFolder(4, "a?b/c"));
        Assert.Equal("Edition 5", WimParts.EditionFolder(5, ".."));
    }

    [Fact]
    public void Editions_list_reads_a_split_piece()
    {
        using var fs = OpenShared(Path.Combine(_root, "split", "install2.swm"));
        Assert.Equal(new[] { "Windows 11 Home", "Windows 11 Pro" }, Dism.ReadEditions(fs).Select(e => e.Name));
    }

    /// <summary>Opens a file the fixture just wrote. On the Windows runner a virus scan can still hold it for a moment
    /// ("being used by another process", 0.9.46 build), so share it and retry briefly.</summary>
    private static FileStream OpenShared(string path)
    {
        for (int tries = 1; ; tries++)
        {
            try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
            catch (IOException) when (tries < 20) { Thread.Sleep(250); }
        }
    }
}
