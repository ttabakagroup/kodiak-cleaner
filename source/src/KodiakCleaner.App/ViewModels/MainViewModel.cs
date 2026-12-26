using System.Collections.ObjectModel;
using System.Windows.Input;
using KodiakCleaner.Core.Util;
using KodiakCleaner.Core.Updates;

namespace KodiakCleaner.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    public MainViewModel()
    {
        // Only the Cleaner and Settings are made at start (audit 2026-12-22, Ted: "go ahead with all the suggestions"). Every other
        // page's view model is made the first time it's opened or another page needs it (its property below), and its links to
        // other pages are set up then, so start-up doesn't build forty tools nobody opens.
        Cleaner = Made("cleaner", new CleanerViewModel());
        SettingsPage = Made("settings", new SettingsViewModel(Cleaner.ReloadTargets));
        Made("about", SettingsPage.About);
        UndoCenter = SettingsPage.Undo;
        UndoCenter.Navigate = Navigate;
        UndoCenter.DuplicatesRestore = new RelayCommand(() => Duplicates.RestoreCommand.Execute(null));
        // The update banner stays off Settings › Updates and About, whose Check for Updates button shows the work (Ted, 2026-12-10).
        SettingsPage.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SettingsViewModel.CurrentSection)) FollowUpdatePage(); };
        SettingsPage.About.ShowUpdateHistory = () => { Navigate("updatehistory"); UpdateHistory.ShowProgram(AppInfo.Name); };
        // Entering a Supporter code turns the donation reminder off and hides the banner.
        Supporter.Changed += () =>
        {
            if (!Supporter.IsSupporter) return;
            Donation.SupporterTurnsPromptOff();
            ShowDonationBanner = false;
        };

        // Glyphs from Segoe Fluent Icons / Segoe MDL2 Assets. Every page here can be pinned to Favorites (Ted, 2026-10-23);
        // the rest show under Tools, A to Z (Ted's choice). The key is the page's --page= name.
        Pinnable.Add(new NavPage("Apps and Updates", "\uE719", () => Apps, OnNavigated, key: "apps"));
        Pinnable.Add(new NavPage("Check My PC", "\uE9D9", () => Checkup, OnNavigated, key: "checkup"));
        Pinnable.Add(new NavPage("Cleaner", "\uE74D", () => Cleaner, OnNavigated, key: "cleaner"));
        Pinnable.Add(new NavPage("Privacy Switches", "\uE72E", () => PrivacySwitches, OnNavigated, key: "privacyswitches"));
        Pinnable.Add(new NavPage("Registry", "\uE943", () => Registry, OnNavigated, key: "registry"));
        Pinnable.Add(new NavPage("Startup", "\uE7E8", () => Startup, OnNavigated, key: "startup"));
        Pinnable.Add(new NavPage("Programs", "\uE71D", () => Programs, OnNavigated, key: "programs"));
        Pinnable.Add(new NavPage("Archives and Discs", "\uF012", () => Archives, OnNavigated, key: "archives"));
        Pinnable.Add(new NavPage("Boot Timer", "\uE916", () => BootTimer, OnNavigated, key: "boottimer"));
        Pinnable.Add(new NavPage("Browser Extensions", "\uEA86", () => Extensions, OnNavigated, key: "extensions"));
        Pinnable.Add(new NavPage("Defrag and TRIM", "\uEC4A", () => Optimize, OnNavigated, key: "optimize"));
        Pinnable.Add(new NavPage("Crash and Wake History", "\uE7BA", () => CrashWake, OnNavigated, key: "crashwake"));
        Pinnable.Add(new NavPage("Deleted File Recovery", "\uE7A7", () => Recovery, OnNavigated, key: "recovery"));
        Pinnable.Add(new NavPage("Disc Burner", "\uE958", () => DiscBurner, OnNavigated, key: "burner"));
        Pinnable.Add(new NavPage("Disk Analyzer", "\uEB05", () => DiskAnalyzer, OnNavigated, key: "disk"));
        Pinnable.Add(new NavPage("Drive Health", "\uE95E", () => DriveHealth, OnNavigated, key: "drivehealth"));
        Pinnable.Add(new NavPage("Drive Wiper", "\uEDA2", () => Wiper, OnNavigated, badge: "\uE74D", key: "wiper"));
        Pinnable.Add(new NavPage("Driver Backup", "\uE8F7", () => DriverBackup, OnNavigated, key: "driverbackup"));
        Pinnable.Add(new NavPage("Driver Cleaner", "\uE950", () => DriverCleaner, OnNavigated, key: "drivers"));
        Pinnable.Add(new NavPage("Duplicate Finder", "\uE8C8", () => Duplicates, OnNavigated, key: "duplicates"));
        Pinnable.Add(new NavPage("Empty Folders", "\uE8B7", () => EmptyFolders, OnNavigated, key: "emptyfolders"));
        Pinnable.Add(new NavPage("File Shredder", "\uE8C6", () => FileShredder, OnNavigated, key: "shredder"));
        Pinnable.Add(new NavPage("Fonts", "\uE8D2", () => Fonts, OnNavigated, key: "fonts"));
        Pinnable.Add(new NavPage("Hash Checker", "\uE928", () => HashChecker, OnNavigated, key: "hash"));
        Pinnable.Add(new NavPage("Integrity Check", "\uEA18", () => Integrity, OnNavigated, key: "integrity"));
        Pinnable.Add(new NavPage("Large Files", "\uE8A5", () => LargeFiles, OnNavigated, key: "largefiles"));
        Pinnable.Add(new NavPage("Mass Rename", "\uE8AC", () => MassRename, OnNavigated, key: "rename"));
        Pinnable.Add(new NavPage("Move to a New PC", "\uE8AB", () => MovePc, OnNavigated, key: "movepc"));
        Pinnable.Add(new NavPage("Network Repair", "\uE90F", () => NetworkRepair, OnNavigated, key: "network"));
        Pinnable.Add(new NavPage("Resource Watch", "\uE9D2", () => ResourceWatch, OnNavigated, key: "resources"));
        Pinnable.Add(new NavPage("Right-Click Menu Cleanup", "\uE700", () => RightClickMenu, OnNavigated, key: "rightclick"));
        Pinnable.Add(new NavPage("Scheduled Tasks", "\uE823", () => ScheduledTasks, OnNavigated, key: "tasks"));
        Pinnable.Add(new NavPage("Sector Viewer", "\uE8A1", () => SectorViewer, OnNavigated, key: "sectors"));
        Pinnable.Add(new NavPage("Services", "\uE9F5", () => Services, OnNavigated, key: "services"));
        Pinnable.Add(new NavPage("Restore Points", "\uE777", () => Restore, OnNavigated, key: "restore"));
        Pinnable.Add(new NavPage("Running Programs", "\uE7C4", () => TaskManager, OnNavigated, key: "taskmanager"));
        Pinnable.Add(new NavPage("Troubleshooter", "\uEBE8", () => Troubleshooter, OnNavigated, key: "troubleshoot"));
        Pinnable.Add(new NavPage("Update History", "\uE81C", () => UpdateHistory, OnNavigated, key: "updatehistory"));
        Pinnable.Add(new NavPage("USB Writer", "\uE88E", () => UsbWriter, OnNavigated, key: "usbwriter"));
        Pinnable.Add(new NavPage("Virtual Drives", "\uE7B8", () => VirtualDrives, OnNavigated, key: "virtualdrives"));
        Pinnable.Add(new NavPage("Windows Image", "\uE770", () => WindowsImage, OnNavigated, key: "windowsimage"));
        Pinnable.Add(new NavPage("Windows Update Repair", "\uE895", () => WindowsUpdateRepair, OnNavigated, key: "windowsupdate"));
        // Settings › Tools lists every one of them with a switch that hides it from the sidebar (Ted, 0.9.1 Beta).
        SettingsPage.SetTools(Pinnable.Select(p => new ToolChoice(p.Key, p.Title, p.Glyph, p.Badge)));
        // Settings › General › Open To (Ted, 2026-12-09): Last Page Used, then every tool A to Z.
        SettingsPage.SetOpenToPages(Pinnable.OrderBy(p => p.Title, StringComparer.OrdinalIgnoreCase).Select(p => (p.Key, p.Title)));
        // The window comes up in stages (audit 2026-12-22): the first frame has the header, Favorites, Find a Tool and the page; the
        // Tools list (forty entries, most below the fold) fills in right after it has been drawn.
        _toolsWait = true;
        ArrangeSidebar();
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, ShowTools);
        FooterPages.Add(new NavPage("Settings", "", SettingsPage, OnNavigated, id: "settings"));
        // System Information sits with Settings and About (Ted, 0.8.46), not in Tools.
        FooterPages.Add(new NavPage("System Information", "\uE7F4", () => SystemInfo, OnNavigated, id: "sysinfo"));
        FooterPages.Add(new NavPage("About", "\uE946", SettingsPage.About, OnNavigated, id: "about"));
        ToggleSidebarCommand = new RelayCommand(() => SidebarCollapsed = !SidebarCollapsed);
        ToggleSidebarLockCommand = new RelayCommand(() => SidebarLocked = !SidebarLocked);
        SidebarSettingsChanged += () =>
        {
            OnPropertyChanged(nameof(ShowPaperclip));
            OnPropertyChanged(nameof(SidebarCollapsed));
            OnPropertyChanged(nameof(ToolsExpanded));
            OnPropertyChanged(nameof(ToolsVisible));
            OnPropertyChanged(nameof(ShowResetToolsOrder));
            OnPropertyChanged(nameof(ShowMoreToolsHeading));
            OnPropertyChanged(nameof(MoreToolsVisible));
            OnPropertyChanged(nameof(SidebarLocked)); // re-sizes the sidebar (MainWindow.ApplySidebar)
            ArrangeSidebar(); // Favorites Order, Restore Default Order and Reset to Default
        };
        SettingsPage.ShowRequested += () => FooterPages[0].IsSelected = true;

        RestartAsAdminCommand = new RelayCommand(() => Elevation.RestartElevated(Elevation.CurrentPage), () => !IsAdministrator);
        HomeCommand = new RelayCommand(OpenHome);
        OpenToolsSettingsCommand = new RelayCommand(() => Navigate("tools"));
        SearchSettingsCommand = new RelayCommand(SearchSettings);
        OpenStartPage();

        BackgroundTasks.Changed += UpdateCornerTask;
        BackgroundTasks.Changed += UpdateTimeGuide;
        SettingsViewModel.TimeGuideChanged += UpdateTimeGuide;
        SettingsViewModel.AppSizeChanged += () => { OnPropertyChanged(nameof(PageMargin)); OnPropertyChanged(nameof(GuidePadding)); };
        HideTimeGuideCommand = new RelayCommand(() =>
        {
            SettingsPage.HideTimeGuide();
            Notice = "The Time Guide is hidden. Turn it back on in Settings › Tools › Time Guide.";
            return Task.CompletedTask;
        });
        _cornerDelay.Tick += (_, _) => { _cornerDelay.Stop(); UpdateCornerTask(); };
        OpenCornerTaskCommand = new RelayCommand(() =>
        {
            var page = EntryOf(CornerTask?.Owner);
            if (page is not null) page.IsSelected = true;
        });
        HideCornerTaskCommand = new RelayCommand(() =>
        {
            foreach (var t in BackgroundTasks.Running) _hidden.Add(t);
            UpdateCornerTask();
        });

        Supporter.Changed += () =>
        {
            OnPropertyChanged(nameof(ShowBadge));
            OnPropertyChanged(nameof(BadgeText));
        };
    }

    // Each page's view model and its --page= key, recorded when it's made (KeyOf never makes one).
    private readonly Dictionary<object, string> _keyOf = new(ReferenceEqualityComparer.Instance);
    private T Made<T>(string key, T page) where T : class { _keyOf[page] = key; return page; }
    private string? KeyOf(object? page) => page is null ? null : _keyOf.GetValueOrDefault(page);
    /// <summary>The sidebar entry showing <paramref name="page"/>, without making any page that isn't made yet.</summary>
    private NavPage? EntryOf(object? page) => KeyOf(page) is { } key ? AllPages.FirstOrDefault(p => p.Id == key) : null;

    public CleanerViewModel Cleaner { get; }
    public ArchivesViewModel Archives => _archives ??= MakeArchives();
    private ArchivesViewModel? _archives;
    private ArchivesViewModel MakeArchives()
    {
        var a = new ArchivesViewModel();
        a.BurnImage = path => { Navigate("burner"); DiscBurner.BurnImage(path); };
        a.WriteToUsb = (path, bootable) =>
        {
            Navigate("usbwriter");
            if (path is null) return;
            UsbWriter.IsBootable = UsbWriter.IsBootable || bootable;
            UsbWriter.ImagePath = path;
        };
        a.MountImage = path => { Navigate("virtualdrives"); return VirtualDrives.MountAsync(path); };
        return Made("archives", a);
    }
    public DiscBurnerViewModel DiscBurner => _discBurner ??= Made("burner", new DiscBurnerViewModel(() => _archives?.OpenImageFile()));
    private DiscBurnerViewModel? _discBurner;
    public UsbDrivesViewModel UsbWriter => _usbWriter ??= Made("usbwriter", new UsbDrivesViewModel(null, () => _archives?.OpenImageFile()));
    private UsbDrivesViewModel? _usbWriter;
    public VirtualDrivesViewModel VirtualDrives => _virtualDrives ??= MakeVirtualDrives();
    private VirtualDrivesViewModel? _virtualDrives;
    private VirtualDrivesViewModel MakeVirtualDrives()
    {
        var a = new VirtualDrivesViewModel();
        a.BrowseImage = path => { Navigate("archives"); _ = Archives.OpenPathAsync(path); };
        return Made("virtualdrives", a);
    }
    public WindowsImageViewModel WindowsImage => _windowsImage ??= Made("windowsimage", new WindowsImageViewModel(null));
    private WindowsImageViewModel? _windowsImage;
    public SectorViewerViewModel SectorViewer => _sectorViewer ??= Made("sectors", new SectorViewerViewModel(null));
    private SectorViewerViewModel? _sectorViewer;
    /// <summary>
    /// Full Tune-Up's steps on the other pages (Ted, 2026-12-06), one after another: the Cleaner (your ticks and safeguards), Scan and
    /// Fix the registry (backed up), Turn Off What's Not Kept (only once the Keep List is set up) and Optimize All Drives (administrator).
    /// </summary>
    private async Task<List<string>> TuneUpStepsAsync(Action<string> say)
    {
        var done = new List<string>();
        say("Cleaning…");
        done.Add(await Cleaner.CleanForTuneUpAsync() ? "ran the Cleaner" : "the Cleaner didn't run (busy, nothing ticked, or stopped by a safeguard)");
        say("Scanning and fixing the registry…");
        done.Add(await Registry.ScanAndFixForTuneUpAsync());
        if (KeepListTools.Current.IsSetUp)
        {
            say("Turning off startup items that aren't allowed to start…");
            var all = await KeepListTools.ReadAsync();
            var off = KeepListTools.Current.ToTurnOff(all);
            var problems = off.Count == 0 ? new List<string>() : await KeepListTools.SetAsync(off, false, KodiakCleaner.Core.Startup.KeepList.WhyNotKept + " (Full Tune-Up)");
            done.Add(off.Count == 0 ? "found nothing to turn off at startup"
                : $"turned off {off.Count - problems.Count} startup item{(off.Count - problems.Count == 1 ? "" : "s")} not allowed to start" +
                  (problems.Count > 0 ? $" ({problems.Count} need administrator rights)" : ""));
        }
        else done.Add("left startup alone (nothing chosen in Choose What Starts yet)");
        say("Optimizing drives…");
        done.Add(await Optimize.OptimizeAllForTuneUpAsync());
        return done;
    }

    public RegistryViewModel Registry => _registry ??= Made("registry", new RegistryViewModel());
    private RegistryViewModel? _registry;
    public StartupViewModel Startup => _startup ??= MakeStartup();
    private StartupViewModel? _startup;
    private StartupViewModel MakeStartup()
    {
        var a = new StartupViewModel();
        a.ShowStartupTasks = () => { Navigate("tasks"); ScheduledTasks.ShowStartupTasks(); };
        return Made("startup", a);
    }
    public ProgramsViewModel Programs => _programs ??= MakePrograms();
    private ProgramsViewModel? _programs;
    private ProgramsViewModel MakePrograms()
    {
        var a = new ProgramsViewModel();
        a.ShowUpdateHistory = name => { Navigate("updatehistory"); UpdateHistory.ShowProgram(name); };
        a.RemoveStoreApps = apps => BuiltInApps.RemoveAsync(apps);
        return Made("programs", a);
    }
    public DuplicatesViewModel Duplicates => _duplicates ??= Made("duplicates", new DuplicatesViewModel());
    private DuplicatesViewModel? _duplicates;
    public DiskAnalyzerViewModel DiskAnalyzer => _diskAnalyzer ??= MakeDiskAnalyzer();
    private DiskAnalyzerViewModel? _diskAnalyzer;
    private DiskAnalyzerViewModel MakeDiskAnalyzer()
    {
        var a = new DiskAnalyzerViewModel();
        a.FindLargeFiles = folder => { Navigate("largefiles"); LargeFiles.SearchIn(folder); };
        return Made("disk", a);
    }
    public DriverCleanerViewModel DriverCleaner => _driverCleaner ??= Made("drivers", new DriverCleanerViewModel());
    private DriverCleanerViewModel? _driverCleaner;
    public EmptyFoldersViewModel EmptyFolders => _emptyFolders ??= Made("emptyfolders", new EmptyFoldersViewModel());
    private EmptyFoldersViewModel? _emptyFolders;
    public HashCheckerViewModel HashChecker => _hashChecker ??= Made("hash", new HashCheckerViewModel());
    private HashCheckerViewModel? _hashChecker;
    public IntegrityCheckViewModel Integrity => _integrity ??= MakeIntegrity();
    private IntegrityCheckViewModel? _integrity;
    private IntegrityCheckViewModel MakeIntegrity()
    {
        var a = new IntegrityCheckViewModel();
        a.OpenDriveHealth = () => Navigate("drivehealth");
        return Made("integrity", a);
    }
    public LargeFilesViewModel LargeFiles => _largeFiles ??= Made("largefiles", new LargeFilesViewModel());
    private LargeFilesViewModel? _largeFiles;
    public MassRenameViewModel MassRename => _massRename ??= Made("rename", new MassRenameViewModel());
    private MassRenameViewModel? _massRename;
    public ResourceWatchViewModel ResourceWatch => _resourceWatch ??= MakeResourceWatch();

    /// <summary>Resource Watch's End Program hands off to Running Programs (one job, one owner: Ted, 2026-12-26).</summary>
    private ResourceWatchViewModel MakeResourceWatch() => Made("resources", new ResourceWatchViewModel
    {
        ShowInRunningPrograms = name => { Navigate("taskmanager"); TaskManager.ShowProgram(name); },
    });
    private ResourceWatchViewModel? _resourceWatch;
    public UpdateHistoryViewModel UpdateHistory => _updateHistory ??= Made("updatehistory", new UpdateHistoryViewModel());
    private UpdateHistoryViewModel? _updateHistory;
    public ScheduledTasksViewModel ScheduledTasks => _scheduledTasks ??= Made("tasks", new ScheduledTasksViewModel());
    private ScheduledTasksViewModel? _scheduledTasks;
    public SystemInfoViewModel SystemInfo => _systemInfo ??= Made("sysinfo", new SystemInfoViewModel());
    private SystemInfoViewModel? _systemInfo;
    public ExtensionsViewModel Extensions => _extensions ??= Made("extensions", new ExtensionsViewModel());
    private ExtensionsViewModel? _extensions;
    public RestoreViewModel Restore => _restore ??= Made("restore", new RestoreViewModel());
    private RestoreViewModel? _restore;
    public WiperViewModel Wiper => _wiper ??= Made("wiper", new WiperViewModel());
    private WiperViewModel? _wiper;
    public DriveHealthViewModel DriveHealth => _driveHealth ??= MakeDriveHealth();
    private DriveHealthViewModel? _driveHealth;
    private DriveHealthViewModel MakeDriveHealth()
    {
        var a = new DriveHealthViewModel();
        a.RepairBadBlocks = async letters => { Navigate("integrity"); await Integrity.PrepareBadSectorRepairAsync(letters); };
        return Made("drivehealth", a);
    }
    public BootTimerViewModel BootTimer => _bootTimer ??= Made("boottimer", new BootTimerViewModel(Startup, Navigate));
    private BootTimerViewModel? _bootTimer;
    public CheckupViewModel Checkup => _checkup ??= MakeCheckup();
    private CheckupViewModel? _checkup;
    private CheckupViewModel MakeCheckup()
    {
        var a = new CheckupViewModel(Navigate, () =>
        {
            // Fix What It Can's cleaning: the Cleaner page with the person's own ticks, its safeguards and its report.
            Navigate("cleaner");
            if (Cleaner.CleanCommand.CanExecute(null)) Cleaner.CleanCommand.Execute(null);
        });
        a.TuneUpSteps = TuneUpStepsAsync;
        return Made("checkup", a);
    }
    public UndoCenterViewModel UndoCenter { get; }
    public ProgramUpdatesViewModel ProgramUpdates => _programUpdates ??= Made("programupdates", new ProgramUpdatesViewModel());
    private ProgramUpdatesViewModel? _programUpdates;
    public BuiltInAppsViewModel BuiltInApps => _builtInApps ??= Made("builtinapps", new BuiltInAppsViewModel());
    private BuiltInAppsViewModel? _builtInApps;
    public AppsViewModel Apps => _apps ??= MakeApps();
    private AppsViewModel? _apps;
    private AppsViewModel MakeApps()
    {
        var a = new AppsViewModel(BuiltInApps, ProgramUpdates);
        a.TabChanged += k => { if (CurrentContent == _apps) Elevation.CurrentPage = k; };
        return Made("apps", a);
    }
    public PrivacySwitchesViewModel PrivacySwitches => _privacySwitches ??= MakePrivacySwitches();
    private PrivacySwitchesViewModel? _privacySwitches;
    private PrivacySwitchesViewModel MakePrivacySwitches()
    {
        var a = new PrivacySwitchesViewModel(HostsFile);
        a.TabChanged += k => { if (CurrentContent == _privacySwitches) Elevation.CurrentPage = k; };
        return Made("privacyswitches", a);
    }
    public RightClickMenuViewModel RightClickMenu => _rightClickMenu ??= Made("rightclick", new RightClickMenuViewModel());
    private RightClickMenuViewModel? _rightClickMenu;
    public ServicesViewModel Services => _services ??= Made("services", new ServicesViewModel());
    private ServicesViewModel? _services;
    public HostsFileViewModel HostsFile => _hostsFile ??= Made("hosts", new HostsFileViewModel());
    private HostsFileViewModel? _hostsFile;
    public FontsViewModel Fonts => _fonts ??= Made("fonts", new FontsViewModel());
    private FontsViewModel? _fonts;
    public CrashWakeViewModel CrashWake => _crashWake ??= Made("crashwake", new CrashWakeViewModel());
    private CrashWakeViewModel? _crashWake;
    public TroubleshooterViewModel Troubleshooter => _troubleshooter ??= MakeTroubleshooter();
    private TroubleshooterViewModel? _troubleshooter;
    private TroubleshooterViewModel MakeTroubleshooter() => Made("troubleshoot", new TroubleshooterViewModel { OpenTool = Navigate }); // its Open buttons open the tool that helps
    public DriverBackupViewModel DriverBackup => _driverBackup ??= Made("driverbackup", new DriverBackupViewModel());
    private DriverBackupViewModel? _driverBackup;
    public FileShredderViewModel FileShredder => _fileShredder ??= Made("shredder", new FileShredderViewModel());
    private FileShredderViewModel? _fileShredder;
    public MovePcViewModel MovePc => _movePc ??= MakeMovePc();
    private MovePcViewModel? _movePc;
    private MovePcViewModel MakeMovePc()
    {
        var a = new MovePcViewModel();
        a.RestoreSettings = path => SettingsPage.RestoreSettingsFrom(path, ask: false, page: "movepc"); // Restore Everything (Ted, 2026-12-17)
        return Made("movepc", a);
    }
    public NetworkRepairViewModel NetworkRepair => _networkRepair ??= Made("network", new NetworkRepairViewModel());
    private NetworkRepairViewModel? _networkRepair;
    public WindowsUpdateRepairViewModel WindowsUpdateRepair => _windowsUpdateRepair ??= Made("windowsupdate", new WindowsUpdateRepairViewModel());
    private WindowsUpdateRepairViewModel? _windowsUpdateRepair;
    public RecoveryViewModel Recovery => _recovery ??= Made("recovery", new RecoveryViewModel());
    private RecoveryViewModel? _recovery;
    public OptimizeViewModel Optimize => _optimize ??= Made("optimize", new OptimizeViewModel());
    private OptimizeViewModel? _optimize;
    public TaskManagerViewModel TaskManager => _taskManager ??= Made("taskmanager", new TaskManagerViewModel(Navigate, id => { Navigate("resources"); ResourceWatch.ShowProgram(id); }));
    private TaskManagerViewModel? _taskManager;
    public SettingsViewModel SettingsPage { get; }

    /// <summary>Every page that can sit in Favorites or Tools.</summary>
    private List<NavPage> Pinnable { get; } = new();
    /// <summary>Pinned at the top of the sidebar; they don't scroll (Ted, 2026-10-23).</summary>
    public ObservableCollection<NavPage> FavoritePages { get; } = new();
    /// <summary>Everything not in Favorites, in the scrolling list: A to Z until tools are dragged into an order of their own.</summary>
    public ObservableCollection<NavPage> ToolPages { get; } = new();

    /// <summary>The less-used tools, under More Tools below Tools (audit 2026-12-24); empty while finding or with Short Sidebar off.</summary>
    public ObservableCollection<NavPage> MoreToolPages { get; } = new();

    public bool MoreToolsExpanded
    {
        get => Settings.Current.MoreToolsExpanded;
        set
        {
            if (Settings.Current.MoreToolsExpanded == value) return;
            Settings.Current.MoreToolsExpanded = value;
            Settings.Current.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(MoreToolsVisible));
        }
    }

    public bool ShowMoreToolsHeading => MoreToolPages.Count > 0 && ToolsVisible && !SidebarCollapsed;
    public bool MoreToolsVisible => MoreToolPages.Count > 0 && ToolsVisible && (MoreToolsExpanded || SidebarCollapsed);
    public string MoreToolsTitle => $"More Tools ({MoreToolPages.Count})";

    /// <summary>Hidden tools and those under More Tools: left as they are when Tools' own order is saved.</summary>
    private HashSet<string> NotInTools()
    {
        var keys = HiddenTools();
        keys.UnionWith(MoreToolPages.Select(p => p.Key));
        return keys;
    }
    public ObservableCollection<NavPage> FooterPages { get; } = new();
    private IEnumerable<NavPage> AllPages => Pinnable.Concat(FooterPages);

    /// <summary>With nothing pinned, Favorites says how to pin something (not when collapsed to icons, nor with every tool hidden).</summary>
    public bool ShowFavoritesHint => FavoritePages.Count == 0 && ToolPages.Count > 0 && !SidebarCollapsed && !IsFinding;
    /// <summary>Every tool is hidden in Settings › Tools: the sidebar says where to turn them back on.</summary>
    public bool NoToolsShown => FavoritePages.Count == 0 && ToolPages.Count == 0 && !IsFinding && !_toolsWait;
    public bool ShowNoToolsHint => NoToolsShown && !SidebarCollapsed;
    public bool FavoritesAToZ => Settings.Current.FavoritesAToZ;
    /// <summary>Reset Tools Order shows under the open Tools list (not when collapsed to icons, nor with every tool hidden).</summary>
    public bool ShowResetToolsOrder => ToolsExpanded && !SidebarCollapsed && !NoToolsShown && !IsFinding && !_toolsWait;

    private List<string> SavedFavorites() =>
        SidebarFavorites.Normalize(Settings.Current.Favorites, Pinnable.Select(p => p.Key).ToList());

    /// <summary>The tools turned off in Settings › Tools.</summary>
    private HashSet<string> HiddenTools() =>
        SidebarFavorites.NormalizeHidden(Settings.Current.HiddenTools, Pinnable.Select(p => p.Key).ToList());

    public bool IsHidden(NavPage page) => page.CanPin && HiddenTools().Contains(page.Key);

    /// <summary>Every page not in <paramref name="favorites"/> in the Tools order, hidden ones included (they keep their place).</summary>
    private List<string> ArrangedTools(ICollection<string> favorites)
    {
        var byKey = Pinnable.ToDictionary(p => p.Key);
        return SidebarFavorites.ArrangeTools(byKey.Keys, favorites, Settings.Current.ToolsOrder, k => byKey[k].Title);
    }

    /// <summary>Fills Favorites and Tools from the saved favorites and the Favorites Order setting, leaving out hidden tools.</summary>
    private bool _toolsWait;

    /// <summary>Fills the Tools list once the first frame is up (see the constructor).</summary>
    private void ShowTools()
    {
        if (!_toolsWait) return;
        _toolsWait = false;
        ArrangeSidebar();
        OnPropertyChanged(nameof(ShowResetToolsOrder));
    }

    private void ArrangeSidebar()
    {
        var favorites = SavedFavorites();
        var hidden = HiddenTools();
        var byKey = Pinnable.ToDictionary(p => p.Key);
        bool Shown(string k) => !hidden.Contains(k) && ToolGroups.Matches(k, byKey[k].Title, FindText);
        Refill(FavoritePages, SidebarFavorites.Arrange(favorites.Where(Shown), byKey, p => p.Title, Settings.Current.FavoritesAToZ));
        var tools = ArrangedTools(favorites).Where(Shown).Select(k => byKey[k]).ToList();
        // Group the Tools (0.9.42): headings A to Z, each tool under its own, keeping the Tools order inside a heading.
        var grouped = Settings.Current.GroupTools; // collapsed to icons the headings hide but the order stays
        if (grouped) tools = tools.OrderBy(p => ToolGroups.Rank(ToolGroups.For(p.Key))).ToList(); // OrderBy is stable
        var more = Settings.Current.ShortSidebar && !IsFinding ? tools.Where(p => ToolGroups.InMore(p.Key)).ToList() : new List<NavPage>();
        if (more.Count > 0) tools = tools.Where(p => !ToolGroups.InMore(p.Key)).ToList();
        Refill(ToolPages, _toolsWait ? new List<NavPage>() : tools);
        Refill(MoreToolPages, _toolsWait ? new List<NavPage>() : more);
        foreach (var p in Pinnable) p.GroupHeader = "";
        foreach (var list in new[] { tools, more })
        {
            string last = "";
            foreach (var p in list)
            {
                var g = ToolGroups.For(p.Key);
                if (grouped && g != last) p.GroupHeader = g;
                last = g;
            }
        }
        OnPropertyChanged(nameof(ShowMoreToolsHeading));
        OnPropertyChanged(nameof(MoreToolsVisible));
        OnPropertyChanged(nameof(MoreToolsTitle));
        foreach (var p in Pinnable) p.IsFavorite = favorites.Contains(p.Key);
        OnPropertyChanged(nameof(ShowFavoritesHint));
        OnPropertyChanged(nameof(NoToolsShown));
        OnPropertyChanged(nameof(ShowNoToolsHint));
        OnPropertyChanged(nameof(ShowResetToolsOrder));
        OnPropertyChanged(nameof(FavoritesAToZ));
        OnPropertyChanged(nameof(ShowNoMatches));
    }

    private string _findText = "";
    /// <summary>
    /// Find a Tool, under the logo (0.9.42, Ctrl+K): Favorites and Tools show only the tools whose name, heading or everyday words
    /// (<see cref="ToolGroups.Keywords"/>) start with what's typed. Dragging is off while it filters, so the order can't be saved
    /// from a partial list.
    /// </summary>
    public string FindText
    {
        get => _findText;
        set
        {
            if (!Set(ref _findText, value ?? "")) return;
            if (IsFinding && !ToolsExpanded) ToolsExpanded = true; // the matches may be in folded Tools
            ArrangeSidebar();
            OnPropertyChanged(nameof(IsFinding));
            OnPropertyChanged(nameof(SearchSettingsText));
        }
    }
    public string SearchSettingsText => $"Search Settings for \u201C{FindText.Trim()}\u201D";
    public bool IsFinding => !string.IsNullOrWhiteSpace(FindText);
    /// <summary>Find a Tool matched nothing that's showing.</summary>
    public bool ShowNoMatches => IsFinding && FavoritePages.Count == 0 && ToolPages.Count == 0 && !SidebarCollapsed;

    /// <summary>Enter in Find a Tool: opens the first match and clears the box.</summary>
    public bool OpenFirstMatch()
    {
        var first = FavoritePages.FirstOrDefault() ?? ToolPages.FirstOrDefault();
        if (first is null) return false;
        FindText = "";
        first.IsSelected = true;
        return true;
    }

    /// <summary>
    /// The logo, and the page Kodiak Cleaner opens on: the Cleaner, or with the Cleaner hidden the first favorite or tool shown,
    /// or with every tool hidden Settings › Tools, where they're turned back on.
    /// </summary>
    private void OpenHome()
    {
        var hidden = HiddenTools();
        var home = Pinnable.FirstOrDefault(p => p.Key == "cleaner" && !hidden.Contains(p.Key))
                   ?? FavoritePages.FirstOrDefault() ?? ToolPages.FirstOrDefault();
        if (home is not null) home.IsSelected = true;
        else Navigate("tools");
    }

    // ---------- Open To and Running Tasks (Ted, 2026-12-09) ----------

    /// <summary>The Open To choice, checked against the pages there are.</summary>
    public string OpenToKey => OpenToPage.Normalize(Settings.Current.OpenTo, Pinnable.Select(p => p.Key));

    /// <summary>What Open To opens, for the Running Tasks pop-up's sentences ("the Cleaner", "the page you were on").</summary>
    public string OpenToTitle => OpenToKey == OpenToPage.LastPage ? "the page you were on"
        : Pinnable.FirstOrDefault(p => p.Key == OpenToKey)?.Title is { } t ? (t == "Cleaner" ? "the Cleaner" : t) : "the Cleaner";

    /// <summary>The key of the page the window comes back to from the tray (Open To's); it stays ready while the window is hidden.</summary>
    public string? ReturnPageKey => OpenToPage.Decide(OpenToKey, Settings.Current.LastPage, 0, showRunningFirst: false).Page;

    /// <summary>The page Kodiak Cleaner starts on: Open To's page (Last Page Used: the one open last time), else Home.</summary>
    private void OpenStartPage()
    {
        var choice = OpenToPage.Decide(OpenToKey, Settings.Current.LastPage, 0, showRunningFirst: false);
        if (choice.Page is null || !OpenPage(choice.Page)) OpenHome();
    }

    /// <summary>
    /// The window was opened again from the tray (Ted, 2026-12-09): goes to Open To's page, and says whether the Running Tasks
    /// pop-up should come up over it (something is running and Show Running Tasks First is on).
    /// </summary>
    public bool ReturnToOpenToPage()
    {
        var choice = OpenToPage.Decide(OpenToKey, Settings.Current.LastPage, BackgroundTasks.Running.Count, Settings.Current.ShowRunningTasksFirst);
        if (choice.Page is not null && choice.Page != CurrentKey && !OpenPage(choice.Page)) OpenHome();
        return choice.ShowRunningTasks;
    }

    /// <summary>Opens a page by key unless it's a tool hidden from the sidebar (then Home); false when there's no such page.</summary>
    private bool OpenPage(string key)
    {
        if (key == OpenToPage.Default) { OpenHome(); return true; } // the Cleaner, or the first tool shown when it's hidden
        if (Pinnable.Any(p => p.Key == key) && HiddenTools().Contains(key)) return false;
        if (!PageByKey.ContainsKey(key)) return false;
        Navigate(key);
        return true;
    }

    /// <summary>The key of the page on screen (Apps and Privacy Switches by their page, not their tab).</summary>
    private string? CurrentKey => KeyOf(CurrentContent);

    /// <summary>The title of the page on screen ("Disk Analyzer"), for error reports; null before the first page.</summary>
    public string? CurrentTitle => CurrentKey is { Length: > 0 } k ? TitleOf(k) : null;

    /// <summary>The sidebar entry of the page running a task (its name and icon in the Running Tasks pop-up).</summary>
    public NavPage? PageFor(RunningTask task) => PageOf(task);

    /// <summary>Running Tasks' Open: the page doing the work.</summary>
    public void OpenTaskPage(RunningTask task)
    {
        if (PageOf(task) is { } page) page.IsSelected = true;
    }

    /// <summary>
    /// Hides a tool from the sidebar or shows it again (Settings › Tools, or right-click › Hide from Sidebar). It stays in the saved
    /// Favorites and Tools order, so it comes back where it was; the jump list follows.
    /// </summary>
    public static void SetToolHidden(string key, bool hide)
    {
        var list = Settings.Current.HiddenTools;
        var had = list.Any(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (had == hide) return;
        if (hide) list.Add(key);
        else list.RemoveAll(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));
        Settings.Current.Save();
        Integration.RefreshJumpList();
        NotifySidebarSettingsChanged();
    }

    /// <summary>Right-click › Hide from Sidebar: says where it went, so it can be found again.</summary>
    public void Hide(NavPage page)
    {
        SetToolHidden(page.Key, true);
        ShowHiddenNotice(page);
    }

    private string? _hiddenNotice;

    private void ShowHiddenNotice(NavPage page)
    {
        Notice = _hiddenNotice = $"{page.Title} is hidden from the sidebar. Turn it back on in Settings › Tools.";
    }

    /// <summary>Changes the lists in place, so entries that stay keep their place on screen (and their selection).</summary>
    private static void Refill(ObservableCollection<NavPage> list, List<NavPage> wanted)
    {
        for (var i = list.Count - 1; i >= 0; i--)
            if (!wanted.Contains(list[i])) list.RemoveAt(i);
        for (var i = 0; i < wanted.Count; i++)
        {
            var at = list.IndexOf(wanted[i]);
            if (at < 0) list.Insert(i, wanted[i]);
            else if (at != i) list.Move(at, i);
        }
    }

    private void SaveFavorites(List<string> favorites)
    {
        Settings.Current.Favorites = favorites;
        Settings.Current.Save();
        ArrangeSidebar();
    }

    /// <summary>Right-click › Pin to Favorites, or a tool dropped on Favorites (at the place it was dropped).</summary>
    public void Pin(NavPage page, int index = -1)
    {
        // The index is a place among the favorites shown; hidden ones go back where they were.
        var favorites = SavedFavorites();
        var hidden = HiddenTools();
        var shown = favorites.Where(k => !hidden.Contains(k)).ToList();
        if (SidebarFavorites.Pin(shown, page.Key, index)) SaveFavorites(SidebarFavorites.MergeHidden(shown, favorites, hidden));
    }

    /// <summary>Right-click › Unpin from Favorites, or a favorite dropped on Tools (at the place it was dropped, which gives Tools
    /// an order of its own).</summary>
    public void Unpin(NavPage page, int index = -1)
    {
        var favorites = SavedFavorites();
        var before = ArrangedTools(favorites);
        if (!SidebarFavorites.Unpin(favorites, page.Key)) return;
        if (index >= 0)
        {
            var tools = ToolPages.Select(p => p.Key).ToList();
            tools.Insert(Math.Clamp(index, 0, tools.Count), page.Key);
            Settings.Current.ToolsOrder = SidebarFavorites.MergeHidden(tools, before, NotInTools());
        }
        SaveFavorites(favorites);
    }

    /// <summary>Move Up and Move Down on a tool, or a drag inside Tools (Ted, 2026-10-23): Tools keep that order from then on.</summary>
    public void MoveTool(NavPage page, int index)
    {
        var tools = ToolPages.Select(p => p.Key).ToList();
        if (Settings.Current.GroupTools)
        {
            // Grouped, a tool moves only inside its own heading (a drag past the heading stops at its edge).
            var g = ToolGroups.For(page.Key);
            var first = tools.FindIndex(k => ToolGroups.For(k) == g);
            var last = tools.FindLastIndex(k => ToolGroups.For(k) == g);
            index = Math.Clamp(index, first, last);
        }
        if (!SidebarFavorites.Move(tools, page.Key, index)) return;
        Settings.Current.ToolsOrder = SidebarFavorites.MergeHidden(tools, ArrangedTools(SavedFavorites()), NotInTools());
        Settings.Current.Save();
        ArrangeSidebar();
    }

    public bool CanMoveTool(NavPage page, int by)
    {
        var at = ToolPages.IndexOf(page);
        if (IsFinding || at < 0 || at + by < 0 || at + by >= ToolPages.Count) return false;
        return !Settings.Current.GroupTools || ToolGroups.For(ToolPages[at + by].Key) == ToolGroups.For(page.Key);
    }

    /// <summary>
    /// Reset Tools Order, under the Tools list (Ted, 2026-10-23; 2026-10-24: Favorites too): Favorites go back to the default
    /// (Cleaner, Registry, Startup, Programs, in that order, anything else unpinned), Favorites Order to Default Order, Tools to A to Z.
    /// </summary>
    public ICommand ResetToolsOrderCommand => _resetToolsOrder ??= new RelayCommand(() =>
    {
        if (!Dialogs.Confirm("Put Favorites back to Cleaner, Registry, Startup and Programs, and the tools back in A to Z order? Any other tools you pinned go back to Tools.")) return;
        Settings.Current.Favorites = null;
        Settings.Current.FavoritesAToZ = false;
        Settings.Current.ToolsOrder = null;
        Settings.Current.Save();
        NotifySidebarSettingsChanged(); // the sidebar, and Favorites Order in Settings
    });
    private ICommand? _resetToolsOrder;

    /// <summary>Move Up and Move Down, or a drag inside Favorites. Only in the saved order; A to Z has no order to change.</summary>
    public void MoveFavorite(NavPage page, int index)
    {
        if (Settings.Current.FavoritesAToZ) return;
        var favorites = SavedFavorites();
        var hidden = HiddenTools();
        var shown = favorites.Where(k => !hidden.Contains(k)).ToList();
        if (SidebarFavorites.Move(shown, page.Key, index)) SaveFavorites(SidebarFavorites.MergeHidden(shown, favorites, hidden));
    }

    public bool CanMoveFavorite(NavPage page, int by)
    {
        if (Settings.Current.FavoritesAToZ) return false;
        var at = FavoritePages.IndexOf(page);
        return at >= 0 && at + by >= 0 && at + by < FavoritePages.Count;
    }

    private object? _currentContent;
    public object? CurrentContent { get => _currentContent; private set => Set(ref _currentContent, value); }

    public ICommand RestartAsAdminCommand { get; }
    /// <summary>The logo and name in the sidebar go back to the Cleaner.</summary>
    public ICommand HomeCommand { get; }
    /// <summary>Choose Tools, shown in the sidebar when every tool is hidden: opens Settings › Tools.</summary>
    public ICommand OpenToolsSettingsCommand { get; }
    /// <summary>
    /// Find a Tool found no tool: look for the words in Settings instead (Ted, 2026-12-07, so "animations" leads straight to the
    /// Animations switch).
    /// </summary>
    public ICommand SearchSettingsCommand { get; }

    private void SearchSettings()
    {
        var words = FindText.Trim();
        FindText = "";
        SettingsPage.SearchQuery = ""; // the same words again still search
        SettingsPage.OpenFirstMatch = true;
        SettingsPage.SearchQuery = words;
        FooterPages[0].IsSelected = true;
    }

    /// <summary>The Tools group in the sidebar starts open and can be folded away; the choice is remembered in KodiakCleaner.ini.</summary>
    public bool ToolsExpanded
    {
        get => Settings.Current.ToolsExpanded;
        set
        {
            if (Settings.Current.ToolsExpanded == value) return;
            Settings.Current.ToolsExpanded = value;
            Settings.Current.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ToolsVisible));
            OnPropertyChanged(nameof(ShowResetToolsOrder));
            OnPropertyChanged(nameof(ShowMoreToolsHeading));
            OnPropertyChanged(nameof(MoreToolsVisible));
        }
    }

    /// <summary>The collapsed sidebar shows every icon, so the tools show even when the group is folded.</summary>
    public bool ToolsVisible => ToolsExpanded || SidebarCollapsed;

    /// <summary>Collapsed: just the logo and the icons. The button at the bottom right of the sidebar switches it. Near the
    /// smallest window size it is also folded on its own (<see cref="SetNarrow"/>, not saved) until the person opens it again.</summary>
    public bool SidebarCollapsed
    {
        get => Settings.Current.SidebarCollapsed || (_narrow && !_keptOpen);
        set
        {
            if (SidebarCollapsed == value) return;
            if (value && _narrow && _keptOpen) _keptOpen = false; // folding it again in a narrow window: nothing to save
            else if (value) { Settings.Current.SidebarCollapsed = true; Settings.Current.Save(); }
            else
            {
                if (Settings.Current.SidebarCollapsed) { Settings.Current.SidebarCollapsed = false; Settings.Current.Save(); }
                if (_narrow) _keptOpen = true; // opened by hand in a narrow window: leave it open
            }
            SidebarCollapsedChanged();
        }
    }

    private bool _narrow, _keptOpen;

    /// <summary>The window is near its smallest width (Ted, 2026-11-27): the sidebar folds to icons, and opens again once wider.</summary>
    public void SetNarrow(bool narrow)
    {
        if (_narrow == narrow) return;
        var was = SidebarCollapsed;
        _narrow = narrow;
        if (!narrow) _keptOpen = false;
        if (SidebarCollapsed != was) SidebarCollapsedChanged();
    }

    private void SidebarCollapsedChanged()
    {
        OnPropertyChanged(nameof(SidebarCollapsed));
        OnPropertyChanged(nameof(ToolsVisible));
        OnPropertyChanged(nameof(ShowResetToolsOrder));
        OnPropertyChanged(nameof(ShowPaperclip));
        OnPropertyChanged(nameof(ShowMoreToolsHeading));
        OnPropertyChanged(nameof(MoreToolsVisible));
        OnPropertyChanged(nameof(ShowFavoritesHint));
        OnPropertyChanged(nameof(ShowNoToolsHint));
    }

    /// <summary>The paperclip: on its side (locked) the sidebar keeps the default width; upright, its edge can be dragged.</summary>
    public bool SidebarLocked
    {
        get => Settings.Current.SidebarLocked;
        set
        {
            if (Settings.Current.SidebarLocked == value) return;
            Settings.Current.SidebarLocked = value;
            if (value) Settings.Current.SidebarWidth = Settings.DefaultSidebarWidth;
            Settings.Current.Save();
            OnPropertyChanged();
        }
    }

    /// <summary>The paperclip shows unless the sidebar is collapsed, fixed (Adjustable Sidebar Width off) or hidden in Settings.</summary>
    public bool ShowPaperclip => !SidebarCollapsed && Settings.Current.SidebarAdjustable && Settings.Current.ShowSidebarLock;

    /// <summary>Raised by Settings › General when Adjustable Sidebar Width or Show the Paperclip changes.</summary>
    public static event Action? SidebarSettingsChanged;
    public static void NotifySidebarSettingsChanged() => SidebarSettingsChanged?.Invoke();

    public ICommand ToggleSidebarCommand { get; }
    public ICommand ToggleSidebarLockCommand { get; }

    public bool IsAdministrator => Elevation.IsAdministrator;

    private AdminNeed? _pageAdminNeed;
    /// <summary>
    /// Running as a standard user: what the open page needs administrator rights for, or runs faster with. Shown at the top
    /// of the page with Restart as Administrator; null (hidden) as administrator and on pages that work the same either way.
    /// </summary>
    public AdminNeed? PageAdminNeed
    {
        get => _pageAdminNeed;
        private set { if (Set(ref _pageAdminNeed, value)) OnPropertyChanged(nameof(HasPageAdminNeed)); }
    }
    public bool HasPageAdminNeed => PageAdminNeed is not null;
    public string VersionName => AppInfo.VersionName;
    public string WindowTitle => AppInfo.Name + (IsAdministrator ? " (Administrator)" : "");
    public bool ShowBadge => Supporter.ShowBadge;
    public string BadgeText => Supporter.BadgeText;

    private string _notice = "";
    /// <summary>One-line message shown under the admin banner (e.g. an update was downloaded).</summary>
    public string Notice { get => _notice; set => ShowNotice(value, NoticeKind.Info); }
    public bool HasNotice => !string.IsNullOrEmpty(Notice);

    private NoticeKind _noticeKind = NoticeKind.Info;
    /// <summary>Good news gets the green checkmark, a note the info sign, a problem the warning sign (Ted, 2026-12-10).</summary>
    public NoticeKind NoticeKind => _noticeKind;
    /// <summary>The kind's name for the NoticeBadge style's Tag.</summary>
    public string NoticeIcon => _noticeKind.ToString();

    /// <summary>Shows <paramref name="text"/> in the notice bar with the icon for its kind; "" hides the bar.</summary>
    public void ShowNotice(string text, NoticeKind kind)
    {
        _noticeKind = kind;
        _notice = text ?? "";
        OnPropertyChanged(nameof(NoticeKind));
        OnPropertyChanged(nameof(NoticeIcon));
        OnPropertyChanged(nameof(Notice));
        OnPropertyChanged(nameof(HasNotice));
        KeepNotice();
    }

    /// <summary>
    /// Never Hide Them (Ted, 2026-12-11: notices kept across restarts): the notice bar's notice is saved, so it shows again the next time
    /// Kodiak Cleaner opens until it's dismissed. With any other choice nothing is kept.
    /// </summary>
    private void KeepNotice()
    {
        var s = Settings.Current;
        string text = s.Notices.KeepsAcrossRestarts ? _notice : "";
        string kind = text.Length > 0 ? _noticeKind.ToString() : "Info";
        if (s.NoticeKept == text && s.NoticeKeptKind == kind) return;
        s.NoticeKept = text;
        s.NoticeKeptKind = kind;
        s.Save();
    }

    /// <summary>At start: the notice that was showing when Kodiak Cleaner closed, when Never Hide Them is chosen.</summary>
    public void RestoreKeptNotice()
    {
        var s = Settings.Current;
        if (s.Notices.KeepsAcrossRestarts && s.NoticeKept.Length > 0)
            ShowNotice(s.NoticeKept, Enum.TryParse<NoticeKind>(s.NoticeKeptKind, out var k) ? k : NoticeKind.Info);
        else KeepNotice(); // another choice: forget anything kept
    }

    private bool _showDonationBanner = Donation.ShouldShowBanner;
    /// <summary>The small donation banner on every 10th launch; never for Supporters (Ted, 0.8.55).</summary>
    public bool ShowDonationBanner { get => _showDonationBanner; set => Set(ref _showDonationBanner, value); }

    // ---------- Time Guide (Ted, 2026-12-09): how long a page's jobs take, before, during and after a run ----------

    /// <summary>One kind of job on the page: "Analyze", "Usually 10 s to 2 min", "Yours: 0:24 on average (5 runs)".</summary>
    public sealed record TimeGuideItem(string Name, string Usual, string Mine)
    {
        public string Label => Usual.Length == 0 ? Name : Name + ":";
        public string Rest => Mine.Length == 0 ? Usual : Usual + " · " + Mine;
        /// <summary>The jobs not shown, for "and N more".</summary>
        public string? Tip { get; init; }
    }

    /// <summary>The X on the Time Guide line: hides it (Settings › Tools › Time Guide turns it back on).</summary>
    public ICommand HideTimeGuideCommand { get; }

    /// <summary>The page area's margin and the Time Guide's padding: tighter at Settings › Appearance › Size › Compact.</summary>
    public System.Windows.Thickness PageMargin
    {
        get { var m = AppSizes.PageMargin(Settings.Current.AppSize); return new(m.Left, m.Top, m.Right, m.Bottom); }
    }

    public System.Windows.Thickness GuidePadding
    {
        get { var p = AppSizes.GuidePadding(Settings.Current.AppSize); return new(p.Sides, p.TopBottom, p.Sides, p.TopBottom); }
    }

    private const int TimeGuideShown = 4;
    private IReadOnlyList<TimeGuideItem> _timeGuide = [];
    public IReadOnlyList<TimeGuideItem> TimeGuide { get => _timeGuide; private set { if (Set(ref _timeGuide, value)) OnPropertyChanged(nameof(HasTimeGuide)); } }
    public bool HasTimeGuide => Settings.Current.ShowTimeGuide && (TimeGuide.Count > 0 || TimeGuideLast.Length > 0);

    private string _timeGuideLast = "";
    /// <summary>"Last run: Checking Drive File System. Took 2:50, 22 s faster than your average (3:12)".</summary>
    public string TimeGuideLast
    {
        get => _timeGuideLast;
        private set { if (Set(ref _timeGuideLast, value)) { OnPropertyChanged(nameof(HasTimeGuideLast)); OnPropertyChanged(nameof(HasTimeGuide)); } }
    }
    public bool HasTimeGuideLast => TimeGuideLast.Length > 0;

    private void UpdateTimeGuide()
    {
        var key = CurrentKey ?? "";
        if (CurrentContent is AppsViewModel) key = "apps";
        var all = TaskGuide.ForPage(key).Select(r =>
        {
            var mine = StepTimesStore.For(r.Key);
            var text = mine is null ? "" : mine.Runs == 1 ? $"Yours: {StepTimes.Said(mine.Last)} last time" : $"Yours: {StepTimes.Said(mine.Average)} on average ({mine.Runs} runs)";
            return new TimeGuideItem(r.Name, r.Estimate, text);
        }).ToList();
        // A short line: the first few jobs (the ones you've run come first), the rest in the tooltip of "and N more".
        var shown = all.OrderBy(i => i.Mine.Length == 0).Take(TimeGuideShown).ToList();
        if (all.Count > shown.Count)
            shown.Add(new TimeGuideItem($"and {all.Count - shown.Count} more", "", "")
            { Tip = string.Join("\n", all.Except(shown).Select(i => $"{i.Name}: {i.Rest}")) });
        TimeGuide = shown;
        TimeGuideLast = CurrentContent is { } page && BackgroundTasks.LastResults.TryGetValue(page, out var last)
            && !BackgroundTasks.Running.Any(t => t.Owner == page)
            ? $"Last run ({last.When:t}): {last.Title}. {last.Compare}." : "";
        OnPropertyChanged(nameof(HasTimeGuide));
    }

    // ---------- Corner pop-up for work running on another page (Ted, 2026-10-23) ----------

    /// <summary>Tasks this new don't show yet, so a quick read never flashes a pop-up.</summary>
    private static readonly TimeSpan CornerDelay = TimeSpan.FromSeconds(1);
    private readonly System.Windows.Threading.DispatcherTimer _cornerDelay = new() { Interval = CornerDelay };

    private RunningTask? _cornerTask;
    /// <summary>The newest task running on a page that isn't open; null hides the pop-up.</summary>
    public RunningTask? CornerTask
    {
        get => _cornerTask;
        private set
        {
            if (!Set(ref _cornerTask, value)) return;
            OnPropertyChanged(nameof(HasCornerTask));
            OnPropertyChanged(nameof(CornerPageTitle));
            OnPropertyChanged(nameof(CornerPageGlyph));
        }
    }

    public bool HasCornerTask => CornerTask is not null;
    public string CornerPageTitle => PageOf(CornerTask)?.Title ?? "";
    public string CornerPageGlyph => PageOf(CornerTask)?.Glyph is { Length: > 0 } g ? g : "\uE9F5";

    private string _cornerMore = "";
    /// <summary>"1 more task running" when several pages are busy.</summary>
    public string CornerMore { get => _cornerMore; private set { if (Set(ref _cornerMore, value)) OnPropertyChanged(nameof(HasCornerMore)); } }
    public bool HasCornerMore => CornerMore.Length > 0;

    /// <summary>Clicking the pop-up opens the page doing the work.</summary>
    public ICommand OpenCornerTaskCommand { get; }

    /// <summary>The X hides the pop-up for the tasks running now; the next task shows it again.</summary>
    public ICommand HideCornerTaskCommand { get; }
    private readonly HashSet<RunningTask> _hidden = new();

    private NavPage? PageOf(RunningTask? task) => task is null ? null : EntryOf(task.Owner);

    private void UpdateCornerTask()
    {
        var now = DateTime.UtcNow;
        _hidden.IntersectWith(BackgroundTasks.Running);
        var elsewhere = BackgroundTasks.Running.Where(t => t.Owner != CurrentContent && !_hidden.Contains(t)).ToList();
        var shown = elsewhere.Where(t => now - t.Started >= CornerDelay).ToList();
        // A page can run one task inside another (Clean runs Analyze first); the newest says what is happening now.
        CornerTask = shown.LastOrDefault();
        var others = shown.Select(t => t.Owner).Distinct().Count() - 1;
        CornerMore = others <= 0 ? "" : others == 1 ? "1 more task running" : $"{others} more tasks running";
        if (elsewhere.Count > shown.Count && !_cornerDelay.IsEnabled) _cornerDelay.Start();
    }

    public void ShowChangelog()
    {
        Navigate("about");
        SettingsPage.About.ShowHistory = false;
        SettingsPage.About.ShowChangelog = true;
    }

    /// <summary>Each page's short name for --page= (jump lists, the Safe Mode and Boot Timer restarts, Restart as Administrator).</summary>
    private Dictionary<string, Func<object>> PageByKey => _pageByKey ??= new()
    {
        ["archives"] = () => Archives,
        ["burner"] = () => DiscBurner,
        ["usbwriter"] = () => UsbWriter,
        ["virtualdrives"] = () => VirtualDrives,
        ["windowsimage"] = () => WindowsImage,
        ["sectors"] = () => SectorViewer,
        ["cleaner"] = () => Cleaner,
        ["registry"] = () => Registry,
        ["startup"] = () => Startup,
        ["programs"] = () => Programs,
        ["duplicates"] = () => Duplicates,
        ["disk"] = () => DiskAnalyzer,
        ["drivers"] = () => DriverCleaner,
        ["emptyfolders"] = () => EmptyFolders,
        ["hash"] = () => HashChecker,
        ["integrity"] = () => Integrity,
        ["largefiles"] = () => LargeFiles,
        ["rename"] = () => MassRename,
        ["resources"] = () => ResourceWatch,
        ["tasks"] = () => ScheduledTasks,
        ["sysinfo"] = () => SystemInfo,
        ["extensions"] = () => Extensions,
        ["restore"] = () => Restore,
        ["wiper"] = () => Wiper,
        ["drivehealth"] = () => DriveHealth,
        ["boottimer"] = () => BootTimer,
        ["checkup"] = () => Checkup,
        ["programupdates"] = () => ProgramUpdates,
        ["apps"] = () => Apps,
        ["builtinapps"] = () => BuiltInApps,
        ["privacyswitches"] = () => PrivacySwitches,
        ["rightclick"] = () => RightClickMenu,
        ["services"] = () => Services,
        ["hosts"] = () => HostsFile,
        ["fonts"] = () => Fonts,
        ["crashwake"] = () => CrashWake,
        ["troubleshoot"] = () => Troubleshooter,
        ["driverbackup"] = () => DriverBackup,
        ["shredder"] = () => FileShredder,
        ["movepc"] = () => MovePc,
        ["network"] = () => NetworkRepair,
        ["windowsupdate"] = () => WindowsUpdateRepair,
        ["recovery"] = () => Recovery,
        ["optimize"] = () => Optimize,
        ["taskmanager"] = () => TaskManager,
        ["updatehistory"] = () => UpdateHistory,
        ["settings"] = () => SettingsPage,
        ["about"] = () => SettingsPage.About,
    };
    private Dictionary<string, Func<object>>? _pageByKey;

    /// <summary>Opens a page by short name (used by jump list tasks: --page=registry). Settings pages work too (--page=feedback).
    /// The keys are listed in <see cref="CommandLineHelp.Pages"/> and <see cref="CommandLineHelp.SettingsPages"/> (a test checks).</summary>
    public void Navigate(string key)
    {
        key = key.ToLowerInvariant();
        // Tools that became tabs (Ted, 2026-12-06): their old keys open the page on that tab.
        if (key is "builtinapps" or "programupdates") { Apps.Tab = key; key = "apps"; }
        else if (key is "privacyswitches" or "hosts") { PrivacySwitches.Tab = key; key = "privacyswitches"; }
        else if (key is "backups") key = "application"; // the Registry settings page joined Backups (Ted, 2026-12-16)
        if (SettingsPage.Sections.Any(s => s.Key == key))
        {
            SettingsPage.Open(key);
            key = "settings";
        }
        var page = PageByKey.ContainsKey(key) ? AllPages.FirstOrDefault(p => p.Id == key) : null;
        if (page is not null) page.IsSelected = true;
    }

    /// <summary>
    /// Kodiak Lock (Ted, 2026-12-20): a locked tool doesn't open. The sidebar goes back to the page you were on, the PIN pop-up asks,
    /// and the tool opens once it's given. Leaving a locked tool tells <see cref="LockGate"/> (Right Away locks it again).
    /// </summary>
    private bool _restoringPage;

    private bool LockedOut(NavPage page)
    {
        // Going back to the page already on screen (the sidebar putting it back) never asks: it's open already.
        if (_restoringPage || page.Content == CurrentContent) return false;
        var key = KeyOf(page.Content);
        var leaving = CurrentKey;
        if (key is null || !LockGate.IsLocked(key))
        {
            if (leaving is not null && leaving != key) LockGate.Left(leaving);
            return false;
        }
        // At start (Open To a locked tool) there's no page yet: the Cleaner shows instead.
        var back = (EntryOf(CurrentContent) is { } open && open != page ? open : null) ?? EntryOf(Cleaner);
        System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
        {
            page.IsSelected = false;
            if (back is not null)
            {
                _restoringPage = true;
                try { back.IsSelected = false; back.IsSelected = true; }
                finally { _restoringPage = false; }
            }
            if (LockGate.Open(key)) page.IsSelected = true;
        }, System.Windows.Threading.DispatcherPriority.Background);
        return true;
    }

    private void FollowUpdatePage() =>
        UpdateFlow.Current.OnUpdatePage = CurrentContent == SettingsPage.About
            || (CurrentContent == SettingsPage && UpdateBanner.IsUpdatePage(SettingsPage.CurrentSection?.Key));

    private void OnNavigated(NavPage page)
    {
        if (LockedOut(page)) return;
        foreach (var p in AllPages)
            if (p != page) p.IsSelected = false;
        CurrentContent = page.Content;
        // A hidden tool still opens (a jump list, --page=, a link on another page); a note says where it went.
        if (IsHidden(page)) ShowHiddenNotice(page);
        else if (_hiddenNotice is not null && Notice == _hiddenNotice) Notice = "";
        Elevation.CurrentPage = page.Content is AppsViewModel apps ? apps.Tab : page.Content is PrivacySwitchesViewModel privacy ? privacy.Tab
            : KeyOf(page.Content);
        PageAdminNeed = IsAdministrator ? null : AdminNeed.For(page.Content);
        // Open To's Last Page Used remembers the page (only while it's chosen, so other choices never write on every click).
        if (OpenToKey == OpenToPage.LastPage && CurrentKey is { } key && key != Settings.Current.LastPage)
        {
            Settings.Current.LastPage = key;
            Settings.Current.Save();
        }
        UpdateCornerTask();
        UpdateTimeGuide();
        FollowUpdatePage();
        if (ToolPages.Contains(page)) ToolsExpanded = true; // opened from a jump list or link: show where it lives
        if (MoreToolPages.Contains(page)) { ToolsExpanded = true; MoreToolsExpanded = true; }
        // Lists are read when their page is first shown, not at startup (unless Ready Tools read them ahead).
        if (page.Content is ILoadOnFirstVisit { LoadAfterDrawn: true } later)
            System.Windows.Application.Current.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, later.EnsureLoaded);
        else (page.Content as ILoadOnFirstVisit)?.EnsureLoaded();
        if (page.Key.Length > 0)
        {
            KodiakCleaner.Core.Util.ErrorLog.Step($"Opened {page.Title}"); // Steps Before It in an error report (Ted, 2026-12-20), in memory only
            Settings.Current.Usage.CountPage(page.Key, DateTime.UtcNow); // Pages Opened for a Usage Report (Ted, 2026-12-11); Visited saves soon after
            ReadyToolsService.Visited(page.Key);
        }
    }

    // ---------- Ready Tools (Ted, 2026-12-10) ----------

    /// <summary>The page view model for a sidebar key, or null.</summary>
    public object? PageFor(string key) => PageByKey.GetValueOrDefault(key.ToLowerInvariant())?.Invoke();

    /// <summary>The page view model for a sidebar key if it has been made, or null (never makes one).</summary>
    public object? PageIfMade(string key) => _keyOf.FirstOrDefault(p => p.Value == key.ToLowerInvariant()).Key;

    /// <summary>Every sidebar page's key, tools A to Z then Settings, System Information and About (the page sweep's order).</summary>
    public IEnumerable<string> SweepKeys => Pinnable.OrderBy(p => p.Key, StringComparer.Ordinal).Concat(FooterPages).Select(p => p.Id);

    /// <summary>Whether there's a page with this key.</summary>
    public bool HasPage(string key) => PageByKey.ContainsKey(key.ToLowerInvariant());

    /// <summary>The tools shown in the sidebar (Favorites and Tools, not hidden ones), key and title.</summary>
    public IReadOnlyList<(string Key, string Title)> ShownTools =>
        Pinnable.Where(p => !IsHidden(p)).Select(p => (p.Key, p.Title)).ToList();

    /// <summary>The keys in Favorites, in their order.</summary>
    public IReadOnlyList<string> FavoriteKeys => FavoritePages.Select(p => p.Key).Where(k => k.Length > 0).ToList();

    /// <summary>The sidebar key of a tool page (Favorites and Tools only), or null.</summary>
    public string? ToolKeyOf(object page) => KeyOf(page) is { } key && Pinnable.Any(p => p.Key == key) ? key : null;

    /// <summary>The title of a sidebar key ("Startup"), or the key.</summary>
    public string TitleOf(string key) => Pinnable.FirstOrDefault(p => p.Key == key)?.Title ?? key;
}
