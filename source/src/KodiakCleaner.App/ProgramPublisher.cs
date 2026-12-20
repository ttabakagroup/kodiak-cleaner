using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Tools.ResourceWatch;

namespace KodiakCleaner.App;

/// <summary>
/// Who published a startup program (Ted, 2026-12-20: allow publishers, and always allow Kodiak apps). The publisher is the file's
/// checked signature (<see cref="FileSignature"/>, offline), so a program can't just claim a name; unsigned programs have none.
/// Remembered per file and last-written time, because reading a signature takes a moment.
/// </summary>
public static class ProgramPublisher
{
    public readonly record struct Info(string Publisher, bool IsKodiak);

    private static readonly ConcurrentDictionary<string, (DateTime Written, Info Info)> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static Info Of(string? program)
    {
        if (string.IsNullOrWhiteSpace(program)) return default;
        try
        {
            var file = new FileInfo(program);
            if (!file.Exists) return default;
            if (Cache.TryGetValue(file.FullName, out var hit) && hit.Written == file.LastWriteTimeUtc) return hit.Info;

            var sig = FileSignature.Check(file.FullName);
            var publisher = sig.Signature is SignatureKind.Signed or SignatureKind.Windows ? sig.Publisher.Trim() : "";
            string? company = null, product = null;
            try
            {
                var v = FileVersionInfo.GetVersionInfo(file.FullName);
                company = v.CompanyName;
                product = v.ProductName;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            var info = new Info(publisher, KeepList.IsKodiakProgram(file.FullName, company, product) || IsThisApp(file.FullName));
            Cache[file.FullName] = (file.LastWriteTimeUtc, info);
            return info;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return default;
        }
    }

    private static bool IsThisApp(string path) =>
        string.Equals(Path.GetFullPath(path), Path.GetFullPath(Integration.ExePath), StringComparison.OrdinalIgnoreCase);
}
