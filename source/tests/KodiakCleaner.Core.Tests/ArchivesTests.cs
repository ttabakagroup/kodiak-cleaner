using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using DiscUtils.Iso9660;
using KodiakCleaner.Core.Tools.Archives;

namespace KodiakCleaner.Core.Tests;

// Windows' image builder (IMAPI) keeps one stash file per process, so two ISOs built at once fail with "Cannot initialize
// file-system stash file". Every test class that builds an ISO shares this collection, so they run one at a time.
[Collection("Windows Image Builder")]
public sealed class ArchivesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kc-arch-" + Guid.NewGuid().ToString("N"));

    public ArchivesTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string P(params string[] parts) => Path.Combine(new[] { _dir }.Concat(parts).ToArray());

    /// <summary>A small folder tree: a.txt, docs/b.txt, docs/deep/c.bin, and an empty folder.</summary>
    private string MakeTree()
    {
        var root = P("tree");
        Directory.CreateDirectory(Path.Combine(root, "docs", "deep"));
        Directory.CreateDirectory(Path.Combine(root, "empty"));
        File.WriteAllText(Path.Combine(root, "a.txt"), "alpha");
        File.WriteAllText(Path.Combine(root, "docs", "b.txt"), "bravo bravo");
        File.WriteAllBytes(Path.Combine(root, "docs", "deep", "c.bin"), Enumerable.Range(0, 5000).Select(i => (byte)i).ToArray());
        return root;
    }

    private static ArchiveContent ContentOf(string folder)
    {
        var c = new ArchiveContent();
        c.AddFromDisk(folder, "");
        return c;
    }

    [Theory]
    [InlineData("a/b/c.txt", "a/b/c.txt")]
    [InlineData("\\a\\b.txt", "a/b.txt")]
    [InlineData("./a/./b.txt", "a/b.txt")]
    [InlineData("FILE.TXT;1", "FILE.TXT")]
    [InlineData("we?ird*.txt", "we_ird_.txt")]
    [InlineData("../evil.txt", null)]
    [InlineData("a/../../evil.txt", null)]
    [InlineData("C:/Windows/evil.dll", null)]
    [InlineData("file.txt:stream", null)]
    [InlineData("", null)]
    public void Entry_names_are_cleaned_and_escapes_refused(string raw, string? expected) =>
        Assert.Equal(expected, ArchiveTree.CleanPath(raw));

    [Fact]
    public void Nothing_lands_outside_the_chosen_folder()
    {
        Assert.Null(ArchiveTree.SafeTarget(_dir, "../x.txt"));
        Assert.Equal(Path.Combine(_dir, "sub", "x.txt"), ArchiveTree.SafeTarget(_dir, "sub/x.txt"));
    }

    [Fact]
    public void A_zip_slip_entry_is_never_written_outside_the_folder()
    {
        var zipPath = P("evil.zip");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(zip.CreateEntry("../../outside.txt").Open())) w.Write("x");
            using (var w = new StreamWriter(zip.CreateEntry("fine.txt").Open())) w.Write("y");
        }
        using var reader = ArchiveReader.Open(zipPath);
        Assert.Equal(new[] { "fine.txt" }, reader.Items.Select(i => i.Path));
        var outFolder = P("out");
        reader.Extract(reader.Items, outFolder, "", false, null, CancellationToken.None);
        Assert.False(File.Exists(P("outside.txt")));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(_dir)!, "outside.txt")));
        Assert.Equal("y", File.ReadAllText(Path.Combine(outFolder, "fine.txt")));
    }

    [Theory]
    [InlineData(ArchiveFormat.Zip, "t.zip")]
    [InlineData(ArchiveFormat.Tar, "t.tar")]
    [InlineData(ArchiveFormat.TarGz, "t.tar.gz")]
    [InlineData(ArchiveFormat.Iso, "t.iso")]
    public void Every_writable_format_round_trips(ArchiveFormat format, string name)
    {
        var tree = MakeTree();
        var target = P(name);
        long reported = 0;
        ArchiveWriter.Write(format, target, ContentOf(tree), new SyncProgress<long>(n => reported = n), CancellationToken.None);
        Assert.False(File.Exists(target + ".kodiak-part"));
        Assert.Equal(format, ArchiveFormats.Detect(target));
        Assert.True(reported >= 5000 + 5 + 11);

        using var reader = ArchiveReader.Open(target);
        var files = reader.Items.Where(i => !i.IsFolder).Select(i => i.Path).ToList();
        Assert.Equal(new[] { "tree/a.txt", "tree/docs/b.txt", "tree/docs/deep/c.bin" }, files);
        Assert.Contains(reader.Items, i => i.IsFolder && i.Path == "tree/empty");
        Assert.Equal(5011 + 5, reader.TotalSize);
        Assert.Equal(5011 + 5, reader.Items.Single(i => i.Path == "tree").Size); // folder sizes add up

        var outFolder = P("out-" + format);
        reader.Extract(reader.Items, outFolder, "tree", false, null, CancellationToken.None);
        Assert.Equal("bravo bravo", File.ReadAllText(Path.Combine(outFolder, "docs", "b.txt")));
        Assert.Equal(File.ReadAllBytes(Path.Combine(tree, "docs", "deep", "c.bin")), File.ReadAllBytes(Path.Combine(outFolder, "docs", "deep", "c.bin")));
    }

    [Fact]
    public void Extract_only_copies_the_picked_files_and_keeps_existing_ones_unless_asked()
    {
        var tree = MakeTree();
        var zip = P("t.zip");
        ArchiveWriter.Write(ArchiveFormat.Zip, zip, ContentOf(tree), null, CancellationToken.None);
        using var reader = ArchiveReader.Open(zip);
        var docs = reader.Items.Single(i => i.Path == "tree/docs");
        var picked = ArchiveTree.FilesUnder(reader.Items, new[] { docs });
        Assert.Equal(2, picked.Count);

        var outFolder = P("out");
        Directory.CreateDirectory(Path.Combine(outFolder, "docs"));
        File.WriteAllText(Path.Combine(outFolder, "docs", "b.txt"), "mine");
        var written = reader.Extract(picked, outFolder, "tree", overwrite: false, null, CancellationToken.None);
        Assert.Single(written);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(outFolder, "docs", "b.txt")));
        Assert.False(File.Exists(Path.Combine(outFolder, "a.txt")));
        reader.Extract(picked, outFolder, "tree", overwrite: true, null, CancellationToken.None);
        Assert.Equal("bravo bravo", File.ReadAllText(Path.Combine(outFolder, "docs", "b.txt")));
    }

    [Fact]
    public void A_cancelled_save_leaves_no_half_written_file()
    {
        var tree = MakeTree();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => ArchiveWriter.Write(ArchiveFormat.Zip, P("c.zip"), ContentOf(tree), null, cts.Token));
        Assert.False(File.Exists(P("c.zip")));
        Assert.False(File.Exists(P("c.zip.kodiak-part")));
    }

    [Fact]
    public void An_archive_cant_contain_itself()
    {
        var tree = MakeTree();
        var inside = Path.Combine(tree, "self.zip");
        File.WriteAllText(inside, "old");
        var ex = Assert.Throws<ArchiveException>(() => ArchiveWriter.Write(ArchiveFormat.Zip, inside, ContentOf(tree), null, CancellationToken.None));
        Assert.Contains("can't contain itself", ex.Message);
        Assert.Equal("old", File.ReadAllText(inside));
    }

    [Fact]
    public void Editing_adds_replaces_and_deletes_then_saves_in_place()
    {
        var tree = MakeTree();
        var zip = P("edit.zip");
        ArchiveWriter.Write(ArchiveFormat.Zip, zip, ContentOf(tree), null, CancellationToken.None);
        var extra = P("extra.txt");
        File.WriteAllText(extra, "charlie");
        var replacement = P("a.txt");
        File.WriteAllText(replacement, "ALPHA!");

        using var session = ArchiveSession.Open(zip);
        Assert.True(session.CanEdit);
        session.Add(new[] { extra }, "tree/docs");
        session.Add(new[] { replacement }, "tree");
        session.Delete(new[] { session.Items.Single(i => i.Path == "tree/docs/deep") });
        Assert.NotNull(session.NewFolder("tree", "New Folder"));
        Assert.True(session.IsDirty);
        Assert.DoesNotContain(session.Items, i => i.Path.StartsWith("tree/docs/deep"));
        Assert.Contains(session.Items, i => i.Path == "tree/docs/extra.txt" && i.IsAdded);

        session.SaveAs(zip, ArchiveFormat.Zip, keepBoot: false, null, CancellationToken.None);
        Assert.False(session.IsDirty);

        using var reader = ArchiveReader.Open(zip);
        var paths = reader.Items.Select(i => i.Path).ToList();
        Assert.Contains("tree/docs/extra.txt", paths);
        Assert.Contains("tree/New Folder", paths);
        Assert.DoesNotContain("tree/docs/deep/c.bin", paths);
        var outFolder = P("check");
        reader.Extract(reader.Items, outFolder, "", true, null, CancellationToken.None);
        Assert.Equal("ALPHA!", File.ReadAllText(Path.Combine(outFolder, "tree", "a.txt")));
    }

    [Fact]
    public void Convert_zip_to_iso_keeps_every_file_and_leaves_the_zip_open()
    {
        var tree = MakeTree();
        var zip = P("conv.zip");
        ArchiveWriter.Write(ArchiveFormat.Zip, zip, ContentOf(tree), null, CancellationToken.None);
        using var session = ArchiveSession.Open(zip);
        double last = 0;
        session.SaveAs(P("conv.iso"), ArchiveFormat.Iso, keepBoot: true, new SyncProgress<double>(p => last = p), CancellationToken.None);
        Assert.Equal(zip, session.FilePath);
        Assert.InRange(last, 0.5, 1.01);
        using var iso = ArchiveReader.Open(P("conv.iso"));
        Assert.Equal(3, iso.FileCount);
        Assert.Equal("CONV", iso.VolumeName);
    }

    [Fact]
    public void Formats_that_cant_be_written_open_read_only()
    {
        var tree = MakeTree();
        var tgz = P("r.tar.gz");
        ArchiveWriter.Write(ArchiveFormat.TarGz, tgz, ContentOf(tree), null, CancellationToken.None);
        var gz = P("one.txt.gz");
        using (var fs = File.Create(gz))
        using (var z = new GZipStream(fs, CompressionLevel.Optimal)) z.Write(Encoding.ASCII.GetBytes("single file"));
        using var session = ArchiveSession.Open(gz);
        Assert.False(session.CanEdit);
        Assert.Throws<ArchiveException>(() => session.Delete(session.Items));
        var item = Assert.Single(session.Items);
        Assert.Equal("one.txt", item.Path);
        Assert.Equal(11, item.Size);
        var outFolder = P("gz");
        session.Reader!.Extract(session.Items, outFolder, "", false, null, CancellationToken.None);
        Assert.Equal("single file", File.ReadAllText(Path.Combine(outFolder, "one.txt")));
    }

    [Fact]
    public void A_bootable_iso_is_recognized_and_its_boot_image_kept()
    {
        var builder = new CDBuilder { UseJoliet = true, VolumeIdentifier = "BOOTME" };
        builder.AddFile("readme.txt", Encoding.ASCII.GetBytes("hi"));
        var boot = Enumerable.Range(0, 2048).Select(i => (byte)(i * 7)).ToArray();
        builder.SetBootImage(new MemoryStream(boot), BootDeviceEmulation.NoEmulation, 0x7C0);
        var iso = P("boot.iso");
        builder.Build(iso);

        using (var reader = ArchiveReader.Open(iso))
        {
            Assert.True(reader.IsBootable);
            var image = Assert.Single(reader.BootImages);
            Assert.Equal(BootPlatform.Bios, image.Platform);
            Assert.Equal(boot.Take(2048), image.Data.Take(2048));
        }
        using var session = ArchiveSession.Open(iso);
        session.SaveAs(P("copy.iso"), ArchiveFormat.Iso, keepBoot: true, null, CancellationToken.None);
        using var copy = ArchiveReader.Open(P("copy.iso"));
        Assert.True(copy.IsBootable);
        Assert.Equal("BOOTME", copy.VolumeName);
    }

    [Fact]
    public void Saving_an_edited_bootable_iso_in_place_keeps_boot_name_dates_and_streams_from_the_original()
    {
        var builder = new CDBuilder { UseJoliet = true, VolumeIdentifier = "SETUP_DISC" };
        builder.AddFile(@"sources\install.wim", Encoding.ASCII.GetBytes("pretend wim"));
        builder.AddFile("setup.exe", Encoding.ASCII.GetBytes("pretend exe"));
        var boot = Enumerable.Range(0, 2048).Select(i => (byte)(i * 3)).ToArray();
        builder.SetBootImage(new MemoryStream(boot), BootDeviceEmulation.NoEmulation, 0x7C0);
        var iso = P("setup.iso");
        builder.Build(iso);
        var extra = P("autounattend.xml");
        File.WriteAllText(extra, "<unattend/>");

        using (var reader = ArchiveReader.Open(iso))
        {
            Assert.Equal(IsoFileSystems.Iso9660 | IsoFileSystems.Joliet, reader.FileSystems);
            Assert.NotNull(reader.StreamOf(reader.Items.First(i => !i.IsFolder)));
        }
        var logFolder = P("logs");
        ArchiveLog.Folder = logFolder;
        try
        {
            using var session = ArchiveSession.Open(iso);
            session.Add(new[] { extra }, "");
            using (var log = ArchiveLog.Start("Save setup.iso"))
                session.SaveAs(iso, ArchiveFormat.Iso, keepBoot: true, null, CancellationToken.None, log);
            Assert.False(session.IsDirty);
            Assert.Contains(session.Items, i => i.Path == "autounattend.xml");
        }
        finally { ArchiveLog.Folder = null; }
        Assert.False(File.Exists(iso + ".kodiak-part"));
        var logText = File.ReadAllText(Assert.Single(Directory.GetFiles(logFolder, "*.log")));
        Assert.Contains("straight from the original image", logText);
        Assert.Contains("Saved", logText);

        using var saved = ArchiveReader.Open(iso);
        Assert.True(saved.IsBootable);
        Assert.Equal(boot, saved.BootImages.Single().Data.Take(2048));
        Assert.Equal("SETUP_DISC", saved.VolumeName);
        Assert.Equal(3, saved.FileCount);
        var outFolder = P("saved");
        saved.Extract(saved.Items, outFolder, "", true, null, CancellationToken.None);
        Assert.Equal("pretend wim", File.ReadAllText(Path.Combine(outFolder, "sources", "install.wim")));
    }

    [Fact]
    public void A_file_over_4_gb_or_deep_folders_make_the_iso_udf_only_like_windows_setup_discs()
    {
        var small = new[] { new SourceFile("a.txt", "") { Length = 10 } };
        var all = IsoFileSystems.Iso9660 | IsoFileSystems.Joliet | IsoFileSystems.Udf;
        Assert.Equal(all, ImapiImage.Choose(IsoFileSystems.None, small, Array.Empty<string>(), out _));
        Assert.Equal(IsoFileSystems.Iso9660 | IsoFileSystems.Udf, ImapiImage.Choose(IsoFileSystems.Iso9660 | IsoFileSystems.Udf, small, Array.Empty<string>(), out _));
        Assert.Equal(IsoFileSystems.Iso9660 | IsoFileSystems.Joliet, ImapiImage.Choose(IsoFileSystems.Joliet, small, Array.Empty<string>(), out _));

        var wim = new[] { new SourceFile("sources/install.wim", "") { Length = 5_100_000_000 } };
        Assert.Equal(IsoFileSystems.Udf, ImapiImage.Choose(all, wim, Array.Empty<string>(), out var why));
        Assert.Contains("install.wim", why);
        Assert.Equal(IsoFileSystems.Udf, ImapiImage.Choose(all, small, new[] { "1/2/3/4/5/6/7/8/9" }, out _));
        Assert.Equal(all, ImapiImage.Choose(all, small, new[] { "1/2/3/4/5/6/7/8" }, out _));
    }

    [Fact]
    public void Rename_moves_a_file_or_a_whole_folder_and_saves()
    {
        var tree = MakeTree();
        var zip = P("ren.zip");
        ArchiveWriter.Write(ArchiveFormat.Zip, zip, ContentOf(tree), null, CancellationToken.None);
        using var session = ArchiveSession.Open(zip);
        Assert.Null(session.Rename(session.Items.Single(i => i.Path == "tree/a.txt"), "docs"));      // taken
        Assert.Null(session.Rename(session.Items.Single(i => i.Path == "tree/a.txt"), "x/y.txt"));   // a slash
        Assert.Null(session.Rename(session.Items.Single(i => i.Path == "tree/a.txt"), "  "));
        Assert.Equal("tree/alpha.txt", session.Rename(session.Items.Single(i => i.Path == "tree/a.txt"), "alpha.txt"));
        Assert.Equal("tree/papers", session.Rename(session.Items.Single(i => i.Path == "tree/docs"), "papers"));
        // A file in the renamed folder can be renamed again, and deleted things stay deleted.
        Assert.Equal("tree/papers/bee.txt", session.Rename(session.Items.Single(i => i.Path == "tree/papers/b.txt"), "bee.txt"));
        session.Delete(new[] { session.Items.Single(i => i.Path == "tree/papers/deep") });
        Assert.Equal("tree/stuff", session.Rename(session.Items.Single(i => i.Path == "tree/papers"), "stuff"));
        Assert.True(session.Items.Single(i => i.Path == "tree/stuff/bee.txt").IsRenamed);
        Assert.True(session.IsDirty);

        session.SaveAs(zip, ArchiveFormat.Zip, keepBoot: false, null, CancellationToken.None);
        using var reader = ArchiveReader.Open(zip);
        var paths = reader.Items.Where(i => !i.IsFolder).Select(i => i.Path).OrderBy(p => p, StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { "tree/alpha.txt", "tree/stuff/bee.txt" }, paths);
        var outFolder = P("ren");
        reader.Extract(reader.Items, outFolder, "", true, null, CancellationToken.None);
        Assert.Equal("bravo bravo", File.ReadAllText(Path.Combine(outFolder, "tree", "stuff", "bee.txt")));
    }

    [Fact]
    public void Too_little_free_space_stops_before_anything_is_written()
    {
        var ex = Assert.Throws<ArchiveException>(() => ArchiveWriter.RequireSpace(_dir, long.MaxValue / 2, "the new file", ArchiveLog.None));
        Assert.Contains("free space", ex.Message);
        ArchiveWriter.RequireSpace(_dir, 1, "the new file", ArchiveLog.None);
    }

    [Fact]
    public void Raw_2352_byte_sector_images_with_a_cue_read_as_iso()
    {
        // Build a plain ISO, then wrap every 2048-byte sector into a MODE1/2352 raw sector (sync, header, data, EDC/ECC space).
        var builder = new CDBuilder { UseJoliet = true, VolumeIdentifier = "RAWDISC" };
        builder.AddFile("music\\track.txt", Encoding.ASCII.GetBytes("from a bin file"));
        var cooked = P("cooked.iso");
        builder.Build(cooked);
        var data = File.ReadAllBytes(cooked);
        var bin = P("game.bin");
        using (var fs = File.Create(bin))
        {
            for (int s = 0; s < data.Length / 2048; s++)
            {
                var raw = new byte[2352];
                raw[0] = 0; for (int i = 1; i <= 10; i++) raw[i] = 0xFF; raw[11] = 0; raw[15] = 1;
                Array.Copy(data, s * 2048, raw, 16, 2048);
                fs.Write(raw);
            }
        }
        File.WriteAllText(P("game.cue"), "FILE \"game.bin\" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n");

        Assert.Equal(ArchiveFormat.RawDisc, ArchiveFormats.Detect(bin));
        foreach (var open in new[] { P("game.cue"), bin })
        {
            using var reader = ArchiveReader.Open(open);
            Assert.Equal("RAWDISC", reader.VolumeName);
            var outFolder = P("raw-" + Path.GetExtension(open).TrimStart('.'));
            reader.Extract(reader.Items, outFolder, "", false, null, CancellationToken.None);
            Assert.Equal("from a bin file", File.ReadAllText(Path.Combine(outFolder, "music", "track.txt")));
        }
    }

    [Fact]
    public void A_cue_can_only_name_a_file_beside_it()
    {
        File.WriteAllText(P("x.cue"), "FILE \"..\\..\\Windows\\secret.bin\" BINARY\r\n TRACK 01 MODE1/2048\r\n");
        var track = RawSectors.ParseCue(P("x.cue"));
        Assert.NotNull(track);
        Assert.Equal(P("secret.bin"), track!.DataFile);
    }

    [Fact]
    public void Contents_decide_the_format_not_the_name()
    {
        var tree = MakeTree();
        var zip = P("looks-like.iso");
        ArchiveWriter.Write(ArchiveFormat.Zip, P("real.zip"), ContentOf(tree), null, CancellationToken.None);
        File.Copy(P("real.zip"), zip);
        Assert.Equal(ArchiveFormat.Zip, ArchiveFormats.Detect(zip));
        File.WriteAllText(P("plain.txt"), "not an archive");
        Assert.Equal(ArchiveFormat.Unknown, ArchiveFormats.Detect(P("plain.txt")));
        Assert.Throws<ArchiveException>(() => ArchiveReader.Open(P("plain.txt")));
    }

    [Fact]
    public void Tar_links_are_never_listed_or_followed()
    {
        var tar = P("links.tar");
        using (var fs = File.Create(tar))
        using (var w = new TarWriter(fs))
        {
            w.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, "link") { LinkName = "/etc/passwd" });
            var f = new PaxTarEntry(TarEntryType.RegularFile, "real.txt") { DataStream = new MemoryStream(Encoding.ASCII.GetBytes("ok")) };
            w.WriteEntry(f);
        }
        using var reader = ArchiveReader.Open(tar);
        Assert.Equal(new[] { "real.txt" }, reader.Items.Select(i => i.Path));
    }

    [Fact]
    public void Iso_disc_names_follow_the_iso_9660_rules()
    {
        Assert.Equal("MY_PHOTOS_2026", ArchiveWriter.IsoVolumeName("My Photos 2026"));
        Assert.Equal("ABCDEFGHIJKLMNOP", ArchiveWriter.IsoVolumeName("abcdefghijklmnopqrstu"));
        Assert.Equal("NEW_DISC", ArchiveWriter.IsoVolumeName("  "));
    }

    [Fact]
    public void Mounted_image_list_is_read_and_sorted_by_drive_letter()
    {
        var output = "C:\\Images\\b.vhdx\t\t1073741824\t3\r\nD:\\x.iso\tG:\t4000000\t1\r\nD:\\y.iso\tE:,F:\t5\t1\r\n";
        var list = VirtualDrives.Parse(output);
        Assert.Equal(new[] { "y.iso", "x.iso", "b.vhdx" }, list.Select(m => m.Name));
        Assert.Equal("E:", list[0].FirstLetter);
        Assert.Equal("VHDX Virtual Disk", list[2].Kind);
        Assert.Equal("ISO Disc Image", list[1].Kind);
    }

    [Fact]
    public void Powershell_quoting_cant_be_broken_out_of()
    {
        Assert.Equal("'C:\\it''s; Remove-Item x'", VirtualDrives.Quote("C:\\it's; Remove-Item x"));
        // PowerShell ends a single-quoted string at curly quotes too, so they are doubled as well (audit, 2026-12-05).
        Assert.Equal("'C:\\it\u2019\u2019s; calc; \u2018\u2018x'", VirtualDrives.Quote("C:\\it\u2019s; calc; \u2018x"));
        Assert.Equal("'a\u201A\u201Ab\u201B\u201Bc'", VirtualDrives.Quote("a\u201Ab\u201Bc"));
        Assert.True(VirtualDrives.NeedsAdministrator("disk.vhdx"));
        Assert.False(VirtualDrives.NeedsAdministrator("disc.ISO"));
    }

    [Fact]
    public void Open_filter_and_writable_lists_stay_a_to_z()
    {
        Assert.Equal(ArchiveFormats.OpenExtensions.OrderBy(e => e, StringComparer.Ordinal), ArchiveFormats.OpenExtensions);
        var names = ArchiveFormats.Writable.Select(ArchiveFormats.Name).ToList();
        Assert.Equal(names.OrderBy(n => n, StringComparer.Ordinal), names);
    }

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Archives", name);

    [Fact]
    public void Seven_zip_archives_open_and_extract()
    {
        using var reader = ArchiveReader.Open(Fixture("sample.7z"));
        Assert.Equal(ArchiveFormat.SevenZip, reader.Format);
        Assert.Equal(new[] { "sample/a.txt", "sample/docs/b.txt" }, reader.Items.Where(i => !i.IsFolder).Select(i => i.Path));
        var outFolder = P("7z");
        reader.Extract(reader.Items, outFolder, "sample", false, null, CancellationToken.None);
        Assert.Equal("bravo bravo", File.ReadAllText(Path.Combine(outFolder, "docs", "b.txt")));
    }

    [Fact]
    public void A_password_protected_archive_asks_and_a_wrong_password_is_said_plainly()
    {
        var path = Fixture("secret.7z");
        var ex = Assert.Throws<PasswordNeededException>(() => { using var r = ArchiveReader.Open(path); r.Extract(r.Items, P("x"), "", false, null, CancellationToken.None); });
        Assert.Contains("password", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<PasswordNeededException>(() => { using var r = ArchiveReader.Open(path, "wrong"); r.Extract(r.Items, P("y"), "", false, null, CancellationToken.None); });
        Assert.False(File.Exists(Path.Combine(P("y"), "sample", "a.txt")));
        using var reader = ArchiveReader.Open(path, "kodiak");
        var outFolder = P("secret");
        reader.Extract(reader.Items, outFolder, "", false, null, CancellationToken.None);
        Assert.Equal("alpha", File.ReadAllText(Path.Combine(outFolder, "sample", "a.txt")));
    }

    [Fact]
    public void A_disk_image_holding_an_ntfs_volume_opens_without_its_system_files()
    {
        var img = P("ntfs.img");
        using (var gz = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ntfs-4k-clusters.img.gz")), CompressionMode.Decompress))
        using (var fs = File.Create(img)) gz.CopyTo(fs);
        Assert.Equal(ArchiveFormat.DiskImage, ArchiveFormats.Detect(img));
        using var reader = ArchiveReader.Open(img);
        Assert.NotEmpty(reader.Items);
        Assert.DoesNotContain(reader.Items, i => i.Name.StartsWith('$'));
    }

    /// <summary>IProgress that reports on the calling thread, so the last value is known when the call returns.</summary>
    private sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
