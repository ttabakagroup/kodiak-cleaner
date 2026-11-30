using System.Globalization;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using KodiakCleaner.Core.Tools.Archives;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>One edition inside a Windows image file (install.wim / install.esd).</summary>
public sealed record WimImage(int Index, string Name, string Description, long SizeBytes)
{
    public string SizeText => SizeBytes <= 0 ? "" : $"{SizeBytes / (double)(1L << 30):0.0} GB";
    public override string ToString() => Name;
}

/// <summary>
/// Windows' own DISM (System32\dism.exe, always run with /English so its output can be read). Lists the editions in a
/// Windows image, splits a large install.wim for FAT32, applies an edition to a drive, exports, deletes and adds drivers.
/// </summary>
public static class Dism
{
    public static string Exe => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "dism.exe");

    private static readonly Regex Percent = new(@"(\d{1,3}(?:\.\d)?)%", RegexOptions.Compiled);

    /// <summary>Reads "/Get-WimInfo" output: blocks of Index, Name, Description and Size lines.</summary>
    public static IReadOnlyList<WimImage> ParseImages(string output)
    {
        var list = new List<WimImage>();
        int index = 0; string name = "", desc = ""; long size = 0;
        void Flush()
        {
            if (index > 0) list.Add(new WimImage(index, name, desc, size));
            index = 0; name = desc = ""; size = 0;
        }
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            int colon = line.IndexOf(':');
            if (colon <= 0) continue;
            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            switch (key)
            {
                case "Index":
                    Flush();
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out index);
                    break;
                case "Name": name = value; break;
                case "Description": desc = value; break;
                case "Size":
                    var digits = new string(value.Where(char.IsDigit).ToArray());
                    long.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out size);
                    break;
            }
        }
        Flush();
        return list;
    }

    /// <summary>
    /// Reads the editions straight from a WIM or ESD file's own header and XML (no DISM, no copy), so the editions inside an ISO
    /// can be listed while it's still an ISO. Header: "MSWIM", the XML resource header at byte 72 (size in 7 bytes, flags,
    /// offset, original size); the XML is UTF-16 and never compressed.
    /// </summary>
    public static IReadOnlyList<WimImage> ReadEditions(Stream wim)
    {
        var header = new byte[208];
        wim.Position = 0;
        if (wim.Read(header, 0, header.Length) < 96 || System.Text.Encoding.ASCII.GetString(header, 0, 5) != "MSWIM") return Array.Empty<WimImage>();
        long size = (long)(System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(72)) & 0x00FFFFFFFFFFFFFF);
        long offset = System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(80));
        if (size <= 0 || size > 64 << 20 || offset <= 0 || offset + size > wim.Length) return Array.Empty<WimImage>();
        var xml = new byte[size];
        wim.Position = offset;
        wim.ReadExactly(xml);
        var text = System.Text.Encoding.Unicode.GetString(xml).TrimStart('\uFEFF');
        var list = new List<WimImage>();
        try
        {
            var doc = System.Xml.Linq.XDocument.Parse(text);
            foreach (var image in doc.Root!.Elements("IMAGE"))
            {
                int.TryParse((string?)image.Attribute("INDEX"), out int index);
                string name = (string?)image.Element("DISPLAYNAME") ?? (string?)image.Element("NAME") ?? $"Edition {index}";
                string desc = (string?)image.Element("DISPLAYDESCRIPTION") ?? (string?)image.Element("DESCRIPTION") ?? "";
                long.TryParse((string?)image.Element("TOTALBYTES"), out long bytes);
                if (index > 0) list.Add(new WimImage(index, name, desc, bytes));
            }
        }
        catch (System.Xml.XmlException) { }
        return list.OrderBy(i => i.Index).ToList();
    }

    /// <summary>The last percentage on a DISM progress line ("[=====  42.0%   ]"), or null.</summary>
    public static double? ParsePercent(string line)
    {
        var m = Percent.Matches(line);
        if (m.Count == 0) return null;
        return double.TryParse(m[^1].Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var p) ? Math.Clamp(p, 0, 100) : null;
    }

    [SupportedOSPlatform("windows")]
    public static IReadOnlyList<WimImage> GetImages(string image, ArchiveLog log, CancellationToken ct = default)
    {
        var (code, output) = UsbWriter.Run(Exe, $"/English /Get-WimInfo /WimFile:{Q(image)}", log, ct: ct);
        if (code != 0) throw new ArchiveException(Problem("read the editions in this image", code, output));
        return ParseImages(output);
    }

    [SupportedOSPlatform("windows")]
    public static void SplitImage(string wim, string swmPath, int sizeMb, ArchiveLog log, CancellationToken ct)
        => Check(UsbWriter.Run(Exe, $"/English /Split-Image /ImageFile:{Q(wim)} /SWMFile:{Q(swmPath)} /FileSize:{sizeMb}", log, ct: ct), "split the Windows image");

    [SupportedOSPlatform("windows")]
    public static void ApplyImage(string image, int index, string applyDir, ArchiveLog log, CancellationToken ct, Action<double>? percent = null, string? swmPattern = null)
        => Check(UsbWriter.Run(Exe, $"/English /Apply-Image /ImageFile:{Q(image)}{(swmPattern is null ? "" : $" /SWMFile:{Q(swmPattern)}")} /Index:{index} /ApplyDir:{Q(applyDir)}", log, Report(percent), ct), "apply the Windows image");

    /// <summary>Copies one edition into a new or existing WIM (an ESD becomes a normal WIM, maximum compression).</summary>
    [SupportedOSPlatform("windows")]
    public static void ExportImage(string source, int index, string target, ArchiveLog log, CancellationToken ct, Action<double>? percent = null, string? swmPattern = null, bool fast = false)
        => Check(UsbWriter.Run(Exe, $"/English /Export-Image /SourceImageFile:{Q(source)}{(swmPattern is null ? "" : $" /SWMFile:{Q(swmPattern)}")} /SourceIndex:{index} /DestinationImageFile:{Q(target)} /Compress:{(fast ? "fast" : "max")} /CheckIntegrity", log, Report(percent), ct), "export the edition");

    [SupportedOSPlatform("windows")]
    public static void DeleteImage(string wim, int index, ArchiveLog log, CancellationToken ct)
        => Check(UsbWriter.Run(Exe, $"/English /Delete-Image /ImageFile:{Q(wim)} /Index:{index} /CheckIntegrity", log, ct: ct), "remove the edition");

    /// <summary>Mounts the edition in a private folder, adds every driver under the folder, and commits (or discards on any failure).</summary>
    [SupportedOSPlatform("windows")]
    public static void AddDrivers(string wim, int index, string driverFolder, ArchiveLog log, CancellationToken ct, Action<string>? step = null)
    {
        var mount = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Mount " + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(mount);
        bool mounted = false;
        try
        {
            step?.Invoke("Opening the edition…");
            Check(UsbWriter.Run(Exe, $"/English /Mount-Image /ImageFile:{Q(wim)} /Index:{index} /MountDir:{Q(mount)}", log, ct: ct), "open the edition");
            mounted = true;
            step?.Invoke("Adding drivers…");
            Check(UsbWriter.Run(Exe, $"/English /Image:{Q(mount)} /Add-Driver /Driver:{Q(driverFolder)} /Recurse", log, ct: ct), "add the drivers");
            step?.Invoke("Saving the edition…");
            Check(UsbWriter.Run(Exe, $"/English /Unmount-Image /MountDir:{Q(mount)} /Commit", log), "save the edition");
            mounted = false;
        }
        finally
        {
            if (mounted) UsbWriter.Run(Exe, $"/English /Unmount-Image /MountDir:{Q(mount)} /Discard", log);
            try { Directory.Delete(mount, false); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static Action<string>? Report(Action<double>? percent)
        => percent is null ? null : line => { if (ParsePercent(line) is { } p) percent(p); };

    private static void Check((int Code, string Output) r, string what)
    {
        if (r.Code != 0) throw new ArchiveException(Problem(what, r.Code, r.Output));
    }

    /// <summary>DISM's own "Error: …" line when there is one.</summary>
    public static string Problem(string what, int code, string output)
    {
        var error = output.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.Contains('%'))
            .SkipWhile(l => !l.StartsWith("Error", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
        return error is null
            ? $"Windows couldn't {what} (DISM error {code}). The log has the details."
            : $"Windows couldn't {what}: {error}";
    }

    /// <summary>Quotes a path; a drive root stays unquoted ("W:\\"), since a backslash before a closing quote escapes it.</summary>
    public static string Q(string path)
    {
        var trimmed = path.TrimEnd('\\');
        return trimmed.Length == 2 && trimmed[1] == ':' ? trimmed + "\\" : "\"" + trimmed + "\"";
    }
}
