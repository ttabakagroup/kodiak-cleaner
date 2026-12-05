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
        "amd.", "anydesk.", "discord.", "filezilla.", "node.", "nvidia.", "onedrive.", "steam.", "vlc.", "whatsapp.", "zoom.",
        "adv.apple", "adv.boxdrive", "adv.foxit", "adv.nextcloud", "adv.store.", "adv.mssearch", "adv.vmware", "adv.whatsapplogs",
    };

    [Fact]
    public void Every_preset_item_is_a_real_item()
    {
        var ids = CleanCatalog.Build().Select(t => t.Id).ToHashSet();
        Assert.Equal(DeepCleaning.Ids.Count, DeepCleaning.Ids.Distinct().Count());
        foreach (var id in DeepCleaning.Ids.Where(id => id != DeepCleaning.RegistryId && !OnlyWhenInstalled.Any(id.StartsWith)))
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
    public void Every_safe_item_is_in_and_the_costly_ones_are_out()
    {
        foreach (var id in new[] { "task.components", "task.hibernate", "task.shadows", "adv.oldprefetch", "adv.printqueue", "task.dc.filehistory",
                     "adv.installercache", "task.fontcache", "task.muicache", "chrome.cookies", "msedge.history", "adv.webcache", "adv.indexdat",
                     "task.rdpmru", "task.regedit", "task.7zip", "adv.store.todo", "win.recyclebin", "task.storagesense", "task.dc.setup",
                     "task.dc.wininstall", "task.dc.setuplogs", "task.dc.upgradelogs", "task.dc.updatecleanup", "chrome.downloads",
                     "msedge.lastdownload", "firefox.history", "firefox.compact", "vivaldi.metrics", "helium.metrics", "win.widgets", "adv.gpucache", "zoom.cache" })
            Assert.Contains(id, DeepCleaning.Ids);
        foreach (var id in new[] { "task.compactos", "task.eventlogs", "task.envpath", "adv.jumplists", "adv.prefetch",
                     "task.netpasswords", "task.iepasswords", "chrome.passwords", "chrome.formdata", "firefox.formdata", "task.shellbags",
                     "brave.cookies", "chrome.session", "firefox.siteprefs", "chrome.bookmarksbackup", "telegram.cache", "adv.notepadpp", "task.netusage" })
        {
            Assert.DoesNotContain(id, DeepCleaning.Ids);
            Assert.NotNull(DeepCleaning.LeftOutReason(id));
        }
        Assert.DoesNotContain(DeepCleaning.Ids, DeepCleaning.IsDownloads);
        // The tray icon cache (Ted, 0.9.23) is cleanable now: Explorer is restarted so it can't write its old copy back. It costs
        // the person's icon choices, so Deep Cleaning leaves it out unless /all or a tick asks for it.
        Assert.Contains(CleanCatalog.Build(), t => t.Id == "task.traynotify");
        Assert.NotNull(DeepCleaning.LeftOutReason("task.traynotify"));
        Assert.NotNull(DeepCleaning.LeftOutReason("whatsapp.storage"));
    }

    /// <summary>Ted, 0.9.23: Deep Cleaning ticks everything that can and should be cleaned, so every item is either in it or left out with a reason.</summary>
    [Fact]
    public void Every_Cleaner_item_is_in_Deep_Cleaning_or_left_out_with_a_reason()
    {
        var ids = CleanCatalog.Build().Select(t => t.Id).ToHashSet();
        var main = File.ReadAllText(Repo.File("src", "KodiakCleaner.Core", "Cleaning", "CleanCatalog.cs"));
        var more = File.ReadAllText(Repo.File("src", "KodiakCleaner.Core", "Cleaning", "CleanCatalog.More.cs"));
        var all = main + more;
        foreach (Match m in Regex.Matches(all, @"Id = ""([a-z0-9.]+[a-z0-9])""")) ids.Add(m.Groups[1].Value);
        foreach (Match m in Regex.Matches(all, @"App\(""[^""]+"", ""([a-z0-9.]+)""")) ids.Add(m.Groups[1].Value);
        foreach (Match m in Regex.Matches(all, @"Task\(""([a-z0-9.]+)""")) ids.Add(m.Groups[1].Value);
        foreach (Match m in Regex.Matches(more, @"\(""(\w+)"", ""[^""]+"", ""[^""]+_""\)")) ids.Add("adv.store." + m.Groups[1].Value);
        string Body(string from, string to) => main[main.IndexOf(from, StringComparison.Ordinal)..main.IndexOf(to, StringComparison.Ordinal)];
        var chromium = Regex.Matches(Body("IEnumerable<CleanTarget> ChromiumTargets(string browser", "IEnumerable<CleanTarget> FirefoxTargets(string browser, string process"), @"Id = \$""\{id\}\.(\w+)""");
        var firefox = Regex.Matches(Body("FirefoxTargets(string browser, string id", "IEnumerable<CleanTarget> MullvadTargets()"), @"Id = \$""\{id\}\.(\w+)""");
        Assert.True(chromium.Count >= 8 && firefox.Count >= 8);
        foreach (var b in new[] { "chrome", "msedge", "brave", "vivaldi", "helium" })
            foreach (Match m in chromium) ids.Add($"{b}.{m.Groups[1].Value}");
        foreach (var b in new[] { "firefox", "floorp", "mullvad", "waterfox" })
            foreach (Match m in firefox) ids.Add($"{b}.{m.Groups[1].Value}");
        ids.Add("opera.cache");
        ids.Add("operagx.cache");
        Assert.True(ids.Count > 150, $"only {ids.Count} ids found");
        foreach (var id in ids)
            Assert.True(DeepCleaning.Ids.Contains(id) ^ DeepCleaning.LeftOutReason(id) is not null,
                id + " must be in Deep Cleaning or have a reason in DeepCleaning.LeftOut (not both)");
        foreach (var id in DeepCleaning.Ids.Where(i => i != DeepCleaning.RegistryId)) Assert.True(ids.Contains(id), id + " isn't a Cleaner item");
    }

    /// <summary>Ted, 0.9.23: the website's Command Line page lists every item and registry check ID (tools/CleanItemList/make.sh).</summary>
    [Fact]
    public void Website_item_list_is_current()
    {
        var path = Path.Combine(Repo.Root, "..", "website", "src", "clean-items.json");
        if (!File.Exists(path)) return; // a copy of source/ without the website beside it
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        var listed = doc.RootElement.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("id").GetString()!, i => i);
        foreach (var t in CleanCatalog.Build())
        {
            Assert.True(listed.ContainsKey(t.Id), t.Id + " is missing from website/src/clean-items.json: run tools/CleanItemList/make.sh");
            Assert.Equal(t.Name, listed[t.Id].GetProperty("name").GetString());
            Assert.Equal(DeepCleaning.Ids.Contains(t.Id), listed[t.Id].GetProperty("deep").GetBoolean());
        }
        foreach (var id in DeepCleaning.Ids.Where(i => i != DeepCleaning.RegistryId)) Assert.True(listed.ContainsKey(id), id + ": run tools/CleanItemList/make.sh");
        Assert.Equal(DeepCleaning.RegistryIds, doc.RootElement.GetProperty("registry").EnumerateArray().Select(r => r.GetProperty("id").GetString()!));
    }

    [Fact]
    public void Storage_Sense_runs_Windows_own_task_and_never_changes_settings()
    {
        var item = CleanCatalog.Build().Single(t => t.Id == "task.storagesense");
        Assert.True(item.Advanced && item.Kind == CleanTargetKind.Task && item.Warning.Length == 0 && !item.RequiresAdmin);
        var tasks = Repo.Read("src", "KodiakCleaner.App", "SystemTasks.cs");
        Assert.Contains(@"Folder = @""\Microsoft\Windows\DiskFootprint""", tasks);
        Assert.Contains(@"Name = ""StorageSense""", tasks);
        Assert.Contains(@"task.RunEx(null, ignoreConstraints, 0, """")", tasks);
        // Only starts the task: no RegisterTask, no Storage Sense policy writes (StoragePolicy).
        var body = tasks[tasks.IndexOf("private static class StorageSense", StringComparison.Ordinal)..tasks.IndexOf("private static class DiskCleanup", StringComparison.Ordinal)];
        Assert.DoesNotContain("RegisterTask", body);
        Assert.DoesNotContain("StoragePolicy", body);
        Assert.DoesNotContain("SetValue", body);
    }

    [Fact]
    public void Downloads_only_when_asked_for()
    {
        var catalog = CleanCatalog.Build();
        Assert.DoesNotContain(DeepCleaning.Pick(catalog), t => DeepCleaning.IsDownloads(t.Id));
        Assert.Equal(6, DeepCleaning.Pick(catalog, withDownloads: true).Count(t => DeepCleaning.IsDownloads(t.Id)));
    }

    /// <summary>Ted, 0.9.23: /deepcleaning = the Deep Cleaning ticks, /all = everything plus the registry, /add: and /remove: on top.</summary>
    [Fact]
    public void Command_line_picks_ticks_all_add_and_remove()
    {
        var catalog = CleanCatalog.Build();
        var every = RegistryScanner.Categories;
        // Never saved: the recommended list, every registry check, no Downloads.
        var (items, registry, unknown) = DeepCleaning.Resolve(catalog, null, all: false, null, null, withDownloads: false);
        Assert.Equal(every, registry);
        Assert.Empty(unknown);
        Assert.Equal(DeepCleaning.Pick(catalog).Select(t => t.Id), items.Select(t => t.Id));
        // Saved ticks, then add and remove (remove wins; "registry" is every check).
        (items, registry, unknown) = DeepCleaning.Resolve(catalog, new[] { "win.usertemp", "win.wer" }, all: false,
            new[] { "task.eventlogs", "WIN.RECENT" }, new[] { "win.wer", "registry", "task.eventlogs" }, withDownloads: false);
        Assert.Equal(new[] { "win.recent", "win.usertemp" }, items.Select(t => t.Id).Order());
        Assert.Empty(registry);
        Assert.Empty(unknown);
        // Each registry check on its own.
        (_, registry, _) = DeepCleaning.Resolve(catalog, new[] { "win.usertemp" }, false, new[] { "registry.fonts", "registry.helpfiles" }, null, false);
        Assert.Equal(new[] { "Fonts", "Help Files" }, registry);
        (_, registry, _) = DeepCleaning.Resolve(catalog, null, true, null, new[] { "registry.windowsservices" }, false);
        Assert.Equal(every.Length - 1, registry.Count);
        Assert.DoesNotContain("Windows Services", registry);
        Assert.Equal(15, DeepCleaning.RegistryIds.Distinct().Count());
        Assert.Contains("registry.activexandclassissues", DeepCleaning.RegistryIds);
        // /all: every item but Downloads, and every registry check.
        (items, registry, _) = DeepCleaning.Resolve(catalog, new[] { "win.usertemp" }, all: true, null, null, withDownloads: false);
        Assert.Equal(every, registry);
        Assert.Equal(catalog.Count(t => !DeepCleaning.IsDownloads(t.Id)), items.Count);
        Assert.Contains(items, t => t.Id == "task.compactos");
        // Wipe Free Space left the Cleaner (Ted, 0.9.37): /remove:task.wipefree still works, /add: reports it.
        Assert.DoesNotContain(catalog, t => t.Id == "task.wipefree");
        (_, _, unknown) = DeepCleaning.Resolve(catalog, null, all: true, null, new[] { "task.wipefree" }, false);
        Assert.Empty(unknown);
        (_, _, unknown) = DeepCleaning.Resolve(catalog, null, false, new[] { "task.wipefree" }, null, false);
        Assert.Equal(new[] { "task.wipefree" }, unknown);
        (items, _, _) = DeepCleaning.Resolve(catalog, null, all: true, null, new[] { "task.eventlogs" }, withDownloads: true);
        Assert.Equal(catalog.Count - 1, items.Count);
        // Unknown ids are reported, not ignored.
        (_, _, unknown) = DeepCleaning.Resolve(catalog, null, false, new[] { "nope.item", "registry.nope" }, new[] { "registry" }, false);
        Assert.Equal(new[] { "nope.item", "registry.nope" }, unknown);
        Assert.Equal(new[] { "a", "b" }, DeepCleaning.SplitIds(" a, ,b "));
        Assert.Equal("They sign you out", DeepCleaning.ShortReason("Cookies: they sign you out"));
    }

    [Fact]
    public void Registry_part_runs_every_check()
    {
        Assert.Equal(RegistryScanner.Categories, DeepCleaning.RegistryChecks);
        Assert.Equal(15, DeepCleaning.RegistryChecks.Count);
        var cli = Repo.Read("src", "KodiakCleaner.App", "CommandLine.cs");
        Assert.Matches(@"Registry\(scanOnly: scan, categories: registryChecks.Count == DeepCleaning.RegistryChecks.Count \? null", cli);
        Assert.Contains("scan = Has(\"scan\") || Has(\"scan-only\");", cli); // only /scan turns the fixes off
        var vm = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "CleanerViewModel.cs");
        Assert.Contains("RegistryScanner.Fix(issues, backup: true)", vm);
        Assert.Contains("DeepCleaning.RegistryChecks", vm);
    }

    [Fact]
    public void Switch_is_described_and_the_button_is_on_the_Cleaner_page()
    {
        Assert.Contains(CommandLineHelp.Switches, s => s.Name == "deepcleaning" && s.Usages.Single() == "KodiakCleaner.exe /deepcleaning [/all] [/add:ID,ID] [/remove:ID,ID] [/downloads]");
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
