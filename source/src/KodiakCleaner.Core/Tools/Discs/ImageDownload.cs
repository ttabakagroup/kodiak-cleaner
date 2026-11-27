using System.Net.Http.Headers;
using KodiakCleaner.Core.Tools.Archives;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>
/// Flash from a Link (Ted, 2026-11-27): downloads an image from a web address the person typed, only when they click Download, into a
/// file they pick (written as .kodiak-part, then moved). Nothing else is sent: no cookies, no Kodiak Cleaner details beyond a plain
/// user agent. http links are refused unless they're https; the server's redirects are followed (download sites use mirrors).
/// </summary>
public static class ImageDownload
{
    /// <summary>The link as an https (or http) address, or null with nothing usable.</summary>
    public static Uri? ParseLink(string text)
    {
        var t = (text ?? "").Trim();
        if (t.Length == 0) return null;
        if (!t.Contains("://")) t = "https://" + t;
        return Uri.TryCreate(t, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) && u.Host.Length > 0 ? u : null;
    }

    /// <summary>A file name for the download: the server's (Content-Disposition), else the link's last part, else image.iso.</summary>
    public static string FileNameFor(Uri link, string? contentDisposition = null)
    {
        string? name = null;
        if (contentDisposition is { Length: > 0 } && ContentDispositionHeaderValue.TryParse(contentDisposition, out var cd))
            name = (cd.FileNameStar ?? cd.FileName)?.Trim('"');
        if (string.IsNullOrWhiteSpace(name)) name = Uri.UnescapeDataString(link.Segments.LastOrDefault() ?? "").Trim('/');
        name = new string((name ?? "").Where(c => !Path.GetInvalidFileNameChars().Contains(c) && c is not ('\\' or '/' or ':')).ToArray()).Trim(' ', '.');
        return name.Length == 0 ? "image.iso" : name.Length > 120 ? name[^120..] : name;
    }

    /// <summary>Downloads <paramref name="link"/> to <paramref name="target"/>; progress gets (bytes so far, total or null).</summary>
    public static async Task DownloadAsync(Uri link, string target, Action<long, long?>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        if (link.Scheme != Uri.UriSchemeHttps) throw new ArchiveException("Only https links can be downloaded, so the file can't be changed on the way.");
        var temp = target + ".kodiak-part";
        using var http = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = true, MaxAutomaticRedirections = 10 }) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("KodiakCleaner");
        log.Line($"Downloading {link} to {target}");
        try
        {
            using var response = await http.GetAsync(link, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) throw new ArchiveException($"The site answered {(int)response.StatusCode} {response.ReasonPhrase}: the file isn't there, or it can't be downloaded directly.");
            if (response.RequestMessage?.RequestUri is { } final && final.Scheme != Uri.UriSchemeHttps)
                throw new ArchiveException("The link sent the download to a plain http address, which isn't safe. Use the https link from the download page.");
            var type = response.Content.Headers.ContentType?.MediaType ?? "";
            if (type.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
                throw new ArchiveException("That link opens a web page, not a file. Copy the direct link of the download itself.");
            long? total = response.Content.Headers.ContentLength;
            ArchiveWriter.RequireSpace(Path.GetDirectoryName(Path.GetFullPath(target))!, (total ?? 0) + (64L << 20), "the download", log);
            await using (var input = await response.Content.ReadAsStreamAsync(ct))
            await using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true))
            {
                var buffer = new byte[1 << 20];
                long done = 0;
                int n;
                while ((n = await input.ReadAsync(buffer, ct)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, n), ct);
                    done += n;
                    progress?.Invoke(done, total);
                }
                if (total is { } t && done != t) throw new ArchiveException($"The download stopped early ({done:N0} of {t:N0} bytes). Try again.");
                log.Line($"Downloaded {done:N0} bytes");
            }
            File.Move(temp, target, overwrite: true);
        }
        catch (HttpRequestException ex)
        {
            throw new ArchiveException("The file couldn't be downloaded: " + ex.Message);
        }
        finally
        {
            if (File.Exists(temp)) try { File.Delete(temp); } catch (IOException) { }
        }
    }
}
