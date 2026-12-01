namespace KodiakCleaner.App;

public sealed record Credit(string Name, string Use, string License, string Url);

/// <summary>Every third-party font, library and tool Kodiak Cleaner uses. Add new credits here; About lists them from this one place.</summary>
public static class Credits
{
    public static IReadOnlyList<Credit> All { get; } = new[]
    {
        new Credit("DiscUtils", "Reads ISO, UDF, VHD, VHDX, NTFS and FAT inside disc and disk images (Archives and Discs)", "MIT License", "https://github.com/DiscUtils/DiscUtils"),
        new Credit("Fredoka", "The font for all text, Regular and SemiBold, built into the app with its license", "SIL Open Font License 1.1", "https://github.com/hafontia/Fredoka-One"),
        new Credit(".NET and WPF", "The runtime and user interface framework", "MIT License", "https://github.com/dotnet/wpf"),
        new Credit("WiX Toolset", "Builds the MSI installer (not part of the app itself)", "Microsoft Reciprocal License", "https://wixtoolset.org"),
        new Credit("Microsoft.Data.Sqlite and SQLitePCLRaw", "Read and tidy browser databases (Cleaner: Download History, Internet History, Compact Databases)", "MIT License and Apache License 2.0", "https://github.com/ericsink/SQLitePCL.raw"),
        new Credit("SQLite", "The database engine browsers use, built in for the browser items", "Public domain", "https://sqlite.org"),
        new Credit("NAudio", "Converts audio with Windows' own codecs (Archives and Discs, Audio CD)", "MIT License", "https://github.com/naudio/NAudio"),
        new Credit("SharpCompress", "Reads ZIP, 7Z, RAR, TAR, GZ, BZ2 and XZ archives (Archives and Discs)", "MIT License", "https://github.com/adamhathcock/sharpcompress"),
        new Credit("wimlib and ManagedWimLib", "Reads Windows images: install.wim, install.esd and split install.swm (Archives and Discs)", "GNU LGPL 3.0 or later", "https://wimlib.net"),
        new Credit("Joveler.DynLoader", "Loads wimlib for ManagedWimLib", "MIT License", "https://github.com/ied206/Joveler.DynLoader"),
        new Credit("Segoe Fluent Icons", "Icons, from the font that comes with Windows (not bundled)", "Part of Windows", "https://learn.microsoft.com/windows/apps/design/style/segoe-fluent-icons-font"),
    };
}
