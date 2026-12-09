using System.Security.Cryptography;
using System.Text.RegularExpressions;
using KodiakCleaner.Core.Tools.Archives;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>
/// One Linux system Download Linux offers (Ted, 2026-11-27). Everything comes from the project's own server: the newest release
/// folder is read from its listing (<see cref="VersionFolder"/>), the newest ISO and its SHA-256 from its official checksum list, and
/// the download is checked against that SHA-256 before it can be used.
/// </summary>
/// <param name="Name">Shown in the list, A to Z.</param>
/// <param name="About">One line on who it suits.</param>
/// <param name="Root">The https folder holding the release folders (or the ISO itself when there's no <see cref="VersionFolder"/>).</param>
/// <param name="VersionFolder">Regex for release folder names in <see cref="Root"/>; the highest version wins. Null = <see cref="Root"/> itself.</param>
/// <param name="SubPath">Added after the release folder ("release/", "Workstation/x86_64/iso/").</param>
/// <param name="Checksums">The checksum list's file name, or a regex for it in the folder's listing when <see cref="ChecksumsIsPattern"/>.</param>
/// <param name="Iso">Regex for the ISO's name in the checksum list; the highest version wins.</param>
public sealed record LinuxDistro(string Name, string About, string Root, string? VersionFolder, string SubPath, string Checksums, string Iso, bool ChecksumsIsPattern = false)
{
    public override string ToString() => Name;
}

/// <summary>Where a Linux ISO was found: its address, file name and the SHA-256 its project publishes.</summary>
public sealed record LinuxRelease(LinuxDistro Distro, Uri Iso, string FileName, string Sha256, Uri ChecksumList);

public static class LinuxImages
{
    /// <summary>Popular desktop systems, A to Z. Only their own servers (or the mirror their download page links).</summary>
    public static readonly IReadOnlyList<LinuxDistro> All =
    [
        new("Arch Linux", "For people who like to build their own system; starts as a text installer.",
            "https://geo.mirror.pkgbuild.com/iso/latest/", null, "", "sha256sums.txt", @"^archlinux-\d{4}\.\d{2}\.\d{2}-x86_64\.iso$"),
        new("Debian", "Stable and long lasting, with the GNOME desktop. Live, so you can try it before installing.",
            "https://cdimage.debian.org/debian-cd/current-live/amd64/iso-hybrid/", null, "", "SHA256SUMS", @"^debian-live-[\d.]+-amd64-gnome\.iso$"),
        new("Fedora Workstation", "Up-to-date and polished, with the GNOME desktop.",
            "https://dl.fedoraproject.org/pub/fedora/linux/releases/", @"^\d+$", "Workstation/x86_64/iso/",
            @"^Fedora-Workstation-.*-CHECKSUM$", @"^Fedora-Workstation-Live-.*x86_64.*\.iso$", ChecksumsIsPattern: true),
        new("Kubuntu (LTS)", "Ubuntu with the KDE Plasma desktop, which feels familiar after Windows. Long-term support.",
            "https://cdimage.ubuntu.com/kubuntu/releases/", @"^\d[02468]\.04$", "release/", "SHA256SUMS", @"^kubuntu-[\d.]+-desktop-amd64\.iso$"),
        new("Linux Mint", "The Cinnamon desktop, laid out like Windows. A popular first Linux.",
            "https://mirrors.edge.kernel.org/linuxmint/stable/", @"^\d+(\.\d+)?$", "", "sha256sum.txt", @"^linuxmint-[\d.]+-cinnamon-64bit\.iso$"),
        new("openSUSE Tumbleweed", "Always the newest programs, tested before each update.",
            "https://download.opensuse.org/tumbleweed/iso/", null, "", "openSUSE-Tumbleweed-DVD-x86_64-Current.iso.sha256", @"^openSUSE-Tumbleweed-DVD-x86_64-.*\.iso$"),
        new("Ubuntu (LTS)", "The most used Linux desktop. Long-term support: five years of updates.",
            "https://releases.ubuntu.com/", @"^\d[02468]\.04$", "", "SHA256SUMS", @"^ubuntu-[\d.]+-desktop-amd64\.iso$"),
        // Arm PCs (Ted, 2026-11-28: Arm support that follows the image): Ubuntu's own desktop image for 64-bit Arm.
        new("Ubuntu (LTS) for Arm", "The same Ubuntu for Arm64 PCs, such as Snapdragon laptops. Starts only on Arm PCs.",
            "https://cdimage.ubuntu.com/ubuntu/releases/", @"^\d[02468]\.04$", "release/", "SHA256SUMS", @"^ubuntu-[\d.]+-desktop-arm64\.iso$"),
        new("Xubuntu (LTS)", "Ubuntu with the light Xfce desktop, good on older PCs. Long-term support.",
            "https://cdimage.ubuntu.com/xubuntu/releases/", @"^\d[02468]\.04$", "release/", "SHA256SUMS", @"^xubuntu-[\d.]+-desktop-amd64\.iso$"),
        // Zorin's download page sends people to this mirror; the checksum list in the release folder is found by its name (Ted, 2026-11-28).
        new("Zorin OS", "Looks and works like Windows, built on Ubuntu. The free Core edition.",
            "https://mirrors.edge.kernel.org/zorinos-isos/", @"^\d+$", "",
            @"(?i)^(sha256sums?(\.txt)?|zorin-os-[\d.]+-core-64-bit[^/]*\.sha256(sum)?(\.txt)?)$", @"^Zorin-OS-[\d.]+-Core-64-bit(-r\d+)?\.iso$", ChecksumsIsPattern: true),
    ];

    private static readonly TimeSpan RegexWait = TimeSpan.FromSeconds(1);

    /// <summary>The names of the folders and files linked from a server's folder listing (no parent links, queries or other sites).</summary>
    public static List<string> ParseListing(string html)
    {
        var names = new List<string>();
        foreach (Match m in Regex.Matches(html, "href=\"([^\"]+)\"", RegexOptions.IgnoreCase, RegexWait))
        {
            var href = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value);
            if (href.Contains(':') || href.StartsWith('?') || href.StartsWith('/') || href.StartsWith('#') || href.StartsWith("..")) continue;
            var name = Uri.UnescapeDataString(href.TrimEnd('/'));
            if (name.Length > 0 && !name.Contains('/') && !names.Contains(name)) names.Add(name);
        }
        return names;
    }

    /// <summary>
    /// Reads a checksum list: "hash *name" or "hash  name" (sha256sum) and "SHA256 (name) = hash" (BSD, Fedora). Only SHA-256 hashes
    /// (64 hex digits) are kept; signature lines and comments are skipped.
    /// </summary>
    public static Dictionary<string, string> ParseChecksums(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("-----")) continue;
            var bsd = Regex.Match(line, @"^SHA256\s*\((.+)\)\s*=\s*([0-9a-fA-F]{64})$", RegexOptions.None, RegexWait);
            if (bsd.Success) { map[bsd.Groups[1].Value.Trim()] = bsd.Groups[2].Value.ToLowerInvariant(); continue; }
            var plain = Regex.Match(line, @"^([0-9a-fA-F]{64})\s+\*?(.+)$", RegexOptions.None, RegexWait);
            if (plain.Success) map[plain.Groups[2].Value.Trim().TrimStart('.', '/')] = plain.Groups[1].Value.ToLowerInvariant();
        }
        return map;
    }

    /// <summary>
    /// Compares names by their first version number ("26.04.1" after "26.04", "24.04.10" after "24.04.9", "43" after "9"), then as
    /// text. Numbers after it (like "amd64") don't count.
    /// </summary>
    public static int CompareVersions(string a, string b)
    {
        static List<long> Parts(string s) => Regex.Match(s, @"\d+(\.\d+)*", RegexOptions.None, RegexWait) is { Success: true } m
            ? m.Value.Split('.').Select(long.Parse).ToList() : [];
        var x = Parts(a);
        var y = Parts(b);
        for (int i = 0; i < Math.Min(x.Count, y.Count); i++)
            if (x[i] != y[i]) return x[i].CompareTo(y[i]);
        return x.Count != y.Count ? x.Count.CompareTo(y.Count) : string.CompareOrdinal(a, b);
    }

    /// <summary>The newest name matching <paramref name="pattern"/>, newest first after it (for falling back), or empty.</summary>
    public static List<string> Newest(IEnumerable<string> names, string pattern) =>
        names.Where(n => Regex.IsMatch(n, pattern, RegexOptions.None, RegexWait)).OrderByDescending(n => n, Comparer<string>.Create(CompareVersions)).ToList();

    /// <summary>The ISO to download from a checksum list: the newest matching name and its SHA-256.</summary>
    public static (string Name, string Sha256)? PickIso(Dictionary<string, string> checksums, string pattern) =>
        Newest(checksums.Keys, pattern) is [var name, ..] ? (name, checksums[name]) : null;

    /// <summary>Looks up the newest release on the project's server (folder listing and checksum list only; nothing downloaded yet).</summary>
    public static async Task<LinuxRelease> FindAsync(LinuxDistro d, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        using var http = Client();
        var root = new Uri(d.Root);
        var folders = new List<Uri>();
        if (d.VersionFolder is { } pattern)
        {
            var names = Newest(ParseListing(await GetTextAsync(http, root, ct)), pattern);
            if (names.Count == 0) throw new ArchiveException($"{d.Name}'s download server didn't list a release. Try again later, or download it from their website.");
            folders.AddRange(names.Take(3).Select(n => new Uri(root, n + "/" + d.SubPath)));
        }
        else folders.Add(new Uri(root, d.SubPath));

        // A brand-new release folder can be listed before its files are there: then the one before it is used.
        Exception? last = null;
        foreach (var folder in folders)
        {
            try
            {
                var sumsName = d.Checksums;
                if (d.ChecksumsIsPattern)
                    sumsName = Newest(ParseListing(await GetTextAsync(http, folder, ct)), d.Checksums).FirstOrDefault()
                        ?? throw new ArchiveException($"{d.Name}'s checksum list wasn't found.");
                var sumsUri = new Uri(folder, sumsName);
                var sums = ParseChecksums(await GetTextAsync(http, sumsUri, ct));
                if (PickIso(sums, d.Iso) is not { } iso) throw new ArchiveException($"{d.Name}'s checksum list doesn't name an ISO.");
                log.Line($"{d.Name}: {iso.Name} in {folder}, SHA-256 {iso.Sha256} from {sumsUri}");
                return new LinuxRelease(d, new Uri(folder, Uri.EscapeDataString(iso.Name)), iso.Name, iso.Sha256, sumsUri);
            }
            catch (ArchiveException ex) { last = ex; log.Line($"{folder}: {ex.Message}"); }
        }
        throw last ?? new ArchiveException($"{d.Name} couldn't be found.");
    }

    /// <summary>
    /// Downloads the ISO to <paramref name="target"/> and checks its SHA-256 against the project's list. A file that doesn't match is
    /// deleted and never used.
    /// </summary>
    public static async Task DownloadAsync(LinuxRelease r, string target, Action<long, long?>? progress, Action? checking, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        await ImageDownload.DownloadAsync(r.Iso, target, progress, ct, log);
        checking?.Invoke();
        var hash = await Task.Run(() => Sha256Of(target, ct), ct);
        if (!string.Equals(hash, r.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(target); } catch (IOException) { }
            log.Line($"SHA-256 {hash} doesn't match {r.Sha256}; deleted");
            throw new ArchiveException($"The download doesn't match the SHA-256 {r.Distro.Name} publishes, so it was deleted. It may have been damaged on the way. Try again.");
        }
        log.Line($"SHA-256 matches {r.Distro.Name}'s list: {hash}");
    }

    public static string Sha256Of(string path, CancellationToken ct)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[4 << 20];
        int n;
        while ((n = fs.Read(buffer, 0, buffer.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            sha.AppendData(buffer, 0, n);
        }
        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }

    private static HttpClient Client()
    {
        var http = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = true, MaxAutomaticRedirections = 10, AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("KodiakCleaner");
        return http;
    }

    /// <summary>A listing or checksum list: https only (redirects too), at most 2 MB.</summary>
    private static async Task<string> GetTextAsync(HttpClient http, Uri uri, CancellationToken ct)
    {
        if (uri.Scheme != Uri.UriSchemeHttps) throw new ArchiveException("Only https addresses are used.");
        try
        {
            using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) throw new ArchiveException($"{uri.Host} answered {(int)response.StatusCode} {response.ReasonPhrase}.");
            if (response.RequestMessage?.RequestUri is { } final && final.Scheme != Uri.UriSchemeHttps)
                throw new ArchiveException($"{uri.Host} sent the request to a plain http address, which isn't safe.");
            await using var s = await response.Content.ReadAsStreamAsync(ct);
            var buffer = new MemoryStream();
            var chunk = new byte[64 << 10];
            int n;
            while ((n = await s.ReadAsync(chunk, ct)) > 0)
            {
                buffer.Write(chunk, 0, n);
                if (buffer.Length > (2 << 20)) throw new ArchiveException($"{uri.Host} sent more than expected.");
            }
            return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
        }
        catch (HttpRequestException ex) { throw new ArchiveException($"{uri.Host} couldn't be reached: {ex.Message}"); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new ArchiveException($"{uri.Host} didn't answer in time."); }
    }
}
