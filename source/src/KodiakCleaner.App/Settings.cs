using System.IO;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>Light, Medium or Dark: Match Device (default), Light, Medium or Dark. Medium (Ted, 2026-12-19, first called Dusk) is the
/// in-between mode: mid-tone colors, light text. Night Light is a separate filter over any of them.</summary>
public enum AppTheme
{
    System,
    Light,
    Dark,
    Medium,
}

/// <summary>Color scheme. Honey is the default and free; Classic, Glacier and Lagoon are Supporter themes.</summary>
public enum Palette
{
    Honey,
    /// <summary>Neutral greys and blue, close to the first versions. Free.</summary>
    Classic,
    Glacier,
    Lagoon,
}

/// <summary>
/// All preferences, stored in KodiakCleaner.ini next to KodiakCleaner.exe. The MSI grants normal users write access to
/// that one file, so the program files themselves stay protected. The Microsoft Store copy can't write beside its exe, so it
/// keeps the file in its package's LocalState folder (<see cref="InstallKinds.SettingsFolder"/>). Backups and logs live in <see cref="Data"/>.
/// </summary>
public sealed class Settings
{
    public static Settings Current { get; private set; } = new();

    public static string Folder => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
    public static string FilePath => Path.Combine(InstallKinds.SettingsFolder(Integration.Kind, Folder,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Integration.PackageFamilyName), "KodiakCleaner.ini");

    /// <summary>A whole copy of the last save, for when the PC lost power mid-save (<see cref="SettingsFile.LooksCutOff"/>).</summary>
    public static string LastGoodPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Kodiak Cleaner", "KodiakCleaner.ini.last");

    /// <summary>True when the settings file was found cut off at start and the last good copy was used.</summary>
    public static bool Recovered { get; private set; }

    /// <summary>
    /// Backups and logs: Documents\Kodiak Cleaner for an installed copy (AppData\Local\Kodiak Cleaner if Documents can't be
    /// written), the folder beside KodiakCleaner.exe for a portable copy (Ted, 0.8.36).
    /// </summary>
    public static DataFolders Data { get; private set; } = new(Folder);

    /// <summary>Picks <see cref="Data"/>, creates its folders and moves backups from the old single Backups folder into them.</summary>
    public static void PrepareDataFolders()
    {
        Data = PickDataFolders();
        ActivityLog.Folder = Data.Logs;
        ActivityLog.Enabled = Current.KeepActivityLog;
        foreach (var dir in Data.All)
        {
            try { Directory.CreateDirectory(dir); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        int moved = 0;
        if (Integration.IsStore) return; // nothing was ever saved in the Store copy's read-only folder
        try { moved = Data.MoveFromOldLayout(Path.Combine(Folder, "Backups")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (moved > 0) ActivityLog.Write("Backups", $"Moved {moved} backup file(s) from {Path.Combine(Folder, "Backups")} to {Data.Backups}");
    }

    private static DataFolders PickDataFolders()
    {
        // Moved by the person (Settings › Backups › Where They're Kept › Change, Ted 2026-12-19): used while it can be written.
        if (Current.DataFolder.Length > 0 && CanWrite(Current.DataFolder)) return new DataFolders(Current.DataFolder);
        if (!InstallKinds.UsesDocuments(Integration.Kind)) return new DataFolders(Folder);
        foreach (var place in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.LocalApplicationData })
        {
            var root = Environment.GetFolderPath(place);
            if (root.Length == 0) continue;
            var data = DataFolders.Installed(root);
            try
            {
                // Controlled folder access in Windows Security can block Documents; then AppData\Local is used.
                Directory.CreateDirectory(data.Root);
                var probe = Path.Combine(data.Root, Path.GetRandomFileName());
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return data;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return new DataFolders(Folder);
    }

    /// <summary>True when a test file can be made and deleted in <paramref name="folder"/> (made if missing).</summary>
    public static bool CanWrite(string folder)
    {
        try
        {
            if (!Path.IsPathFullyQualified(folder)) return false;
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, Path.GetRandomFileName());
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; }
    }

    /// <summary>The usual place, as if Where They're Kept had never been changed.</summary>
    public static string DefaultDataRoot()
    {
        var saved = Current.DataFolder;
        try { Current.DataFolder = ""; return PickDataFolders().Root; }
        finally { Current.DataFolder = saved; }
    }

    /// <summary>Set when KodiakCleaner.ini could not be written; the Settings page shows a warning.</summary>
    public static string? SaveError { get; private set; }

    // [General]
    public bool CleanOnStartup { get; set; }
    public bool RecycleBinMenu { get; set; }
    /// <summary>Shred with Kodiak Cleaner on Explorer's right-click menu for files and folders (File Shredder, off by default).</summary>
    public bool ShredMenu { get; set; }
    /// <summary>File Shredder's passes: OnePass (default), Dod3 or Dod7.</summary>
    public string ShredLevel { get; set; } = "OnePass";
    /// <summary>Run Kodiak Cleaner from the Command Line (Ted, 0.9.23): Kodiak Cleaner's folder on this person's PATH. Off by default.</summary>
    public bool CommandLine { get; set; }
    /// <summary>The folder Kodiak Cleaner put on PATH, so off (or a moved copy) removes exactly that entry.</summary>
    public string? CommandLinePathEntry { get; set; }
    public bool ShowWhatsNewAfterUpdate { get; set; } = true;
    /// <summary>Pop up when new startup programs appear, with Keep, Disable or Delete for each (Ted, 0.8.53).</summary>
    public bool NotifyNewStartup { get; set; } = true;
    /// <summary>Guard My Choices (Ted, 2026-12-20): one switch for every guard; <see cref="GuardsOff"/> are the ones turned off in Advanced.</summary>
    public bool GuardMyChoices { get; set; } = true;
    public HashSet<KodiakCleaner.Core.Guards.GuardKind> GuardsOff { get; set; } = new();
    public bool GuardOn(KodiakCleaner.Core.Guards.GuardKind kind) => GuardMyChoices && !GuardsOff.Contains(kind);
    /// <summary>Kodiak Lock (Ted, 2026-12-20): Lock Risky Tools, the PIN's salted hash (never the PIN), the locked tools and Lock Again After.</summary>
    public bool LockOn { get; set; }
    public string? LockHash { get; set; }
    public List<string> LockTools { get; set; } = KodiakCleaner.Core.Guards.KodiakLock.DefaultTools.ToList();
    public int LockRelock { get; set; } = KodiakCleaner.Core.Guards.KodiakLock.DefaultRelock;
    /// <summary>Unlock with Windows Hello (on by default; only offered when Windows Hello is set up).</summary>
    public bool LockUseHello { get; set; } = true;
    /// <summary>The Time Guide line at the bottom of each tool page (Ted, 2026-12-09).</summary>
    public bool ShowTimeGuide { get; set; } = true;
    /// <summary>Settings › General › Running Tasks (Ted, 2026-12-16): closing during a task asks Pause and Resume Later, Cancel
    /// Task and Close or Keep Running. Off uses <see cref="CloseTaskChoice"/> without asking.</summary>
    public bool AskBeforeClosingTask { get; set; } = true;
    /// <summary>What closing during a task does while Ask Before Closing During a Task is off: Pause (default) or Cancel.</summary>
    public KodiakCleaner.Core.Util.CloseChoice CloseTaskChoice { get; set; } = KodiakCleaner.Core.Util.CloseChoice.Pause;
    /// <summary>Days a paused task is kept before it's forgotten (0 = until resumed).</summary>
    public int PausedTaskKeepDays { get; set; } = KodiakCleaner.Core.Util.PausedTasks.DefaultKeepDays;
    /// <summary>Paused tasks start again as soon as the window opens, without asking.</summary>
    public bool ResumePausedRightAway { get; set; }
    /// <summary>
    /// Settings › General › Notifications (Ted, 2026-12-10): how long a notice in the window stays (seconds, 0 = until closed) and
    /// which kinds Kodiak Cleaner shows by itself.
    /// </summary>
    public int NoticeSeconds { get; set; } = KodiakCleaner.Core.Util.Notices.DefaultSeconds;
    /// <summary>Show Notifications (Ted, 2026-12-14): off, Kodiak Cleaner shows nothing by itself.</summary>
    public bool NoticesOn { get; set; } = true;
    /// <summary>The kinds of notification turned off one by one (Ted, 2026-12-14), e.g. Updates.</summary>
    public IReadOnlySet<KodiakCleaner.Core.Util.NoticeTopic> NoticesOff { get; set; } = new HashSet<KodiakCleaner.Core.Util.NoticeTopic>();
    /// <summary>The Notifications pop-up's Advanced section (How Long Notices Stay) was left open.</summary>
    public bool NoticesAdvanced { get; set; }
    /// <summary>The "still running here" reminder by the clock has been shown once; it never shows again (Ted, 2026-12-18).</summary>
    public bool TrayReminderShown { get; set; }
    /// <summary>Clear Notices When the Window Closes or Minimizes (Ted, 2026-12-11), on by default ("disappears when minimized to the tray").</summary>
    public bool NoticeClearWhenAway { get; set; } = true;
    /// <summary>Keep Warnings Until I Close Them (Ted, 2026-12-11), off by default.</summary>
    public bool NoticeKeepWarnings { get; set; }
    /// <summary>The notice bar's notice while Never Hide Them is chosen, so it shows again after a restart ("" = none).</summary>
    public string NoticeKept { get; set; } = "";
    public string NoticeKeptKind { get; set; } = "Info";
    public KodiakCleaner.Core.Util.NoticeChoices Notices => new(NoticeSeconds, NoticesOn, NoticesOff, NoticeClearWhenAway, NoticeKeepWarnings);
    /// <summary>Low Space Alert (0.9.43): warn when a fixed drive has less free space than this many GB; 0 = off.</summary>
    public int LowSpaceAlertGb { get; set; } = KodiakCleaner.Core.Util.LowSpace.DefaultGb;
    /// <summary>The moving icon by the clock while cleaning without a window (Ted, 2026-12-03, the WorkingIcon class). Off is fully silent.</summary>
    public bool WorkingIcon { get; set; } = true;

    /// <summary>The live progress bar on the last line of the terminal during a command-line run (Ted, 2026-12-03). /bar and /nobar decide for one run.</summary>
    public bool TerminalBar { get; set; } = true;
    /// <summary>The detailed report each command-line cleaning, Clean Everything, registry run or /scan saves to Reports\Cleaning Reports
    /// (Ted, 2026-12-05), and since 0.9.36 each scheduled cleaning and /autoclean: Off (default), HTML, Log or Text. /report and /noreport decide for one run.</summary>
    public KodiakCleaner.Core.Util.DetailedReportFormat DetailedReport { get; set; } = KodiakCleaner.Core.Util.DetailedReportFormat.Off;
    /// <summary>Days cleaning reports, cleaning records and run logs are kept (Ted, 2026-12-05): 7, 14, 30, 60 or 90 (default; never longer).</summary>
    public int KeepReportsDays { get; set; } = KodiakCleaner.Core.Util.ReportRetention.Default;
    /// <summary>How many times the window has opened (command-line and scheduled runs don't count). Kept by Reset.</summary>
    public int LaunchCount { get; set; }
    /// <summary>The donation pop-up at startup (Ted, 0.8.55). It can only be turned off after <see cref="Donation.LaunchesBeforeOptOut"/> launches.</summary>
    public bool ShowDonationPrompt { get; set; } = true;
    public string? LastSeenVersion { get; set; }
    /// <summary>Whether the Tools group in the sidebar is open. Open by default since 0.8.11 (Ted), saved under a new key
    /// so copies that saved the old closed default open too.</summary>
    public bool ToolsExpanded { get; set; } = true;

    /// <summary>Settings › Tools › Keep Less-Used Tools Under More Tools (audit 2026-12-24, <c>[Layout] ShortSidebar</c>).</summary>
    public bool ShortSidebar { get; set; } = true;

    /// <summary>More Tools folded open in the sidebar (<c>[Layout] MoreToolsOpen</c>), folded at first.</summary>
    public bool MoreToolsExpanded { get; set; }
    /// <summary>Sidebar: default width 310; the paperclip locks it there, unlocked it can be dragged (0.8.11).</summary>
    public const int DefaultSidebarWidth = 310, MinSidebarWidth = 240, MaxSidebarWidth = 480;
    public int SidebarWidth { get; set; } = DefaultSidebarWidth;
    public bool SidebarLocked { get; set; } = true;
    public bool SidebarCollapsed { get; set; }
    /// <summary>
    /// Where the page dividers were dragged to (Ted, 0.8.99): "startup=420|260;duplicates=310|900", each the two areas' sizes.
    /// Empty until a divider is moved; Reset to Default empties it.
    /// </summary>
    public string PaneSizes { get; set; } = "";
    /// <summary>Where and how big the main window was when it was last closed (<c>[Layout] Window</c>, screen pixels,
    /// <see cref="KodiakCleaner.Core.Util.WindowSize.Placement"/>). Empty until the first close: the window then opens at the
    /// comfortable size, or maximized on a screen too small for it (Ted, 2026-11-28).</summary>
    public string WindowPlacement { get; set; } = "";
    /// <summary>Settings › General › Window › Snap to Screen Edges (Ted, 2026-12-11; <c>[Layout] SnapToEdges</c>, default on): the window's
    /// edges snap to its screen's edges while it is dragged or resized and are held there (<see cref="KodiakCleaner.Core.Util.WindowSnap"/>).</summary>
    public bool SnapToEdges { get; set; } = true;
    /// <summary>How close an edge must come before it snaps, in pixels at 100% (<c>[Layout] SnapDistance</c>, 6, 12 or 24).</summary>
    public int SnapDistance { get; set; } = KodiakCleaner.Core.Util.WindowSnap.DefaultDistance;
    /// <summary>How hard it is to push the window onto another screen (<c>[Layout] SnapHold</c>: Easy, Firm, Locked).</summary>
    public KodiakCleaner.Core.Util.SnapHold SnapHold { get; set; } = KodiakCleaner.Core.Util.SnapHold.Firm;
    /// <summary>Off: the sidebar always keeps the default width and the paperclip is hidden (Settings › General, 0.8.12).</summary>
    public bool SidebarAdjustable { get; set; } = true;
    /// <summary>Tools sit under five headings (Discs and Images, Drives, ...) instead of one A to Z list (clarity review, 2026-12-06).</summary>
    public bool GroupTools { get; set; } = true;

    /// <summary>Settings search sections (Ted, 2026-12-09; <c>[Settings Search]</c>, Settings › General › Settings Search): Recent,
    /// Most Changed and Similar Settings can each be turned off (Similar off = exact words only).</summary>
    public bool SearchShowRecent { get; set; } = true;
    public bool SearchShowMostChanged { get; set; } = true;
    public bool SearchShowSimilar { get; set; } = true;
    /// <summary>Settings opened from the search, newest first ("page|title;..."), and how often each setting was changed.</summary>
    public string SearchRecent { get; set; } = "";
    public string SearchChanged { get; set; } = "";
    /// <summary>Off hides the paperclip button; the sidebar keeps whatever width and lock it had.</summary>
    public bool ShowSidebarLock { get; set; } = true;
    /// <summary>Sidebar Favorites (Ted, 2026-10-23): page keys in the order they show; null until changed, which means
    /// <see cref="KodiakCleaner.Core.Util.SidebarFavorites.Default"/>. Reset to Default puts the default back.</summary>
    public List<string>? Favorites { get; set; }
    /// <summary>Settings › General › Favorites Order: A to Z instead of the order set by dragging or Move Up and Move Down.</summary>
    public bool FavoritesAToZ { get; set; }
    /// <summary>Tools in the order set by dragging (Ted, 2026-10-23); null until changed, which means A to Z. Reset Tools Order clears it (and puts Favorites back to the default).</summary>
    public List<string>? ToolsOrder { get; set; }
    /// <summary>Tools turned off in Settings › Tools (Ted, 0.9.1 Beta; <c>[Layout] HiddenTools</c>): left out of Favorites and Tools in the
    /// sidebar and the jump list, but kept in <see cref="Favorites"/> and <see cref="ToolsOrder"/> so turning one back on puts it
    /// where it was. Empty shows every tool; Reset to Default empties it.</summary>
    public List<string> HiddenTools { get; set; } = new();

    /// <summary>Settings › Tools › Show Power Tools off (audit 2026-12-24, <c>[Layout] HidePowerTools</c>): also hides Programs' Product Code column.</summary>
    public bool HidePowerTools { get; set; }
    /// <summary>Settings › General › Open Tools In (one-click audit, Ted 2026-12-06; <c>[Layout] OpenToolsIn</c>).</summary>
    public KodiakCleaner.Core.Util.OpenToolsIn OpenToolsIn { get; set; } = KodiakCleaner.Core.Util.OpenToolsIn.LastUsed;
    /// <summary>Settings › General › Open To (Ted, 2026-12-09; <c>[Layout] OpenTo</c>): the page shown at start and on every return
    /// from the tray, or <see cref="KodiakCleaner.Core.Util.OpenToPage.LastPage"/>. Normalized against the page keys by MainViewModel.</summary>
    public string OpenTo { get; set; } = KodiakCleaner.Core.Util.OpenToPage.Default;
    /// <summary>The page last opened, for Open To's Last Page Used (<c>[Layout] LastPage</c>; written only while that's chosen).</summary>
    public string LastPage { get; set; } = "";
    /// <summary>Settings › General › Show Running Tasks First (Ted, 2026-12-09; <c>[Layout] ShowRunningTasks</c>, default on).</summary>
    public bool ShowRunningTasksFirst { get; set; } = true;
    /// <summary>Settings › Tools › Ready Tools › Optimized Mode (Ted, 2026-12-10; <c>[Performance] OptimizedMode</c>, off by default):
    /// every tool is got ready at start and kept ready. See Core <see cref="KodiakCleaner.Core.Util.ReadyTools"/>.</summary>
    public bool OptimizedMode { get; set; }
    /// <summary>Ready the Tools You Use Most (<c>[Performance] ReadyAhead</c>, default on): the likely tools are got ready after start.</summary>
    public bool ReadyAhead { get; set; } = true;
    /// <summary>Optimized Mode's Read the Lists Again, in minutes; 0 = only at start (<c>[Performance] RefreshMinutes</c>).</summary>
    public int ReadyRefreshMinutes { get; set; } = KodiakCleaner.Core.Util.ReadyTools.DefaultRefresh;
    /// <summary>Unused Tools Give Back Memory, in minutes; 0 = never (<c>[Performance] FreeAfterMinutes</c>, default 30).</summary>
    public int ReadyFreeAfterMinutes { get; set; } = KodiakCleaner.Core.Util.ReadyTools.DefaultFreeAfter;
    /// <summary>How often each page is opened, older visits counting less (<c>[Layout] PageUses</c>), for Ready Tools' guess.</summary>
    public Dictionary<string, double> PageUses { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The view each tool with a Simple and Advanced switch was last left in (<c>[Layout] ToolViews</c>; true = Simple).</summary>
    public Dictionary<string, bool> ToolViews { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Windows Update Repair's ticked steps (Ted, 2026-12-16; <c>[Windows Update Repair] Steps</c>), run by its main button. Empty: the recommended ones.</summary>
    public List<string> UpdateRepairSteps { get; set; } = new();
    /// <summary>Network Repair's ticked steps, the same way (<c>[Network Repair] Steps</c>).</summary>
    public List<string> NetworkRepairSteps { get; set; } = new();
    /// <summary>Cookies to Keep (0.9.43, <c>[Cleaning] CookiesToKeep</c>): sites whose cookies the Cleaner leaves alone.</summary>
    public List<string> CookiesToKeep { get; set; } = new();
    /// <summary>Your Own Folders (Ted, 2026-12-19; <c>[Cleaning] AlsoClean</c>): folders added to the Cleaner, each its own item. Kept by Reset.</summary>
    public List<KodiakCleaner.Core.Cleaning.OwnFolder> AlsoClean { get; set; } = new();
    /// <summary>Never Clean (<c>[Cleaning] NeverClean</c>): folders the Cleaner never deletes anything in. Kept by Reset, since it protects files.</summary>
    public List<string> NeverClean { get; set; } = new();
    /// <summary>Skip Programs That Are Open (Ted, 2026-12-19, as Linux and Mac; <c>[Cleaning] SkipOpenPrograms</c>, on by default): off cleans a
    /// program's files while it runs. Browser edits always wait for the browser to close.</summary>
    public bool SkipOpenPrograms { get; set; } = true;

    /// <summary>Game Mode (Ted, 2026-12-20, from Kodiak Snap; <c>[Game Mode]</c>): while a game or another full-screen program is in
    /// front, pop-ups wait and scheduled runs wait until it ends. On by default. See <see cref="GameModeWatch"/>.</summary>
    public bool GameMode { get; set; } = true;
    /// <summary>Full-Screen Programs Count as Games (on): anything covering its whole screen, videos included.</summary>
    public bool GameModeFullScreen { get; set; } = true;
    /// <summary>Games Installed by Game Stores (on): programs in Steam, Epic, GOG, Xbox, Ubisoft, EA, Riot, Battle.net, Amazon and itch folders.</summary>
    public bool GameModeStores { get; set; } = true;
    /// <summary>Always Count as Games: program file names (* for any letters). Kept by Reset, like Your Own Folders.</summary>
    public List<string> GameModeAlways { get; set; } = new();
    /// <summary>Never Count as Games: program file names that never turn Game Mode on. Kept by Reset.</summary>
    public List<string> GameModeNever { get; set; } = new();
    /// <summary>Keep Recent Files For (Ted, 2026-12-19; <c>[Advanced] KeepRecentDays</c>): 1 (default), 7 or 30 days, for both Keep Recent switches.</summary>
    public int KeepRecentDays { get; set; } = KodiakCleaner.Core.Util.RecentFiles.DefaultDays;
    /// <summary>Keep Backups For (Ted, 2026-12-19; <c>[General] KeepBackupsDays</c>): 0 = forever (default), 30, 90 or 365 days.</summary>
    public int KeepBackupsDays { get; set; }
    /// <summary>Where backups, logs and reports go when the person moved them (<c>[General] DataFolder</c>; "" = the usual place).</summary>
    public string DataFolder { get; set; } = "";
    /// <summary>Remember How Lists Are Sorted (Ted, 2026-12-19; <c>[Layout] RememberSorts</c>, on by default) and each table's last sort
    /// (<c>[Layout] Sorts</c>, "programs=Name:A;services=Status:D").</summary>
    public bool RememberSorts { get; set; } = true;
    public Dictionary<string, string> Sorts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Each tool's last choices (Ted, 2026-12-19; <c>[Tool Choices]</c> "duplicates.minsize=1"): Duplicate Finder, Large Files,
    /// Crash and Wake, Services, Hash Checker and Task Manager pick up where they were left. Reset to Default empties it.</summary>
    public Dictionary<string, string> ToolChoices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string? Choice(string key) => ToolChoices.TryGetValue(key, out var v) ? v : null;
    public bool Choice(string key, bool fallback) => Choice(key) switch { "1" => true, "0" => false, _ => fallback };
    public int Choice(string key, int fallback) => int.TryParse(Choice(key), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : fallback;
    /// <summary>Remembers a tool choice and saves (nothing written when it didn't change).</summary>
    public void SetChoice(string key, string value)
    {
        if (Choice(key) == value) return;
        ToolChoices[key] = value;
        Save();
    }
    public void SetChoice(string key, bool value) => SetChoice(key, value ? "1" : "0");
    public void SetChoice(string key, int value) => SetChoice(key, value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    /// <summary>Program Updates (0.9.43, <c>[Programs] UpdatesAllowed</c>): winget checks online, so off until the page's Turn On.</summary>
    public bool ProgramUpdatesAllowed { get; set; }
    /// <summary>Built-In Apps (0.9.43, <c>[Built-In Apps] Removed</c>): apps removed there, newest first, for Get It Again.</summary>
    public List<RemovedApp> RemovedApps { get; set; } = new();
    /// <summary>Settings' Sort By dropdown: A to Z instead of the Default order (General, then the most used).</summary>
    public bool SettingsAToZ { get; set; }
    public bool ShowBetaNotice { get; set; } = true;

    // [Appearance]
    public AppTheme Theme { get; set; } = AppTheme.System;
    /// <summary>Night Light (Ted, 2026-12-19): a blue-light filter over Light, Medium or Dark, keeping the color scheme. Core NightLight.</summary>
    public bool NightLight { get; set; }
    /// <summary>1 Gentle, 2 Warm (default), 3 Warmest.</summary>
    public int NightLightWarmth { get; set; } = KodiakCleaner.Core.Appearance.NightLight.DefaultLevel;
    /// <summary>Only between <see cref="NightLightFrom"/> and <see cref="NightLightTo"/> (hours, 0-23), when on.</summary>
    public bool NightLightOnlyAtNight { get; set; }
    public int NightLightFrom { get; set; } = KodiakCleaner.Core.Appearance.NightLight.DefaultFromHour;
    public int NightLightTo { get; set; } = KodiakCleaner.Core.Appearance.NightLight.DefaultToHour;
    public Palette Palette { get; set; } = Palette.Honey;
    /// <summary>Window Style (Ted, 2026-12-19, from Kodiak Snap): Solid (default), Gradient, or for Supporters on Windows 11 Glass,
    /// Gradient Glass and Liquid Glass. [Appearance] WindowStyle. See Core <see cref="KodiakCleaner.Core.Appearance.WindowLooks"/>.</summary>
    public KodiakCleaner.Core.Appearance.WindowLook WindowLook { get; set; } = KodiakCleaner.Core.Appearance.WindowLook.Solid;
    /// <summary>Which Windows backdrop the glass styles show: Mica (default) or Acrylic. [Appearance] GlassBackdrop.</summary>
    public KodiakCleaner.Core.Appearance.GlassBackdrop GlassBackdrop { get; set; } = KodiakCleaner.Core.Appearance.GlassBackdrop.Mica;
    /// <summary>Optional accent color name (Windows, Blue, ...); "" keeps the color scheme's own accent.</summary>
    /// <summary>Logo dance and moving busy bars; off stops every animation (Ted, 0.8.10).</summary>
    public bool Animations { get; set; } = true;
    /// <summary>Animation Speed (Ted, 2026-12-20, from Kodiak Snap; <c>[Appearance] AnimationSpeed</c>): Fast, Medium (default) or Slow.</summary>
    public string AnimationSpeed { get; set; } = KodiakCleaner.Core.Appearance.AnimationSpeed.Medium;
    /// <summary>Follow Windows Animation Effects (<c>[Appearance] FollowWindowsAnimations</c>, on): off plays animations even when Windows' are off.</summary>
    public bool FollowWindowsAnimations { get; set; } = true;
    /// <summary>Rainbow Progress (Ted, 2026-11-28): the glowing border and fill on Archives and Discs progress cards.</summary>
    public bool RainbowProgress { get; set; } = true;
    /// <summary>Strong Danger Warnings (Ted, 2026-12-06): red buttons, hazard stripes and red frames on risky cleaning actions.
    /// On by default since 0.9.52 (Ted, 2026-12-07); see <see cref="DangerOnSince"/>.</summary>
    public bool StrongDangerCues { get; set; } = true;

    /// <summary>
    /// The version that turned Strong Danger Warnings on by default. Anyone who last ran an older version (where it was off by
    /// default and so saved as off) gets it turned on once; after that, the What's New check saves the new version and their
    /// own choice sticks.
    /// </summary>
    public static readonly Version DangerOnSince = new(0, 9, 52);
    public string Accent { get; set; } = "";
    /// <summary>Colors added with the + after the accent swatches, as #RRGGBB in the order added (Ted, 2026-12-20). [Appearance] CustomAccents.</summary>
    public List<string> CustomAccents { get; set; } = new();

    /// <summary>Liquid Glass Accent (Ted, 2026-12-20): buttons, switches, chips and card edges as clear, pearly glass in the accent color.
    /// [Appearance] LiquidAccent. Core <see cref="KodiakCleaner.Core.Appearance.LiquidAccent"/>.</summary>
    public bool LiquidAccent { get; set; }
    /// <summary>Text Size in percent (Ted, 2026-10-24): every window scaled by it, on top of Windows' display scaling. See <see cref="TextScale"/>.</summary>
    public int TextSize { get; set; } = KodiakCleaner.Core.Util.TextSize.Default;
    /// <summary>Settings › Appearance › Size (Ted, 2026-12-10): Compact, Medium (default) or Large, [Appearance] Size.</summary>
    public KodiakCleaner.Core.Util.AppSize AppSize { get; set; } = KodiakCleaner.Core.Util.AppSizes.Default;
    /// <summary>How the Archives and Discs toolbar fits a narrow window (Ted, 2026-11-27). See <see cref="Views.GroupToolbar"/>.</summary>
    public KodiakCleaner.Core.Util.ToolbarLayout ArchivesToolbar { get; set; } = KodiakCleaner.Core.Util.ToolbarLayouts.Default;

    // [Cleaner]
    public List<string>? CheckedTargets { get; set; }
    /// <summary>Clean Everything's own ticks ([Deep Cleaning] Items, Ted 0.9.23; "registry" = Fix the Registry). Null = the recommended list.</summary>
    public List<string>? DeepCleaningItems { get; set; }
    /// <summary>Extensions Kodiak Cleaner asked a browser to remove ("Browser|id"), until the browser has done it (0.8.65).</summary>
    public List<string> RemovedExtensions { get; set; } = new();
    public bool ConfirmBeforeCleaning { get; set; } = true;
    /// <summary>Big Cleaning Safeguard (Ted, 2026-12-06): a cleaning bigger than this many GB, or much more than usual, is big; 0 is off.</summary>
    public int BigCleaningGb { get; set; } = KodiakCleaner.Core.Util.BigCleaning.DefaultSizeGb;
    /// <summary>What happens to a big cleaning: ask first, back the files up first, or don't clean.</summary>
    public KodiakCleaner.Core.Util.BigCleaningAction BigCleaningAction { get; set; } = KodiakCleaner.Core.Util.BigCleaningAction.Ask;
    /// <summary>How the Cleaner list is ordered (0.8.21).</summary>
    public CleanSort CleanerSort { get; set; } = CleanSort.Default;
    /// <summary>When each item was last cleaned and how much it freed ([Cleaner History]).</summary>
    public CleanerHistory History { get; set; } = new();
    /// <summary>Tools That Are Due (Ted, 2026-12-06): which tools are watched, the pop-up, Run Them Automatically, and when each
    /// last ran ([Due Tools] and [Tool Runs]).</summary>
    public KodiakCleaner.Core.Tools.DueToolSettings DueTools { get; set; } = new();
    /// <summary>Usage counts (Ted, 2026-12-11, [Usage]): pages opened, tools run, days used. Never sent on their own, only inside a
    /// Usage Report the person reads and sends; Clear Usage Counts in that window resets them.</summary>
    public KodiakCleaner.Core.About.UsageCounts Usage { get; set; } = new();
    /// <summary>Scheduled cleanings ([Schedule id] sections), started by Windows Task Scheduler.</summary>
    public List<CleaningSchedule> Schedules { get; set; } = new();

    // [Updates]
    /// <summary>Check for updates on the schedule below and say when one is available (Ted, 0.8.51: checking alone never installs).</summary>
    public bool AutoUpdate { get; set; }
    /// <summary>Also download a found update and install it when Kodiak Cleaner closes (Ted, 0.8.51). Only used while AutoUpdate is on.</summary>
    public bool AutoInstall { get; set; }
    /// <summary>
    /// Install Right Away When Running as Administrator (Ted, 2026-12-14; off by default): a copy running as administrator installs a
    /// downloaded update without waiting for it to close (Core QuietInstall decides when). Only used while AutoInstall is on.
    /// </summary>
    public bool InstallWhenAdmin { get; set; }
    /// <summary>The version an on-its-own install went to; the next start shows a tray notice when that's this version, then clears it.</summary>
    public string? QuietUpdateTo { get; set; }
    /// <summary>The one-time notice that updates installing themselves became a Supporter perk (Ted, 2026-12-25) was shown.</summary>
    public bool PerkNoticeShown { get; set; }
    /// <summary>How often automatic updates check (Ted, 0.8.44); On Startup was the only behavior in 0.8.43.</summary>
    public KodiakCleaner.Core.Updates.UpdateInterval UpdateInterval { get; set; } = KodiakCleaner.Core.Updates.UpdateInterval.OnStartup;
    public DateTime? LastUpdateCheckUtc { get; set; }
    /// <summary>
    /// Scheduled Update Check (Ted, 2026-12-01, off by default): a Windows task starts Kodiak Cleaner with no window on a schedule
    /// to check for updates (and note changes for Update History). ScheduledInstall also downloads and installs a found update
    /// then; otherwise a notice comes up in the system tray.
    /// </summary>
    public bool ScheduledUpdateCheck { get; set; }
    public KodiakCleaner.Core.Updates.UpdateTaskEvery ScheduledUpdateEvery { get; set; } = KodiakCleaner.Core.Updates.UpdateTaskEvery.Week;
    public int ScheduledUpdateHour { get; set; } = KodiakCleaner.Core.Updates.UpdateTaskSchedule.DefaultHour;
    public bool ScheduledUpdateInstall { get; set; }
    /// <summary>The task's first run, for "Next check" (local time).</summary>
    public DateTime? ScheduledUpdateStart { get; set; }
    /// <summary>The exe the task starts, so a moved portable copy points it at itself again.</summary>
    public string? ScheduledUpdateTaskFor { get; set; }

    // [Drive Health] (Ted, 2026-12-06): the scheduled quick and deep scans (Windows tasks, off by default).
    public bool DriveScanQuick { get; set; }
    public KodiakCleaner.Core.Updates.UpdateTaskEvery DriveScanQuickEvery { get; set; } = KodiakCleaner.Core.Updates.UpdateTaskEvery.Day;
    public int DriveScanQuickHour { get; set; } = KodiakCleaner.Core.Updates.UpdateTaskSchedule.DefaultHour;
    /// <summary>The quick scan's task was made with administrator rights (only an administrator can remake it).</summary>
    public bool DriveScanAsAdmin { get; set; }
    public string? DriveScanQuickTaskFor { get; set; }
    public bool DriveScanDeep { get; set; }
    public KodiakCleaner.Core.Updates.UpdateTaskEvery DriveScanDeepEvery { get; set; } = KodiakCleaner.Core.Updates.UpdateTaskEvery.ThirtyDays;
    public int DriveScanDeepHour { get; set; } = 20;
    public KodiakCleaner.Core.Tools.DeepScanDrives DriveScanDeepDrives { get; set; } = KodiakCleaner.Core.Tools.DeepScanDrives.All;
    public string? DriveScanDeepTaskFor { get; set; }

    // [Move to a New PC] (Ted, 2026-12-17): what a kit holds, Save Kits To (a folder kits go straight into) and the automatic kit.
    public bool MoveKitPasswords { get; set; } = true;
    public bool MoveKitKey { get; set; } = true;
    public bool MoveKitKodiak { get; set; } = true;
    /// <summary>Save Kits To: kits go straight here with no Save As (empty: ask each time).</summary>
    public string? MoveKitFolder { get; set; }
    public int MoveKitKeep { get; set; } = KodiakCleaner.Core.Tools.MoveKit.DefaultKeep;
    /// <summary>Make a New Kit Automatically: a Windows task makes one in <see cref="MoveKitFolder"/> this often.</summary>
    public KodiakCleaner.Core.Tools.MoveKitEvery MoveKitEvery { get; set; }
    /// <summary>The exe the task starts, so a moved portable copy points it at itself again.</summary>
    public string? MoveKitTaskFor { get; set; }
    /// <summary>The exe Startup Guard's sign-in task starts, so a moved portable copy points it at itself again (Ted, 2026-12-18).</summary>
    public string? StartupGuardTaskFor { get; set; }
    /// <summary>The last kit made by Save Kits To or the automatic kit: "17 Dec 2026 14:00: Saved ..." or what went wrong.</summary>
    public string? MoveKitLast { get; set; }
    /// <summary>The last scheduled scan's result, shown under Scheduled Scans.</summary>
    public string DriveScanLast { get; set; } = "";

    // [System Information]
    /// <summary>The format Export Report saves in (Ted, 0.8.46): Text, HTML or CSV, remembered between runs.</summary>
    public KodiakCleaner.Core.Tools.ReportFormat ReportFormat { get; set; } = KodiakCleaner.Core.Tools.ReportFormat.Html;

    // [Duplicate Finder]
    /// <summary>Remove Selected moves duplicates to <see cref="DuplicatesMoveFolder"/> instead of the Recycle Bin (Ted, 2026-10-23).</summary>
    public bool DuplicatesMoveToFolder { get; set; }
    /// <summary>Where moved duplicates go; "" means the user folder's Kodiak Cleaner Duplicates.</summary>
    public string DuplicatesMoveFolder { get; set; } = "";

    // [Task Manager] (Ted, 2026-11-27)
    /// <summary>Remembered priorities and processor cores, put back when the program starts while Kodiak Cleaner is open.</summary>
    public List<KodiakCleaner.Core.Tools.TaskManager.ProcessRule> TaskManagerRules { get; set; } = new();
    /// <summary>Show CPU and Memory by the Clock: a second tray icon with the processor percentage (off by default).</summary>
    public bool TaskManagerTrayReadout { get; set; }
    /// <summary>The process list as a parent and child tree (default) or a flat list.</summary>
    public bool TaskManagerFlatList { get; set; }

    // [USB Writer]
    /// <summary>Names drives were made with, newest first (Ted, 2026-11-28), offered again in the Drive Name box.</summary>
    public List<string> UsbRecentNames { get; set; } = new();
    /// <summary>Ask to type FORMAT, with the drive's details, before USB Writer erases a drive (Ted, 2026-11-28; on by default).</summary>
    public bool UsbTypeFormat { get; set; } = true;

    // [Mass Rename]
    /// <summary>The rules from the last rename, so a pattern used before is ready again (Ted, 2026-10-12).</summary>
    public KodiakCleaner.Core.Tools.RenameRules MassRename { get; set; } = new();

    // [Advanced]
    public bool TempOlderThan24h { get; set; } = true;
    public bool RecycleBinOlderThan24h { get; set; }
    /// <summary>
    /// Off (the default): every registry fix is backed up first, no question asked. On: each fix asks first, with Back Up and Fix as
    /// the default, so a backup is never skipped without a prompt (Ted, 2026-12-24; replaces Ask Whether to Back Up, which was on).
    /// </summary>
    public bool AllowSkippingRegistryBackup { get; set; }

    /// <summary>Settings › Advanced › Background Work (audit 2026-12-24): every task and sign-in entry is off, each choice kept.</summary>
    public bool PauseBackground { get; set; }
    public bool MinimizeToTray { get; set; }
    public bool CloseToTray { get; set; }
    /// <summary>Clicking the Tray Icon (Ted, 2026-12-19): what a click on the icon does (minimize or close the open window, and so on).</summary>
    public KodiakCleaner.Core.Util.TrayClickDoes TrayClick { get; set; } = KodiakCleaner.Core.Util.TrayClickDoes.Minimize;
    /// <summary>Double-Clicking the Tray Icon (Ted, 2026-12-19): Same as One Click unless changed.</summary>
    public KodiakCleaner.Core.Util.TrayClickDoes TrayDoubleClick { get; set; } = KodiakCleaner.Core.Util.TrayClickDoes.SameAsClick;
    /// <summary>Always Show the Tray Icon (Ted, 2026-12-06; on by default): the icon by the clock stays the whole time Kodiak
    /// Cleaner runs, not only while it's hidden there.</summary>
    public bool AlwaysShowTrayIcon { get; set; } = true;
    public bool SkipUac { get; set; }
    public bool AlwaysAdmin { get; set; }
    public bool JumpList { get; set; } = true;
    /// <summary>Writes the monthly activity log in Logs (0.8.36).</summary>
    public bool KeepActivityLog { get; set; } = true;

    /// <summary>Start Kodiak Cleaner When Windows Starts (Ted, 2026-11-27, for Resource Watch): one HKCU Run entry, off by default.</summary>
    public bool StartWithWindows { get; set; }
    /// <summary>Safe Mode (Ted, 2026-12-20; <c>[Safe Mode] Always</c>): every start pauses the settings in Core <see cref="KodiakCleaner.Core.Util.SafeMode"/>. Off.</summary>
    public bool StartInSafeMode { get; set; }
    /// <summary>Turn On Safe Mode After Crashes (<c>[Safe Mode] AfterCrashes</c>, on): two starts in a row that closed while starting turn it on.</summary>
    public bool SafeModeAfterCrashes { get; set; } = true;
    /// <summary>Start as Administrator Without Asking (Ted, 2026-12-14): the sign-in start goes through the no-prompt task
    /// (<see cref="Integration.SyncNoPromptTask"/>), so Windows doesn't ask. Installed (MSI) copy only; off by default.</summary>
    public bool StartAsAdminAtSignIn { get; set; }
    /// <summary>How a start from that entry opens (Ted, 2026-11-28): hidden in the system tray, minimized on the taskbar or as a
    /// normal window. [General] StartAs; older settings had StartInTray (on = tray, off = minimized), read when StartAs is missing.</summary>
    public StartMode StartAs { get; set; } = StartMode.Tray;
    /// <summary>How every other start opens (Ted, 2026-12-01): a normal window (the default), minimized or in the system tray.
    /// [General] OpenAs. The --tray, --silent, --minimized and --window switches beat it for one start.</summary>
    public StartMode OpenAs { get; set; } = StartMode.Window;

    // [Resource Watch] (Ted, 2026-11-27): records only while Kodiak Cleaner is open or in the tray (Ted's choice), off until turned on.
    public bool ResourceWatch { get; set; }
    public int ResourceKeepDays { get; set; } = 30;
    public KodiakCleaner.Core.Tools.ResourceWatch.ResourceLimits ResourceLimits { get; set; } = KodiakCleaner.Core.Tools.ResourceWatch.ResourceLimits.Default;
    /// <summary>A Windows notification when a flagged program starts.</summary>
    public bool ResourceAlerts { get; set; } = true;
    /// <summary>Program ids marked Trusted: never flagged or alerted.</summary>
    public List<string> ResourceTrusted { get; set; } = new();
    /// <summary>Ask "Is This Normal?" when a program uses more than it usually does (Ted, 2026-12-07). On with Resource Watch.</summary>
    public bool ResourceUnusual { get; set; } = true;
    /// <summary>Levels marked "That's Normal", as "id:Metric=value" (see Core ResourceTrends.TrendAccepted).</summary>
    public List<string> ResourceNormal { get; set; } = new();
    /// <summary>When each program was last asked about, as "id=yyyy-MM-ddTHH:mm" (UTC): asked once a day at most.</summary>
    public List<string> ResourceAsked { get; set; } = new();
    /// <summary>Hidden Activity (Ted, 2026-12-09): check 2 minutes after start and every 6 hours while Resource Watch records.</summary>
    public bool HiddenActivityAuto { get; set; } = true;
    /// <summary>How far back new services are listed: 30, 60 or 90 days.</summary>
    public int HiddenActivityDays { get; set; } = 30;
    /// <summary>As administrator, listen to Windows' process-start events to catch programs that run for under 5 seconds.</summary>
    public bool HiddenActivityQuick { get; set; } = true;

    // [Update History] (Ted, 2026-12-01): two checks, each its own switch. While open: at start and hourly (on by default).
    // Daily: a Windows task at noon (off by default). ShowDefinitionUpdates: Microsoft Defender's several-a-day updates.
    public bool UpdateHistoryWhileOpen { get; set; } = true;
    public bool UpdateHistoryDaily { get; set; }
    /// <summary>The exe the daily task starts, so a moved or updated copy remakes it.</summary>
    public string? UpdateHistoryTaskFor { get; set; }
    public bool UpdateHistoryDefinitions { get; set; }
    /// <summary>
    /// Kodiak Cleaner's own version at the last start, and when (Ted, 2026-12-01). A start with another version records the
    /// update in SelfUpdate* until Update History has kept it; the activity log has the same starts, but it can be turned off.
    /// </summary>
    public string? SelfLastVersion { get; set; }
    public DateTime? SelfLastStart { get; set; }
    public string? SelfUpdateFrom { get; set; }
    public DateTime? SelfUpdateSince { get; set; }
    public DateTime? SelfUpdateWhen { get; set; }

    // [Supporter]
    public string SupporterCode { get; set; } = "";
    public bool ShowSupporterBadge { get; set; } = true;

    public TimeSpan? TempMinAge => TempOlderThan24h ? TimeSpan.FromDays(KeepRecentDays) : null;
    public TimeSpan? RecycleBinMinAge => RecycleBinOlderThan24h ? TimeSpan.FromDays(KeepRecentDays) : null;

    /// <summary>Hands Your Own Folders to Core, where the Cleaner reads them.</summary>
    private void ShareOwnFolders()
    {
        KodiakCleaner.Core.Cleaning.OwnFolders.AlsoClean = AlsoClean.ToList();
        KodiakCleaner.Core.Cleaning.OwnFolders.RunningAsAdmin = Elevation.IsAdministrator;
        KodiakCleaner.Core.Cleaning.OwnFolders.NeverClean = NeverClean.ToList();
    }

    /// <summary>
    /// Why the settings file couldn't be read at start (locked by another copy for several seconds, or not allowed), or null.
    /// While set, this copy runs on defaults but never saves over the file and never changes Windows registrations from them
    /// (<see cref="Integration.SyncAll"/>), so a bad read can't turn off the Recycle Bin menu or scheduled cleanings (Ted, 2026-12-05).
    /// </summary>
    public static string? LoadProblem { get; private set; }

    public static void Load()
    {
        var s = new Settings();
        var read = SettingsFile.Read(FilePath, lastGood: LastGoodPath);
        if (read.Ok) s.Read(IniFile.Parse(read.Text));
        LoadProblem = read.Ok ? null : read.Problem;
        Recovered = read.Recovered;
        Current = s;
    }

    /// <summary>
    /// Safe Mode (Ted, 2026-12-20): reads the settings file again with the settings Core <see cref="KodiakCleaner.Core.Util.SafeMode"/>
    /// lists paused, and returns what was paused. <paramref name="worked"/> is the copy from the last normal close (marks likely causes).
    /// </summary>
    public static List<KodiakCleaner.Core.Util.PausedSetting> LoadSafe(IniFile? worked)
    {
        var read = SettingsFile.Read(FilePath, lastGood: LastGoodPath);
        if (!read.Ok) return [];
        var ini = IniFile.Parse(read.Text);
        var paused = KodiakCleaner.Core.Util.SafeMode.Pause(ini, KodiakCleaner.Core.Util.SafeMode.WindowsItems, worked);
        var s = new Settings();
        s.Read(ini);
        Current = s;
        return paused;
    }

    /// <summary>Restore Settings (0.9.43) copied a backup over the settings file and restarts: nothing may write over it now.</summary>
    public static bool HoldSaves { get; set; }

    public void Save()
    {
        if (HoldSaves) return;
        if (LoadProblem is not null)
        {
            // Saving now would replace the person's real settings with the defaults this copy fell back to.
            SaveError = $"Settings weren't saved because {FilePath} couldn't be read when Kodiak Cleaner started ({LoadProblem}). " +
                        "Close every copy of Kodiak Cleaner and open it again.";
            return;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); // the Store copy's LocalState folder, normally there already
            // Locked while written, so a copy starting at the same moment never reads a half-written file (SettingsFile).
            SettingsFile.Write(FilePath, Write().Serialize(
                "Kodiak Cleaner settings. Edit with Kodiak Cleaner closed; unknown or invalid values fall back to defaults."), lastGood: LastGoodPath);
            SaveError = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SaveError = $"Settings can't be saved because {FilePath} is read-only ({e.Message}). " +
                        "Reinstall Kodiak Cleaner, or move the portable version to a folder you can write to.";
        }
    }

    /// <summary>
    /// Restores every preference to its default but keeps the update bookkeeping and the supporter code. The launch count starts
    /// again, so the donation reminder is back until 10 more starts (Ted, 0.8.60); Supporters still never see it.
    /// </summary>
    /// <summary>A local time as written in the settings file ("2026-12-01T17:15:00"), or "".</summary>
    private static string LocalText(DateTime? t) => t?.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) ?? "";

    private static DateTime? LocalTime(string? text) =>
        DateTime.TryParseExact(text, "yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var t) ? t : null;

    public static void Reset()
    {
        Current = new Settings
        {
            LastSeenVersion = Current.LastSeenVersion,
            LastUpdateCheckUtc = Current.LastUpdateCheckUtc,
            SupporterCode = Current.SupporterCode,
            // Kept: the schedules have Windows tasks that point at them, and the history is a record, not a preference.
            History = Current.History,
            Schedules = Current.Schedules,
            // Kept: it is another program's Windows setting, put back when Ctrl+Shift+Esc goes back to Windows.
            // Kept: Update History's daily check has a Windows task; it's turned off on its own page.
            UpdateHistoryDaily = Current.UpdateHistoryDaily,
            UpdateHistoryTaskFor = Current.UpdateHistoryTaskFor,
            // Kept: records of Kodiak Cleaner's own versions, not preferences.
            SelfLastVersion = Current.SelfLastVersion,
            SelfLastStart = Current.SelfLastStart,
            SelfUpdateFrom = Current.SelfUpdateFrom,
            SelfUpdateSince = Current.SelfUpdateSince,
            SelfUpdateWhen = Current.SelfUpdateWhen,
            // Kept: Scheduled Update Check has a Windows task; it's turned off under Settings > Updates.
            ScheduledUpdateCheck = Current.ScheduledUpdateCheck,
            ScheduledUpdateEvery = Current.ScheduledUpdateEvery,
            ScheduledUpdateHour = Current.ScheduledUpdateHour,
            ScheduledUpdateInstall = Current.ScheduledUpdateInstall,
            ScheduledUpdateStart = Current.ScheduledUpdateStart,
            ScheduledUpdateTaskFor = Current.ScheduledUpdateTaskFor,
            // Kept: Drive Health's scheduled scans have Windows tasks; they're turned off on the Drive Health page.
            DriveScanQuick = Current.DriveScanQuick,
            DriveScanQuickEvery = Current.DriveScanQuickEvery,
            DriveScanQuickHour = Current.DriveScanQuickHour,
            DriveScanAsAdmin = Current.DriveScanAsAdmin,
            DriveScanQuickTaskFor = Current.DriveScanQuickTaskFor,
            DriveScanDeep = Current.DriveScanDeep,
            DriveScanDeepEvery = Current.DriveScanDeepEvery,
            DriveScanDeepHour = Current.DriveScanDeepHour,
            DriveScanDeepDrives = Current.DriveScanDeepDrives,
            DriveScanDeepTaskFor = Current.DriveScanDeepTaskFor,
            // Kept: the automatic kit has a Windows task; it's turned off on the Move to a New PC page.
            MoveKitFolder = Current.MoveKitFolder,
            MoveKitEvery = Current.MoveKitEvery,
            MoveKitTaskFor = Current.MoveKitTaskFor,
            // Kept: Startup Guard's task belongs to the blocked list in Startup History, not to a setting.
            StartupGuardTaskFor = Current.StartupGuardTaskFor,
            MoveKitLast = Current.MoveKitLast,
            // Kept: Your Own Folders are the person's lists, and Never Clean protects files; Use Defaults never clears them.
            AlsoClean = Current.AlsoClean,
            NeverClean = Current.NeverClean,
            // Kept: Game Mode's two lists are the person's own, like Your Own Folders.
            GameModeAlways = Current.GameModeAlways,
            GameModeNever = Current.GameModeNever,
            // Kept: colors added with the + swatch are the person's own (the accent in use still goes back to the scheme's own).
            CustomAccents = Current.CustomAccents,
            // Kept: moving the folder back is its own button; Reset never moves files.
            DataFolder = Current.DataFolder,
            DriveScanLast = Current.DriveScanLast,
            // Kept: when each tool last ran is a record, not a preference; the choices go back to their defaults.
            DueTools = Current.DueTools.KeepRecords(),
            // Kept: usage counts are a record; Clear Usage Counts in Send Usage Report resets them.
            Usage = Current.Usage,
            // Kept: Kodiak Lock is turned off only with its PIN, so Use Defaults can't be used to get around it.
            LockOn = Current.LockOn,
            LockHash = Current.LockHash,
            LockTools = Current.LockTools,
            LockRelock = Current.LockRelock,
            LockUseHello = Current.LockUseHello,
        };
        Current.Save();
    }

    private void Read(IniFile ini)
    {
        CleanOnStartup = ini.GetBool("General", "CleanOnStartup", CleanOnStartup);
        RecycleBinMenu = ini.GetBool("General", "RecycleBinMenu", RecycleBinMenu);
        ShredMenu = ini.GetBool("File Shredder", "RightClickMenu", ShredMenu);
        ShredLevel = ini.GetString("File Shredder", "Passes", ShredLevel);
        CommandLine = ini.GetBool("General", "CommandLine", CommandLine);
        CommandLinePathEntry = ini.Get("General", "CommandLinePathEntry") is { Length: > 0 } entry ? entry : null;
        ShowWhatsNewAfterUpdate = ini.GetBool("General", "ShowWhatsNewAfterUpdate", ShowWhatsNewAfterUpdate);
        NotifyNewStartup = ini.GetBool("General", "NotifyNewStartup", NotifyNewStartup);
        GuardMyChoices = ini.GetBool("Guards", "On", GuardMyChoices);
        GuardsOff = KodiakCleaner.Core.Guards.ChoiceGuards.ReadOff(ini.Get("Guards", "Off"));
        LockHash = ini.Get("Kodiak Lock", "Hash") is { Length: > 0 } lockHash ? lockHash : null;
        LockOn = ini.GetBool("Kodiak Lock", "On", LockOn) && LockHash is not null;
        LockTools = KodiakCleaner.Core.Guards.KodiakLock.Read(ini.Get("Kodiak Lock", "Tools"));
        var relock = ini.GetInt("Kodiak Lock", "LockAgainAfter", LockRelock);
        LockRelock = KodiakCleaner.Core.Guards.KodiakLock.RelockChoices.Any(c => c.Minutes == relock) ? relock : KodiakCleaner.Core.Guards.KodiakLock.DefaultRelock;
        LockUseHello = ini.GetBool("Kodiak Lock", "UseWindowsHello", LockUseHello);
        ShowTimeGuide = ini.GetBool("General", "ShowTimeGuide", ShowTimeGuide);
        AskBeforeClosingTask = ini.GetBool("General", "AskBeforeClosingTask", AskBeforeClosingTask);
        CloseTaskChoice = Enum.TryParse<KodiakCleaner.Core.Util.CloseChoice>(ini.Get("General", "CloseTaskChoice"), true, out var closeChoice)
            && closeChoice != KodiakCleaner.Core.Util.CloseChoice.Ask && Enum.IsDefined(closeChoice) ? closeChoice : KodiakCleaner.Core.Util.CloseChoice.Pause;
        var keepPaused = ini.GetInt("General", "PausedTaskKeepDays", PausedTaskKeepDays);
        PausedTaskKeepDays = KodiakCleaner.Core.Util.PausedTasks.KeepDayChoices.Contains(keepPaused) ? keepPaused : KodiakCleaner.Core.Util.PausedTasks.DefaultKeepDays;
        ResumePausedRightAway = ini.GetBool("General", "ResumePausedRightAway", ResumePausedRightAway);
        NoticeSeconds = KodiakCleaner.Core.Util.Notices.Normalize(ini.GetInt("General", "NoticeSeconds", NoticeSeconds));
        NoticesOn = ini.GetBool("General", "NoticesOn", NoticesOn);
        NoticesAdvanced = ini.GetBool("General", "NoticesAdvanced", NoticesAdvanced);
        TrayReminderShown = ini.GetBool("General", "TrayReminderShown", TrayReminderShown);
        // 0.9.75: one switch per kind instead of Good News / Updates and Progress / Warnings; kinds turned off before stay off.
        NoticesOff = ini.Get("General", "NoticesOff") is { } off
            ? KodiakCleaner.Core.Util.Notices.ReadOff(off)
            : KodiakCleaner.Core.Util.Notices.FromOldSwitches(ini.GetBool("General", "NoticeGood", true), ini.GetBool("General", "NoticeInfo", true),
                ini.GetBool("General", "NoticeWarnings", true));
        NoticeClearWhenAway = ini.GetBool("General", "NoticeClearWhenAway", NoticeClearWhenAway);
        NoticeKeepWarnings = ini.GetBool("General", "NoticeKeepWarnings", NoticeKeepWarnings);
        NoticeKept = ini.GetString("General", "NoticeKept", NoticeKept);
        NoticeKeptKind = ini.GetString("General", "NoticeKeptKind", NoticeKeptKind);
        var lowSpace = ini.GetInt("General", "LowSpaceAlertGb", LowSpaceAlertGb);
        LowSpaceAlertGb = lowSpace <= 0 ? 0 : KodiakCleaner.Core.Util.LowSpace.Normalize(lowSpace);
        WorkingIcon = ini.GetBool("General", "WorkingIcon", WorkingIcon);
        TerminalBar = ini.GetBool("General", "TerminalBar", TerminalBar);
        DetailedReport = Enum.TryParse<KodiakCleaner.Core.Util.DetailedReportFormat>(ini.Get("General", "DetailedReport"), true, out var report) && Enum.IsDefined(report)
            ? report : KodiakCleaner.Core.Util.DetailedReportFormat.Off;
        KeepReportsDays = KodiakCleaner.Core.Util.ReportRetention.Normalize(ini.GetInt("General", "KeepReportsDays", KodiakCleaner.Core.Util.ReportRetention.Default));
        KodiakCleaner.Core.Util.ReportRetention.Days = KeepReportsDays;
        LaunchCount = Math.Max(0, ini.GetInt("General", "LaunchCount", LaunchCount));
        ShowDonationPrompt = ini.GetBool("General", "ShowDonationPrompt", ShowDonationPrompt);
        LastSeenVersion = ini.Get("General", "LastSeenVersion");
        ToolsExpanded = ini.GetBool("General", "ToolsOpen", ToolsExpanded);
        ShortSidebar = ini.GetBool("Layout", "ShortSidebar", ShortSidebar);
        MoreToolsExpanded = ini.GetBool("Layout", "MoreToolsOpen", MoreToolsExpanded);
        SidebarWidth = Math.Clamp(ini.GetInt("General", "SidebarWidth", SidebarWidth), MinSidebarWidth, MaxSidebarWidth);
        PaneSizes = ini.Get("Layout", "Panes") ?? "";
        WindowPlacement = ini.Get("Layout", "Window") ?? "";
        SnapToEdges = ini.GetBool("Layout", "SnapToEdges", SnapToEdges);
        SnapDistance = KodiakCleaner.Core.Util.WindowSnap.NormalizeDistance(ini.GetInt("Layout", "SnapDistance", SnapDistance));
        SnapHold = KodiakCleaner.Core.Util.WindowSnap.ParseHold(ini.Get("Layout", "SnapHold"));
        OpenToolsIn = KodiakCleaner.Core.Util.ToolViews.ParseOpenIn(ini.Get("Layout", "OpenToolsIn"));
        OpenTo = (ini.Get("Layout", "OpenTo") ?? OpenTo).Trim().ToLowerInvariant();
        LastPage = (ini.Get("Layout", "LastPage") ?? "").Trim().ToLowerInvariant();
        ShowRunningTasksFirst = ini.GetBool("Layout", "ShowRunningTasks", ShowRunningTasksFirst);
        OptimizedMode = ini.GetBool("Performance", "OptimizedMode", OptimizedMode);
        ReadyAhead = ini.GetBool("Performance", "ReadyAhead", ReadyAhead);
        ReadyRefreshMinutes = KodiakCleaner.Core.Util.ReadyTools.Normalize(ini.GetInt("Performance", "RefreshMinutes", ReadyRefreshMinutes),
            KodiakCleaner.Core.Util.ReadyTools.RefreshChoices, KodiakCleaner.Core.Util.ReadyTools.DefaultRefresh);
        ReadyFreeAfterMinutes = KodiakCleaner.Core.Util.ReadyTools.Normalize(ini.GetInt("Performance", "FreeAfterMinutes", ReadyFreeAfterMinutes),
            KodiakCleaner.Core.Util.ReadyTools.FreeAfterChoices, KodiakCleaner.Core.Util.ReadyTools.DefaultFreeAfter);
        PageUses = KodiakCleaner.Core.Util.ReadyTools.ParseUses(ini.Get("Layout", "PageUses"));
        ToolViews = KodiakCleaner.Core.Util.ToolViews.Parse(ini.Get("Layout", "ToolViews"));
        HidePowerTools = ini.GetBool("Layout", "HidePowerTools", HidePowerTools);
        HiddenTools = (ini.Get("Layout", "HiddenTools") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        UpdateRepairSteps = (ini.Get("Windows Update Repair", "Steps") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        NetworkRepairSteps = (ini.Get("Network Repair", "Steps") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        CookiesToKeep = (ini.Get("Cleaning", "CookiesToKeep") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(KodiakCleaner.Core.Cleaning.CookieKeep.Normalize).OfType<string>().Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList();
        KodiakCleaner.Core.Cleaning.CookieKeep.Sites = CookiesToKeep.ToList();
        AlsoClean = KodiakCleaner.Core.Cleaning.OwnFolders.Parse(Unquote(ini.Get("Cleaning", "AlsoClean")));
        NeverClean = KodiakCleaner.Core.Cleaning.OwnFolders.ParsePaths(Unquote(ini.Get("Cleaning", "NeverClean")));
        ShareOwnFolders();
        SkipOpenPrograms = ini.GetBool("Cleaning", "SkipOpenPrograms", SkipOpenPrograms);
        GameMode = ini.GetBool("Game Mode", "On", GameMode);
        GameModeFullScreen = ini.GetBool("Game Mode", "FullScreen", GameModeFullScreen);
        GameModeStores = ini.GetBool("Game Mode", "GameStores", GameModeStores);
        GameModeAlways = KodiakCleaner.Core.Util.GameMode.Parse(ini.Get("Game Mode", "Always"));
        GameModeNever = KodiakCleaner.Core.Util.GameMode.Parse(ini.Get("Game Mode", "Never"));
        KeepRecentDays = KodiakCleaner.Core.Util.RecentFiles.Normalize(ini.GetInt("Advanced", "KeepRecentDays", KeepRecentDays));
        KeepBackupsDays = KodiakCleaner.Core.Util.BackupRetention.Normalize(ini.GetInt("General", "KeepBackupsDays", KeepBackupsDays));
        DataFolder = Unquote(ini.Get("General", "DataFolder")) ?? "";
        RememberSorts = ini.GetBool("Layout", "RememberSorts", RememberSorts);
        Sorts = KodiakCleaner.Core.Util.ListSorts.Parse(ini.Get("Layout", "Sorts"));
        ToolChoices = new(ini.Section("Tool Choices").Where(kv => kv.Key.Length > 0), StringComparer.OrdinalIgnoreCase);
        ProgramUpdatesAllowed = ini.GetBool("Programs", "UpdatesAllowed", false);
        RemovedApps = RemovedApp.ParseList(ini.Get("Built-In Apps", "Removed"));
        SidebarLocked = ini.GetBool("General", "SidebarLocked", SidebarLocked);
        SidebarCollapsed = ini.GetBool("General", "SidebarCollapsed", SidebarCollapsed);
        SidebarAdjustable = ini.GetBool("General", "SidebarAdjustable", SidebarAdjustable);
        GroupTools = ini.GetBool("General", "GroupTools", GroupTools);
        SearchShowRecent = ini.GetBool("Settings Search", "ShowRecent", SearchShowRecent);
        SearchShowMostChanged = ini.GetBool("Settings Search", "ShowMostChanged", SearchShowMostChanged);
        SearchShowSimilar = ini.GetBool("Settings Search", "ShowSimilar", SearchShowSimilar);
        SearchRecent = ini.Get("Settings Search", "Recent") ?? "";
        SearchChanged = ini.Get("Settings Search", "Changed") ?? "";
        ShowSidebarLock = ini.GetBool("General", "ShowSidebarLock", ShowSidebarLock);
        Favorites = ini.Get("General", "Favorites")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        FavoritesAToZ = string.Equals(ini.Get("General", "FavoritesOrder"), "AToZ", StringComparison.OrdinalIgnoreCase);
        ToolsOrder = ini.Get("General", "ToolsOrder")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        SettingsAToZ = string.Equals(ini.Get("General", "SettingsSort"), "AToZ", StringComparison.OrdinalIgnoreCase);
        ShowBetaNotice = ini.GetBool("General", "ShowBetaNotice", ShowBetaNotice);

        var themeName = ini.Get("Appearance", "Theme");
        // Review builds of 0.9.78 called Medium "Dusk" and had a Night mode, which is now Night Light over Dark.
        if (string.Equals(themeName, "Dusk", StringComparison.OrdinalIgnoreCase)) themeName = nameof(AppTheme.Medium);
        bool wasNightMode = string.Equals(themeName, "Night", StringComparison.OrdinalIgnoreCase);
        if (wasNightMode) themeName = nameof(AppTheme.Dark);
        Theme = Enum.TryParse<AppTheme>(themeName, ignoreCase: true, out var t) && Enum.IsDefined(t) ? t : Theme;
        NightLight = wasNightMode || ini.GetBool("Appearance", "NightLight", NightLight);
        NightLightWarmth = int.TryParse(ini.Get("Appearance", "NightLightWarmth"), out var warmth) && warmth is >= 1 and <= 3 ? warmth : NightLightWarmth;
        NightLightOnlyAtNight = ini.GetBool("Appearance", "NightLightOnlyAtNight", NightLightOnlyAtNight);
        NightLightFrom = int.TryParse(ini.Get("Appearance", "NightLightFrom"), out var from) && from is >= 0 and <= 23 ? from : NightLightFrom;
        NightLightTo = int.TryParse(ini.Get("Appearance", "NightLightTo"), out var to) && to is >= 0 and <= 23 ? to : NightLightTo;
        Palette = Enum.TryParse<Palette>(ini.Get("Appearance", "Palette"), ignoreCase: true, out var pal) ? pal : Palette;
        WindowLook = KodiakCleaner.Core.Appearance.WindowLooks.Parse(ini.Get("Appearance", "WindowStyle"), WindowLook);
        GlassBackdrop = Enum.TryParse<KodiakCleaner.Core.Appearance.GlassBackdrop>(ini.Get("Appearance", "GlassBackdrop"), ignoreCase: true, out var gb) && Enum.IsDefined(gb) ? gb : GlassBackdrop;
        Accent = AccentColors.Migrate(ini.Get("Appearance", "Accent") ?? Accent);
        CustomAccents = KodiakCleaner.Core.Appearance.CustomAccents.Parse(ini.Get("Appearance", "CustomAccents"));
        LiquidAccent = ini.GetBool("Appearance", "LiquidAccent", LiquidAccent);
        Animations = ini.GetBool("Appearance", "Animations", Animations);
        AnimationSpeed = KodiakCleaner.Core.Appearance.AnimationSpeed.Normalize(ini.Get("Appearance", "AnimationSpeed"));
        FollowWindowsAnimations = ini.GetBool("Appearance", "FollowWindowsAnimations", FollowWindowsAnimations);
        StrongDangerCues = ini.GetBool("Appearance", "StrongDangerWarnings", StrongDangerCues);
        if (!Version.TryParse(LastSeenVersion, out var seen) || seen < DangerOnSince) StrongDangerCues = true;
        RainbowProgress = ini.GetBool("Appearance", "RainbowProgress", RainbowProgress);
        TextSize = KodiakCleaner.Core.Util.TextSize.Normalize(ini.GetInt("Appearance", "TextSize", TextSize));
        AppSize = KodiakCleaner.Core.Util.AppSizes.Parse(ini.Get("Appearance", "Size"));
        ArchivesToolbar = KodiakCleaner.Core.Util.ToolbarLayouts.Parse(ini.Get("Appearance", "ArchivesToolbar"));

        RemovedExtensions = (ini.Get("Extensions", "Removed") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var targets = ini.Get("Cleaner", "CheckedTargets");
        CheckedTargets = targets is null ? null : targets.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var deep = ini.Get("Deep Cleaning", "Items");
        DeepCleaningItems = deep is null ? null : deep.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        ConfirmBeforeCleaning = ini.GetBool("Cleaner", "ConfirmBeforeCleaning", ConfirmBeforeCleaning);
        var big = ini.GetInt("Cleaner", "BigCleaningGb", BigCleaningGb);
        BigCleaningGb = big <= 0 ? 0 : KodiakCleaner.Core.Util.BigCleaning.NormalizeSize(big);
        BigCleaningAction = Enum.TryParse<KodiakCleaner.Core.Util.BigCleaningAction>(ini.Get("Cleaner", "BigCleaningAction"), ignoreCase: true, out var bca) ? bca : BigCleaningAction;
        CleanerSort = Enum.TryParse<CleanSort>(ini.Get("Cleaner", "SortBy"), ignoreCase: true, out var sort) ? sort : CleanerSort;
        History = CleanerHistory.Read(ini);
        DueTools = KodiakCleaner.Core.Tools.DueToolSettings.Read(ini);
        Usage = KodiakCleaner.Core.About.UsageCounts.Read(ini);
        Schedules = CleaningSchedule.ReadAll(ini).ToList();

        AutoUpdate = ini.GetBool("Updates", "AutoUpdate", AutoUpdate);
        // Before 0.8.51 automatic updates always downloaded and installed, so anyone who had them on keeps that.
        AutoInstall = ini.GetBool("Updates", "AutoInstall", AutoUpdate);
        InstallWhenAdmin = ini.GetBool("Updates", "InstallWhenAdmin", InstallWhenAdmin);
        PerkNoticeShown = ini.GetBool("Updates", "PerkNoticeShown", PerkNoticeShown);
        QuietUpdateTo = ini.Get("Updates", "QuietUpdateTo") is { Length: > 0 } quietTo ? quietTo : null;
        UpdateInterval = Enum.TryParse<KodiakCleaner.Core.Updates.UpdateInterval>(ini.Get("Updates", "Interval"), ignoreCase: true, out var every) ? every : UpdateInterval;
        LastUpdateCheckUtc = DateTime.TryParse(ini.Get("Updates", "LastCheckUtc"), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var d) ? d : null;
        ScheduledUpdateCheck = ini.GetBool("Updates", "ScheduledCheck", ScheduledUpdateCheck);
        ScheduledUpdateEvery = Enum.TryParse<KodiakCleaner.Core.Updates.UpdateTaskEvery>(ini.Get("Updates", "ScheduledEvery"), true, out var schedEvery) && Enum.IsDefined(schedEvery)
            ? schedEvery : ScheduledUpdateEvery;
        ScheduledUpdateHour = Math.Clamp(ini.GetInt("Updates", "ScheduledHour", ScheduledUpdateHour), 0, 23);
        ScheduledUpdateInstall = ini.GetBool("Updates", "ScheduledInstall", ScheduledUpdateInstall);
        ScheduledUpdateStart = LocalTime(ini.Get("Updates", "ScheduledStart"));
        ScheduledUpdateTaskFor = ini.Get("Updates", "ScheduledTaskFor") is { Length: > 0 } schedFor ? schedFor : null;

        DriveScanQuick = ini.GetBool("Drive Health", "QuickScan", DriveScanQuick);
        DriveScanQuickEvery = Enum.TryParse<KodiakCleaner.Core.Updates.UpdateTaskEvery>(ini.Get("Drive Health", "QuickEvery"), true, out var dqe) && Enum.IsDefined(dqe) ? dqe : DriveScanQuickEvery;
        DriveScanQuickHour = Math.Clamp(ini.GetInt("Drive Health", "QuickHour", DriveScanQuickHour), 0, 23);
        DriveScanAsAdmin = ini.GetBool("Drive Health", "QuickAsAdmin", DriveScanAsAdmin);
        DriveScanQuickTaskFor = ini.Get("Drive Health", "QuickTaskFor") is { Length: > 0 } dqf ? dqf : null;
        DriveScanDeep = ini.GetBool("Drive Health", "DeepScan", DriveScanDeep);
        DriveScanDeepEvery = Enum.TryParse<KodiakCleaner.Core.Updates.UpdateTaskEvery>(ini.Get("Drive Health", "DeepEvery"), true, out var dde) && Enum.IsDefined(dde) ? dde : DriveScanDeepEvery;
        DriveScanDeepHour = Math.Clamp(ini.GetInt("Drive Health", "DeepHour", DriveScanDeepHour), 0, 23);
        DriveScanDeepDrives = Enum.TryParse<KodiakCleaner.Core.Tools.DeepScanDrives>(ini.Get("Drive Health", "DeepDrives"), true, out var ddd) && Enum.IsDefined(ddd) ? ddd : DriveScanDeepDrives;
        DriveScanDeepTaskFor = ini.Get("Drive Health", "DeepTaskFor") is { Length: > 0 } ddf ? ddf : null;

        MoveKitPasswords = ini.GetBool("Move to a New PC", "Passwords", MoveKitPasswords);
        MoveKitKey = ini.GetBool("Move to a New PC", "ProductKey", MoveKitKey);
        MoveKitKodiak = ini.GetBool("Move to a New PC", "KodiakCleaner", MoveKitKodiak);
        MoveKitFolder = ini.Get("Move to a New PC", "SaveTo") is { Length: > 0 } mkf ? mkf : null;
        MoveKitKeep = Math.Clamp(ini.GetInt("Move to a New PC", "Keep", MoveKitKeep), 1, 20);
        MoveKitEvery = Enum.TryParse<KodiakCleaner.Core.Tools.MoveKitEvery>(ini.Get("Move to a New PC", "Automatic"), true, out var mke) && Enum.IsDefined(mke) ? mke : MoveKitEvery;
        MoveKitTaskFor = ini.Get("Move to a New PC", "TaskFor") is { Length: > 0 } mkt ? mkt : null;
        StartupGuardTaskFor = ini.Get("Startup", "GuardTaskFor") is { Length: > 0 } sgt ? sgt : null;
        MoveKitLast = ini.Get("Move to a New PC", "Last") is { Length: > 0 } mkl ? mkl : null;
        DriveScanLast = Unquote(ini.Get("Drive Health", "LastScheduledScan")) ?? "";

        ReportFormat = Enum.TryParse<KodiakCleaner.Core.Tools.ReportFormat>(ini.Get("System Information", "ReportFormat"), ignoreCase: true, out var format) ? format : ReportFormat;
        UsbRecentNames = KodiakCleaner.Core.Tools.Discs.UsbPlans.ParseRecentNames(Unquote(ini.Get("USB Writer", "RecentNames")));
        UsbTypeFormat = ini.GetBool("USB Writer", "TypeFormat", UsbTypeFormat);
        DuplicatesMoveToFolder = ini.GetBool("Duplicate Finder", "MoveToFolder", DuplicatesMoveToFolder);
        DuplicatesMoveFolder = ini.GetString("Duplicate Finder", "MoveFolder", DuplicatesMoveFolder);
        MassRename = ReadMassRename(ini);
        TaskManagerRules = Enumerable.Range(1, 500).Select(i => ini.Get("Task Manager", $"Rule{i}")).TakeWhile(v => v is not null)
            .Select(KodiakCleaner.Core.Tools.TaskManager.ProcessRules.Parse).OfType<KodiakCleaner.Core.Tools.TaskManager.ProcessRule>().ToList();
        TaskManagerTrayReadout = ini.GetBool("Task Manager", "TrayReadout", TaskManagerTrayReadout);
        TaskManagerFlatList = string.Equals(ini.Get("Task Manager", "View"), "List", StringComparison.OrdinalIgnoreCase);

        TempOlderThan24h = ini.GetBool("Advanced", "TempOlderThan24h", TempOlderThan24h);
        RecycleBinOlderThan24h = ini.GetBool("Advanced", "RecycleBinOlderThan24h", RecycleBinOlderThan24h);
        AllowSkippingRegistryBackup = ini.GetBool("Advanced", "AllowSkippingRegistryBackup", AllowSkippingRegistryBackup);
        PauseBackground = ini.GetBool("Advanced", "PauseBackground", PauseBackground);
        MinimizeToTray = ini.GetBool("Advanced", "MinimizeToTray", MinimizeToTray);
        CloseToTray = ini.GetBool("Advanced", "CloseToTray", CloseToTray);
        TrayClick = KodiakCleaner.Core.Util.TrayClickOption.ParseClick(ini.Get("General", "TrayClick"));
        TrayDoubleClick = KodiakCleaner.Core.Util.TrayClickOption.ParseDoubleClick(ini.Get("General", "TrayDoubleClick"));
        AlwaysShowTrayIcon = ini.GetBool("Advanced", "AlwaysShowTrayIcon", AlwaysShowTrayIcon);
        SkipUac = ini.GetBool("Advanced", "SkipUac", SkipUac);
        AlwaysAdmin = ini.GetBool("Advanced", "AlwaysAdmin", AlwaysAdmin);
        // Skip the User Account Control Prompt now sits under Always Start as Administrator and only acts with it on (settings
        // audit, Ted 2026-12-14). Before, it made every start elevated on its own, so that keeps working the same way.
        if (SkipUac && !AlwaysAdmin) AlwaysAdmin = true;
        JumpList = ini.GetBool("Advanced", "JumpList", JumpList);
        KeepActivityLog = ini.GetBool("Advanced", "KeepActivityLog", KeepActivityLog);
        StartWithWindows = ini.GetBool("General", "StartWithWindows", StartWithWindows);
        StartInSafeMode = ini.GetBool("Safe Mode", "Always", StartInSafeMode);
        SafeModeAfterCrashes = ini.GetBool("Safe Mode", "AfterCrashes", SafeModeAfterCrashes);
        StartAsAdminAtSignIn = ini.GetBool("General", "StartAsAdminAtSignIn", StartAsAdminAtSignIn);
        StartAs = Enum.TryParse<StartMode>(ini.Get("General", "StartAs"), true, out var startAs) && Enum.IsDefined(startAs) ? startAs
            : ini.GetBool("General", "StartInTray", true) ? StartMode.Tray : StartMode.Minimized;
        OpenAs = Enum.TryParse<StartMode>(ini.Get("General", "OpenAs"), true, out var openAs) && Enum.IsDefined(openAs) ? openAs : StartMode.Window;
        ResourceWatch = ini.GetBool("Resource Watch", "Enabled", ResourceWatch);
        UpdateHistoryWhileOpen = ini.GetBool("Update History", "CheckWhileOpen", UpdateHistoryWhileOpen);
        UpdateHistoryDaily = ini.GetBool("Update History", "CheckDaily", UpdateHistoryDaily);
        UpdateHistoryTaskFor = ini.Get("Update History", "TaskFor") is { Length: > 0 } taskFor ? taskFor : null;
        UpdateHistoryDefinitions = ini.GetBool("Update History", "ShowDefinitionUpdates", UpdateHistoryDefinitions);
        SelfLastVersion = ini.Get("Update History", "SelfLastVersion") is { Length: > 0 } selfV ? selfV : null;
        SelfLastStart = LocalTime(ini.Get("Update History", "SelfLastStart"));
        SelfUpdateFrom = ini.Get("Update History", "SelfUpdateFrom") is { Length: > 0 } selfFrom ? selfFrom : null;
        SelfUpdateSince = LocalTime(ini.Get("Update History", "SelfUpdateSince"));
        SelfUpdateWhen = LocalTime(ini.Get("Update History", "SelfUpdateWhen"));
        ResourceKeepDays = Math.Clamp(ini.GetInt("Resource Watch", "KeepDays", ResourceKeepDays), 1, 365);
        ResourceAlerts = ini.GetBool("Resource Watch", "Alerts", ResourceAlerts);
        ResourceTrusted = (ini.Get("Resource Watch", "Trusted") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        ResourceUnusual = ini.GetBool("Resource Watch", "Unusual", ResourceUnusual);
        ResourceNormal = (ini.Get("Resource Watch", "Normal") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        ResourceAsked = (ini.Get("Resource Watch", "Asked") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        HiddenActivityAuto = ini.GetBool("Resource Watch", "HiddenActivity", HiddenActivityAuto);
        HiddenActivityDays = KodiakCleaner.Core.Tools.ResourceWatch.NewServices.DayChoices.Contains(ini.GetInt("Resource Watch", "NewServiceDays", HiddenActivityDays))
            ? ini.GetInt("Resource Watch", "NewServiceDays", HiddenActivityDays) : 30;
        HiddenActivityQuick = ini.GetBool("Resource Watch", "CatchQuickPrograms", HiddenActivityQuick);
        var l = KodiakCleaner.Core.Tools.ResourceWatch.ResourceLimits.Default;
        ResourceLimits = new KodiakCleaner.Core.Tools.ResourceWatch.ResourceLimits
        {
            WriteGbPerHour = ReadDouble(ini, "WriteGbPerHour", l.WriteGbPerHour),
            CpuPercent = ReadDouble(ini, "CpuPercent", l.CpuPercent),
            CpuMinutes = ini.GetInt("Resource Watch", "CpuMinutes", l.CpuMinutes),
            MemoryGb = ReadDouble(ini, "MemoryGb", l.MemoryGb),
            GpuPercent = ReadDouble(ini, "GpuPercent", l.GpuPercent),
            GpuMinutes = ini.GetInt("Resource Watch", "GpuMinutes", l.GpuMinutes),
            Stricter = ini.GetBool("Resource Watch", "StricterForNewOrUnsigned", l.Stricter),
        }.Clamped();

        SupporterCode = ini.GetString("Supporter", "Code", SupporterCode);
        ShowSupporterBadge = ini.GetBool("Supporter", "ShowBadge", ShowSupporterBadge);
    }

    private IniFile Write()
    {
        var ini = new IniFile();
        ini.Set("General", "CleanOnStartup", CleanOnStartup);
        ini.Set("General", "RecycleBinMenu", RecycleBinMenu);
        ini.Set("File Shredder", "RightClickMenu", ShredMenu);
        ini.Set("File Shredder", "Passes", ShredLevel);
        ini.Set("General", "CommandLine", CommandLine);
        if (CommandLinePathEntry is not null) ini.Set("General", "CommandLinePathEntry", CommandLinePathEntry);
        ini.Set("General", "ShowWhatsNewAfterUpdate", ShowWhatsNewAfterUpdate);
        ini.Set("General", "NotifyNewStartup", NotifyNewStartup);
        ini.Set("Guards", "On", GuardMyChoices);
        ini.Set("Guards", "Off", KodiakCleaner.Core.Guards.ChoiceGuards.SaveOff(GuardsOff));
        ini.Set("Kodiak Lock", "On", LockOn);
        ini.Set("Kodiak Lock", "Hash", LockHash ?? "");
        ini.Set("Kodiak Lock", "Tools", KodiakCleaner.Core.Guards.KodiakLock.Save(LockTools));
        ini.Set("Kodiak Lock", "LockAgainAfter", LockRelock);
        ini.Set("Kodiak Lock", "UseWindowsHello", LockUseHello);
        ini.Set("General", "ShowTimeGuide", ShowTimeGuide);
        ini.Set("General", "AskBeforeClosingTask", AskBeforeClosingTask);
        ini.Set("General", "CloseTaskChoice", CloseTaskChoice.ToString());
        ini.Set("General", "PausedTaskKeepDays", PausedTaskKeepDays);
        ini.Set("General", "ResumePausedRightAway", ResumePausedRightAway);
        ini.Set("General", "NoticeSeconds", NoticeSeconds);
        ini.Set("General", "NoticesOn", NoticesOn);
        ini.Set("General", "NoticesAdvanced", NoticesAdvanced);
        ini.Set("General", "TrayReminderShown", TrayReminderShown);
        ini.Set("General", "NoticesOff", KodiakCleaner.Core.Util.Notices.SaveOff(NoticesOff));
        ini.Set("General", "NoticeClearWhenAway", NoticeClearWhenAway);
        ini.Set("General", "NoticeKeepWarnings", NoticeKeepWarnings);
        ini.Set("General", "NoticeKept", NoticeKept);
        ini.Set("General", "NoticeKeptKind", NoticeKeptKind);
        ini.Set("General", "LowSpaceAlertGb", LowSpaceAlertGb);
        ini.Set("General", "WorkingIcon", WorkingIcon);
        ini.Set("General", "TerminalBar", TerminalBar);
        ini.Set("General", "DetailedReport", DetailedReport.ToString());
        ini.Set("General", "KeepReportsDays", KeepReportsDays);
        ini.Set("General", "LaunchCount", LaunchCount);
        ini.Set("General", "ShowDonationPrompt", ShowDonationPrompt);
        ini.Set("General", "LastSeenVersion", LastSeenVersion ?? "");
        ini.Set("General", "ToolsOpen", ToolsExpanded);
        ini.Set("Layout", "ShortSidebar", ShortSidebar);
        ini.Set("Layout", "MoreToolsOpen", MoreToolsExpanded);
        ini.Set("General", "SidebarWidth", SidebarWidth);
        ini.Set("Layout", "Panes", PaneSizes);
        ini.Set("Layout", "Window", WindowPlacement);
        ini.Set("Layout", "SnapToEdges", SnapToEdges);
        ini.Set("Layout", "SnapDistance", SnapDistance);
        ini.Set("Layout", "SnapHold", SnapHold.ToString());
        ini.Set("Layout", "HiddenTools", string.Join(",", HiddenTools));
        ini.Set("Layout", "HidePowerTools", HidePowerTools);
        ini.Set("Layout", "OpenToolsIn", OpenToolsIn.ToString());
        ini.Set("Layout", "OpenTo", OpenTo);
        ini.Set("Layout", "LastPage", LastPage);
        ini.Set("Layout", "ShowRunningTasks", ShowRunningTasksFirst);
        ini.Set("Performance", "OptimizedMode", OptimizedMode);
        ini.Set("Performance", "ReadyAhead", ReadyAhead);
        ini.Set("Performance", "RefreshMinutes", ReadyRefreshMinutes);
        ini.Set("Performance", "FreeAfterMinutes", ReadyFreeAfterMinutes);
        ini.Set("Layout", "PageUses", KodiakCleaner.Core.Util.ReadyTools.FormatUses(PageUses));
        ini.Set("Layout", "ToolViews", KodiakCleaner.Core.Util.ToolViews.Format(ToolViews));
        ini.Set("Windows Update Repair", "Steps", string.Join(",", UpdateRepairSteps));
        ini.Set("Network Repair", "Steps", string.Join(",", NetworkRepairSteps));
        ini.Set("Cleaning", "CookiesToKeep", string.Join(",", CookiesToKeep));
        ini.Set("Programs", "UpdatesAllowed", ProgramUpdatesAllowed);
        ini.Set("Built-In Apps", "Removed", RemovedApp.FormatList(RemovedApps));
        KodiakCleaner.Core.Cleaning.CookieKeep.Sites = CookiesToKeep.ToList();
        ini.Set("Cleaning", "AlsoClean", Quote(KodiakCleaner.Core.Cleaning.OwnFolders.Format(AlsoClean)));
        ini.Set("Cleaning", "NeverClean", Quote(KodiakCleaner.Core.Cleaning.OwnFolders.FormatPaths(NeverClean)));
        ShareOwnFolders();
        ini.Set("Cleaning", "SkipOpenPrograms", SkipOpenPrograms);
        ini.Set("Game Mode", "On", GameMode);
        ini.Set("Game Mode", "FullScreen", GameModeFullScreen);
        ini.Set("Game Mode", "GameStores", GameModeStores);
        ini.Set("Game Mode", "Always", KodiakCleaner.Core.Util.GameMode.Format(GameModeAlways));
        ini.Set("Game Mode", "Never", KodiakCleaner.Core.Util.GameMode.Format(GameModeNever));
        ini.Set("Advanced", "KeepRecentDays", KeepRecentDays);
        ini.Set("General", "KeepBackupsDays", KeepBackupsDays);
        if (DataFolder.Length > 0) ini.Set("General", "DataFolder", Quote(DataFolder));
        ini.Set("Layout", "RememberSorts", RememberSorts);
        ini.Set("Layout", "Sorts", KodiakCleaner.Core.Util.ListSorts.Format(Sorts));
        foreach (var (key, value) in ToolChoices.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)) ini.Set("Tool Choices", key, value);
        ini.Set("General", "SidebarLocked", SidebarLocked);
        ini.Set("General", "SidebarCollapsed", SidebarCollapsed);
        ini.Set("General", "SidebarAdjustable", SidebarAdjustable);
        ini.Set("General", "GroupTools", GroupTools);
        ini.Set("Settings Search", "ShowRecent", SearchShowRecent);
        ini.Set("Settings Search", "ShowMostChanged", SearchShowMostChanged);
        ini.Set("Settings Search", "ShowSimilar", SearchShowSimilar);
        ini.Set("Settings Search", "Recent", SearchRecent);
        ini.Set("Settings Search", "Changed", SearchChanged);
        ini.Set("General", "ShowSidebarLock", ShowSidebarLock);
        if (Favorites is not null) ini.Set("General", "Favorites", string.Join(",", Favorites));
        ini.Set("General", "FavoritesOrder", FavoritesAToZ ? "AToZ" : "Default");
        if (ToolsOrder is not null) ini.Set("General", "ToolsOrder", string.Join(",", ToolsOrder));
        ini.Set("General", "SettingsSort", SettingsAToZ ? "AToZ" : "Default");
        ini.Set("General", "ShowBetaNotice", ShowBetaNotice);

        ini.Set("Appearance", "Theme", Theme.ToString());
        ini.Set("Appearance", "NightLight", NightLight);
        ini.Set("Appearance", "NightLightWarmth", NightLightWarmth.ToString());
        ini.Set("Appearance", "NightLightOnlyAtNight", NightLightOnlyAtNight);
        ini.Set("Appearance", "NightLightFrom", NightLightFrom.ToString());
        ini.Set("Appearance", "NightLightTo", NightLightTo.ToString());
        ini.Set("Appearance", "Palette", Palette.ToString());
        ini.Set("Appearance", "WindowStyle", WindowLook.ToString());
        ini.Set("Appearance", "GlassBackdrop", GlassBackdrop.ToString());
        ini.Set("Appearance", "Accent", Accent);
        ini.Set("Appearance", "CustomAccents", KodiakCleaner.Core.Appearance.CustomAccents.Format(CustomAccents));
        ini.Set("Appearance", "LiquidAccent", LiquidAccent);
        ini.Set("Appearance", "Animations", Animations);
        ini.Set("Appearance", "AnimationSpeed", AnimationSpeed);
        ini.Set("Appearance", "FollowWindowsAnimations", FollowWindowsAnimations);
        ini.Set("Appearance", "StrongDangerWarnings", StrongDangerCues);
        ini.Set("Appearance", "RainbowProgress", RainbowProgress);
        ini.Set("Appearance", "TextSize", TextSize);
        ini.Set("Appearance", "Size", KodiakCleaner.Core.Util.AppSizes.Name(AppSize));
        ini.Set("Appearance", "ArchivesToolbar", ArchivesToolbar.ToString());

        if (CheckedTargets is not null) ini.Set("Cleaner", "CheckedTargets", string.Join(",", CheckedTargets));
        if (DeepCleaningItems is not null) ini.Set("Deep Cleaning", "Items", string.Join(",", DeepCleaningItems));
        if (RemovedExtensions.Count > 0) ini.Set("Extensions", "Removed", string.Join(",", RemovedExtensions));
        ini.Set("Cleaner", "ConfirmBeforeCleaning", ConfirmBeforeCleaning);
        ini.Set("Cleaner", "BigCleaningGb", BigCleaningGb);
        ini.Set("Cleaner", "BigCleaningAction", BigCleaningAction.ToString());
        ini.Set("Cleaner", "SortBy", CleanerSort.ToString()); // "Sort" (0.8.21) meant A to Z for everyone, so it isn't read

        ini.Set("Updates", "AutoUpdate", AutoUpdate);
        ini.Set("Updates", "AutoInstall", AutoInstall);
        ini.Set("Updates", "InstallWhenAdmin", InstallWhenAdmin);
        ini.Set("Updates", "QuietUpdateTo", QuietUpdateTo ?? "");
        ini.Set("Updates", "PerkNoticeShown", PerkNoticeShown);
        ini.Set("Updates", "Interval", UpdateInterval.ToString());
        ini.Set("Updates", "LastCheckUtc", LastUpdateCheckUtc?.ToString("o") ?? "");
        ini.Set("Updates", "ScheduledCheck", ScheduledUpdateCheck);
        ini.Set("Updates", "ScheduledEvery", ScheduledUpdateEvery.ToString());
        ini.Set("Updates", "ScheduledHour", ScheduledUpdateHour);
        ini.Set("Updates", "ScheduledInstall", ScheduledUpdateInstall);
        ini.Set("Updates", "ScheduledStart", LocalText(ScheduledUpdateStart));
        ini.Set("Updates", "ScheduledTaskFor", ScheduledUpdateTaskFor ?? "");

        ini.Set("Drive Health", "QuickScan", DriveScanQuick);
        ini.Set("Drive Health", "QuickEvery", DriveScanQuickEvery.ToString());
        ini.Set("Drive Health", "QuickHour", DriveScanQuickHour);
        ini.Set("Drive Health", "QuickAsAdmin", DriveScanAsAdmin);
        ini.Set("Drive Health", "QuickTaskFor", DriveScanQuickTaskFor ?? "");
        ini.Set("Drive Health", "DeepScan", DriveScanDeep);
        ini.Set("Drive Health", "DeepEvery", DriveScanDeepEvery.ToString());
        ini.Set("Drive Health", "DeepHour", DriveScanDeepHour);
        ini.Set("Drive Health", "DeepDrives", DriveScanDeepDrives.ToString());
        ini.Set("Drive Health", "DeepTaskFor", DriveScanDeepTaskFor ?? "");

        ini.Set("Move to a New PC", "Passwords", MoveKitPasswords);
        ini.Set("Move to a New PC", "ProductKey", MoveKitKey);
        ini.Set("Move to a New PC", "KodiakCleaner", MoveKitKodiak);
        ini.Set("Move to a New PC", "SaveTo", MoveKitFolder ?? "");
        ini.Set("Move to a New PC", "Keep", MoveKitKeep);
        ini.Set("Move to a New PC", "Automatic", MoveKitEvery.ToString());
        ini.Set("Move to a New PC", "TaskFor", MoveKitTaskFor ?? "");
        ini.Set("Startup", "GuardTaskFor", StartupGuardTaskFor ?? "");
        ini.Set("Move to a New PC", "Last", MoveKitLast ?? "");
        ini.Set("Drive Health", "LastScheduledScan", Quote(DriveScanLast));

        ini.Set("System Information", "ReportFormat", ReportFormat.ToString());
        ini.Set("USB Writer", "RecentNames", Quote(string.Join("|", UsbRecentNames)));
        ini.Set("USB Writer", "TypeFormat", UsbTypeFormat);
        ini.Set("Duplicate Finder", "MoveToFolder", DuplicatesMoveToFolder);
        if (DuplicatesMoveFolder.Length > 0) ini.Set("Duplicate Finder", "MoveFolder", DuplicatesMoveFolder);
        WriteMassRename(ini, MassRename);
        for (int i = 0; i < TaskManagerRules.Count; i++)
            ini.Set("Task Manager", $"Rule{i + 1}", KodiakCleaner.Core.Tools.TaskManager.ProcessRules.Format(TaskManagerRules[i]));
        ini.Set("Task Manager", "TrayReadout", TaskManagerTrayReadout);
        ini.Set("Task Manager", "View", TaskManagerFlatList ? "List" : "Tree");

        ini.Set("Advanced", "TempOlderThan24h", TempOlderThan24h);
        ini.Set("Advanced", "RecycleBinOlderThan24h", RecycleBinOlderThan24h);
        ini.Set("Advanced", "AllowSkippingRegistryBackup", AllowSkippingRegistryBackup);
        ini.Set("Advanced", "PauseBackground", PauseBackground);
        ini.Set("Advanced", "MinimizeToTray", MinimizeToTray);
        ini.Set("Advanced", "CloseToTray", CloseToTray);
        ini.Set("General", "TrayClick", TrayClick.ToString());
        ini.Set("General", "TrayDoubleClick", TrayDoubleClick.ToString());
        ini.Set("Advanced", "AlwaysShowTrayIcon", AlwaysShowTrayIcon);
        ini.Set("Advanced", "SkipUac", SkipUac);
        ini.Set("Advanced", "AlwaysAdmin", AlwaysAdmin);
        ini.Set("Advanced", "JumpList", JumpList);
        ini.Set("Advanced", "KeepActivityLog", KeepActivityLog);
        ini.Set("General", "StartWithWindows", StartWithWindows);
        ini.Set("Safe Mode", "Always", StartInSafeMode);
        ini.Set("Safe Mode", "AfterCrashes", SafeModeAfterCrashes);
        ini.Set("General", "StartAsAdminAtSignIn", StartAsAdminAtSignIn);
        ini.Set("General", "StartAs", StartAs.ToString());
        ini.Set("General", "OpenAs", OpenAs.ToString());
        ini.Set("Resource Watch", "Enabled", ResourceWatch);
        ini.Set("Update History", "CheckWhileOpen", UpdateHistoryWhileOpen);
        ini.Set("Update History", "CheckDaily", UpdateHistoryDaily);
        ini.Set("Update History", "TaskFor", UpdateHistoryTaskFor ?? "");
        ini.Set("Update History", "ShowDefinitionUpdates", UpdateHistoryDefinitions);
        ini.Set("Update History", "SelfLastVersion", SelfLastVersion ?? "");
        ini.Set("Update History", "SelfLastStart", LocalText(SelfLastStart));
        ini.Set("Update History", "SelfUpdateFrom", SelfUpdateFrom ?? "");
        ini.Set("Update History", "SelfUpdateSince", LocalText(SelfUpdateSince));
        ini.Set("Update History", "SelfUpdateWhen", LocalText(SelfUpdateWhen));
        ini.Set("Resource Watch", "KeepDays", ResourceKeepDays);
        ini.Set("Resource Watch", "Alerts", ResourceAlerts);
        ini.Set("Resource Watch", "Trusted", string.Join(",", ResourceTrusted));
        ini.Set("Resource Watch", "Unusual", ResourceUnusual);
        ini.Set("Resource Watch", "Normal", string.Join(",", ResourceNormal));
        ini.Set("Resource Watch", "Asked", string.Join(",", ResourceAsked));
        ini.Set("Resource Watch", "HiddenActivity", HiddenActivityAuto);
        ini.Set("Resource Watch", "NewServiceDays", HiddenActivityDays);
        ini.Set("Resource Watch", "CatchQuickPrograms", HiddenActivityQuick);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        ini.Set("Resource Watch", "WriteGbPerHour", ResourceLimits.WriteGbPerHour.ToString(inv));
        ini.Set("Resource Watch", "CpuPercent", ResourceLimits.CpuPercent.ToString(inv));
        ini.Set("Resource Watch", "CpuMinutes", ResourceLimits.CpuMinutes);
        ini.Set("Resource Watch", "MemoryGb", ResourceLimits.MemoryGb.ToString(inv));
        ini.Set("Resource Watch", "GpuPercent", ResourceLimits.GpuPercent.ToString(inv));
        ini.Set("Resource Watch", "GpuMinutes", ResourceLimits.GpuMinutes);
        ini.Set("Resource Watch", "StricterForNewOrUnsigned", ResourceLimits.Stricter);

        ini.Set("Supporter", "Code", SupporterCode);
        ini.Set("Supporter", "ShowBadge", ShowSupporterBadge);

        History.Write(ini);
        DueTools.Write(ini);
        Usage.Write(ini);
        foreach (var schedule in Schedules) schedule.Write(ini);
        // Safe Mode (Ted, 2026-12-20): the paused settings keep their real values in the file; only this run has them off.
        if (KodiakCleaner.Core.Util.SafeMode.Active) KodiakCleaner.Core.Util.SafeMode.WriteBack(ini, KodiakCleaner.Core.Util.SafeMode.Paused);
        return ini;
    }

    private static double ReadDouble(IniFile ini, string key, double fallback) =>
        double.TryParse(ini.Get("Resource Watch", key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private static KodiakCleaner.Core.Tools.RenameRules ReadMassRename(IniFile ini)
    {
        const string S = "Mass Rename";
        var r = new KodiakCleaner.Core.Tools.RenameRules();
        r.Pattern = Unquote(ini.Get(S, "Pattern")) ?? r.Pattern;
        r.Find = Unquote(ini.Get(S, "Find")) ?? r.Find;
        r.Replace = Unquote(ini.Get(S, "Replace")) ?? r.Replace;
        r.MatchCase = ini.GetBool(S, "MatchCase", r.MatchCase);
        r.UseRegex = ini.GetBool(S, "RegularExpression", r.UseRegex);
        r.Case = Enum.TryParse<KodiakCleaner.Core.Tools.RenameCase>(ini.Get(S, "Case"), true, out var c) ? c : r.Case;
        r.Extension = Enum.TryParse<KodiakCleaner.Core.Tools.RenameExtension>(ini.Get(S, "Extension"), true, out var e) ? e : r.Extension;
        r.NewExtension = Unquote(ini.Get(S, "NewExtension")) ?? r.NewExtension;
        r.TidySpaces = ini.GetBool(S, "TidySpaces", r.TidySpaces);
        r.Start = ini.GetInt(S, "Start", r.Start);
        r.Step = ini.GetInt(S, "Step", r.Step);
        r.Digits = Math.Clamp(ini.GetInt(S, "Digits", r.Digits), 1, 12);
        r.Order = Enum.TryParse<KodiakCleaner.Core.Tools.RenameOrder>(ini.Get(S, "Order"), true, out var o) ? o : r.Order;
        return r;
    }

    private static void WriteMassRename(IniFile ini, KodiakCleaner.Core.Tools.RenameRules r)
    {
        const string S = "Mass Rename";
        ini.Set(S, "Pattern", Quote(r.Pattern));
        ini.Set(S, "Find", Quote(r.Find));
        ini.Set(S, "Replace", Quote(r.Replace));
        ini.Set(S, "MatchCase", r.MatchCase);
        ini.Set(S, "RegularExpression", r.UseRegex);
        ini.Set(S, "Case", r.Case.ToString());
        ini.Set(S, "Extension", r.Extension.ToString());
        ini.Set(S, "NewExtension", Quote(r.NewExtension));
        ini.Set(S, "TidySpaces", r.TidySpaces);
        ini.Set(S, "Start", r.Start);
        ini.Set(S, "Step", r.Step);
        ini.Set(S, "Digits", r.Digits);
        ini.Set(S, "Order", r.Order.ToString());
    }

    // Quoted so a Find or Replace of spaces survives (the ini trims values).
    private static string Quote(string value) => "\"" + value + "\"";
    private static string? Unquote(string? value) =>
        value is { Length: >= 2 } && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
}

/// <summary>How Kodiak Cleaner opens: when Windows starts it (Start As) and on every other start (Open As).</summary>
public enum StartMode { Tray, Minimized, Window }

/// <summary>A Start As choice, A to Z by label.</summary>
public sealed record StartModeOption(StartMode Mode, string Label)
{
    // The themed ComboBox shows the chosen item's text, not DisplayMemberPath.
    public override string ToString() => Label;

    public static IReadOnlyList<StartModeOption> All { get; } = new StartModeOption[]
    {
        new(StartMode.Tray, "In the System Tray"),
        new(StartMode.Minimized, "Minimized on the Taskbar"),
        new(StartMode.Window, "Normal Window"),
    };
}

/// <summary>A choice in Settings > Cleaning > Save a Detailed Report of Background Cleanings.</summary>
/// <summary>A choice in Settings > Backups > Keep Reports and Logs For.</summary>
/// <summary>An app Built-In Apps removed: its name, Store family name (for Get It Again) and when.</summary>
public sealed record RemovedApp(string Title, string FamilyName, DateTime When)
{
    public string WhenText => When.ToString("d");

    /// <summary>"Title|Family|yyyy-MM-dd;..." (at most 50 kept).</summary>
    public static string FormatList(IEnumerable<RemovedApp> list) =>
        string.Join(";", list.Take(50).Select(r => $"{r.Title.Replace("|", " ").Replace(";", " ")}|{r.FamilyName}|{r.When:yyyy-MM-dd}"));

    public static List<RemovedApp> ParseList(string? text) =>
        (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Split('|')).Where(p => p.Length == 3)
            .Select(p => new RemovedApp(p[0], p[1], DateTime.TryParse(p[2], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : DateTime.MinValue))
            .ToList();
}

/// <summary>A Warn Me When a Drive Is Almost Full choice (0 = Off).</summary>
public sealed record LowSpaceOption(int Gb, string Label)
{
    public override string ToString() => Label;
}
/// <summary>A Without Asking choice (Settings › General › Running Tasks).</summary>
public sealed record CloseChoiceOption(KodiakCleaner.Core.Util.CloseChoice Choice, string Label)
{
    public override string ToString() => Label;
}
public sealed record SnapDistanceOption(int Pixels, string Label)
{
    // A disabled drop-down shows ToString, not DisplayMemberPath.
    public override string ToString() => Label;
}
public sealed record SnapHoldOption(KodiakCleaner.Core.Util.SnapHold Hold, string Label)
{
    public override string ToString() => Label;
}
public sealed record BigCleaningOption(KodiakCleaner.Core.Util.BigCleaningAction Action, string Label)
{
    // A disabled drop-down shows ToString, not DisplayMemberPath.
    public override string ToString() => Label;
}

public sealed record KeepDaysOption(int Days, string Label)
{
    public override string ToString() => Label; // WPF ignores DisplayMemberPath for records in the closed drop-down
}

public sealed record DetailedReportOption(KodiakCleaner.Core.Util.DetailedReportFormat Format, string Label)
{
    public override string ToString() => Label;

    public static IReadOnlyList<DetailedReportOption> All { get; } =
        KodiakCleaner.Core.Util.CleanReportWriter.Formats.Select(f => new DetailedReportOption(f.Format, f.Label)).ToList();
}
