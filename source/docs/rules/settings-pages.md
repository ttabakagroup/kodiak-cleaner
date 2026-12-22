# Settings Pages

Part of the project rules ([CLAUDE.md](../../CLAUDE.md)). Read before changing: Settings sidebar, card layout, A to Z cards, Settings search, Reset to Default, footer.

- Settings sidebar (2026-10-23 review; Sort By, Ted 2026-10-23; Tools and Help > Command Line added in 0.9.1 Beta): headings "", Personalize, Protect, Help (Ted removed the Developer heading and Developer Tools page in 0.9.0 Beta: no plan preview, no dev-only hooks; a test checks). Its Sort By dropdown
  is Default (General first, then the most used pages, the order of the `Add` calls) or A to Z under each heading (`SettingsSort` in the ini);
  Settings opens on General.
  Help has FAQ (`faq.md`, questions A to Z): keep its answers true to the code whenever a feature changes. A test (`StaysCurrentTests`) checks the order, that Getting Started lists every sidebar page, and that every
  Backups folder is a `DataFolders.BackupKinds` entry named in both privacy policies (never `Path.Combine(Settings.Data.Backups, "...")`).
  Check for Updates is a large button on About right below the version card (Ted, 0.8.41; on the right with the text beside it, 0.8.42), and also stays under Settings > Updates;
  the automatic-updates switch is only in Settings.
- Settings pages are titled cards of related switches. The logo dances on hover/click (sidebar and Getting Started, `LogoDance`) unless animations are off: the Animations switch (Settings > Appearance > Motion) and Windows animation effects both gate `Motion.Enabled`.
- Settings layout (tidied 2026-12-09, Ted: "clean up the toggles and sections"): every setting row is title + help on the left, the
  control docked right (switch, `SettingChoice` dropdown at least 220 wide so their edges line up, segments, button); cards open with
  `IntroText` and a `FirstSettingRow`. A setting that only works when the one above it is on (or a choice that belongs to it) is a
  `SubSettingRow` with `SubSettingTitle` right under it, no line between, bound IsEnabled to the parent; `SettingRow` dims itself at 50%
  when disabled, so never hide a dependent setting. Sub-settings aren't counted in the A to Z order. Cards by job (regrouped Ted 2026-12-16, "group similar settings"; `Related_settings_sit_together`): General = Opening Kodiak
  Cleaner, Pop-Ups and Alerts, Running Tasks, Settings Search, System Tray, Window, Windows Integration; Cleaning = Automatic Cleaning (incl.
  background reports, moving icon), Cookies to Keep, Keep Recent Files, Safety; Tools = Ready Tools, Reminders for Tools That Are Due, Simple
  and Advanced Views, Time Guide, Sidebar (every sidebar setting + the tool list; last on purpose, the test allows it); Advanced =
  Administrator Rights (Always Start as Administrator, Skip UAC, Start as Administrator Without Asking, which needs Start When Windows
  Starts), Reset to Default; Backups (key application; --page=backups works too; the old Registry page is gone) = Backups, Logs and
  Reports, Before You Uninstall (Store), Registry Backups, Your Settings; Command Line opens with Command Line Settings (Run Kodiak Cleaner
  From the Command Line, Show Progress on the Command Line). One Start Kodiak Cleaner When Windows Starts switch with Open As When Windows Starts under it (StartInTray stays in the
  view model for Close/Minimize to System Tray).
- Settings cards A to Z (Ted, 0.8.63): every Settings card, and every setting inside a card, is A to Z (a test checks); Reset to
  Default stays the last card in Advanced. Row hover details (0.8.63): Registry, Startup and Programs rows use the DetailsRow style,
  whose tooltip is the item's Details (DetailText.Lines).
- Settings audit (Ted, 2026-12-14): Skip the User Account Control Prompt is a sub-setting of Always Start as Administrator and only acts
  with it on (`Settings.Load` turns AlwaysAdmin on for an old SkipUac-only ini); Show Running Tasks First sits under Open To, Restore
  Favorites under Favorites Order. Every settings card opens with an `IntroText` line, never a hand-made Caption (`SettingsAuditTests`).
- Settings search (Ted, 0.8.45): a `SearchBox` above General filters the Settings sidebar (`SettingsSearch`: every word must appear in the page's title,
  description or labels). Labels are read from the page templates themselves on the first search, so new settings are found automatically.
  While it has words, the page on screen shows only matching settings (Ted, 2026-12-09; `SettingsPageFilter` in Core decides, `SettingsView.Filter.cs`
  reads the realized page: Card borders, their SectionTitle, RowDivider lines, SettingTitle sub-headings, loose text, rows and plain ItemsControl
  lists entry by entry). Hidden parts get Visibility Collapsed and their old value or binding back afterwards. A note with Show All sits above the page;
  a page whose name matches, or that shows nothing matching, stays whole; when the open page doesn't match, the first matching page opens.
  Keep settings pages as cards whose rows are direct children of the card's panel so the filter sees each setting.
  Sections (Ted, 2026-12-09): while searching, the sidebar lists results in titled sections Recent, Most Changed, Exact Matches, Similar Settings
  (`SettingsFinder` in Core, a setting shows in one only); with no words only Recent and Most Changed show above the pages. Similar = related words
  from `SettingsRelated.Groups` (whole words, short lines only; cards with no settings match related words by name only). The open page shows exact
  matches, and similar ones only when it has no exact match. Clicking a result adds it to Recent and scrolls to the row with a tint. A change counts
  only when the control is under the mouse or has keyboard focus. Settings > General > Settings Search turns each section off ([Settings Search]).
  Linux and Mac have the same sections, options and related-word list.
  The Check for Updates interval is a dropdown (Ted, 0.8.45) so more choices fit.
- Reset to Default for all settings is the last card in Settings > Advanced (Ted, 0.8.59; was on the Developer page in 0.8.55, removed
  in 0.9.0 Beta, and replaces the old Reset Settings row in Application). `Settings.Reset` keeps the supporter code but starts LaunchCount again
  (Ted, 0.8.60), then `Donation.SupporterTurnsPromptOff` keeps Supporters' reminder off.
- Settings footer, two lines: `Copyright © 2026 TED TABAKA.` then `Free and open source under the MIT License.`
  No Terms of Use link there (Ted removed it); Terms of Use and Privacy Policy are pages under Help.
- Missing-settings audit (Ted, 2026-12-19, doc https://claude.ai/artifact/EvVUS7YufH1H7K4TyAySHK): Use Defaults is a LinkButton (E777) always in
  view under the Settings list, running the same `Reset` as Reset to Default (which stays last in Advanced). Backups adds Keep Backups For
  (`[General] KeepBackupsDays` 0/30/90/365, Core `BackupRetention`: pruned at start by `BackupKeep`, newest file per folder always kept) and
  Where They're Kept > Change / Use Default (`[General] DataFolder`, `DataFolders.MoveAll` never overwrites, then restarts). Tools page starts
  with Lists and Tables > Remember How Lists Are Sorted (`[Layout] RememberSorts`/`Sorts`, `Views/SortMemory` on every DataGrid through the
  shared style; the key is the page plus x:Name or index; restored by invoking the heading click so pages with their own sorting keep it).
  Tools' last choices go in `[Tool Choices]` through `ToolMemory` (duplicates.*, largefiles.*, crashwake.*, services.showwindows, hash.kind,
  taskmanager.speed/hidden); Reset clears them. Drive Wiper deliberately remembers nothing.
- Guards and Lock (key guards, Protect; Ted 2026-12-20, thread "Explore guard features for other tools"): Guard My Choices card (one switch
  `[Guards] On`, each guard a sub-setting, `[Guards] Off` keys; Core `ChoiceGuards`, App `ChoiceGuard`, state in Backups\Guards\guards.json,
  reports under Reports\Guard My Choices, notices kind Guard My Choices) and Kodiak Lock card (Lock Risky Tools `[Kodiak Lock]` On/Hash/Tools/
  LockAgainAfter/UseWindowsHello; PBKDF2 hash only, never the PIN; `LockGate` in MainViewModel.OnNavigated and tool commands; every change
  that weakens it asks the PIN; Use Defaults keeps it). Guards only act on choices made in Kodiak Cleaner and a guard's first look only records.
  Windows Hello is called through raw WinRT COM (`WindowsHello`, IIDs from Core `WinRtIid`), no SDK projection. Linux and Mac have the same page.
