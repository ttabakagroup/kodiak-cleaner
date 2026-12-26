using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Appearance;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One page in the Settings sidebar.</summary>
public sealed class SettingsSection : ObservableObject
{
    private readonly Action<SettingsSection> _onSelected;

    public SettingsSection(string key, string title, string glyph, string group, string description, object context, Action<SettingsSection> onSelected)
    {
        Key = key;
        Title = title;
        Glyph = glyph;
        Group = group;
        Description = description;
        Context = context;
        _onSelected = onSelected;
    }

    /// <summary>Short name used by --page=settings/about and to pick the page's template.</summary>
    public string Key { get; }
    public string Title { get; }
    public string Glyph { get; }
    /// <summary>Sidebar heading this page sits under ("" = the app's own pages at the top).</summary>
    public string Group { get; }
    /// <summary>One line shown under the page title.</summary>
    public string Description { get; }
    /// <summary>The page's view model (or, for a page with its own view, the page itself).</summary>
    public object Context { get; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!Set(ref _isSelected, value)) return;
            if (value) _onSelected(this);
        }
    }

    /// <summary>Labels on the page (titles, switches, buttons) for the Settings search; filled by SettingsView the first time someone searches.</summary>
    public IReadOnlyList<string> Labels { get; set; } = [];

    public bool Matches(string query) => SettingsSearch.Matches(query, [Title, Description, Group, .. Labels]);

    /// <summary>While searching, the labels on this page that match, shown in small text under its name.</summary>
    private string _searchHint = "";
    public string SearchHint { get => _searchHint; set => Set(ref _searchHint, value); }
}

/// <summary>
/// Options &amp; Settings: the app's own pages (Advanced, Cleaning, General, Tools, Updates), then Personalize
/// (Appearance, Supporter), Protect (Application, Registry), Help (Command Line, Contact and Feedback, FAQ, Privacy Policy,
/// Terms of Use, Why It Was Made). Pages are in the Default order (General first, then the
/// most used) or A to Z under each heading, as picked in the sidebar's Sort By dropdown. About has its own sidebar entry under Settings in the main window.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly Action _cleanerOptionsChanged;
    private UpdateInfo? _available;
    /// <summary>Every version the found update brings (from the website's changelog), newest first; null when it couldn't be read.</summary>
    private IReadOnlyList<ChangelogRelease>? _availableChanges;

    public SettingsViewModel(Action cleanerOptionsChanged)
    {
        // The tray icon's menu can turn the Recycle Bin menu entry on or off too (Ted, 2026-12-05).
        Integration.RecycleBinMenuSettingChanged += () => OnPropertyChanged(nameof(RecycleBinMenu));
        ReadyToolsService.Changed += () => OnPropertyChanged(nameof(ReadySummary));
        _cleanerOptionsChanged = cleanerOptionsChanged;
        About = new AboutViewModel(this);
        Feedback = new FeedbackViewModel();
        SupporterPage = new SupporterViewModel();
        Faq = new DocumentViewModel(AppInfo.ReadResource("faq.md") ?? "");
        Terms = new DocumentViewModel(AppInfo.ReadResource("terms-of-use.md") ?? "");
        Privacy = new DocumentViewModel(AppInfo.ReadResource("PRIVACY.md") ?? "");
        Story = new DocumentViewModel(AppInfo.ReadResource("why-it-was-made.md") ?? "", bodySize: 17);
        SupportCommand = new RelayCommand(() => Shell.OpenUrl(AppInfo.KoFiUrl));
        NotificationsCommand = new RelayCommand(() =>
        {
            if (!NotificationsWindow.Ask()) return;
            OnPropertyChanged(nameof(NoticeSummary));
            OnPropertyChanged(nameof(NotificationsOn));
        });
        OpenSectionCommand = new RelayCommand<string>(Open);
        LockedPaletteCommand = new RelayCommand(() => Open("supporter"));
        OpenBackupsCommand = new RelayCommand(() => Elevation.OpenFolder(Settings.Data.Registry));
        OpenSettingsFolderCommand = new RelayCommand(() => Elevation.ShowInExplorer(Settings.FilePath));
        RemoveWindowsChangesCommand = new RelayCommand(RemoveWindowsChanges);
        OpenDataFolderCommand = new RelayCommand(() => Elevation.OpenFolder(Settings.Data.Root));
        ResetCommand = new RelayCommand(Reset);
        DefaultTextSizeCommand = new RelayCommand(() => TextSize = KodiakCleaner.Core.Util.TextSize.Default, () => !IsDefaultTextSize);
        RestoreFavoritesOrderCommand = new RelayCommand(RestoreFavoritesOrder);
        ShowAllToolsCommand = new RelayCommand(ShowAllTools, () => S.HiddenTools.Count > 0);
        CopyCommandCommand = new RelayCommand<string>(CopyCommand);
        BackUpRegistryCommand = new RelayCommand(BackUpRegistryAsync, () => !IsBackingUp);
        BackUpSettingsCommand = new RelayCommand(BackUpSettings);
        RestoreSettingsCommand = new RelayCommand(RestoreSettings);
        AddCookieSiteCommand = new RelayCommand(AddCookieSite);
        RemoveCookieSiteCommand = new RelayCommand<string>(RemoveCookieSite);
        foreach (var site in S.CookiesToKeep) CookieSites.Add(site);
        LoadOwnFolders();
        LoadGameLists();
        CheckForUpdatesCommand = new RelayCommand(CheckForUpdatesAsync, () => !IsCheckingUpdates);
        InstallUpdateCommand = new RelayCommand(InstallUpdateAsync, () => _available is not null && !IsCheckingUpdates);
        SeeWhatsNewCommand = new RelayCommand(() => ShowUpdateChanges(), () => _availableChanges is not null && !IsCheckingUpdates);
        UpdateButtonCommand = new RelayCommand(() => UpdatePhase == UpdatePhase.Ready ? InstallReadyNow() : _available is not null ? InstallUpdateAsync() : CheckForUpdatesAsync(),
            () => !IsCheckingUpdates);
        UpdateFlow.Current.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(UpdateFlow.Stage) or nameof(UpdateFlow.Progress)) FollowUpdateFlow(); };
        FollowUpdateFlow();
        BuildChoices();

        // Default order (Ted, 2026-10-23): General first, then the pages people open most, under each heading. Sort By › A to Z
        // shows each heading's pages alphabetically instead (SortSections). Settings still opens on General.
        Add("general", "General", "\uE713", "", "How Kodiak Cleaner opens, what it tells you, the tray and shortcuts in Windows.", this);
        Add("cleaning", "Cleaning", "\uE74D", "", "What the Cleaner asks and keeps.", this);
        Add("tools", "Tools", "\uEC7A", "", "How tools open, when they remind you, and the sidebar: Favorites and which tools show.", this);
        Add("updates", "Updates", "\uE895", "", "Get new versions of Kodiak Cleaner.", this);
        Add("advanced", "Advanced", "\uE9F5", "", "Options for people who know what they need, and Reset to Default.", this);
        Add("appearance", "Appearance", "\uE790", "Personalize", "Color scheme, accent color, light or dark mode, size and text size.", this);
        Add("supporter", "Supporter", "\uEB51", "Personalize", "Say thanks and unlock a few extras.", SupporterPage);
        // Backups (Ted, 2026-12-16): the Registry page and Application became one page; its key stays "application" (--page=backups opens it too).
        Add("application", "Backups", "\uE8F1", "Protect", "Registry backups, your settings, backups, logs and reports, and how long they're kept.", this);
        // Guards and Lock (Ted, 2026-12-20): Guard My Choices and Kodiak Lock.
        Add("guards", "Guards and Lock", "\uEA18", "Protect", "Guards that put back what other programs change, and a PIN or password for the risky tools.", this);
        Add("undo", "Undo Center", "\uE7A7", "Protect", "Every way to put back what Kodiak Cleaner changed, with how many backups each holds.", Undo);
        Add("faq", "FAQ", "\uE897", "Help", "Plain answers to common questions about Kodiak Cleaner.", Faq);
        Add("commandline", "Command Line", "\uE756", "Help", "Run Kodiak Cleaner from Command Prompt, PowerShell or a script, with no window.", this);
        Add("feedback", "Contact and Feedback", "\uE8BD", "Help", "Tell us what's working and what isn't.", Feedback);
        Add("story", "Why It Was Made", "\uE736", "Help", "The story behind Kodiak Cleaner, in Ted's words.", Story);
        Add("privacy", "Privacy Policy", "\uE72E", "Help", "What Kodiak Cleaner does with information: everything stays on this PC.", Privacy);
        Add("terms", "Terms of Use", "\uE8A5", "Help", "The terms for using Kodiak Cleaner.", Terms);
        _defaultOrder = Sections.ToList();
        // Reset Tools Order in the sidebar can switch Favorites Order back to Default Order; keep the choice here in step.
        MainViewModel.SidebarSettingsChanged += () =>
        {
            foreach (var c in FavoriteOrders) c.IsSelected = c.Value == S.FavoritesAToZ;
            RefreshToolChoices(); // a tool hidden from the sidebar's right-click menu
        };
        SortSections();
        Sections.First(s => s.Key == "general").IsSelected = true;

        Supporter.Changed += () =>
        {
            OnPropertyChanged(nameof(ShowSupportLink));
            Donation.SupporterTurnsPromptOff();
            OnPropertyChanged(nameof(ShowDonationPrompt));
            OnPropertyChanged(nameof(CanTurnOffDonationPrompt));
            OnPropertyChanged(nameof(DonationPromptCaption));
            foreach (var n in new[] { nameof(AutoInstall), nameof(CanAutoInstall), nameof(CanInstallWhenAdmin), nameof(ScheduledUpdateInstall),
                         nameof(CanScheduledUpdateInstall), nameof(UpdatesNeedSupporter), nameof(UpdateButtonText) })
                OnPropertyChanged(n);
            BuildChoices();
        };
        ThemeManager.Applied += () =>
        {
            // A scheme change can change the swatch list (Classic hides Blue, its own color).
            if (!Accents.Select(a => a.Name).SequenceEqual(AccentNames)) BuildAccents();
            foreach (var a in Accents) a.Refresh(CurrentAccent);
            // Light or dark can change, so the scheme tiles' color strips follow.
            foreach (var p in Palettes) p.Refresh();
            foreach (var l in WindowLooks) l.Refresh();
            OnPropertyChanged(nameof(GlassChosen));
            OnPropertyChanged(nameof(WindowLookNote));
        };
    }

    /// <summary>Asks the main window to show Settings (used when another page opens a settings page).</summary>
    public event Action? ShowRequested;

    private static Settings S => Settings.Current;

    public ObservableCollection<SettingsSection> Sections { get; } = new();

    /// <summary>The Settings search box above General (Ted, 0.8.45). SettingsView filters the sidebar as it changes.</summary>
    private string _searchQuery = "";
    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (!Set(ref _searchQuery, value ?? "")) return;
            foreach (var s in Sections) s.SearchHint = string.Join(" · ", SettingsSearch.Hints(_searchQuery, s.Labels));
            RefreshResults();
        }
    }

    /// <summary>Set by Find a Tool's Search Settings link: the next search opens its first matching page.</summary>
    public bool OpenFirstMatch { get; set; }

    private bool _noMatches;
    /// <summary>Set by SettingsView after filtering: shows "No settings match" under the search box.</summary>
    public bool NoMatches { get => _noMatches; set => Set(ref _noMatches, value); }

    private SettingsSection? _current;
    public SettingsSection? CurrentSection { get => _current; private set => Set(ref _current, value); }

    public AboutViewModel About { get; }
    public FeedbackViewModel Feedback { get; }
    public SupporterViewModel SupporterPage { get; }
    public DocumentViewModel Faq { get; }
    public UndoCenterViewModel Undo { get; } = new();
    public DocumentViewModel Terms { get; }
    public DocumentViewModel Privacy { get; }
    public DocumentViewModel Story { get; }

    public ICommand SupportCommand { get; }
    /// <summary>Settings › General › Notifications' Change button: the pop-up for what shows and how long (Ted, 2026-12-10).</summary>
    public ICommand NotificationsCommand { get; }
    public string NoticeSummary => KodiakCleaner.Core.Util.Notices.Summary(S.Notices);

    /// <summary>Show Notifications (Ted, 2026-12-14: "an option to disable notifications"): one touch on the Settings row.</summary>
    public bool NotificationsOn
    {
        get => S.NoticesOn;
        set
        {
            Apply(value, v => S.NoticesOn = v);
            ActivityLog.Write("Settings", "Notifications: " + KodiakCleaner.Core.Util.Notices.Summary(S.Notices));
            OnPropertyChanged(nameof(NoticeSummary));
        }
    }
    public ICommand OpenSectionCommand { get; }
    public ICommand LockedPaletteCommand { get; }

    /// <summary>The quiet "Support Kodiak Cleaner" link is hidden once someone is a supporter.</summary>
    public bool ShowSupportLink => !Supporter.IsSupporter;
    public string SupportLinkText => $"Support {AppInfo.ShortName}";
    public string PrivacyNote => "Everything stays on this PC. Only update checks go online, and only when you ask.";
    public string Footer => "Copyright © 2026 TED TABAKA.";
    public string LicenseLine => "Free and open source under the MIT License.";

    public ObservableCollection<Choice<AppTheme>> Themes { get; } = new();
    /// <summary>Settings › Appearance › Size (Ted, 2026-12-10): Compact, Medium or Large.</summary>
    public ObservableCollection<Choice<KodiakCleaner.Core.Util.AppSize>> AppSizeChoices { get; } = new();
    /// <summary>Size changed: the main window's margins and Large's scale follow (MainViewModel, MainWindow).</summary>
    public static event Action? AppSizeChanged;
    public string AppSizeHelp => S.AppSize switch
    {
        KodiakCleaner.Core.Util.AppSize.Compact => "Compact draws everything a little smaller, with tighter page edges and the same spacing between things, so every tool fits a smaller window or screen.",
        KodiakCleaner.Core.Util.AppSize.Large => "Large draws everything at least 15% bigger than Medium, and more as the window grows: make the window bigger or maximize it and everything gets bigger to fill it, up to 150%.",
        _ => "Medium is the size every tool was laid out at. Compact fits more on a small screen; Large grows with the window.",
    };
    /// <summary>Favorites Order: Default Order (as set by dragging or Move Up and Move Down) or A to Z (Ted, 2026-10-23).</summary>
    public ObservableCollection<Choice<bool>> FavoriteOrders { get; } = new();
    /// <summary>Open Tools In: Last Used, Simple or Advanced (one-click audit, Ted 2026-12-06).</summary>
    public ObservableCollection<Choice<KodiakCleaner.Core.Util.OpenToolsIn>> OpenToolsInChoices { get; } = new();
    public ObservableCollection<PaletteChoice> Palettes { get; } = new();
    public ObservableCollection<AccentChoice> Accents { get; } = new();

    private static string CurrentAccent => AccentColors.Effective(S.Accent, ThemeManager.ActivePalette);

    /// <summary>The scheme's own accent always comes first, then Windows, the swatches, your own colors and the + that adds one.</summary>
    private static IEnumerable<string> AccentNames =>
        AccentColors.NamesFor(ThemeManager.ActivePalette).Prepend("").Concat(S.CustomAccents).Append(AccentChoice.AddName);

    /// <summary>Opens a settings page by key ("about", "feedback", ...).</summary>
    public void Open(string key)
    {
        var section = Sections.FirstOrDefault(s => s.Key == key);
        if (section is null) return;
        section.IsSelected = true;
        ShowRequested?.Invoke();
    }

    /// <summary>The Settings sidebar's Sort By dropdown (Ted, 2026-10-23): Default (General, then the most used) or A to Z.</summary>
    public IReadOnlyList<SectionSortOption> SectionSorts { get; } =
        [new SectionSortOption(false, "Default"), new SectionSortOption(true, "A to Z")];

    public SectionSortOption SectionSort
    {
        get => SectionSorts[S.SettingsAToZ ? 1 : 0];
        set
        {
            if (value is null || S.SettingsAToZ == value.AToZ) return;
            S.SettingsAToZ = value.AToZ;
            S.Save();
            SortSections();
            OnPropertyChanged();
        }
    }

    private readonly List<SettingsSection> _defaultOrder;

    /// <summary>Puts the sidebar in the chosen order. Headings keep their place; only the pages under each one move.</summary>
    private void SortSections()
    {
        var groups = _defaultOrder.Select(x => x.Group).Distinct().ToList();
        var wanted = _defaultOrder
            .OrderBy(x => groups.IndexOf(x.Group))
            .ThenBy(x => S.SettingsAToZ ? 0 : _defaultOrder.IndexOf(x))
            .ThenBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        for (var i = 0; i < wanted.Count; i++)
        {
            var at = Sections.IndexOf(wanted[i]);
            if (at != i) Sections.Move(at, i);
        }
    }

    private void Add(string key, string title, string glyph, string group, string description, object context) =>
        Sections.Add(new SettingsSection(key, title, glyph, group, description, context, OnSelected));

    private void OnSelected(SettingsSection section)
    {
        foreach (var s in Sections)
            if (s != section) s.IsSelected = false;
        CurrentSection = section;
        (section.Context as ILoadOnFirstVisit)?.EnsureLoaded();
        if (section.Key == "advanced") OnPropertyChanged(nameof(TimedJobRows));
    }

    public ICommand OpenBackupsCommand { get; }
    public ICommand OpenSettingsFolderCommand { get; }
    public ICommand OpenDataFolderCommand { get; }

    public string DataFolder => Settings.Data.Root;
    public string RegistryBackupFolder => Settings.Data.Registry;
    public string DataFolderNote => (InstallKinds.UsesDocuments(Integration.Kind)
            ? "Kept in your Documents folder, so saving them never needs administrator rights. "
            : "This portable copy keeps them beside KodiakCleaner.exe. ") +
        $"Backups has a folder for each kind ({string.Join(", ", DataFolders.BackupKinds[..^1])} and {DataFolders.BackupKinds[^1]}); " +
        "Logs has the activity log; Reports has the System Information reports you export and the Boot Timer and Integrity Check results. " +
        (Integration.IsInstalled ? "Uninstalling Kodiak Cleaner asks whether to delete them."
            : Integration.IsStore ? "They stay after you uninstall the Microsoft Store version; delete the folder to remove them."
            : "Delete the folder to remove them.");
    public ICommand ResetCommand { get; }
    public ICommand RestoreFavoritesOrderCommand { get; }

    /// <summary>
    /// Restore Default Order: Cleaner, Registry, Startup and Programs back at the top in that order (pinned again if they were
    /// unpinned), other favorites after them, and Favorites Order back to Default Order.
    /// </summary>
    private void RestoreFavoritesOrder()
    {
        var known = KodiakCleaner.Core.Util.SidebarFavorites.Default.ToList();
        var saved = S.Favorites ?? known;
        S.Favorites = KodiakCleaner.Core.Util.SidebarFavorites.RestoreDefaultOrder(saved, saved.Concat(known).ToList());
        S.FavoritesAToZ = false;
        S.Save();
        foreach (var c in FavoriteOrders) c.IsSelected = c.Value == false;
        MainViewModel.NotifySidebarSettingsChanged();
    }
    public ICommand BackUpRegistryCommand { get; }
    public ICommand BackUpSettingsCommand { get; }
    // ---- Cookies to Keep (0.9.43): sites whose cookies the Cleaner leaves alone, A to Z ----

    public ObservableCollection<string> CookieSites { get; } = new();
    public ICommand AddCookieSiteCommand { get; }
    public ICommand RemoveCookieSiteCommand { get; }

    private string _newCookieSite = "";
    public string NewCookieSite { get => _newCookieSite; set { Set(ref _newCookieSite, value); CookieSiteNote = ""; } }

    private string _cookieSiteNote = "";
    public string CookieSiteNote { get => _cookieSiteNote; private set => Set(ref _cookieSiteNote, value); }

    private void AddCookieSite()
    {
        if (KodiakCleaner.Core.Cleaning.CookieKeep.Normalize(NewCookieSite) is not { } site)
        {
            CookieSiteNote = "Type a site's name, such as google.com, or paste its address.";
            return;
        }
        if (!S.CookiesToKeep.Contains(site, StringComparer.OrdinalIgnoreCase))
        {
            S.CookiesToKeep.Add(site);
            S.CookiesToKeep.Sort(StringComparer.OrdinalIgnoreCase);
            S.Save();
            CookieSites.Clear();
            foreach (var s in S.CookiesToKeep) CookieSites.Add(s);
            ActivityLog.Write("Cleaner", $"Cookies to Keep: added {site}.");
        }
        NewCookieSite = "";
    }

    private void RemoveCookieSite(string? site)
    {
        if (site is null) return;
        S.CookiesToKeep.RemoveAll(s => s.Equals(site, StringComparison.OrdinalIgnoreCase));
        S.Save();
        CookieSites.Remove(site);
        ActivityLog.Write("Cleaner", $"Cookies to Keep: removed {site}.");
    }

    /// <summary>Restore Settings (0.9.43): puts a Back Up Settings copy back, with its histories, and restarts.</summary>
    public ICommand RestoreSettingsCommand { get; }

    // ---- Tools (Ted, 0.9.1 Beta): each tool can be turned off, which only hides it from the sidebar ----

    /// <summary>Every tool, A to Z, with its switch.</summary>
    public ObservableCollection<ToolChoice> ToolChoices { get; } = new();

    /// <summary>Called once by the main window with every page that can sit in Favorites or Tools.</summary>
    public void SetTools(IEnumerable<ToolChoice> tools)
    {
        ToolChoices.Clear();
        foreach (var t in tools.OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase)) ToolChoices.Add(t);
        RefreshToolChoices();
    }

    /// <summary>Open To's drop-down (Ted, 2026-12-09): Last Page Used, then every tool A to Z.</summary>
    public ObservableCollection<OpenToOption> OpenToChoices { get; } = new();

    public void SetOpenToPages(IEnumerable<(string Key, string Title)> pages)
    {
        OpenToChoices.Clear();
        OpenToChoices.Add(new OpenToOption(KodiakCleaner.Core.Util.OpenToPage.LastPage, "Last Page Used"));
        foreach (var (key, title) in pages) OpenToChoices.Add(new OpenToOption(key, title));
        OnPropertyChanged(nameof(OpenTo));
    }

    /// <summary>Open To: the page Kodiak Cleaner starts on and goes back to each time it's opened from the tray.</summary>
    public string OpenTo
    {
        get => KodiakCleaner.Core.Util.OpenToPage.Normalize(S.OpenTo, OpenToChoices.Select(c => c.Key).Where(k => k != KodiakCleaner.Core.Util.OpenToPage.LastPage));
        set
        {
            if (value is null || value == S.OpenTo) return;
            S.OpenTo = value;
            S.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(SaveError));
            OnPropertyChanged(nameof(HasSaveError));
        }
    }

    /// <summary>Show Running Tasks First (Ted, 2026-12-09): opening from the tray while something runs shows the Running Tasks pop-up.</summary>
    public bool ShowRunningTasksFirst
    {
        get => S.ShowRunningTasksFirst;
        set => Apply(value, v => S.ShowRunningTasksFirst = v);
    }

    /// <summary>Snap the Window to Screen Edges (Ted, 2026-12-11): read at the start of every drag, so a change works at once.</summary>
    public bool SnapToEdges
    {
        get => S.SnapToEdges;
        set => Apply(value, v => S.SnapToEdges = v);
    }

    // ---------- Running Tasks (Ted, 2026-12-16): ask before closing during a task, pause and resume later ----------

    public bool AskBeforeClosingTask
    {
        get => S.AskBeforeClosingTask;
        set { Apply(value, v => S.AskBeforeClosingTask = v); OnPropertyChanged(nameof(CloseWithoutAsking)); }
    }

    /// <summary>Without Asking is used only while Ask Before Closing During a Task is off.</summary>
    public bool CloseWithoutAsking => !S.AskBeforeClosingTask;

    public IReadOnlyList<CloseChoiceOption> CloseTaskChoices { get; } =
    [
        new(KodiakCleaner.Core.Util.CloseChoice.Pause, "Pause and Resume Later"),
        new(KodiakCleaner.Core.Util.CloseChoice.Cancel, "Cancel Task and Close"),
    ];

    public KodiakCleaner.Core.Util.CloseChoice CloseTaskChoice
    {
        get => S.CloseTaskChoice;
        set
        {
            if (S.CloseTaskChoice == value || value == KodiakCleaner.Core.Util.CloseChoice.Ask) return;
            S.CloseTaskChoice = value;
            S.Save();
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<KeepDaysOption> PausedKeepChoices { get; } =
        KodiakCleaner.Core.Util.PausedTasks.KeepDayChoices.Select(d => new KeepDaysOption(d, KodiakCleaner.Core.Util.PausedTasks.KeepLabel(d))).ToList();

    public int PausedTaskKeepDays
    {
        get => S.PausedTaskKeepDays;
        set
        {
            if (S.PausedTaskKeepDays == value || !KodiakCleaner.Core.Util.PausedTasks.KeepDayChoices.Contains(value)) return;
            S.PausedTaskKeepDays = value;
            S.Save();
            OnPropertyChanged();
        }
    }

    public bool ResumePausedRightAway
    {
        get => S.ResumePausedRightAway;
        set => Apply(value, v => S.ResumePausedRightAway = v);
    }

    public IReadOnlyList<SnapDistanceOption> SnapDistances { get; } =
        KodiakCleaner.Core.Util.WindowSnap.Distances.Select(d => new SnapDistanceOption(d.Pixels, d.Label)).ToList();

    public int SnapDistance
    {
        get => S.SnapDistance;
        set
        {
            if (S.SnapDistance == value) return;
            S.SnapDistance = KodiakCleaner.Core.Util.WindowSnap.NormalizeDistance(value);
            S.Save();
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<SnapHoldOption> SnapHolds { get; } =
        KodiakCleaner.Core.Util.WindowSnap.Holds.Select(h => new SnapHoldOption(h.Hold, h.Label)).ToList();

    public KodiakCleaner.Core.Util.SnapHold SnapHold
    {
        get => S.SnapHold;
        set
        {
            if (S.SnapHold == value) return;
            S.SnapHold = value;
            S.Save();
            OnPropertyChanged();
        }
    }

    private void RefreshToolChoices()
    {
        foreach (var t in ToolChoices) t.Refresh(!S.HiddenTools.Contains(t.Key, StringComparer.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(HiddenToolsSummary));
        OnPropertyChanged(nameof(ShowPowerTools));
    }

    /// <summary>"Every tool shows in the sidebar." or "2 of 18 tools are hidden."</summary>
    public string HiddenToolsSummary
    {
        get
        {
            var hidden = ToolChoices.Count(t => !t.IsShown);
            return hidden == 0 ? "Every tool shows in the sidebar."
                : hidden == ToolChoices.Count ? "Every tool is hidden from the sidebar."
                : $"{hidden} of {ToolChoices.Count} tools {(hidden == 1 ? "is" : "are")} hidden from the sidebar.";
        }
    }

    public ICommand ShowAllToolsCommand { get; }

    public bool ShortSidebar
    {
        get => S.ShortSidebar;
        set
        {
            if (S.ShortSidebar == value) return;
            S.ShortSidebar = value;
            S.Save();
            MainViewModel.NotifySidebarSettingsChanged();
            OnPropertyChanged();
        }
    }

    /// <summary>The tools Show Power Tools hides (audit 2026-12-24).</summary>
    public static readonly string[] PowerTools = ["sectors", "windowsimage"];

    /// <summary>On while any power tool shows; off hides them all and Programs' Product Code column, keeping every other choice.</summary>
    public bool ShowPowerTools
    {
        get => !S.HidePowerTools && PowerTools.Any(k => !S.HiddenTools.Contains(k, StringComparer.OrdinalIgnoreCase));
        set
        {
            S.HidePowerTools = !value;
            if (value) S.HiddenTools.RemoveAll(k => PowerTools.Contains(k, StringComparer.OrdinalIgnoreCase));
            else foreach (var k in PowerTools.Where(k => !S.HiddenTools.Contains(k, StringComparer.OrdinalIgnoreCase))) S.HiddenTools.Add(k);
            S.Save();
            Integration.RefreshJumpList();
            MainViewModel.NotifySidebarSettingsChanged();
            RefreshToolChoices();
            OnPropertyChanged();
        }
    }

    private void ShowAllTools()
    {
        S.HiddenTools.Clear();
        S.Save();
        Integration.RefreshJumpList();
        MainViewModel.NotifySidebarSettingsChanged();
    }

    // ---- Command Line (Ted, 0.9.1 Beta): the same text as KodiakCleaner.exe /help ----

    public IReadOnlyList<CliSwitch> CliSwitches => CommandLineHelp.Switches;
    public IReadOnlyList<CliSwitch> CliSetUpSwitches => CommandLineHelp.SetUpByKodiakCleaner;
    public IReadOnlyList<CliSwitch> CliTools => CommandLineHelp.Tools;
    public string CliToolNote => CommandLineHelp.ToolNote;
    public IReadOnlyList<CliExitCode> CliExitCodes => CommandLineHelp.ExitCodes;
    public IReadOnlyList<CliPage> CliPages => CommandLineHelp.Pages;
    public IReadOnlyList<CliPage> CliSettingsPages => CommandLineHelp.SettingsPages;
    public IReadOnlyList<string> CliNotes => CommandLineHelp.Notes;
    public string CliPageUsage => CommandLineHelp.PageUsage;
    public string CliPageExample => CommandLineHelp.PageExample;
    public IReadOnlyList<IReadOnlyList<string>> CliPageUsageWords => new[] { CommandLineHelp.Words(CommandLineHelp.PageUsage) };
    public IReadOnlyList<string> CliPageExampleWords => CommandLineHelp.Words(CommandLineHelp.PageExample);
    public string CliPageSummary => CommandLineHelp.PageSummary;
    public string CliFolderNote => Integration.IsStore
        ? $"The Microsoft Store copy starts from {Integration.LaunchPath}. Copy puts that path in front, so the command runs from any folder."
        : $"Kodiak Cleaner is in {Settings.Folder}. Copy puts its full path in front, so the command runs from any folder.";
    public string CliLogFolder => $"Everything a command does is also written to the activity log in {Settings.Data.Logs}.";

    public ICommand CopyCommandCommand { get; }

    /// <summary>Copies an example with this copy's full path in place of KodiakCleaner.exe, ready to paste into Command Prompt.</summary>
    private void CopyCommand(string? example)
    {
        if (string.IsNullOrWhiteSpace(example)) return;
        const string exe = "KodiakCleaner.exe";
        var command = example.StartsWith(exe, StringComparison.OrdinalIgnoreCase)
            ? $"\"{(Integration.IsStore ? Integration.LaunchPath : System.IO.Path.Combine(Settings.Folder, exe))}\"{example[exe.Length..]}"
            : example;
        if (ClipboardHelper.CopyOrExplain(command)) CliCopyStatus = "Copied: " + command;
    }

    private string _cliCopyStatus = "";
    /// <summary>Says what Copy put on the clipboard, under the Commands card's heading.</summary>
    public string CliCopyStatus { get => _cliCopyStatus; private set { if (Set(ref _cliCopyStatus, value)) OnPropertyChanged(nameof(HasCliCopyStatus)); } }
    public bool HasCliCopyStatus => CliCopyStatus.Length > 0;

    private bool _isBackingUp;
    public bool IsBackingUp { get => _isBackingUp; private set => Set(ref _isBackingUp, value); }

    private string _registryBackupStatus = "";
    public string RegistryBackupStatus { get => _registryBackupStatus; private set => Set(ref _registryBackupStatus, value); }

    private string _settingsBackupStatus = "";
    public string SettingsBackupStatus { get => _settingsBackupStatus; private set => Set(ref _settingsBackupStatus, value); }

    /// <summary>Saves every registry area Kodiak Cleaner can change into one .reg file in Backups.</summary>
    private async Task BackUpRegistryAsync()
    {
        IsBackingUp = true;
        RegistryBackupStatus = "Backing up…";
        try
        {
            var path = await Task.Run(() => Core.RegistryTools.RegistryBackup.Save(Core.RegistryTools.RegistryBackup.AreasKodiakCleanerChanges(), "Full"));
            RegistryBackupStatus = $"Saved {System.IO.Path.GetFileName(path)}.";
            ActivityLog.Write("Backups", $"Registry backed up to {path}");
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            RegistryBackupStatus = "The backup couldn't be saved: " + e.Message;
        }
        finally { IsBackingUp = false; }
    }

    /// <summary>Copies KodiakCleaner.ini into Backups with the date and time in its name.</summary>
    private void BackUpSettings()
    {
        try
        {
            S.Save();
            System.IO.Directory.CreateDirectory(Settings.Data.Settings);
            var stamp = $"{DateTime.Now:yyyy-MM-dd_HHmmss}";
            var target = System.IO.Path.Combine(Settings.Data.Settings, $"{stamp}_Settings.ini");
            System.IO.File.Copy(Settings.FilePath, target, overwrite: false);
            // The Programs and Startup histories go with it, so a restored setup still knows what it removed.
            var saved = new List<string> { System.IO.Path.GetFileName(target) };
            foreach (var (folder, file, label) in new[]
            {
                (ProgramHistoryStore.Folder, Core.Programs.ProgramHistory.FileName, "Programs History"),
                (StartupHistoryStore.Folder, Core.Startup.StartupHistory.FileName, "Startup History"),
            })
            {
                var history = System.IO.Path.Combine(folder, file);
                if (!System.IO.File.Exists(history)) continue;
                var historyTarget = System.IO.Path.Combine(Settings.Data.Settings, $"{stamp}_{label}.json");
                System.IO.File.Copy(history, historyTarget, overwrite: false);
                saved.Add(System.IO.Path.GetFileName(historyTarget));
            }
            SettingsBackupStatus = $"Saved {(saved.Count == 1 ? saved[0] : string.Join(", ", saved.Take(saved.Count - 1)) + " and " + saved[^1])} in Backups\\Settings.";
            ActivityLog.Write("Backups", SettingsBackupStatus);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            SettingsBackupStatus = "The settings couldn't be backed up: " + e.Message;
        }
    }
    /// <summary>
    /// Restore Settings (Ted, 2026-12-06: "settings backup ... easy to move to a new PC"): pick a *_Settings.ini that Back Up Settings
    /// saved (from this PC's Backups\Settings or one copied from another PC). The settings in use now are backed up first, the
    /// chosen file and its same-time Programs and Startup histories are copied into place, and Kodiak Cleaner restarts with them.
    /// </summary>
    private void RestoreSettings()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Restore Settings",
            Filter = "Kodiak Cleaner Settings Backups (*_Settings.ini)|*_Settings.ini|Settings Files (*.ini)|*.ini",
            InitialDirectory = System.IO.Directory.Exists(Settings.Data.Settings) ? Settings.Data.Settings : null,
        };
        if (dialog.ShowDialog() != true) return;
        RestoreSettingsFrom(dialog.FileName, ask: true);
    }

    /// <summary>
    /// Restores the settings in <paramref name="chosen"/> (Restore Settings, and Move to a New PC's Restore Everything, which has
    /// already asked): the settings in use are backed up first, then Kodiak Cleaner restarts with the restored ones. False when it
    /// didn't (cancelled, or the file couldn't be used; the reason is in <see cref="SettingsBackupStatus"/>).
    /// </summary>
    public bool RestoreSettingsFrom(string chosen, bool ask, string page = "application")
    {
        if (ask && !Dialogs.Confirm($"Restore the settings in {System.IO.Path.GetFileName(chosen)}? Your current settings are backed up first, then Kodiak Cleaner restarts with the restored ones.")) return false;
        if (!MainWindow.ConfirmExit("Restart")) return false;
        BackUpSettings();
        try
        {
            if (!System.IO.File.ReadAllText(chosen).Contains("[General]", StringComparison.OrdinalIgnoreCase)) throw new System.IO.IOException("That file isn't a settings file Kodiak Cleaner can read.");
            var stem = System.IO.Path.GetFileName(chosen);
            var stamp = stem.EndsWith("_Settings.ini", StringComparison.OrdinalIgnoreCase) ? stem[..^"_Settings.ini".Length] : null;
            var dir = System.IO.Path.GetDirectoryName(chosen)!;
            Settings.HoldSaves = true; // closing must not write the old settings back over the restored file
            System.IO.File.Copy(chosen, Settings.FilePath, overwrite: true);
            var restored = new List<string> { "settings" };
            if (stamp is not null)
                foreach (var (folder, file, label) in new[]
                {
                    (ProgramHistoryStore.Folder, Core.Programs.ProgramHistory.FileName, "Programs History"),
                    (StartupHistoryStore.Folder, Core.Startup.StartupHistory.FileName, "Startup History"),
                })
                {
                    var saved = System.IO.Path.Combine(dir, $"{stamp}_{label}.json");
                    if (!System.IO.File.Exists(saved)) continue;
                    System.IO.Directory.CreateDirectory(folder);
                    System.IO.File.Copy(saved, System.IO.Path.Combine(folder, file), overwrite: true);
                    restored.Add(label);
                }
            ActivityLog.Write("Backups", $"Restored {string.Join(", ", restored)} from {chosen}; restarting.");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Integration.LaunchPath,
                $"{Elevation.RestartedArg} {Integration.PageArgPrefix}{page}") { UseShellExecute = true });
            System.Windows.Application.Current.Shutdown();
            return true;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Settings.HoldSaves = false;
            MainWindow.ExitCancelled();
            SettingsBackupStatus = "The settings couldn't be restored: " + e.Message;
            return false;
        }
    }

    public ICommand CheckForUpdatesCommand { get; }
    public ICommand InstallUpdateCommand { get; }
    /// <summary>Opens the list of changes in every version the found update brings (Ted, 2026-12-03).</summary>
    public ICommand SeeWhatsNewCommand { get; }

    public string SettingsFile => Settings.FilePath;
    public string SettingsFileNote => Integration.IsStore
        ? "All settings are saved to KodiakCleaner.ini in the Microsoft Store app's own folder, which Windows deletes when you uninstall it."
        : "All settings are saved to KodiakCleaner.ini next to KodiakCleaner.exe.";
    public ICommand RemoveWindowsChangesCommand { get; }
    public string? SaveError => Settings.SaveError;
    public bool HasSaveError => Settings.SaveError is not null;
    public bool IsInstalled => Integration.IsInstalled;
    public bool CanSkipUac => Integration.CanSkipUac;
    public string SkipUacNote => Integration.CanSkipUac
        ? "Kodiak Cleaner gets administrator rights through a scheduled task, so Windows doesn't show its permission prompt. Turning this on or off needs administrator rights."
        : Integration.IsStore
            ? "Not available in the Microsoft Store version. Windows starts Store apps from a folder other programs can change, so a no-prompt start could be misused."
            : "Only available when Kodiak Cleaner is installed with the MSI (a portable copy could be swapped out by other programs).";

    // ---- General ----
    public bool CleanOnStartup
    {
        get => S.CleanOnStartup;
        set => Apply(value, v => { Integration.SetCleanOnStartup(v); S.CleanOnStartup = v; });
    }

    public bool StartWithWindows
    {
        get => S.StartWithWindows;
        set
        {
            Apply(value, v =>
            {
                Integration.SetStartWithWindows(v);
                S.StartWithWindows = v;
                // The no-prompt task goes with it when only Start as Administrator Without Asking used it (needs administrator rights;
                // a standard user's change leaves the task, and the sign-in entry it serves is gone anyway).
                if (S.StartAsAdminAtSignIn && Elevation.IsAdministrator && Integration.CanSkipUac) Integration.SyncNoPromptTask();
            });
            OnPropertyChanged(nameof(StartInTray));
        }
    }

    /// <summary>
    /// Start in the System Tray When Windows Starts (Ted, 2026-12-07): one switch for Start Kodiak Cleaner When Windows Starts with
    /// When Windows Starts set to In the System Tray. Turning on Close or Minimize to System Tray turns it on too (Ted: "on by default as
    /// soon as you enable" them); it can be turned off again on its own.
    /// </summary>
    public bool StartInTray
    {
        get => S.StartWithWindows && S.StartAs == StartMode.Tray;
        set
        {
            if (value == StartInTray) return;
            if (value) StartAs = StartMode.Tray;
            StartWithWindows = value;
        }
    }

    /// <summary>
    /// Start as Administrator Without Asking (Ted, 2026-12-14: "keep the current startup method, then add this as a secondary option"):
    /// the sign-in start still comes from the same Run entry, then hands over to the no-prompt task, so Kodiak Cleaner opens with
    /// administrator rights and Windows doesn't ask. Installed (MSI) copy only, like Skip UAC; turning it on or off needs the rights.
    /// </summary>
    public bool StartAsAdminAtSignIn
    {
        get => S.StartAsAdminAtSignIn && Integration.CanSkipUac;
        set => Apply(value, v =>
        {
            if (!Elevation.IsAdministrator)
            {
                Elevation.OfferRestart("Turning this on or off needs administrator rights.");
                return;
            }
            S.StartAsAdminAtSignIn = v;
            try { Integration.SyncNoPromptTask(); }
            catch (InvalidOperationException) { S.StartAsAdminAtSignIn = !v; throw; }
            KodiakCleaner.Core.Util.ActivityLog.Write("Settings", v
                ? "Start as Administrator Without Asking turned on: the start when you sign in gets administrator rights without the Windows prompt."
                : "Start as Administrator Without Asking turned off.");
        });
    }

    public string StartAsAdminNote => Integration.CanSkipUac
        ? "When you sign in, Kodiak Cleaner opens with administrator rights and Windows doesn't ask for permission. Turning this on or off needs administrator rights."
        : Integration.IsStore
            ? "Not available in the Microsoft Store version. Windows starts Store apps from a folder other programs can change, so a no-prompt start could be misused."
            : "Only available when Kodiak Cleaner is installed with the MSI (a portable copy could be swapped out by other programs).";

    public bool CanStartAsAdminAtSignIn => Integration.CanSkipUac;

    /// <summary>The short warning under the switch (Ted asked for one), shown wherever the switch can be used.</summary>
    public const string StartAsAdminWarning = "Kodiak Cleaner will start as administrator automatically every time you sign in. Only turn this on if you trust everyone who uses this Windows account.";
    public string StartAsAdminWarningText => StartAsAdminWarning;

    public IReadOnlyList<StartModeOption> StartModes => StartModeOption.All;

    public StartMode StartAs
    {
        get => S.StartAs;
        set
        {
            if (S.StartAs == value) return;
            S.StartAs = value;
            S.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(StartInTray));
            OnPropertyChanged(nameof(SaveError));
            OnPropertyChanged(nameof(HasSaveError));
        }
    }

    /// <summary>Open Kodiak Cleaner As (Ted, 2026-12-01): how every start that isn't from Windows' sign-in opens.</summary>
    public StartMode OpenAs
    {
        get => S.OpenAs;
        set
        {
            if (S.OpenAs == value) return;
            S.OpenAs = value;
            S.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(SaveError));
            OnPropertyChanged(nameof(HasSaveError));
        }
    }

    /// <summary>Run Kodiak Cleaner from the Command Line (Ted, 0.9.23): Kodiak Cleaner's folder on PATH, so "kodiak" works anywhere.</summary>
    public bool CommandLine
    {
        get => S.CommandLine;
        set => Apply(value, v => { Integration.SetCommandLine(v); S.CommandLine = v; });
    }

    public bool CanAddToPath => Integration.CanAddToPath;

    public bool RecycleBinMenu
    {
        get => S.RecycleBinMenu;
        set => Apply(value, v => Integration.ChangeRecycleBinMenuSetting(v, "turned " + (v ? "on" : "off") + " in Settings"));
    }

    /// <summary>Settings > General's donation switch: on shows the reminder at startup; it can only go off after 10 launches.</summary>
    public bool ShowDonationPrompt
    {
        get => S.ShowDonationPrompt;
        set => Apply(value, v => S.ShowDonationPrompt = v || !Donation.CanOptOut);
    }
    public bool CanTurnOffDonationPrompt => Donation.CanOptOut;
    public string DonationPromptCaption => Supporter.IsSupporter
        ? "Thank you for being a Supporter! The reminder is off for you."
        : Donation.CanOptOut
            ? "At startup, a short note mentions that you can support Kodiak Cleaner on Ko-fi. It's always optional."
            : $"At startup, a short note mentions that you can support Kodiak Cleaner on Ko-fi. It can be turned off after Kodiak Cleaner has started {Donation.LaunchesBeforeOptOut} times ({Donation.LaunchesLeft} more to go).";

    public bool WorkingIcon
    {
        get => S.WorkingIcon;
        set => Apply(value, v => S.WorkingIcon = v);
    }

    /// <summary>Save a Detailed Report of Background Cleanings (Ted, 2026-12-05): Off, HTML, Log or Text.</summary>
    public IReadOnlyList<DetailedReportOption> DetailedReportFormats => DetailedReportOption.All;

    public KodiakCleaner.Core.Util.DetailedReportFormat DetailedReport
    {
        get => S.DetailedReport;
        set
        {
            if (S.DetailedReport == value) return;
            S.DetailedReport = value;
            S.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(SaveError));
            OnPropertyChanged(nameof(HasSaveError));
        }
    }

    /// <summary>Keep Reports and Logs For (Ted, 2026-12-05): 7, 14, 30, 60 or 90 days.</summary>
    public IReadOnlyList<KeepDaysOption> KeepReportsChoices { get; } =
        KodiakCleaner.Core.Util.ReportRetention.Choices.Select(d => new KeepDaysOption(d, KodiakCleaner.Core.Util.ReportRetention.Label(d))).ToList();

    public int KeepReportsDays
    {
        get => S.KeepReportsDays;
        set
        {
            value = KodiakCleaner.Core.Util.ReportRetention.Normalize(value);
            if (S.KeepReportsDays == value) return;
            S.KeepReportsDays = value;
            KodiakCleaner.Core.Util.ReportRetention.Days = value;
            S.Save();
            CleanReports.PruneNow();
            OnPropertyChanged();
            OnPropertyChanged(nameof(SaveError));
            OnPropertyChanged(nameof(HasSaveError));
        }
    }

    public bool TerminalBar
    {
        get => S.TerminalBar;
        set => Apply(value, v => S.TerminalBar = v);
    }

    /// <summary>Night Light (Ted, 2026-12-19): a blue-light filter over Light, Medium or Dark.</summary>
    /// <summary>Liquid Glass Accent (Ted, 2026-12-20): glass buttons, switches, chips and card edges in the accent color.</summary>
    public bool LiquidAccent
    {
        get => S.LiquidAccent;
        set => Apply(value, v => { S.LiquidAccent = v; ThemeManager.Apply(); });
    }

    public bool NightLight
    {
        get => S.NightLight;
        set => Apply(value, v => { S.NightLight = v; ThemeManager.Apply(); });
    }

    public IReadOnlyList<LowSpaceOption> NightLightWarmths { get; } =
        KodiakCleaner.Core.Appearance.NightLight.Levels.Select(l => new LowSpaceOption(l.Level, l.Name)).ToList();

    public int NightLightWarmth
    {
        get => S.NightLightWarmth;
        set { if (S.NightLightWarmth == value) return; S.NightLightWarmth = value; S.Save(); ThemeManager.Apply(); OnPropertyChanged(); }
    }

    public bool NightLightOnlyAtNight
    {
        get => S.NightLightOnlyAtNight;
        set => Apply(value, v => { S.NightLightOnlyAtNight = v; ThemeManager.Apply(); });
    }

    /// <summary>The hours of the day for Only at Night's From and To, shown as 12 AM to 11 PM.</summary>
    public IReadOnlyList<LowSpaceOption> NightLightHours { get; } =
        Enumerable.Range(0, 24).Select(h => new LowSpaceOption(h, new DateTime(2000, 1, 1, h, 0, 0).ToString("h tt", System.Globalization.CultureInfo.InvariantCulture))).ToList();

    public int NightLightFrom
    {
        get => S.NightLightFrom;
        set { if (S.NightLightFrom == value) return; S.NightLightFrom = value; S.Save(); ThemeManager.Apply(); OnPropertyChanged(); }
    }

    public int NightLightTo
    {
        get => S.NightLightTo;
        set { if (S.NightLightTo == value) return; S.NightLightTo = value; S.Save(); ThemeManager.Apply(); OnPropertyChanged(); }
    }

    /// <summary>Warn Me When a Drive Is Almost Full (0.9.43): Off, or 5, 10, 20 or 50 GB free.</summary>
    public IReadOnlyList<LowSpaceOption> LowSpaceChoices { get; } =
        new[] { new LowSpaceOption(0, "Off") }.Concat(KodiakCleaner.Core.Util.LowSpace.ChoicesGb.Select(g => new LowSpaceOption(g, $"Under {g} GB Free"))).ToList();

    public int LowSpaceAlertGb
    {
        get => S.LowSpaceAlertGb;
        set
        {
            if (S.LowSpaceAlertGb == value) return;
            S.LowSpaceAlertGb = value;
            S.Save();
            OnPropertyChanged();
        }
    }

    // ---- Tools That Are Due (Ted, 2026-12-06) ----
    /// <summary>The pop-up that lists the watched tools that haven't run for their time (on unless turned off).</summary>
    public bool DueRemind
    {
        get => S.DueTools.Remind;
        set => Apply(value, v => S.DueTools.Remind = v);
    }

    /// <summary>Run Them Automatically: the tools that are due run by themselves instead of the pop-up (off unless turned on).</summary>
    public bool DueAutoRun
    {
        get => S.DueTools.AutoRun;
        set => Apply(value, v =>
        {
            S.DueTools.AutoRun = v;
            ActivityLog.Write("Tools That Are Due", "Run Them Automatically turned " + (v ? "on." : "off."));
        });
    }

    /// <summary>Don't Watch, or every 7, 14, 30, 60 or 90 days.</summary>
    public IReadOnlyList<DueDaysOption> DueDayChoices { get; } =
        new[] { 0 }.Concat(KodiakCleaner.Core.Tools.DueTools.DayChoices).Select(d => new DueDaysOption(d, KodiakCleaner.Core.Tools.DueTools.PeriodLabel(d))).ToList();

    private List<DueToolRow>? _dueRows;
    /// <summary>One row per watched tool, A to Z: how often it should run and when it last did.</summary>
    public IReadOnlyList<DueToolRow> DueToolRows => _dueRows ??= MakeDueRows();

    private static List<DueToolRow> MakeDueRows()
    {
        var rows = KodiakCleaner.Core.Tools.DueTools.All.Select(t => new DueToolRow(t)).ToList();
        DueToolsWatch.Changed += () => { foreach (var r in rows) r.Refresh(); };
        return rows;
    }

    private RelayCommand? _checkDueNow;
    public ICommand CheckDueNowCommand => _checkDueNow ??= new RelayCommand(DueToolsWatch.ShowNow);

    /// <summary>The Time Guide line at the bottom of each tool page (Ted, 2026-12-09).</summary>
    public bool ShowTimeGuide
    {
        get => S.ShowTimeGuide;
        set => Apply(value, v => { S.ShowTimeGuide = v; TimeGuideChanged?.Invoke(); });
    }

    public static event Action? TimeGuideChanged;

    // ---------- Ready Tools (Ted, 2026-12-10): Settings › Tools ----------

    /// <summary>Optimized Mode: every tool is got ready when Kodiak Cleaner starts and kept ready.</summary>
    public bool OptimizedMode
    {
        get => S.OptimizedMode;
        set => Apply(value, v => { S.OptimizedMode = v; ReadyToolsService.SettingsChanged(); });
    }

    /// <summary>Ready the Tools You Use Most (default on).</summary>
    public bool ReadyAhead
    {
        get => S.ReadyAhead;
        set => Apply(value, v => { S.ReadyAhead = v; ReadyToolsService.SettingsChanged(); });
    }

    public IReadOnlyList<KodiakCleaner.Core.Util.ReadyChoice> ReadyRefreshChoices => KodiakCleaner.Core.Util.ReadyTools.RefreshChoices;
    public IReadOnlyList<KodiakCleaner.Core.Util.ReadyChoice> ReadyFreeAfterChoices => KodiakCleaner.Core.Util.ReadyTools.FreeAfterChoices;

    /// <summary>Optimized Mode › Read the Lists Again (minutes; 0 = only at start).</summary>
    public int ReadyRefreshMinutes
    {
        get => S.ReadyRefreshMinutes;
        set
        {
            if (value == S.ReadyRefreshMinutes) return;
            S.ReadyRefreshMinutes = value;
            S.Save();
            OnPropertyChanged();
        }
    }

    /// <summary>Unused Tools Give Back Memory (minutes; 0 = never).</summary>
    public int ReadyFreeAfterMinutes
    {
        get => S.ReadyFreeAfterMinutes;
        set
        {
            if (value == S.ReadyFreeAfterMinutes) return;
            S.ReadyFreeAfterMinutes = value;
            S.Save();
            OnPropertyChanged();
        }
    }

    /// <summary>Which tools are ready now.</summary>
    public string ReadySummary => ReadyToolsService.Summary;


    /// <summary>The X on the Time Guide line (Ted, 2026-12-10): the same as turning the switch off here.</summary>
    public void HideTimeGuide() => ShowTimeGuide = false;

    private RelayCommand? _openStepTimes;
    public ICommand OpenStepTimesCommand => _openStepTimes ??= new RelayCommand(() =>
    {
        var file = StepTimesStore.FilePath;
        if (System.IO.File.Exists(file)) Shell.OpenFile(file);
        else Dialogs.Info("No step times yet. They're kept as each tool finishes a step.", "Your Step Times");
    });

    public bool NotifyNewStartup
    {
        get => S.NotifyNewStartup;
        set => Apply(value, v => S.NotifyNewStartup = v);
    }

    public bool ShowWhatsNewAfterUpdate
    {
        get => S.ShowWhatsNewAfterUpdate;
        set => Apply(value, v => S.ShowWhatsNewAfterUpdate = v);
    }

    public bool IsPreRelease => AppInfo.Channel != ReleaseChannel.Stable;

    public bool ShowBetaNotice
    {
        get => S.ShowBetaNotice;
        set => Apply(value, v => S.ShowBetaNotice = v);
    }

    // ---- Cleaning ----
    /// <summary>Big Cleaning Safeguard (Ted, 2026-12-06): Off, or over 1 to 50 GB (much more than usual counts too).</summary>
    public IReadOnlyList<LowSpaceOption> BigCleaningChoices { get; } =
        new[] { new LowSpaceOption(0, "Off") }.Concat(KodiakCleaner.Core.Util.BigCleaning.SizeChoices.Select(g => new LowSpaceOption(g, $"Over {g} GB"))).ToList();

    public int BigCleaningGb
    {
        get => S.BigCleaningGb;
        set
        {
            if (S.BigCleaningGb == value) return;
            S.BigCleaningGb = value;
            S.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(BigCleaningOn));
        }
    }

    public bool BigCleaningOn => S.BigCleaningGb > 0;

    public IReadOnlyList<BigCleaningOption> BigCleaningActions { get; } =
        KodiakCleaner.Core.Util.BigCleaning.Actions.Select(a => new BigCleaningOption(a.Action, a.Label)).ToList();

    public KodiakCleaner.Core.Util.BigCleaningAction BigCleaningAction
    {
        get => S.BigCleaningAction;
        set
        {
            if (S.BigCleaningAction == value) return;
            S.BigCleaningAction = value;
            S.Save();
            OnPropertyChanged();
        }
    }

    public bool ConfirmBeforeCleaning
    {
        get => S.ConfirmBeforeCleaning;
        set => Apply(value, v => S.ConfirmBeforeCleaning = v);
    }

    // ---- Updates ----
    public bool AutoUpdate
    {
        get => S.AutoUpdate;
        set { Apply(value, v => S.AutoUpdate = v); OnPropertyChanged(nameof(CanInstallWhenAdmin)); OnPropertyChanged(nameof(CanAutoInstall)); }
    }

    /// <summary>
    /// Download and install found updates by themselves (Ted, 0.8.51); greyed out while checking is off. A Supporter perk since
    /// 2026-12-25: a free copy shows it off and greyed out, with the Supporter Perk chip, and keeps the saved choice so it comes
    /// back once a code is entered.
    /// </summary>
    public bool AutoInstall
    {
        get => S.AutoInstall && !UpdateService.NeedsSupporter;
        set { if (UpdateService.NeedsSupporter) return; Apply(value, v => S.AutoInstall = v); OnPropertyChanged(nameof(CanInstallWhenAdmin)); }
    }

    /// <summary>A free copy: the install switches are a Supporter perk (Ted, 2026-12-25). Checking stays free.</summary>
    public bool UpdatesNeedSupporter => UpdateService.NeedsSupporter;
    public string UpdatesPerkNote => UpdatePerk.FreeNote(AppInfo.Name);
    public string UpdatesPerkChip => UpdatePerk.Chip;
    public bool CanAutoInstall => S.AutoUpdate && !UpdateService.NeedsSupporter;

    /// <summary>
    /// Install Right Away When Running as Administrator (Ted, 2026-12-14; off by default), under Download and Install Updates
    /// Automatically and greyed out until both switches above are on. It can be turned on as a standard user too; it only acts
    /// while Kodiak Cleaner runs as administrator, which <see cref="InstallWhenAdminNote"/> says.
    /// </summary>
    public bool InstallWhenAdmin
    {
        get => S.InstallWhenAdmin;
        set => Apply(value, v =>
        {
            S.InstallWhenAdmin = v;
            KodiakCleaner.Core.Util.ActivityLog.Write("Updates", v ? "Install right away when running as administrator turned on" : "Install right away when running as administrator turned off");
            QuietUpdateWatch.SettingChanged();
        });
    }

    public bool CanInstallWhenAdmin => S.AutoUpdate && S.AutoInstall && !UpdateService.NeedsSupporter;

    /// <summary>Shown under the switch when this copy isn't running as administrator, so it's clear why nothing installs on its own.</summary>
    public bool ShowInstallWhenAdminNote => !Elevation.IsAdministrator;

    public string InstallWhenAdminNote => Elevation.IsAdministrator ? "" :
        $"{AppInfo.Name} isn't running as administrator right now, so updates still install when you close it.";

    /// <summary>Check for Updates interval choices (Ted, 0.8.44; a dropdown since 0.8.45, so more can be added).</summary>
    public IReadOnlyList<UpdateIntervalOption> UpdateIntervals { get; } =
        UpdateSchedule.Options.Select(o => new UpdateIntervalOption(o.Interval, o.Label)).ToList();

    public UpdateInterval UpdateInterval
    {
        get => S.UpdateInterval;
        set
        {
            if (S.UpdateInterval == value) return;
            S.UpdateInterval = value;
            try { S.Save(); }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or System.IO.IOException)
            {
                Dialogs.Error(e.Message);
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(SaveError));
            OnPropertyChanged(nameof(HasSaveError));
        }
    }

    // ---- Scheduled Update Check (Ted, 2026-12-01): a Windows task starts Kodiak Cleaner with no window to check ----
    public bool ScheduledUpdateCheck
    {
        get => S.ScheduledUpdateCheck;
        set
        {
            if (value == S.ScheduledUpdateCheck) return;
            try { global::KodiakCleaner.App.ScheduledUpdateCheck.Set(value); }
            catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or System.IO.IOException)
            {
                Dialogs.Error("Windows couldn't make the scheduled check:\n\n" + e.Message, "Scheduled Update Check");
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(NextScheduledCheck));
            OnPropertyChanged(nameof(CanScheduledUpdateInstall));
        }
    }

    public IReadOnlyList<ScheduledEveryOption> ScheduledEveryOptions { get; } =
        UpdateTaskSchedule.Options.Select(o => new ScheduledEveryOption(o.Every, o.Label)).ToList();

    public IReadOnlyList<ScheduledHourOption> ScheduledHourOptions { get; } =
        UpdateTaskSchedule.Hours().Select(h => new ScheduledHourOption(h.Hour, h.Label)).ToList();

    public UpdateTaskEvery ScheduledUpdateEvery
    {
        get => S.ScheduledUpdateEvery;
        set { if (S.ScheduledUpdateEvery != value) ChangeSchedule(() => S.ScheduledUpdateEvery = value); }
    }

    public int ScheduledUpdateHour
    {
        get => S.ScheduledUpdateHour;
        set { if (S.ScheduledUpdateHour != value) ChangeSchedule(() => S.ScheduledUpdateHour = Math.Clamp(value, 0, 23)); }
    }

    /// <summary>A new schedule makes the task again (when it's on).</summary>
    private void ChangeSchedule(Action change, [CallerMemberName] string? name = null)
    {
        change();
        try { global::KodiakCleaner.App.ScheduledUpdateCheck.Reschedule(); }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or System.IO.IOException)
        {
            Dialogs.Error("Windows couldn't change the scheduled check:\n\n" + e.Message, "Scheduled Update Check");
        }
        OnPropertyChanged(name);
        OnPropertyChanged(nameof(NextScheduledCheck));
    }

    /// <summary>Also download and install what the scheduled check finds (off: a notice in the system tray instead).</summary>
    public bool ScheduledUpdateInstall
    {
        get => S.ScheduledUpdateInstall && !UpdateService.NeedsSupporter;
        set { if (!UpdateService.NeedsSupporter) Apply(value, v => S.ScheduledUpdateInstall = v); }
    }

    public bool CanScheduledUpdateInstall => S.ScheduledUpdateCheck && !UpdateService.NeedsSupporter;

    public string NextScheduledCheck => S.ScheduledUpdateCheck && S.ScheduledUpdateStart is { } start
        ? UpdateTaskSchedule.NextText(start, S.ScheduledUpdateEvery, DateTime.Now) : "";

    private bool _isCheckingUpdates;
    public bool IsCheckingUpdates { get => _isCheckingUpdates; private set { if (Set(ref _isCheckingUpdates, value)) FollowStatusTimer(); } }

    private string _updateStatus = "";
    /// <summary>
    /// The line under Check for Updates on About and Settings › Updates. Like every notice (Ted, 2026-12-11: "any Check for updates
    /// notification dismisses after two minutes") it clears itself after the Notifications time once nothing is running, in the tray
    /// too; Clear Notices When the Window Closes or Minimizes clears it at once.
    /// </summary>
    public string UpdateStatus
    {
        get => _updateStatus;
        private set { if (Set(ref _updateStatus, value)) { _statusCountdown.Restart(); FollowStatusTimer(); } }
    }

    private NoticeKind _statusKind = NoticeKind.Info;
    private readonly NoticeCountdown _statusCountdown = new();
    private System.Windows.Threading.DispatcherTimer? _statusTimer;

    private void FollowStatusTimer()
    {
        bool counting = _updateStatus.Length > 0 && !IsCheckingUpdates;
        if (!counting) { _statusTimer?.Stop(); return; }
        if (_statusTimer is null)
        {
            _statusTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _statusTimer.Tick += (_, _) =>
            {
                // The time runs in the tray too (Ted, 2026-12-11).
                if (!_statusCountdown.Tick(1, IsCheckingUpdates, S.Notices.SecondsFor(_statusKind))) return;
                ClearUpdateStatus();
            };
            Views.AutoHideNotice.Away += ClearUpdateStatus;
        }
        _statusTimer.Start();
    }

    private void ClearUpdateStatus()
    {
        if (IsCheckingUpdates) return;
        _statusTimer?.Stop();
        _statusKind = NoticeKind.Info;
        UpdateStatus = "";
    }

    public bool UpdateAvailable => _available is not null;
    public bool HasUpdateChanges => _availableChanges is not null;

    // The Check for Updates button animates in place instead of a busy bar appearing under it (Ted, 2026-12-06): it turns while
    // checking, draws its progress around its own edge while an update downloads, and shows a tick when Kodiak Cleaner is up to
    // date. One button: it checks, or installs once a version has been found. Views/UpdateButton draws it.
    private UpdatePhase _updatePhase = UpdatePhase.Idle;
    public UpdatePhase UpdatePhase { get => _updatePhase; private set { if (Set(ref _updatePhase, value)) OnPropertyChanged(nameof(UpdateButtonText)); } }

    private double _updateProgress;
    /// <summary>How much of the update has downloaded, 0 to 1 (the button's edge).</summary>
    public double UpdateProgress { get => _updateProgress; private set => Set(ref _updateProgress, value); }

    public string UpdateButtonText => UpdatePhase switch
    {
        UpdatePhase.Checking => "Checking…",
        UpdatePhase.Downloading => $"Downloading {Math.Round(UpdateProgress * 100)}%",
        UpdatePhase.Current => "You're Up to Date",
        UpdatePhase.Ready => "Restart to Update",
        _ when _available is { } offered => UpdateService.CanInstall(offered) ? $"Install {offered.Version.ToString(3)}" : "Get the Update",
        _ => "Check for Updates",
    };

    /// <summary>Check, or install what the last check found.</summary>
    public RelayCommand UpdateButtonCommand { get; private set; } = null!;
    private CancellationTokenSource? _currentFade;

    public string LastChecked => Integration.IsStore ? StoreUpdatesText
        : S.LastUpdateCheckUtc is { } t ? $"Last checked {t.ToLocalTime():g}." : "Never checked.";

    /// <summary>The Microsoft Store copy is updated by the Store, never from the website (Store policy 10.2.2).</summary>
    public const string StoreUpdatesText = "Updates come from the Microsoft Store.";
    public bool IsStore => Integration.IsStore;
    public bool ShowWebsiteUpdates => !Integration.IsStore;

    // ---- Advanced ----
    public bool TempOlderThan24h
    {
        get => S.TempOlderThan24h;
        set => Apply(value, v => { S.TempOlderThan24h = v; _cleanerOptionsChanged(); OnPropertyChanged(nameof(KeepsRecentFiles)); });
    }

    public bool RecycleBinOlderThan24h
    {
        get => S.RecycleBinOlderThan24h;
        set => Apply(value, v => { S.RecycleBinOlderThan24h = v; _cleanerOptionsChanged(); OnPropertyChanged(nameof(KeepsRecentFiles)); });
    }

    public bool PauseBackground
    {
        get => S.PauseBackground;
        set
        {
            Apply(value, v =>
            {
                S.PauseBackground = v;
                var left = Integration.SetBackgroundPaused(v);
                PauseBackgroundNote = left == 0 ? "" :
                    $"{left} of Kodiak Cleaner's tasks need administrator rights to change. Use Restart as Administrator, then switch this again.";
            });
            OnPropertyChanged(nameof(PauseBackgroundNote));
        }
    }

    public string PauseBackgroundNote { get; private set; } = "";

    /// <summary>Everything on a Timer (Ted, 2026-12-26): every job Kodiak Cleaner runs by itself, read fresh each time the page shows.</summary>
    public IReadOnlyList<TimedJobRow> TimedJobRows =>
        TimedJobs.Read(key => (System.Windows.Application.Current as App)?.ShowPage(key), Open);

    public bool AllowSkippingRegistryBackup
    {
        get => S.AllowSkippingRegistryBackup;
        set => Apply(value, v => S.AllowSkippingRegistryBackup = v);
    }

    public bool AlwaysShowTrayIcon
    {
        get => S.AlwaysShowTrayIcon;
        set => Apply(value, v => { S.AlwaysShowTrayIcon = v; TrayIcon.Current?.SyncWithSetting(); });
    }

    /// <summary>Clicking and Double-Clicking the Tray Icon (Ted, 2026-12-19).</summary>
    public IReadOnlyList<KodiakCleaner.Core.Util.TrayClickOption> TrayClickChoices => KodiakCleaner.Core.Util.TrayClickOption.Click;
    public IReadOnlyList<KodiakCleaner.Core.Util.TrayClickOption> TrayDoubleClickChoices => KodiakCleaner.Core.Util.TrayClickOption.DoubleClick;

    public KodiakCleaner.Core.Util.TrayClickDoes TrayClick
    {
        get => S.TrayClick;
        set { if (S.TrayClick == value) return; S.TrayClick = value; SaveChoice(); }
    }

    public KodiakCleaner.Core.Util.TrayClickDoes TrayDoubleClick
    {
        get => S.TrayDoubleClick;
        set { if (S.TrayDoubleClick == value) return; S.TrayDoubleClick = value; SaveChoice(); }
    }

    private void SaveChoice([System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        S.Save();
        OnPropertyChanged(name);
        OnPropertyChanged(nameof(SaveError));
        OnPropertyChanged(nameof(HasSaveError));
    }

    public bool MinimizeToTray
    {
        get => S.MinimizeToTray;
        set
        {
            Apply(value, v => S.MinimizeToTray = v);
            if (value) StartInTray = true;
        }
    }

    public bool Animations
    {
        get => S.Animations;
        set => Apply(value, v => { S.Animations = v; Motion.Instance.Refresh(); });
    }

    /// <summary>Animation Speed (Ted, 2026-12-20, from Kodiak Snap): Fast, Medium or Slow.</summary>
    public IReadOnlyList<string> AnimationSpeedChoices { get; } = KodiakCleaner.Core.Appearance.AnimationSpeed.Choices;

    public string AnimationSpeed
    {
        get => S.AnimationSpeed;
        set
        {
            value = KodiakCleaner.Core.Appearance.AnimationSpeed.Normalize(value);
            if (S.AnimationSpeed == value) return;
            S.AnimationSpeed = value;
            S.Save();
            Motion.Instance.Refresh();
            OnPropertyChanged();
        }
    }

    public bool FollowWindowsAnimations
    {
        get => S.FollowWindowsAnimations;
        set => Apply(value, v => { S.FollowWindowsAnimations = v; Motion.Instance.Refresh(); });
    }

    public bool StrongDangerCues
    {
        get => S.StrongDangerCues;
        set => Apply(value, v => { S.StrongDangerCues = v; DangerCues.Instance.Refresh(); });
    }

    public bool RainbowProgress
    {
        get => S.RainbowProgress;
        set => Apply(value, v => { S.RainbowProgress = v; Motion.Instance.Refresh(); });
    }

    /// <summary>Text Size in percent. The slider sends it when let go (or on each arrow key), not while dragging: the window
    /// rescaling under the pointer would move the slider away from it.</summary>
    public int TextSize
    {
        get => S.TextSize;
        set
        {
            var size = KodiakCleaner.Core.Util.TextSize.Normalize(value);
            if (size == S.TextSize) return;
            S.TextSize = size;
            try { S.Save(); }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or System.IO.IOException)
            {
                Dialogs.Error(e.Message);
            }
            TextScale.Refresh();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDefaultTextSize));
            OnPropertyChanged(nameof(SaveError));
            OnPropertyChanged(nameof(HasSaveError));
        }
    }

    public sealed record ToolbarStyleOption(KodiakCleaner.Core.Util.ToolbarLayout Layout, string Name)
    {
        public override string ToString() => Name;
    }

    public IReadOnlyList<ToolbarStyleOption> ToolbarStyles { get; } =
        KodiakCleaner.Core.Util.ToolbarLayouts.All.Select(a => new ToolbarStyleOption(a.Layout, a.Name)).ToList();

    /// <summary>Archives and Discs toolbar style (Ted, 2026-11-27); the toolbar reads it each time its page is shown.</summary>
    public KodiakCleaner.Core.Util.ToolbarLayout ArchivesToolbar
    {
        get => S.ArchivesToolbar;
        set
        {
            if (value == S.ArchivesToolbar) return;
            S.ArchivesToolbar = value;
            try { S.Save(); }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or System.IO.IOException)
            {
                Dialogs.Error(e.Message);
            }
            OnPropertyChanged();
        }
    }

    public bool IsDefaultTextSize => S.TextSize == KodiakCleaner.Core.Util.TextSize.Default;
    public ICommand DefaultTextSizeCommand { get; }

    public bool GroupTools
    {
        get => S.GroupTools;
        set => Apply(value, v => { S.GroupTools = v; MainViewModel.NotifySidebarSettingsChanged(); });
    }

    public bool SidebarAdjustable
    {
        get => S.SidebarAdjustable;
        set => Apply(value, v => { S.SidebarAdjustable = v; MainViewModel.NotifySidebarSettingsChanged(); });
    }

    public bool ShowSidebarLock
    {
        get => S.ShowSidebarLock;
        set => Apply(value, v => { S.ShowSidebarLock = v; MainViewModel.NotifySidebarSettingsChanged(); });
    }

    public bool CloseToTray
    {
        get => S.CloseToTray;
        set
        {
            Apply(value, v => S.CloseToTray = v);
            if (value) StartInTray = true;
        }
    }

    /// <summary>Every start asks Windows for administrator rights; with Skip UAC on, installed copies get them without a prompt.</summary>
    public bool AlwaysAdmin
    {
        get => S.AlwaysAdmin;
        set => Apply(value, v => S.AlwaysAdmin = v);
    }

    public bool SkipUac
    {
        get => S.SkipUac;
        set => Apply(value, v =>
        {
            if (!Elevation.IsAdministrator)
            {
                Elevation.OfferRestart("Turning this on or off needs administrator rights.");
                return;
            }
            S.SkipUac = v;
            try { Integration.SyncNoPromptTask(); } // kept while Start as Administrator Without Asking still uses it
            catch (InvalidOperationException) { S.SkipUac = !v; throw; }
        });
    }

    public bool KeepActivityLog
    {
        get => S.KeepActivityLog;
        set => Apply(value, v => { S.KeepActivityLog = v; Core.Util.ActivityLog.Enabled = v; });
    }

    public bool JumpList
    {
        get => S.JumpList;
        set => Apply(value, v => { Integration.ApplyJumpList(v); S.JumpList = v; });
    }

    /// <summary>Runs the change, saves, and puts the toggle back if Windows refused.</summary>
    private void Apply(bool value, Action<bool> change, [CallerMemberName] string? name = null)
    {
        try
        {
            change(value);
            S.Save();
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or System.IO.IOException)
        {
            Dialogs.Error(e.Message);
        }
        OnPropertyChanged(name);
        OnPropertyChanged(nameof(SaveError));
        OnPropertyChanged(nameof(HasSaveError));
    }

    /// <summary>Store copy: the MSI's uninstall cleanup, run by hand before uninstalling (Store policy 10.2.7, clean uninstall).</summary>
    private void RemoveWindowsChanges()
    {
        if (!Dialogs.Confirm("Turn off Clean When Windows Starts, Start Kodiak Cleaner When Windows Starts, the Recycle Bin menu entry and every scheduled cleaning, so nothing is left in Windows when you uninstall Kodiak Cleaner?",
                "Remove Windows Changes")) return;
        var left = UninstallCleanup.RemoveWindowsChanges();
        foreach (var name in new[] { nameof(CleanOnStartup), nameof(CommandLine), nameof(RecycleBinMenu), nameof(StartWithWindows), nameof(StartInTray) }) OnPropertyChanged(name);
        var message = left
            ? "Done, except the scheduled cleanings set to run as administrator. Restart Kodiak Cleaner as administrator and click Remove Windows Changes again to remove those too."
            : "Done. Nothing Kodiak Cleaner set up is left in Windows. You can uninstall it from Settings > Apps > Installed Apps (open it now?).";
        if (left) { Dialogs.Info(message, "Remove Windows Changes"); return; }
        if (Dialogs.Confirm(message, "Open Installed Apps"))
            try { Shell.OpenUrl("ms-settings:appsfeatures"); } catch (System.ComponentModel.Win32Exception) { }
    }

    private async Task CheckForUpdatesAsync()
    {
        if (Integration.IsStore)
        {
            // The Store's own Downloads and Updates page, where Get Updates checks every Store app (Kodiak Cleaner included).
            try { Shell.OpenUrl("ms-windows-store://downloadsandupdates"); UpdateStatus = "Opened the Microsoft Store. Click Get Updates there."; }
            catch (System.ComponentModel.Win32Exception) { UpdateStatus = "Open the Microsoft Store, then Downloads, and click Get Updates."; }
            return;
        }
        IsCheckingUpdates = true;
        _currentFade?.Cancel();
        UpdatePhase = UpdatePhase.Checking;
        UpdateStatus = "Checking…";
        UpdateFlow.Current.Checking();
        bool upToDate = false;
        UpdateCheckResult? result = null;
        try
        {
            result = await UpdateService.CheckAsync();
            upToDate = !result.Available && result.Info is not null;
            _available = result.Available ? result.Info : null;
            // Every version between this one and the new one (Ted, 2026-12-03), so skipped versions' changes show too.
            _availableChanges = _available is { } offered ? await UpdateService.ChangesAsync(offered) : null;
            _statusKind = result.Kind;
            UpdateStatus = result.Message
                + (_availableChanges is { } changes ? $" What's New lists the changes in {UpdateChanges.Summary(changes)}." : "")
                + (result.Available && result.Info is { } found && !UpdateService.CanInstall(found) ? " Download it from the website." : "");
            // The update banner shows what was found, with Download Update (Ted, 2026-12-10).
            if (_available is { } shown) UpdateFlow.Current.Found(shown, result.Message);
        }
        finally
        {
            UpdateFlow.Current.CheckDone(result);
            IsCheckingUpdates = false;
            UpdatePhase = upToDate ? UpdatePhase.Current : UpdatePhase.Idle;
            OnPropertyChanged(nameof(UpdateButtonText));
            if (upToDate) _ = BackToIdleLater();
            OnPropertyChanged(nameof(UpdateAvailable));
            OnPropertyChanged(nameof(HasUpdateChanges));
            OnPropertyChanged(nameof(LastChecked));
        }
        // A check the person asked for that finds a new version shows what it brings right away, with Install Update.
        if (_availableChanges is not null) ShowUpdateChanges();
    }

    private void ShowUpdateChanges()
    {
        if (_available is not { } info || _availableChanges is not { } changes) return;
        if (WhatsNewWindow.ShowComing(changes, info, UpdateService.CanInstall(info)))
        {
            if (UpdateService.CanInstall(info)) _ = InstallUpdateAsync();
            else Shell.OpenUrl(AppInfo.HomepageUrl + "download/");
        }
    }

    private async Task InstallUpdateAsync()
    {
        if (_available is not { } info) return;
        // A portable copy updates itself when the website offers the Portable ZIP and its folder can be written (Ted, 2026-11-28).
        if (!UpdateService.CanInstall(info))
        {
            Shell.OpenUrl(AppInfo.HomepageUrl + "download/");
            return;
        }
        // The download runs in the update flow, so the banner shows it with its progress bar and both Check for Updates
        // buttons animate (Ted, 2026-12-10); FollowUpdateFlow mirrors it here.
        if (!await UpdateFlow.Current.DownloadAsync(info)) return;
        // Install Update closes Kodiak Cleaner by itself and installs silently, then opens the new version (Ted, 2026-12-15:
        // "close out the application automatically and update it silently"). No "Close and install now?" question; only a
        // scan or clean still running on another page is asked about first.
        if (MainWindow.ConfirmExit())
            UpdateService.InstallPendingNow();
        else
            UpdateStatus = "The update will install when you close Kodiak Cleaner, or click Restart to Update.";
    }

    /// <summary>
    /// The Check for Updates button follows the update however it was started (Ted, 2026-12-10: "animates, indicating that a new
    /// build is being downloaded"): the banner's Download Update, the automatic check and the scheduled one included.
    /// </summary>
    private void FollowUpdateFlow()
    {
        var flow = UpdateFlow.Current;
        switch (flow.Stage)
        {
            case UpdateStage.Downloading or UpdateStage.Verifying:
                IsCheckingUpdates = true;
                UpdatePhase = UpdatePhase.Downloading;
                UpdateProgress = flow.Progress;
                UpdateStatus = flow.Text;
                OnPropertyChanged(nameof(UpdateButtonText));
                break;
            case UpdateStage.Ready:
                IsCheckingUpdates = false;
                UpdateProgress = 1;
                UpdatePhase = UpdatePhase.Ready;
                UpdateStatus = flow.Text;
                break;
            case UpdateStage.Available when flow.Info is { } found && _available is null:
                _available = found;
                OnPropertyChanged(nameof(UpdateAvailable));
                OnPropertyChanged(nameof(UpdateButtonText));
                break;
            case UpdateStage.Failed when UpdatePhase == UpdatePhase.Downloading:
                IsCheckingUpdates = false;
                UpdateProgress = 0;
                UpdatePhase = UpdatePhase.Idle;
                _statusKind = NoticeKind.Warning;
                UpdateStatus = "Update failed: " + flow.Text;
                break;
        }
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>The button after a download: close and install now (asked about running work first, like Install Now).</summary>
    private Task InstallReadyNow()
    {
        if (MainWindow.ConfirmExit()) UpdateService.InstallPendingNow();
        return Task.CompletedTask;
    }

    /// <summary>"You're Up to Date" stays on the button for a few seconds, then it reads Check for Updates again.</summary>
    private async Task BackToIdleLater()
    {
        var cts = _currentFade = new CancellationTokenSource();
        try { await Task.Delay(3500, cts.Token); } catch (TaskCanceledException) { return; }
        if (UpdatePhase == UpdatePhase.Current) UpdatePhase = UpdatePhase.Idle;
    }

    private void BuildChoices()
    {
        FavoriteOrders.Clear();
        foreach (var (label, aToZ) in new[] { ("Default Order", false), ("A to Z", true) })
            FavoriteOrders.Add(new Choice<bool>(label, aToZ, S.FavoritesAToZ == aToZ, v =>
            {
                S.FavoritesAToZ = v;
                S.Save();
                MainViewModel.NotifySidebarSettingsChanged();
            }));

        OpenToolsInChoices.Clear();
        foreach (var (label, openIn) in new[] { ("Last Used", KodiakCleaner.Core.Util.OpenToolsIn.LastUsed), ("Recommended", KodiakCleaner.Core.Util.OpenToolsIn.Simple) })
            OpenToolsInChoices.Add(new Choice<KodiakCleaner.Core.Util.OpenToolsIn>(label, openIn, S.OpenToolsIn == openIn, v =>
            {
                S.OpenToolsIn = v;
                S.Save();
            }));

        AppSizeChoices.Clear();
        foreach (var (size, label) in KodiakCleaner.Core.Util.AppSizes.All)
            AppSizeChoices.Add(new Choice<KodiakCleaner.Core.Util.AppSize>(label, size, S.AppSize == size, v =>
            {
                if (S.AppSize == v) return;
                S.AppSize = v;
                S.Save();
                TextScale.Refresh();
                AppSizeChanged?.Invoke();
                OnPropertyChanged(nameof(AppSizeHelp));
            }));

        Themes.Clear();
        foreach (var (label, theme) in new[] { ("Match Device", AppTheme.System), ("Light", AppTheme.Light), ("Medium", AppTheme.Medium), ("Dark", AppTheme.Dark) })
            Themes.Add(new Choice<AppTheme>(label, theme, S.Theme == theme, t =>
            {
                S.Theme = t;
                S.Save();
                ThemeManager.Apply();
            }));

        Palettes.Clear();
        Palettes.Add(new PaletteChoice(Palette.Honey, "Honey", "Warm cream and gold", locked: false, OnPalettePicked));
        Palettes.Add(new PaletteChoice(Palette.Classic, "Classic", "Crisp white and blue", locked: !Supporter.IsSupporter, OnPalettePicked));
        Palettes.Add(new PaletteChoice(Palette.Glacier, "Glacier", "Calm blue-gray", locked: !Supporter.IsSupporter, OnPalettePicked));
        Palettes.Add(new PaletteChoice(Palette.Lagoon, "Lagoon", "Deep blue and clear water", locked: !Supporter.IsSupporter, OnPalettePicked));

        WindowLooks.Clear();
        foreach (var (look, name, about) in KodiakCleaner.Core.Appearance.WindowLooks.All)
            WindowLooks.Add(new WindowLookChoice(look, name, about, OnWindowLookPicked));

        BuildAccents();
    }

    private void BuildAccents()
    {
        Accents.Clear();
        var own = AccentShades.SchemeSwatch(ThemeManager.ActivePalette.ToString());
        foreach (var name in AccentNames)
            Accents.Add(new AccentChoice(name, name switch
            {
                "" => own is null ? "Theme Accent" : $"Theme Accent ({own})",
                "Windows" => "Windows Accent",
                AccentChoice.AddName => "Add a Color",
                _ when CustomAccents.IsCustom(name) => $"Your Color {name}",
                _ => name,
            }, OnAccentPicked, RemoveCustomAccent));
        foreach (var a in Accents) a.Refresh(CurrentAccent);
    }

    private void OnAccentPicked(AccentChoice choice)
    {
        if (choice.IsAdd)
        {
            AddCustomAccent();
            return;
        }
        if (S.Accent == choice.Name) return;
        S.Accent = choice.Name;
        S.Save();
        ThemeManager.Apply();
    }

    /// <summary>
    /// The + after the swatches (Ted, 2026-12-20: "a plus button at the end of the accent color to let users create a swatch of any desired
    /// color"): pick any color, and it becomes a swatch of its own and the accent in use, in one go.
    /// </summary>
    private void AddCustomAccent()
    {
        var start = CustomAccents.IsCustom(S.Accent) ? S.Accent
            : System.Windows.Application.Current.TryFindResource("Accent") is System.Windows.Media.SolidColorBrush b ? $"#{b.Color.R:X2}{b.Color.G:X2}{b.Color.B:X2}" : null;
        if (AccentPickerWindow.Pick(start) is not { } picked) return;
        var color = CustomAccents.Add(S.CustomAccents, picked);
        if (color is null) return;
        S.Accent = color;
        S.Save();
        ActivityLog.Write("Settings", $"Accent Color: added your own color {color}.");
        BuildAccents();
        ThemeManager.Apply();
    }

    /// <summary>Right-click a color of your own > Remove This Color. When it was in use, the scheme's own accent takes over.</summary>
    private void RemoveCustomAccent(AccentChoice choice)
    {
        if (!choice.IsCustom) return;
        S.Accent = CustomAccents.Remove(S.CustomAccents, choice.Name, S.Accent);
        S.Save();
        BuildAccents();
        ThemeManager.Apply();
    }

    /// <summary>Window Style tiles (Ted, 2026-12-19, from Kodiak Snap). A locked glass tile opens Supporter, or explains what Windows needs.</summary>
    public ObservableCollection<WindowLookChoice> WindowLooks { get; } = new();

    private void OnWindowLookPicked(WindowLookChoice choice)
    {
        if (choice.IsLocked)
        {
            if (!Supporter.IsSupporter) Open("supporter");
            else Dialogs.Info(ThemeManager.GlassUnavailableReason ?? "");
            return;
        }
        if (S.WindowLook == choice.Look) return;
        S.WindowLook = choice.Look;
        S.Save();
        ThemeManager.Apply();
        OnPropertyChanged(nameof(GlassChosen));
    }

    /// <summary>A glass style is showing, so Glass Backdrop applies (grayed out otherwise, never hidden).</summary>
    public bool GlassChosen => ThemeManager.IsGlass;

    /// <summary>What the glass styles need, under the tiles, or the usual help when they can be used.</summary>
    public string WindowLookNote => ThemeManager.GlassUnavailableReason is { } why && Supporter.IsSupporter
        ? why + " Until then Gradient Glass shows as Gradient, and Glass and Liquid Glass as Solid."
        : "Glass, Gradient Glass and Liquid Glass need Windows 11 and come with a Supporter code.";

    public IReadOnlyList<LowSpaceOption> GlassBackdrops { get; } =
        KodiakCleaner.Core.Appearance.WindowLooks.Backdrops.Select(b => new LowSpaceOption((int)b.Backdrop, b.Name)).ToList();

    public int GlassBackdrop
    {
        get => (int)S.GlassBackdrop;
        set
        {
            if ((int)S.GlassBackdrop == value) return;
            S.GlassBackdrop = (KodiakCleaner.Core.Appearance.GlassBackdrop)value;
            S.Save();
            ThemeManager.Apply();
            OnPropertyChanged();
        }
    }

    private void OnPalettePicked(PaletteChoice choice)
    {
        if (choice.IsLocked)
        {
            Open("supporter");
            return;
        }
        S.Palette = choice.Palette;
        S.Save();
        ThemeManager.Apply();
        foreach (var p in Palettes) p.Refresh();
    }

    private void Reset()
    {
        if (!Dialogs.Confirm("Use the default settings? Every setting goes back to how it was when Kodiak Cleaner was installed, and the Cleaner's ticks too. " +
                             "Nothing is deleted: your backups, reports, logs, Supporter code, scheduled cleanings, Cleaner history and Your Own Folders stay.")) return;
        bool hadSkipUac = S.SkipUac, hadAdminAtSignIn = S.StartAsAdminAtSignIn;
        var wasSkipUac = hadSkipUac || hadAdminAtSignIn;
        Settings.Reset();
        TaskManagerTools.UpdateListening(); // the CPU readout by the clock is off again and remembered programs are forgotten
        if (wasSkipUac && Elevation.IsAdministrator)
        {
            try { Integration.SetSkipUac(false); } catch (InvalidOperationException) { }
        }
        else if (wasSkipUac)
        {
            // can't remove the task without admin rights; keep the settings truthful
            S.SkipUac = hadSkipUac;
            S.StartAsAdminAtSignIn = hadAdminAtSignIn;
            S.Save();
        }
        Integration.SyncAll();
        Supporter.Refresh();
        Donation.SupporterTurnsPromptOff(); // the reminder comes back with the count at 0, but never for Supporters
        ThemeManager.Apply();
        Motion.Instance.Refresh();
        DangerCues.Instance.Refresh();
        TextScale.Refresh();
        AppSizeChanged?.Invoke();
        MainViewModel.NotifySidebarSettingsChanged(); // the sidebar's width, lock and collapse follow the reset
        SortSections();
        BuildChoices();
        LoadOwnFolders();
        LoadGameLists();
        _cleanerOptionsChanged();
        OnPropertyChanged(string.Empty);
    }
}

/// <summary>One Open To choice: a page key (or "last") and its name.</summary>
public sealed record OpenToOption(string Key, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One choice in the Settings sidebar's Sort By dropdown.</summary>
public sealed record SectionSortOption(bool AToZ, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One choice in Settings > Updates' Scheduled Update Check: how often.</summary>
public sealed record ScheduledEveryOption(UpdateTaskEvery Every, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One choice in Settings > Updates' Scheduled Update Check: at what hour.</summary>
public sealed record ScheduledHourOption(int Hour, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One choice in Settings > Updates' Check for Updates dropdown.</summary>
public sealed record UpdateIntervalOption(UpdateInterval Interval, string Label)
{
    // The themed ComboBox shows the chosen item's text, not DisplayMemberPath.
    public override string ToString() => Label;
}

/// <summary>One tool on Settings › Tools: on shows it in the sidebar, off hides it (Ted, 0.9.1 Beta).</summary>
public sealed class ToolChoice : ObservableObject
{
    public ToolChoice(string key, string title, string glyph, string badge)
    {
        Key = key;
        Title = title;
        Glyph = glyph;
        Badge = badge;
    }

    public string Key { get; }
    public string Title { get; }
    public string Glyph { get; }
    public string Badge { get; }
    public bool HasBadge => Badge.Length > 0;
    public string SwitchName => $"Show {Title} in the Sidebar";

    private bool _isShown = true;
    public bool IsShown
    {
        get => _isShown;
        set
        {
            if (!Set(ref _isShown, value)) return;
            MainViewModel.SetToolHidden(Key, !value);
        }
    }

    /// <summary>Follows the saved setting without saving it again.</summary>
    public void Refresh(bool shown)
    {
        if (_isShown == shown) return;
        _isShown = shown;
        OnPropertyChanged(nameof(IsShown));
    }
}

/// <summary>What the Check for Updates button is doing (Views/UpdateButton).</summary>
public enum UpdatePhase { Idle, Checking, Downloading, Ready, Current }
