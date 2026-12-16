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
    /// The older, unused copies: packages that share an original .inf name are one driver; the newest (by version, then date) and every
    /// package in <paramref name="inUse"/> stay. A package whose original name isn't known is never offered.
    /// </summary>
    public static List<OldDriverVersion> Old(IEnumerable<DriverPackage> packages, IReadOnlyDictionary<string, string> originalOf, ISet<string> inUse)
    {
        var old = new List<OldDriverVersion>();
        var known = packages.Where(p => originalOf.TryGetValue(p.PublishedName, out var o) && o.Length > 0);
        foreach (var group in known.GroupBy(p => originalOf[p.PublishedName], StringComparer.OrdinalIgnoreCase))
        {
            var newestFirst = group.OrderByDescending(p => VersionOf(p.Version)).ThenByDescending(p => DateOf(p.Date))
                .ThenByDescending(p => p.PublishedName, StringComparer.OrdinalIgnoreCase).ToList();
            if (newestFirst.Count < 2) continue;
            var kept = newestFirst[0];
            foreach (var p in newestFirst.Skip(1))
                if (!inUse.Contains(p.PublishedName)) old.Add(new OldDriverVersion(p, kept, group.Key));
        }
        return old.OrderBy(o => o.Provider, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.Description, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(o => VersionOf(o.Version)).ToList();
    }
}
