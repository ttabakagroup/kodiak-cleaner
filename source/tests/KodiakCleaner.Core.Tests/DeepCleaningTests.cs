using System.Text.RegularExpressions;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Deep Cleaning (Ted, 0.9.14 Beta): the preset, its switch, the registry part and the Advanced Cleaning items added with it.</summary>
public sealed class DeepCleaningTests
{
    // Items that only show when a browser or program is installed; the rest are always in the catalog.
    private static readonly string[] OnlyWhenInstalled =
    {
        "brave.", "chrome.", "firefox.", "floorp.", "helium.", "msedge.", "mullvad.", "opera.", "operagx.", "vivaldi.", "waterfox.",
        "filezilla.", "nvidia.", "onedrive.", "steam.", "vlc.", "adv.apple", "adv.foxit", "adv.store.", "adv.mssearch",
    };

    [Fact]
    public void Every_preset_item_is_a_real_item()
    {
        var ids = CleanCatalog.Build().Select(t => t.Id).ToHashSet();
        Assert.Equal(DeepCleaning.Ids.Count, DeepCleaning.Ids.Distinct().Count());
        foreach (var id in DeepCleaning.Ids.Where(id => !OnlyWhenInstalled.Any(id.StartsWith)))
            Assert.True(ids.Contains(id), id + " isn't a Cleaner item");
        // Program items use the ids their catalog code makes.
        var catalog = File.ReadAllText(Repo.File("src", "KodiakCleaner.Core", "Cleaning", "CleanCatalog.cs")) +
                      File.ReadAllText(Repo.File("src", "KodiakCleaner.Core", "Cleaning", "CleanCatalog.More.cs"));
        foreach (var id in DeepCleaning.Ids.Where(id => OnlyWhenInstalled.Any(id.StartsWith)))
        {
            var dot = id.IndexOf('.');
            var start = id[..dot];
            var rest = id[(dot + 1)..];
            Assert.True(catalog.Contains($"\"{id}\"") || catalog.Contains($"\"{start}\"") || catalog.Contains($"(\"{rest.Split('.').Last()}\""),
                id + " isn't made anywhere in the catalog");
        }
    }

    [Fact]
    public void Ted_s_list_is_in_and_the_unticked_ones_are_out()
    {
        foreach (var id in new[] { "task.components", "task.hibernate", "task.shadows", "adv.prefetch", "adv.printqueue", "task.dc.filehistory",
                     "adv.installercache", "task.fontcache", "task.muicache", "chrome.cookies", "msedge.history", "adv.webcache", "adv.indexdat",
                     "task.rdpmru", "task.regedit", "task.7zip", "adv.store.todo", "win.recyclebin" })
            Assert.Contains(id, DeepCleaning.Ids);
        foreach (var id in new[] { "task.compactos", "task.eventlogs", "task.wipefree", "task.envpath", "adv.jumplists", "adv.oldprefetch",
                     "task.netpasswords", "chrome.passwords", "chrome.formdata", "task.shellbags" })
            Assert.DoesNotContain(id, DeepCleaning.Ids);
        Assert.DoesNotContain(DeepCleaning.Ids, DeepCleaning.IsDownloads);
        // The tray icon cache stays out of the catalog: Explorer writes its own copy back, so clearing it does nothing.
        Assert.DoesNotContain(CleanCatalog.Build(), t => t.Id == "task.traynotify");
    }

    [Fact]
    public void Downloads_only_when_asked_for()
    {
        var catalog = CleanCatalog.Build();
        Assert.DoesNotContain(DeepCleaning.Pick(catalog), t => DeepCleaning.IsDownloads(t.Id));
        Assert.Equal(6, DeepCleaning.Pick(catalog, withDownloads: true).Count(t => DeepCleaning.IsDownloads(t.Id)));
    }

    [Fact]
    public void Registry_part_runs_every_check()
    {
        Assert.Equal(RegistryScanner.Categories, DeepCleaning.RegistryChecks);
        Assert.Equal(15, DeepCleaning.RegistryChecks.Count);
        var cli = Repo.Read("src", "KodiakCleaner.App", "CommandLine.cs");
        Assert.Matches(@"Registry\(scanOnly: false, categories: null\)", cli);
        var vm = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "CleanerViewModel.cs");
        Assert.Contains("RegistryScanner.Fix(issues, backup: true)", vm);
        Assert.Contains("DeepCleaning.RegistryChecks", vm);
    }

    [Fact]
    public void Switch_is_described_and_the_button_is_on_the_Cleaner_page()
    {
        Assert.Contains(CommandLineHelp.Switches, s => s.Name == "deepcleaning" && s.Usages.Single() == "KodiakCleaner.exe /deepcleaning [/downloads]");
        Assert.Contains("\"deepcleaning\"", Repo.Read("src", "KodiakCleaner.App", "CommandLine.cs"));
        Assert.Contains("Command=\"{Binding DeepCleanCommand}\"", Repo.Read("src", "KodiakCleaner.App", "Views", "CleanerView.xaml"));
        Assert.Contains("/deepcleaning", Repo.Read("README.md"));
    }

    [Fact]
    public void New_items_are_Advanced_Cleaning_and_the_risky_ones_ask_first()
    {
        var catalog = CleanCatalog.Build().ToDictionary(t => t.Id);
        foreach (var id in new[] { "adv.indexdat", "adv.webcache", "adv.oldprefetch", "adv.installercache", "adv.webdav", "adv.mmc", "adv.wmp",
                     "adv.officepictures", "task.fontcache", "task.muicache", "task.rdpmru", "task.ieforms", "task.iepasswords",
                     "task.ielastdownload", "task.netpasswords", "task.netusage" })
        {
            Assert.True(catalog.ContainsKey(id), id);
            Assert.True(catalog[id].Advanced && catalog[id].Group == CleanCatalog.AdvancedGroup && !catalog[id].EnabledByDefault, id);
        }
        foreach (var id in new[] { "adv.installercache", "task.iepasswords", "task.netpasswords", "task.netusage" })
            Assert.True(catalog[id].Warning.Length > 0, id + " should ask first");
        foreach (var id in new[] { "task.fontcache", "task.netusage", "adv.installercache", "adv.oldprefetch", "adv.webdav" })
            Assert.True(catalog[id].RequiresAdmin, id + " needs administrator rights");
        // The installer cache item only ever touches $PatchCache$, never the installers Windows needs to uninstall programs.
        Assert.All(catalog["adv.installercache"].Rules, r => Assert.EndsWith(@"$PatchCache$", r.Directory));
    }

    [Fact]
    public void Foxit_filter_keeps_settings_and_documents()
    {
        Assert.True(CleanCatalog.InCacheTempOrLogFolder(@"C:\Users\A\AppData\Local\Foxit Software\Foxit PDF Editor\Cache\x.dat"));
        Assert.True(CleanCatalog.InCacheTempOrLogFolder(@"C:\Users\A\AppData\Roaming\Foxit Software\Addon\logs\a.log"));
        Assert.False(CleanCatalog.InCacheTempOrLogFolder(@"C:\Users\A\AppData\Roaming\Foxit Software\Foxit PDF Editor\Preferences.xml"));
        Assert.False(CleanCatalog.InCacheTempOrLogFolder(@"C:\Users\A\AppData\Roaming\Foxit Software\Catalog\Templates\t.pdf"));
    }

    [Fact]
    public void Network_passwords_are_only_Windows_domain_credentials()
    {
        const string list = """

            Currently stored credentials:

                Target: Domain:target=NAS
                Type: Domain Password
                User: NAS\ted

                Target: LegacyGeneric:target=git:https://example.com
                Type: Generic
                User: ted

                Target: Domain:target=TERMSRV/office-pc
                Type: Domain Password
                User: ted

                Target: WindowsLive:target=virtualapp/didlogical
                Type: Generic
                Local machine persistence
            """;
        Assert.Equal(new[] { "NAS", "TERMSRV/office-pc" }, NetworkCredentials.Parse(list.Replace("\n", "\r\n")));
        Assert.Empty(NetworkCredentials.Parse("* NONE *"));
    }

    [Fact]
    public void New_registry_lists_are_backed_up_and_MUI_keeps_LangID()
    {
        var tasks = Repo.Read("src", "KodiakCleaner.App", "SystemTasks.cs");
        foreach (var id in new[] { "task.muicache", "task.rdpmru", "task.ieforms", "task.iepasswords", "task.ielastdownload" })
            Assert.Matches(new Regex($@"\[""{Regex.Escape(id)}""\] = new\(""\w+"""), tasks);
        Assert.Contains("Keep: new[] { \"LangID\" }", tasks);
        Assert.Contains("RegistryBackup.Save(keys.Select", tasks);
    }
}
