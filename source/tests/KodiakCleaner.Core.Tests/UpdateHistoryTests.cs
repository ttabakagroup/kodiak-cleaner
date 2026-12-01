using KodiakCleaner.Core.Tools.UpdateHistory;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>Update History (Ted, 2026-12-01): reading Windows' records, comparing version lists and putting them together.</summary>
public class UpdateHistoryTests
{
    private static readonly DateTime T0 = new(2026, 11, 30, 14, 0, 0);
    private static readonly DateTime T1 = new(2026, 12, 1, 15, 0, 0);

    private static SnapshotItem Item(string key, string name, string version, DateTime? date = null) =>
        new() { Key = key, Name = name, Version = version, Publisher = "Maker", InstallDate = date };

    private static ProgramSnapshot Snap(DateTime when, params SnapshotItem[] items) => new() { Taken = when, Items = items.ToList() };

    [Theory]
    [InlineData("7-Zip 24.08 (x64)", "7-zip")]
    [InlineData("7-Zip 23.01 (x64 edition)", "7-zip")]
    [InlineData("Mozilla Firefox (x64 en-US)", "mozilla firefox")]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.38.33130", "microsoft visual c++ 2015-2022 redistributable")]
    [InlineData("Notepad++ (64-bit x64)", "notepad++")]
    [InlineData("VLC media player", "vlc media player")]
    public void Program_names_group_without_versions_and_editions(string name, string key) =>
        Assert.Equal(key, UpdateHistoryText.ProgramKey(name));

    [Fact]
    public void Windows_update_titles_split_into_name_version_and_kb()
    {
        var cu = UpdateHistoryText.ParseUpdateTitle("2025-11 Cumulative Update for Windows 11 Version 24H2 for x64-based Systems (KB5068861) (26100.7171)");
        Assert.Equal("Cumulative Update for Windows 11 Version 24H2 for x64-based Systems", cu.Name);
        Assert.Equal("26100.7171", cu.Version);
        Assert.Equal("KB5068861", cu.Kb);
        Assert.Equal(HistoryCategory.WindowsUpdate, cu.Category);

        var defender = UpdateHistoryText.ParseUpdateTitle("Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.421.1234.0) - Current Channel (Broad)");
        Assert.Equal("Security Intelligence Update for Microsoft Defender Antivirus - Current Channel (Broad)", defender.Name);
        Assert.Equal("1.421.1234.0", defender.Version);

        var driver = UpdateHistoryText.ParseUpdateTitle("Intel Corporation - Display - 32.0.101.6078");
        Assert.Equal("Intel Corporation - Display", driver.Name);
        Assert.Equal("32.0.101.6078", driver.Version);

        var store = UpdateHistoryText.ParseUpdateTitle("9WZDNCRFJ3PT-Microsoft.ZuneMusic");
        Assert.Equal(HistoryCategory.StoreApp, store.Category);
        Assert.Equal("Microsoft.ZuneMusic", store.Name);

        // Every month's cumulative update groups as one "program".
        var older = UpdateHistoryText.ParseUpdateTitle("2025-10 Cumulative Update for Windows 11 Version 24H2 for x64-based Systems (KB5066835) (26100.6899)");
        Assert.Equal(UpdateHistoryText.ProgramKey(cu.Name, HistoryCategory.WindowsUpdate), UpdateHistoryText.ProgramKey(older.Name, HistoryCategory.WindowsUpdate));
    }

    [Fact]
    public void Store_package_names_give_key_name_and_version_and_skip_resource_pieces()
    {
        var calc = UpdateHistoryText.ParsePackage("Microsoft.WindowsCalculator_11.2405.2.0_x64__8wekyb3d8bbwe");
        Assert.NotNull(calc);
        Assert.Equal("microsoft.windowscalculator_8wekyb3d8bbwe|x64", calc!.Value.Key);
        Assert.Equal("11.2405.2.0", calc.Value.Version);
        Assert.Null(UpdateHistoryText.ParsePackage("Microsoft.WindowsCalculator_11.2405.2.0_neutral_split.scale-100_8wekyb3d8bbwe"));
        Assert.Null(UpdateHistoryText.ParsePackage("not a package"));
        Assert.Equal("Windows Calculator", UpdateHistoryText.PackageName("Microsoft.WindowsCalculator"));
    }

    [Fact]
    public void Installer_log_events_become_records_with_their_versions()
    {
        const string xml = """
            <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='MsiInstaller'/><EventID Qualifiers='0'>1033</EventID><TimeCreated SystemTime='2026-11-30T18:05:00.000Z'/></System><EventData><Data>7-Zip 24.08 (x64 edition)</Data><Data>24.08.00.0</Data><Data>1033</Data><Data>0</Data><Data>Igor Pavlov</Data><Data>(NULL)</Data><Data></Data><Binary></Binary></EventData></Event>
            <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='MsiInstaller'/><EventID Qualifiers='0'>1034</EventID><TimeCreated SystemTime='2026-11-29T10:00:00.000Z'/></System><EventData><Data>Old Tool</Data><Data>1.0</Data><Data>1033</Data><Data>0</Data><Data>Someone</Data></EventData></Event>
            <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='MsiInstaller'/><EventID Qualifiers='0'>1033</EventID><TimeCreated SystemTime='2026-11-28T10:00:00.000Z'/></System><EventData><Data>Broken</Data><Data>2.0</Data><Data>1033</Data><Data>1603</Data><Data>Someone</Data></EventData></Event>
            <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='MsiInstaller'/><EventID Qualifiers='0'>11707</EventID><TimeCreated SystemTime='2026-11-28T10:00:00.000Z'/></System><EventData><Data>Product: X -- Installation completed successfully.</Data></EventData></Event>
            """;
        var list = UpdateHistoryReader.ParseInstallerEvents(xml);
        Assert.Equal(3, list.Count);
        var zip = list[0];
        Assert.Equal(HistoryChange.Installed, zip.Change);
        Assert.Equal("24.08.00.0", zip.ToVersion);
        Assert.Equal("Igor Pavlov", zip.Publisher);
        Assert.Equal(DateTimeKind.Local, zip.When.Kind);
        Assert.Equal(HistoryChange.Removed, list[1].Change);
        Assert.Equal("1.0", list[1].FromVersion);
        Assert.True(list[2].Failed);
        Assert.Contains("1603", list[2].Detail);
        Assert.Equal("Failed: Installed", list[2].ChangeText);
        Assert.Empty(UpdateHistoryReader.ParseInstallerEvents("not xml <"));
    }

    [Fact]
    public void Windows_update_history_keeps_finished_ones_and_marks_failures()
    {
        var when = new DateTime(2026, 11, 20, 3, 0, 0, DateTimeKind.Utc);
        var list = UpdateHistoryReader.FromWindowsUpdate(new UpdateHistoryReader.UpdateRecord[]
        {
            new(when, "2025-11 Cumulative Update for Windows 11 Version 24H2 for x64-based Systems (KB5068861) (26100.7171)", 1, 2, 0),
            new(when, "Something", 1, 4, unchecked((int)0x80070643)),
            new(when, "In progress", 1, 1, 0),
            new(when, "Removed one (KB123456)", 2, 2, 0),
        });
        Assert.Equal(3, list.Count);
        Assert.Equal("KB5068861", list[0].Detail);
        Assert.Equal("26100.7171", list[0].ToVersion);
        Assert.True(list[1].Failed);
        Assert.Contains("0x80070643", list[1].Detail);
        Assert.Equal(HistoryChange.Removed, list[2].Change);
    }

    [Fact]
    public void First_check_records_install_dates_and_later_ones_what_changed()
    {
        var store = new UpdateHistoryStore(Path.Combine(Path.GetTempPath(), "uh-" + Guid.NewGuid().ToString("N")));
        try
        {
            Assert.Equal(1, store.Record(Snap(T0, Item("a", "Alpha", "1.0", new DateTime(2026, 1, 5)), Item("b", "Beta", "2.0")), []));
            Assert.Equal(HistorySource.InstallDate, store.Entries.Single().Source);

            // Alpha updated, Beta removed, Gamma and Delta installed.
            var added = store.Record(Snap(T1, Item("a", "Alpha", "1.1"), Item("c", "Gamma", "3.0"), Item("d2", "Delta 2.0", "2.0")),
                Array.Empty<HistoryEntry>());
            Assert.Equal(4, added);
            var byName = store.Entries.Where(e => e.Source == HistorySource.VersionCheck).ToDictionary(e => e.Name);
            Assert.Equal(HistoryChange.Updated, byName["Alpha"].Change);
            Assert.Equal("1.0 to 1.1", byName["Alpha"].VersionText);
            Assert.Equal(T0, byName["Alpha"].Since);
            Assert.Equal(HistoryChange.Removed, byName["Beta"].Change);
            Assert.Equal(HistoryChange.Installed, byName["Gamma"].Change);

            var again = UpdateHistoryStore.Load(store.Folder);
            Assert.Equal(store.Entries.Count, again.Entries.Count);
            Assert.Equal(T1, again.LastChecked);
            Assert.Equal(0, again.Record(Snap(T1.AddHours(1), Item("a", "Alpha", "1.1"), Item("c", "Gamma", "3.0"), Item("d2", "Delta 2.0", "2.0")), []));
        }
        finally { if (Directory.Exists(store.Folder)) Directory.Delete(store.Folder, true); }
    }

    [Fact]
    public void A_new_entry_with_the_same_name_counts_as_an_update()
    {
        var list = UpdateHistoryReader.Compare(Snap(T0, Item("{old}", "7-Zip 23.01 (x64)", "23.01")), Snap(T1, Item("{new}", "7-Zip 24.08 (x64)", "24.08")));
        var e = Assert.Single(list);
        Assert.Equal(HistoryChange.Updated, e.Change);
        Assert.Equal("23.01 to 24.08", e.VersionText);
    }

    [Fact]
    public void Exact_records_replace_a_checks_record_of_the_same_change()
    {
        var check = new HistoryEntry
        {
            Id = "check|1", When = T1, Since = T0, Change = HistoryChange.Updated, Source = HistorySource.VersionCheck,
            Name = "7-Zip 24.08 (x64)", FromVersion = "23.01", ToVersion = "24.08",
        };
        var msi = new HistoryEntry
        {
            Id = "msi|1", When = T0.AddHours(3), Change = HistoryChange.Installed, Source = HistorySource.InstallerLog,
            Name = "7-Zip 24.08 (x64 edition)", ToVersion = "24.08",
        };
        var date = new HistoryEntry
        {
            Id = "date|1", When = T0.Date, Change = HistoryChange.Installed, Source = HistorySource.InstallDate, Name = "7-Zip 24.08 (x64)", ToVersion = "24.08",
        };
        var shown = UpdateHistoryReader.ForDisplay([check, msi, date]);
        var one = Assert.Single(shown);
        Assert.Equal("msi|1", one.Id);
        Assert.Equal(HistoryChange.Updated, one.Change);
        Assert.Equal("23.01 to 24.08", one.VersionText);
        Assert.Empty(msi.FromVersion); // the stored record is left as it was

        // Outside the check's time span, both stay.
        var late = new HistoryEntry { Id = "msi|2", When = T1.AddDays(2), Change = HistoryChange.Installed, Source = HistorySource.InstallerLog, Name = "7-Zip", ToVersion = "24.08" };
        Assert.Equal(2, UpdateHistoryReader.ForDisplay([check, late]).Count);
    }

    [Fact]
    public void Kodiak_Cleaners_uninstall_folds_into_windows_installers_removal()
    {
        var own = new HistoryEntry { Id = "kc|1", When = T1, Change = HistoryChange.Removed, Source = HistorySource.KodiakCleaner, Name = "Tool", Detail = "Uninstalled from Kodiak Cleaner" };
        var msi = new HistoryEntry { Id = "msi|1", When = T1.AddMinutes(2), Change = HistoryChange.Removed, Source = HistorySource.InstallerLog, Name = "Tool", FromVersion = "1.0" };
        var one = Assert.Single(UpdateHistoryReader.ForDisplay([own, msi]));
        Assert.Equal("msi|1", one.Id);
        Assert.Equal("Uninstalled from Kodiak Cleaner", one.Detail);
    }

    [Fact]
    public void Programs_list_is_A_to_Z_and_the_report_is_csv()
    {
        var shown = new[]
        {
            new HistoryEntry { Id = "1", When = T1, Name = "zeta", Change = HistoryChange.Installed, ToVersion = "1" },
            new HistoryEntry { Id = "2", When = T0, Name = "Alpha, Inc. Tool", Change = HistoryChange.Updated, FromVersion = "1", ToVersion = "2" },
        };
        Assert.Equal(["Alpha, Inc. Tool", "zeta"], UpdateHistoryReader.Programs(shown).Select(p => p.Name));
        var csv = UpdateHistoryReader.ToCsv(shown).Split(Environment.NewLine);
        Assert.StartsWith("When,Between,Change,Type,Name", csv[0]);
        Assert.Contains("\"Alpha, Inc. Tool\"", csv[2]);
    }

    [Fact]
    public void Defender_definition_updates_are_recognised()
    {
        var e = UpdateHistoryReader.FromWindowsUpdate([new(T1, "Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.421.1234.0) - Current Channel (Broad)", 1, 2, 0)]).Single();
        Assert.True(UpdateHistoryText.IsDefinitionUpdate(e));
    }

    [Fact]
    public void The_daily_task_is_wired_up_and_removed_on_uninstall()
    {
        var service = Repo.Read("src", "KodiakCleaner.App", "UpdateHistoryService.cs");
        Assert.Contains("<ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>", service);
        Assert.Contains("<StartWhenAvailable>true</StartWhenAvailable>", service);
        Assert.Contains("<RunLevel>LeastPrivilege</RunLevel>", service);
        var uninstall = Repo.Read("src", "KodiakCleaner.App", "UninstallCleanup.cs");
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(uninstall, @"UpdateHistoryService\.RemoveTask").Count);
        Assert.Contains("UpdateHistoryService.SyncTask", Repo.Read("src", "KodiakCleaner.App", "Integration.cs"));
        var app = Repo.Read("src", "KodiakCleaner.App", "App.xaml.cs");
        Assert.Contains("UpdateHistoryService.RunFromTask()", app);
        Assert.Contains("UpdateHistoryService.StartIfOn", app);
        // Ted's defaults: the check while open is on, the daily task off.
        var settings = Repo.Read("src", "KodiakCleaner.App", "Settings.cs");
        Assert.Contains("public bool UpdateHistoryWhileOpen { get; set; } = true;", settings);
        Assert.Contains("public bool UpdateHistoryDaily { get; set; }\n", settings.Replace("\r\n", "\n"));
    }
}

/// <summary>Ted (2026-12-01): Kodiak Cleaner can open straight to the tray or minimized, from a setting or a switch.</summary>
public class OpenSwitchTests
{
    [Theory]
    [InlineData("--tray", OpenMode.Tray)]
    [InlineData("/silent", OpenMode.Tray)]
    [InlineData("-Minimized", OpenMode.Minimized)]
    [InlineData("/window", OpenMode.Window)]
    public void Switches_are_read_with_either_dash_or_slash(string arg, OpenMode mode) => Assert.Equal(mode, OpenSwitches.Parse(arg));

    [Fact]
    public void Switches_come_out_of_the_arguments_and_the_last_one_wins()
    {
        var (mode, rest) = OpenSwitches.Take(["--tray", "--page=cleaner", "--minimized"]);
        Assert.Equal(OpenMode.Minimized, mode);
        Assert.Equal(["--page=cleaner"], rest);
        Assert.Null(OpenSwitches.Parse("--page=tray"));
        Assert.Null(OpenSwitches.Parse("tray"));
    }

    [Theory]
    [InlineData(OpenMode.Tray, false, false, OpenMode.Tray)]        // a switch beats everything
    [InlineData(null, true, false, OpenMode.Minimized)]             // sign-in follows Start As
    [InlineData(null, false, false, OpenMode.Tray)]                 // every other start follows Open As
    [InlineData(null, false, true, OpenMode.Window)]                // opening a page or file shows the window
    public void Each_start_opens_the_way_it_should(OpenMode? asked, bool atSignIn, bool otherArgs, OpenMode expected) =>
        Assert.Equal(expected, OpenSwitches.Decide(asked, atSignIn, OpenMode.Minimized, OpenMode.Tray, otherArgs));

    [Fact]
    public void The_app_uses_the_decision_and_holds_pop_ups_for_a_minimized_start()
    {
        var app = Repo.Read("src", "KodiakCleaner.App", "App.xaml.cs");
        Assert.Contains("OpenSwitches.Decide(", app);
        Assert.Contains("if (openMode == OpenMode.Tray) _tray.StartHidden();", app);
        var window = Repo.Read("src", "KodiakCleaner.App", "MainWindow.xaml.cs");
        Assert.Contains("ShowStartPopups()", window);
        Assert.Contains("--tray", CommandLineHelp.OpenNote);
        Assert.Contains("Open Kodiak Cleaner As", Repo.Read("src", "KodiakCleaner.App", "Views", "SettingsView.xaml"));
    }
}

/// <summary>Kodiak Cleaner's own history (Ted, 2026-12-01): its starts in the activity log, and how it shows with Windows' records.</summary>
public class SelfHistoryTests
{
    private static readonly string[] Log =
    [
        "Kodiak Cleaner activity log for November 2026. It stays on this PC and is never sent anywhere.",
        "",
        "2026-11-02 09:00:00  Start       Kodiak Cleaner 0.9.20 Beta started (as a standard user, installed)",
        "2026-11-02 09:05:00  Cleaner     Cleaned 12 items",
        "2026-11-20 18:00:00  Start       Kodiak Cleaner 0.9.20 Beta started (as a standard user, installed)",
        "2026-11-20 18:30:00  Updates     Installing the update KodiakCleaner-Beta-0.9.23.msi",
        "2026-11-20 18:31:10  Start       Kodiak Cleaner 0.9.23 Beta started (as a standard user, installed)",
        "2026-12-01 17:20:00  Start       Kodiak Cleaner 0.9.24.3 Beta started (as administrator, portable)",
    ];

    [Fact]
    public void Reads_starts_and_installs_from_the_activity_log()
    {
        var (starts, installs) = SelfHistory.ReadLog(Log);
        Assert.Equal(["0.9.20", "0.9.20", "0.9.23", "0.9.24.3"], starts.Select(s => s.Version));
        Assert.Equal([new DateTime(2026, 11, 20, 18, 30, 0)], installs);
    }

    [Fact]
    public void Each_version_change_between_starts_is_an_update()
    {
        var (starts, installs) = SelfHistory.ReadLog(Log);
        var list = SelfHistory.FromStarts(starts, installs, "Kodiak Cleaner", "Ted Tabaka");
        Assert.Equal(2, list.Count);
        Assert.Equal(("0.9.20", "0.9.23"), (list[0].FromVersion, list[0].ToVersion));
        Assert.Equal(new DateTime(2026, 11, 20, 18, 30, 0), list[0].Since); // narrowed to the install line
        Assert.Equal(new DateTime(2026, 11, 20, 18, 31, 10), list[0].When);
        Assert.Equal(new DateTime(2026, 11, 20, 18, 31, 10), list[1].Since); // no install line: the start before
        Assert.All(list, e => Assert.Equal(HistorySource.AppStart, e.Source));
        Assert.All(list, e => Assert.False(e.IsExact));
    }

    [Fact]
    public void The_settings_note_is_skipped_when_the_log_has_that_start()
    {
        var (starts, installs) = SelfHistory.ReadLog(Log);
        var logged = SelfHistory.FromStarts(starts, installs, "Kodiak Cleaner", "");
        var noted = SelfHistory.Transition("Kodiak Cleaner", "", "0.9.20", null, "0.9.24.3", new DateTime(2026, 12, 1, 17, 20, 1));
        Assert.True(SelfHistory.AlreadyLogged(logged, noted));
        Assert.False(SelfHistory.AlreadyLogged([], noted));
    }

    [Fact]
    public void Going_back_to_an_older_version_is_a_change()
    {
        var e = SelfHistory.Transition("Kodiak Cleaner", "", "0.9.24", null, "0.9.23", new DateTime(2026, 12, 2, 8, 0, 0));
        Assert.Equal(HistoryChange.Changed, e.Change);
        Assert.Contains("older", e.Detail);
    }

    [Fact]
    public void The_log_and_the_settings_give_one_record_for_one_update()
    {
        var when = new DateTime(2026, 12, 1, 17, 20, 0);
        var a = SelfHistory.Transition("Kodiak Cleaner", "", "0.9.23", null, "0.9.24", when);
        var b = SelfHistory.Transition("Kodiak Cleaner", "", "0.9.23", null, "0.9.24", when.AddSeconds(1));
        Assert.Equal(a.Id, b.Id);
    }

    [Fact]
    public void Windows_Installer_record_wins_over_the_start_record_and_the_version_check()
    {
        var since = new DateTime(2026, 11, 20, 18, 0, 0);
        var start = SelfHistory.Transition("Kodiak Cleaner", "Ted Tabaka", "0.9.20", since, "0.9.23", new DateTime(2026, 11, 20, 18, 31, 0));
        var msi = new HistoryEntry
        {
            Id = "msi|1", When = new DateTime(2026, 11, 20, 18, 30, 40), Change = HistoryChange.Installed, Source = HistorySource.InstallerLog,
            Name = "Kodiak Cleaner", ToVersion = "0.9.23",
        };
        var shown = UpdateHistoryReader.ForDisplay([start, msi]);
        var only = Assert.Single(shown);
        Assert.Equal(HistorySource.InstallerLog, only.Source);
        Assert.Equal("0.9.20", only.FromVersion);
        Assert.Equal(HistoryChange.Updated, only.Change);
    }

    [Fact]
    public void Start_record_wins_over_the_version_check_that_saw_the_same_update()
    {
        var start = SelfHistory.Transition("Kodiak Cleaner", "", "0.9.23", new DateTime(2026, 12, 1, 9, 0, 0), "0.9.24", new DateTime(2026, 12, 1, 17, 20, 0));
        var check = new HistoryEntry
        {
            Id = "vc|1", Since = new DateTime(2026, 12, 1, 16, 0, 0), When = new DateTime(2026, 12, 1, 17, 21, 0), Change = HistoryChange.Updated,
            Source = HistorySource.VersionCheck, Name = "Kodiak Cleaner", FromVersion = "0.9.23", ToVersion = "0.9.24",
        };
        var date = new HistoryEntry
        {
            Id = "date|1", When = new DateTime(2026, 12, 1), Change = HistoryChange.Installed, Source = HistorySource.InstallDate,
            Name = "Kodiak Cleaner", ToVersion = "0.9.24",
        };
        var only = Assert.Single(UpdateHistoryReader.ForDisplay([start, check, date]));
        Assert.Equal(HistorySource.AppStart, only.Source);
    }

    [Fact]
    public void Summary_gives_first_use_and_the_newest_update()
    {
        var first = SelfHistory.FirstUse("Kodiak Cleaner", "", new DateTime(2026, 11, 2, 9, 0, 0), "0.9.20");
        var upd = SelfHistory.Transition("Kodiak Cleaner", "", "0.9.23", null, "0.9.24", new DateTime(2026, 12, 1, 17, 20, 0));
        var other = new HistoryEntry { Id = "x", When = DateTime.Now, Name = "Firefox", Change = HistoryChange.Updated, Source = HistorySource.InstallerLog };
        var (f, latest) = SelfHistory.Summary([first, upd, other], "Kodiak Cleaner");
        Assert.Same(first, f);
        Assert.Same(upd, latest);
        var (onlyFirst, none) = SelfHistory.Summary([first], "Kodiak Cleaner");
        Assert.Same(first, onlyFirst);
        Assert.Null(none);
    }

    [Fact]
    public void App_notes_its_version_at_each_start_and_shows_it_on_About()
    {
        Assert.Contains("UpdateHistoryService.NoteStart()", Repo.Read("src", "KodiakCleaner.App", "App.xaml.cs"));
        Assert.Contains("SelfRecords", Repo.Read("src", "KodiakCleaner.App", "UpdateHistoryService.cs"));
        Assert.Contains("InstalledText", Repo.Read("src", "KodiakCleaner.App", "Views", "AboutPage.xaml"));
    }
}

/// <summary>Scheduled Update Check (Ted, 2026-12-01): a Windows task on a schedule, off by default.</summary>
public class UpdateTaskScheduleTests
{
    [Fact]
    public void First_run_is_today_at_the_hour_or_tomorrow_when_it_has_passed()
    {
        Assert.Equal(new DateTime(2026, 12, 1, 18, 0, 0), KodiakCleaner.Core.Updates.UpdateTaskSchedule.FirstRun(new DateTime(2026, 12, 1, 17, 30, 0), 18));
        Assert.Equal(new DateTime(2026, 12, 2, 12, 0, 0), KodiakCleaner.Core.Updates.UpdateTaskSchedule.FirstRun(new DateTime(2026, 12, 1, 17, 30, 0), 12));
    }

    [Fact]
    public void Next_run_steps_by_the_interval()
    {
        var start = new DateTime(2026, 12, 2, 12, 0, 0);
        var week = KodiakCleaner.Core.Updates.UpdateTaskEvery.Week;
        Assert.Equal(start, KodiakCleaner.Core.Updates.UpdateTaskSchedule.NextRun(start, week, new DateTime(2026, 12, 1)));
        Assert.Equal(start.AddDays(7), KodiakCleaner.Core.Updates.UpdateTaskSchedule.NextRun(start, week, start.AddHours(1)));
        Assert.Equal(start.AddDays(14), KodiakCleaner.Core.Updates.UpdateTaskSchedule.NextRun(start, week, start.AddDays(10)));
        Assert.Equal(start.AddDays(3), KodiakCleaner.Core.Updates.UpdateTaskSchedule.NextRun(start, KodiakCleaner.Core.Updates.UpdateTaskEvery.ThreeDays, start.AddDays(3)));
    }

    [Fact]
    public void Choices_are_shortest_to_longest_and_every_hour_is_offered()
    {
        var days = KodiakCleaner.Core.Updates.UpdateTaskSchedule.Options.Select(o => (int)o.Every).ToList();
        Assert.Equal(days.OrderBy(d => d), days);
        Assert.Equal(24, KodiakCleaner.Core.Updates.UpdateTaskSchedule.Hours(System.Globalization.CultureInfo.InvariantCulture).Count);
    }

    [Fact]
    public void Off_by_default_removed_on_uninstall_and_explained()
    {
        var settings = Repo.Read("src", "KodiakCleaner.App", "Settings.cs");
        Assert.Contains("public bool ScheduledUpdateCheck { get; set; }\n", settings.Replace("\r\n", "\n"));
        Assert.Contains("public bool ScheduledUpdateInstall { get; set; }\n", settings.Replace("\r\n", "\n"));
        var uninstall = Repo.Read("src", "KodiakCleaner.App", "UninstallCleanup.cs");
        Assert.Equal(2, uninstall.Split("ScheduledUpdateCheck.RemoveTask").Length - 1);
        Assert.Contains("ScheduledUpdateCheck.SyncTask", Repo.Read("src", "KodiakCleaner.App", "Integration.cs"));
        Assert.Contains("Scheduled Update Check", Repo.Read("PRIVACY.md"));
        var task = Repo.Read("src", "KodiakCleaner.App", "ScheduledUpdateCheck.cs");
        Assert.Contains("<RunLevel>LeastPrivilege</RunLevel>", task);
        Assert.Contains("<RunOnlyIfNetworkAvailable>true</RunOnlyIfNetworkAvailable>", task);
    }
}
