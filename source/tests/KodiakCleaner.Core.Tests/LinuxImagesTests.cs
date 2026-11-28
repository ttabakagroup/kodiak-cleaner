using KodiakCleaner.Core.Tools.Discs;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Download Linux (Ted, 2026-11-27): newest release from each project's own server, checked against its published SHA-256.</summary>
// Windows' image builder (IMAPI) keeps one stash file per process, so two ISOs built at once fail with "Cannot initialize
// file-system stash file". Every test class that builds an ISO shares this collection, so they run one at a time.
[Collection("Windows Image Builder")]
public class LinuxImagesTests
{
    private const string H1 = "faabcf33ae53976d2b8207a001ff32f4e5daae013505ac7188c9ea63988f8328";
    private const string H2 = "601e30fbf5d97759367c632e2c33630665039b7e2158fd068403da3ccf1bda1f";

    [Fact]
    public void The_list_is_a_to_z_and_uses_only_https()
    {
        var names = LinuxImages.All.Select(d => d.Name).ToList();
        Assert.Equal(names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase), names);
        Assert.All(LinuxImages.All, d => Assert.StartsWith("https://", d.Root));
        Assert.All(LinuxImages.All, d => Assert.EndsWith("/", d.Root));
    }

    [Fact]
    public void Zorin_picks_the_newest_core_iso_and_its_checksum_list()
    {
        // Ted, 2026-11-28: Zorin OS Core. Release folders are plain numbers; only the free Core 64-bit ISO is offered.
        var z = LinuxImages.All.Single(d => d.Name == "Zorin OS");
        Assert.Equal(new[] { "18", "17", "16" }, LinuxImages.Newest(new[] { "16", "17", "18", "Pro", "lost+found" }, z.VersionFolder!));
        Assert.True(z.ChecksumsIsPattern);
        var listing = new[] { "Zorin-OS-18-Core-64-bit.iso", "Zorin-OS-18-Core-64-bit.iso.sha256", "Zorin-OS-18-Lite-64-bit.iso.sha256", "SHA256SUMS", "README.txt" };
        var lists = LinuxImages.Newest(listing, z.Checksums);
        Assert.Contains("SHA256SUMS", lists);
        Assert.Contains("Zorin-OS-18-Core-64-bit.iso.sha256", lists);
        Assert.DoesNotContain("Zorin-OS-18-Lite-64-bit.iso.sha256", lists);
        var sums = LinuxImages.ParseChecksums($"{H1}  Zorin-OS-18-Core-64-bit.iso\n{H2}  Zorin-OS-18.1-Core-64-bit.iso\n{H1}  Zorin-OS-18.1-Lite-64-bit.iso\n{H1}  Zorin-OS-18.1-Education-64-bit.iso\n");
        Assert.Equal(("Zorin-OS-18.1-Core-64-bit.iso", H2), LinuxImages.PickIso(sums, z.Iso));
        Assert.StartsWith("https://", z.Root);
    }

    [Fact]
    public void Ubuntu_style_lists_pick_the_newest_point_release()
    {
        var sums = LinuxImages.ParseChecksums($"{H1} *ubuntu-26.04-desktop-amd64.iso\n{H2} *ubuntu-26.04.1-desktop-amd64.iso\n{H1} *ubuntu-26.04.1-live-server-amd64.iso\n");
        var pick = LinuxImages.PickIso(sums, LinuxImages.All.Single(d => d.Name.StartsWith("Ubuntu")).Iso);
        Assert.Equal(("ubuntu-26.04.1-desktop-amd64.iso", H2), pick);
    }

    [Fact]
    public void Debian_arch_and_mint_lists_are_read()
    {
        var debian = LinuxImages.ParseChecksums($"{H1}  debian-live-13.2.0-amd64-gnome.iso\n{H2}  debian-live-13.2.0-amd64-kde.iso\n");
        Assert.Equal("debian-live-13.2.0-amd64-gnome.iso", LinuxImages.PickIso(debian, LinuxImages.All.Single(d => d.Name == "Debian").Iso)!.Value.Name);
        var arch = LinuxImages.ParseChecksums($"{H1}  archlinux-2026.11.01-x86_64.iso\n{H2}  archlinux-x86_64.iso\n{H1}  archlinux-bootstrap-x86_64.tar.zst\n");
        Assert.Equal("archlinux-2026.11.01-x86_64.iso", LinuxImages.PickIso(arch, LinuxImages.All.Single(d => d.Name == "Arch Linux").Iso)!.Value.Name);
        var mint = LinuxImages.ParseChecksums($"{H1} *linuxmint-22.2-cinnamon-64bit.iso\n{H2} *linuxmint-22.2-mate-64bit.iso\n");
        Assert.Equal((H1), LinuxImages.PickIso(mint, LinuxImages.All.Single(d => d.Name == "Linux Mint").Iso)!.Value.Sha256);
    }

    [Fact]
    public void Fedora_bsd_style_signed_lists_are_read()
    {
        var text = "-----BEGIN PGP SIGNED MESSAGE-----\nHash: SHA256\n\n# Fedora-Workstation-Live-43-1.6.x86_64.iso: 2000000000 bytes\n"
            + $"SHA256 (Fedora-Workstation-Live-43-1.6.x86_64.iso) = {H2.ToUpperInvariant()}\n-----BEGIN PGP SIGNATURE-----\nabc\n";
        var sums = LinuxImages.ParseChecksums(text);
        var pick = LinuxImages.PickIso(sums, LinuxImages.All.Single(d => d.Name.StartsWith("Fedora")).Iso);
        Assert.Equal(("Fedora-Workstation-Live-43-1.6.x86_64.iso", H2), pick);
    }

    [Fact]
    public void Folder_listings_give_release_folders_newest_first()
    {
        var html = "<a href=\"?C=N;O=D\">Name</a><a href=\"/xubuntu/\">Parent</a><a href=\"22.04/\">22.04/</a><a href=\"24.04.5/\">x</a>"
            + "<a href=\"26.04/\">26.04/</a><a href=\"26.10/\">26.10/</a><a href=\"27.04/\">27.04/</a><a href=\"noble/\">noble/</a><a href=\"https://example.com/\">e</a>";
        var names = LinuxImages.ParseListing(html);
        Assert.DoesNotContain(names, n => n.Contains('?') || n.Contains(':') || n.Contains('/'));
        Assert.Equal(new[] { "26.04", "22.04" }, LinuxImages.Newest(names, LinuxImages.All.Single(d => d.Name.StartsWith("Ubuntu")).VersionFolder!));
        Assert.Equal(new[] { "43", "9" }, LinuxImages.Newest(new[] { "9", "43", "test" }, @"^\d+$"));
    }

    [Fact]
    public void A_download_that_doesnt_match_is_never_used()
    {
        var src = Repo.Read("src", "KodiakCleaner.Core", "Tools", "Discs", "LinuxImages.cs");
        Assert.Contains("File.Delete(target)", src);
        Assert.Contains("Uri.UriSchemeHttps", src);
        Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
            LinuxImages.Sha256Of(WriteEmpty(), CancellationToken.None));
    }

    private static string WriteEmpty()
    {
        var p = Path.Combine(Path.GetTempPath(), "kc-empty-" + Guid.NewGuid().ToString("N"));
        File.WriteAllBytes(p, []);
        return p;
    }

    [Fact]
    public void A_bootable_usb_is_checked_file_by_file_afterwards()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kc-verify-" + Guid.NewGuid().ToString("N"));
        try
        {
            var tree = Path.Combine(dir, "tree");
            Directory.CreateDirectory(Path.Combine(tree, "boot"));
            File.WriteAllText(Path.Combine(tree, "boot", "grub.cfg"), "menuentry");
            File.WriteAllBytes(Path.Combine(tree, "big.bin"), Enumerable.Range(0, 3 << 20).Select(i => (byte)i).ToArray());
            var content = new KodiakCleaner.Core.Tools.Archives.ArchiveContent();
            content.AddFromDisk(tree, "");
            var iso = Path.Combine(dir, "t.iso");
            KodiakCleaner.Core.Tools.Archives.ArchiveWriter.Write(KodiakCleaner.Core.Tools.Archives.ArchiveFormat.Iso, iso, content, null, CancellationToken.None);
            using var reader = KodiakCleaner.Core.Tools.Archives.ArchiveReader.Open(iso);
            var usb = Path.Combine(dir, "usb");
            var files = reader.Items.Where(i => !i.IsFolder).ToList();
            reader.Extract(files, usb, "", true, null, CancellationToken.None);
            var checks = files.Select(f => (f, usb)).ToList();
            UsbWriter.VerifyFiles(reader, checks, null, CancellationToken.None, KodiakCleaner.Core.Tools.Archives.ArchiveLog.None);

            File.WriteAllText(Directory.GetFiles(usb, "grub.cfg", SearchOption.AllDirectories).Single(), "menuentrX");
            var ex = Assert.Throws<KodiakCleaner.Core.Tools.Archives.ArchiveException>(() =>
                UsbWriter.VerifyFiles(reader, checks, null, CancellationToken.None, KodiakCleaner.Core.Tools.Archives.ArchiveLog.None));
            Assert.Contains("doesn't read back the same", ex.Message);
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
