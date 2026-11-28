namespace KodiakCleaner.Core.Cleaning;

public static partial class CleanCatalog
{
    /// <summary>
    /// More Advanced Cleaning items (Ted, 0.9.14 Beta, from his list of what a deep clean covers): Internet Explorer leftovers,
    /// the Windows Web Cache, old Prefetch data, the Windows Installer patch cache, Store apps' temporary files and a few
    /// programs' logs and caches. Like every Advanced Cleaning item they are never ticked by default. Only files a program or
    /// Windows makes again are offered; chats, documents, projects and settings are never touched.
    /// </summary>
    private static IEnumerable<CleanTarget> MoreAdvancedTargets()
    {
        const string g = AdvancedGroup;
        var twoWeeks = TimeSpan.FromDays(14);

        yield return new CleanTarget
        {
            Id = "adv.indexdat", Group = g, Advanced = true,
            Name = "Index.dat Files",
            Description = "The index files older Internet Explorer kept for its cache, history and cookies. Files in use are skipped.",
            Rules = new[]
            {
                new CleanRule(Local(@"Microsoft\Windows\History"), "index.dat"),
                new CleanRule(Local(@"Microsoft\Windows\INetCache"), "index.dat"),
                new CleanRule(Local(@"Microsoft\Windows\Temporary Internet Files"), "index.dat"),
                new CleanRule(Roaming(@"Microsoft\Windows\Cookies"), "index.dat"),
                new CleanRule(Roaming(@"Microsoft\Windows\IETldCache"), "index.dat"),
            },
        };
        yield return new CleanTarget
        {
            Id = "adv.webcache", Group = g, Advanced = true,
            Name = "Windows Web Cache",
            Description = "The shared database Windows and Internet Explorer keep their web cache and history in (WebCache). Windows makes a new one; files in use are skipped until you restart.",
            Rules = new[] { new CleanRule(Local(@"Microsoft\Windows\WebCache")) },
        };
        yield return new CleanTarget
        {
            Id = "adv.oldprefetch", Group = g, Advanced = true, RequiresAdmin = true,
            Name = "Old Prefetch Data",
            Description = "Prefetch files for programs not started in the last 14 days. The ones Windows uses now are kept, so start-up isn't slowed.",
            Rules = new[] { new CleanRule(WinDir("Prefetch"), "*.pf", Recursive: false, MinAge: twoWeeks, Filter: f => IsOlderThan(f, twoWeeks)) },
        };
        yield return new CleanTarget
        {
            Id = "adv.installercache", Group = g, Advanced = true, RequiresAdmin = true,
            Name = "Windows Installer Patch Cache",
            Description = @"Spare copies of program files Windows Installer keeps so updates can be removed ($PatchCache$ in C:\Windows\Installer). The installers themselves are never touched.",
            Warning = "Removing or repairing an update of some programs (such as Microsoft Office) may then ask for the program's original setup files.",
            Rules = new[] { new CleanRule(WinDir(@"Installer\$PatchCache$")) },
        };
        yield return new CleanTarget
        {
            Id = "adv.webdav", Group = g, Advanced = true, RequiresAdmin = true,
            Name = "WebDAV Cache",
            Description = "Files Windows copied from web folders (WebDAV network drives). They are downloaded again when you open them.",
            Rules = new[] { new CleanRule(WinDir(@"ServiceProfiles\LocalService\AppData\Local\Temp\TfsStore\Tfs_DAV")) },
        };
        yield return new CleanTarget
        {
            Id = "adv.mmc", Group = g, Advanced = true,
            Name = "Microsoft Management Console",
            Description = "The window sizes and column layouts saved for consoles such as Device Manager and Event Viewer. They open at their standard layout.",
            BlockingProcesses = new[] { "mmc" },
            Rules = new[] { new CleanRule(Roaming(@"Microsoft\MMC")) },
        };
        yield return new CleanTarget
        {
            Id = "adv.wmp", Group = g, Advanced = true,
            Name = "Windows Media Player Cache",
            Description = "Album art and converted copies Windows Media Player saved. Your music, videos and playlists are kept.",
            BlockingProcesses = new[] { "wmplayer" },
            Rules = new[]
            {
                new CleanRule(Local(@"Microsoft\Media Player\Art Cache")),
                new CleanRule(Local(@"Microsoft\Media Player\Transcoded Files Cache")),
            },
        };
        yield return new CleanTarget
        {
            Id = "adv.officepictures", Group = g, Advanced = true,
            Name = "Office Picture Manager Cache",
            Description = "Thumbnails Microsoft Office Picture Manager saved. Your pictures aren't touched.",
            BlockingProcesses = new[] { "ois" },
            Rules = new[] { new CleanRule(Local(@"Microsoft\OIS")) },
        };

        // Programs: listed only when their folder is there.
        string[] appleFolders = { Local(@"Apple\Apple Software Update"), Local(@"Apple Computer\Apple Software Update") };
        if (appleFolders.Any(Directory.Exists))
            yield return new CleanTarget
            {
                Id = "adv.apple", Group = g, Advanced = true,
                Name = "Apple Install Files",
                Description = "Installers Apple Software Update downloaded (iTunes, iCloud and others). Installed programs aren't touched.",
                Rules = appleFolders.Select(f => new CleanRule(f)).ToArray(),
            };
        var box = Local(@"Box\Box\logs");
        if (Directory.Exists(box))
            yield return new CleanTarget
            {
                Id = "adv.boxdrive", Group = g, Advanced = true,
                Name = "Box Drive Log Files",
                Description = "Box Drive's own logs more than 7 days old. Your files aren't touched.",
                Rules = new[] { new CleanRule(box, MinAge: TimeSpan.FromDays(7)) },
            };
        string[] foxit = { Local("Foxit Software"), Roaming("Foxit Software") };
        if (foxit.Any(Directory.Exists))
            yield return new CleanTarget
            {
                Id = "adv.foxit", Group = g, Advanced = true,
                Name = "Foxit PDF Cache and Logs",
                Description = "Files in the Cache, Temp and Log folders of Foxit's PDF programs. Your documents and settings are kept.",
                BlockingProcesses = new[] { "FoxitPDFEditor", "FoxitPhantomPDF", "FoxitPDFReader", "FoxitReader" },
                Rules = foxit.Select(f => new CleanRule(f, Filter: InCacheTempOrLogFolder)).ToArray(),
            };
        var nextcloud = Roaming(@"Nextcloud\logs");
        if (Directory.Exists(nextcloud))
            yield return new CleanTarget
            {
                Id = "adv.nextcloud", Group = g, Advanced = true,
                Name = "Nextcloud Log Files",
                Description = "The Nextcloud desktop client's sync logs more than 7 days old. Your files aren't touched.",
                Rules = new[] { new CleanRule(nextcloud, MinAge: TimeSpan.FromDays(7)) },
            };
        var notepadPp = Roaming(@"Notepad++");
        if (Directory.Exists(notepadPp))
            yield return new CleanTarget
            {
                Id = "adv.notepadpp", Group = g, Advanced = true,
                Name = "Notepad++ Session",
                Description = "The list of files Notepad++ reopens at start. The files themselves, and unsaved work in its backup folder, are kept.",
                Warning = "Notepad++ opens without the files you had open last time; you open them again yourself.",
                BlockingProcesses = new[] { "notepad++" },
                Rules = new[] { new CleanRule(notepadPp, "session.xml", Recursive: false) },
            };
        string[] vmware = { Local("VMware"), Roaming("VMware") };
        if (vmware.Any(Directory.Exists))
            yield return new CleanTarget
            {
                Id = "adv.vmware", Group = g, Advanced = true,
                Name = "VMware Log Files",
                Description = "Logs that VMware Horizon Client, Player and Workstation keep in your profile. Virtual machines and their own logs aren't touched.",
                BlockingProcesses = new[] { "vmware", "vmplayer", "vmware-view" },
                Rules = vmware.Select(f => new CleanRule(f, "*.log")).ToArray(),
            };
        var whatsAppLogs = Roaming(@"WhatsApp\logs");
        if (Directory.Exists(whatsAppLogs))
            yield return new CleanTarget
            {
                Id = "adv.whatsapplogs", Group = g, Advanced = true,
                Name = "WhatsApp Log Files",
                Description = "WhatsApp's own log files. Chats, pictures and sign-in are kept.",
                BlockingProcesses = new[] { "WhatsApp" },
                Rules = new[] { new CleanRule(whatsAppLogs) },
            };

        // Microsoft Store apps: each app's web cache and temporary folders only (AC\INetCache, AC\Temp, TempState).
        foreach (var (id, name, package) in StoreApps)
        {
            var folders = StorePackages(package).ToList();
            if (folders.Count == 0) continue;
            yield return new CleanTarget
            {
                Id = "adv.store." + id, Group = g, Advanced = true,
                Name = $"{name} Temporary Files",
                Description = $"Web cache and temporary files of the {name} app from the Microsoft Store. Its own data and sign-in are kept.",
                Rules = folders.SelectMany(p => new[]
                {
                    new CleanRule(Path.Combine(p, @"AC\INetCache")),
                    new CleanRule(Path.Combine(p, @"AC\Temp")),
                    new CleanRule(Path.Combine(p, "TempState")),
                }).ToArray(),
            };
        }
        var search = StorePackages("Microsoft.Windows.Search_").ToList();
        if (search.Count > 0)
            yield return new CleanTarget
            {
                Id = "adv.mssearch", Group = g, Advanced = true,
                Name = "Windows Search Cache",
                Description = "The Start menu search box's cache of web results and recent searches. Windows builds it again; files in use are skipped.",
                Rules = search.SelectMany(p => new[]
                {
                    new CleanRule(Path.Combine(p, @"AC\INetCache")),
                    new CleanRule(Path.Combine(p, "TempState")),
                    new CleanRule(Path.Combine(p, @"LocalState\DeviceSearchCache")),
                }).ToArray(),
            };

        // Windows tasks and registry lists (SystemTasks in the app does the work; registry lists are backed up first).
        yield return Task("task.fontcache", "Windows Font Cache",
            "Stops the Windows Font Cache service, deletes the cache it built and starts it again. Windows rebuilds it; fonts may look wrong until it does, so restart if they do.",
            admin: true);
        yield return Task("task.muicache", "Windows MUI Cache",
            "The names Windows saved for programs you've run, including ones that are gone. It is backed up to a .reg file first.");
        yield return Task("task.rdpmru", "Remote Desktop Recent Connections",
            "The computers Remote Desktop Connection lists as recent, and the user names remembered for them. It is backed up to a .reg file first. Saved .rdp files are kept.");
        yield return Task("task.ieforms", "Internet Explorer Form History",
            "Entries Internet Explorer offers again in forms and search boxes. It is backed up to a .reg file first.");
        yield return Task("task.iepasswords", "Internet Explorer Saved Passwords",
            "Passwords Internet Explorer saved for web forms. It is backed up to a .reg file first.",
            warning: "You'll have to type those passwords again in Internet Explorer. Passwords in other browsers and Windows' Credential Manager are kept.");
        yield return Task("task.ielastdownload", "Internet Explorer Last Download Location",
            "The folder Internet Explorer last saved a download to. It is backed up to a .reg file first.");
        yield return Task("task.netpasswords", "Network Passwords",
            "Windows passwords saved for other computers, shared folders and network drives (Credential Manager's Windows Credentials). Web and app sign-ins are kept.",
            warning: "You'll have to type the user name and password again for each shared folder, network drive and remote PC. They can't be brought back from here.");
        yield return Task("task.netusage", "Network Data Usage",
            "Stops Windows' usage service, deletes its record of how much data and battery each app used (System Resource Usage Monitor) and starts it again.",
            admin: true,
            warning: "Settings > Network usage and battery usage start counting again from zero.");
    }

    /// <summary>Store apps with their package family name start (the part before the publisher hash is enough to find them).</summary>
    private static readonly (string Id, string Name, string Package)[] StoreApps =
    {
        ("bingnews", "Microsoft News", "Microsoft.BingNews_"),
        ("clipchamp", "Clipchamp", "Clipchamp.Clipchamp_"),
        ("netflix", "Netflix", "4DF9E0F8.Netflix_"),
        ("photos", "Photos", "Microsoft.Windows.Photos_"),
        ("snip", "Snipping Tool", "Microsoft.ScreenSketch_"),
        ("stickynotes", "Sticky Notes", "Microsoft.MicrosoftStickyNotes_"),
        ("todo", "Microsoft To Do", "Microsoft.Todos_"),
        ("whatsapp", "WhatsApp", "5319275A.WhatsAppDesktop_"),
    };

    private static IEnumerable<string> StorePackages(string prefix) =>
        SafeDirectories(Local("Packages")).Where(d => Path.GetFileName(d).StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>True for a file inside a folder named Cache, Temp, Log or Logs (Foxit keeps those beside its settings).</summary>
    internal static bool InCacheTempOrLogFolder(string file)
    {
        var parts = file.Split('\\', '/').SkipLast(1);
        return parts.Any(p => p.Equals("Cache", StringComparison.OrdinalIgnoreCase) || p.Equals("Temp", StringComparison.OrdinalIgnoreCase) ||
                              p.Equals("Log", StringComparison.OrdinalIgnoreCase) || p.Equals("Logs", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Prefetch files: Windows rewrites a .pf each time the program starts, so its last-write time says when it last ran.</summary>
    private static bool IsOlderThan(string file, TimeSpan age)
    {
        try { return DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > age; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
