namespace KodiakCleaner.Core.Tools;

/// <summary>An older copy of a driver Windows keeps in its driver store, and the copy that stays.</summary>
public sealed record OldDriverVersion(DriverPackage Package, DriverPackage Kept, string OriginalName)
{
    public string Description => Package.Description;
    public string Provider => Package.Provider;
    public string Version => Package.Version;
    public string Date => Package.Date;
    public string PublishedName => Package.PublishedName;
    public string KeptVersion => Kept.Version;
    /// <summary>What its driver store folder holds (0 when unknown).</summary>
    public long Bytes { get; init; }
    public string SizeText => Bytes > 0 ? Util.ByteSize.Format(Bytes) : "";
}

/// <summary>
/// Remove Old Driver Versions (Ted's audit, 2026-12-16): Windows keeps every version of a driver it ever installed (each update adds
/// another oemNN.inf with the same original .inf name). The newest version of each driver and every version a device uses stay; only
/// older, unused copies are offered, and Windows itself refuses to delete one a device still needs (no /force).
/// </summary>
public static class DriverVersions
{
    /// <summary>"nvlddmkm.inf" from a driver store folder name such as "nvlddmkm.inf_amd64_8f2e0c1d5a7b3e9f"; "" when it isn't one.</summary>
    public static string OriginalName(string storeFolder)
    {
        var at = storeFolder.LastIndexOf(".inf_", StringComparison.OrdinalIgnoreCase);
        return at <= 0 ? "" : storeFolder[..(at + 4)].ToLowerInvariant();
    }

    /// <summary>A driver version ("31.0.15.3699") as a comparable Version; unreadable versions sort lowest.</summary>
    public static Version VersionOf(string text) =>
        System.Version.TryParse((text ?? "").Trim(), out var v) ? v : new Version(0, 0);

    /// <summary>A driver date ("12/31/2024", the INF's DriverVer form) for breaking ties; unreadable dates sort lowest.</summary>
    public static DateTime DateOf(string text) =>
        DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : DateTime.MinValue;

    /// <summary>
    /// The older, unused copies: a package is offered only when packages with the same original .inf name and a higher version (or the
    /// same version and a later date) cover every device it is for. Makers ship one .inf name for several devices (Intel's ibtusb.inf:
    /// one package per Bluetooth chip, all the same version), so the name alone doesn't make two packages versions of one driver (Ted's
    /// PC, 2026-12-16). Packages in <paramref name="inUse"/> stay; one whose original name or devices aren't known is never offered.
    /// </summary>
    public static List<OldDriverVersion> Old(IEnumerable<DriverPackage> packages, IReadOnlyDictionary<string, string> originalOf,
        IReadOnlyDictionary<string, IReadOnlySet<string>> idsOf, ISet<string> inUse)
    {
        // ponytail: Windows-version and processor limits on a model section aren't compared; add them if a newer package ever narrows those.
        var old = new List<OldDriverVersion>();
        var known = packages.Where(p => originalOf.TryGetValue(p.PublishedName, out var o) && o.Length > 0 &&
                                        idsOf.TryGetValue(p.PublishedName, out var ids) && ids.Count > 0);
        foreach (var group in known.GroupBy(p => originalOf[p.PublishedName], StringComparer.OrdinalIgnoreCase))
        {
            var newestFirst = group.OrderByDescending(p => VersionOf(p.Version)).ThenByDescending(p => DateOf(p.Date)).ToList();
            foreach (var p in newestFirst.Where(p => !inUse.Contains(p.PublishedName)))
            {
                var mine = idsOf[p.PublishedName];
                var newer = newestFirst.Where(n => IsNewer(n, p) && idsOf[n.PublishedName].Overlaps(mine)).ToList();
                if (newer.Count > 0 && mine.All(id => newer.Any(n => idsOf[n.PublishedName].Contains(id)))) old.Add(new OldDriverVersion(p, newer[0], group.Key));
            }
        }
        return old.OrderBy(o => o.Provider, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.Description, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(o => VersionOf(o.Version)).ToList();
    }

    private static bool IsNewer(DriverPackage a, DriverPackage b)
    {
        int byVersion = VersionOf(a.Version).CompareTo(VersionOf(b.Version));
        return byVersion > 0 || (byVersion == 0 && DateOf(a.Date) > DateOf(b.Date));
    }
}
