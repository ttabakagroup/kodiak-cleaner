using KodiakCleaner.Core.About;

// dotnet run --project tools/MakeDocs -- <output-folder> <dev|beta|stable> [portable-folder]
// The optional third folder gets the Portable ZIP's own files (shortcuts and the version file, e.g. 0.9.13.txt).
if (args.Length is < 2 or > 3 || !Enum.TryParse<ReleaseChannel>(args[1], ignoreCase: true, out var channel))
{
    Console.Error.WriteLine("Usage: MakeDocs <output-folder> <dev|beta|stable> [portable-folder]");
    return 1;
}
var repo = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(repo, "version.json"))) repo = Path.GetDirectoryName(repo) ?? throw new DirectoryNotFoundException("version.json not found");
DocsFolder.Write(repo, args[0], channel);
foreach (var file in DocsFolder.Files) Console.WriteLine($"Docs: {Path.Combine(args[0], file)}");
if (args.Length == 3)
{
    DocsFolder.WritePortable(repo, args[2], channel);
    foreach (var file in DocsFolder.PortableFiles(File.ReadAllText(Path.Combine(repo, "version.json")))) Console.WriteLine($"Portable: {Path.Combine(args[2], file)}");
}
return 0;
