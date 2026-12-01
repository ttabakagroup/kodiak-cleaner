using System.Text.Encodings.Web;
using System.Text.Json;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.RegistryTools;

// Every Cleaner item (as a PC with every known program would list it) and every registry check, with what the website shows.
var onlyWhenInstalled = new[] { "adv.apple", "adv.boxdrive", "adv.foxit", "adv.mssearch", "adv.nextcloud", "adv.notepadpp", "adv.store.", "adv.vmware", "adv.whatsapplogs" };
var items = CleanCatalog.Build().Select(t => new
{
    id = t.Id, group = t.Group, name = t.Name, description = t.Description, advanced = t.Advanced, caution = t.Warning,
    admin = t.RequiresAdmin, ticked = t.EnabledByDefault, deep = DeepCleaning.Ids.Contains(t.Id),
    leftOut = DeepCleaning.LeftOutReason(t.Id) is { } r ? DeepCleaning.ShortReason(r) : "",
    downloads = DeepCleaning.IsDownloads(t.Id),
    whenInstalled = (!t.Advanced && t.Group != "Windows") || onlyWhenInstalled.Any(p => t.Id.StartsWith(p, StringComparison.Ordinal)),
}).ToList();
var registry = RegistryScanner.Categories.Select(c => new { id = DeepCleaning.RegistryIdFor(c), name = c }).ToList();
var json = JsonSerializer.Serialize(new { allRegistry = DeepCleaning.RegistryId, items, registry },
    new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
File.WriteAllText(args[0], json + "\n");
Console.WriteLine($"{items.Count} items, {registry.Count} registry checks -> {args[0]}");
