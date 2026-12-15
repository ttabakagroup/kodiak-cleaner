# Kodiak Cleaner: Project Rules

Kodiak Cleaner is Ted Tabaka's Windows cleaner: C# .NET 10 (LTS) WPF app (`src/KodiakCleaner.App`), logic in
`src/KodiakCleaner.Core`, xunit tests in `tests/`, WiX v5 MSI in `installer/`. It follows Ted's app standard:
privacy first, local first, security paramount, convenient, practical and useful to everyone.

## Privacy and Safety
- No telemetry, analytics, crash reporting, ads, upsells or background services. Nothing is sent automatically (a usage or log report goes
  only when the person reads it and presses Send).
- The only network uses are Flash from a Link and Download Linux (Archives and Discs, downloads the person starts; `LinuxImages` reads only the project's own listing and checksum list, https, and deletes a download whose SHA-256 doesn't match) and the update check on the website (`UpdateManifest`, https://www.kodiakcleaner.app/updates/<channel>.json, beta.json for the Beta, since 0.8.40
  because the GitHub repo went private; Ted), off by default and only on request. Any new online feature
  must be off until turned on, explained where it's turned on, and added to PRIVACY.md and store-assets/privacy-policy.html.
- Usage and log reports (Ted, 2026-12-11: "send usage reports directly to me, if they wish ... opt-in, with the user explicitly requesting it"):
  the only thing Kodiak Cleaner sends about the PC. Settings > Contact & Feedback > Send a Report Directly has Send Usage Report and Send Log
  Report; the error pop-up (`Dialogs.Problem`) offers Send Log Report too. Each opens `ReportWindow`, which shows every word (user folder, user
  name and PC name replaced), takes an optional note and reply address, and posts only on Send (`SendReports.SendAsync` -> Core
  `ReportSender`, https://www.kodiakcleaner.app/api/report, website/functions/api/report.js, which emails Ted through Resend and stores
  nothing). Never send one on a timer, at start, from the command line or without the window (`UsageReportTests` checks the callers).
  Usage counts are Core `UsageCounts` in `[Usage]` (pages opened from OnNavigated, tools from `DueToolsWatch.Ran`, days used from
  `Donation.CountLaunch`); cleanings come from Cleaning Reports' records. A Usage Report holds `AppInfo.Details`, counts and choice-only
  settings (`SendReports.SettingsList`), never paths, names or codes. Log Report = recent errors; Advanced adds this month's activity log and
  the newest run log (newest lines kept, 190,000 characters at most). Linux and Mac have the same window and endpoint.
- No remote resources (CDNs, web fonts). Fredoka Regular + SemiBold and its OFL are bundled (`Assets/Fonts`); icons are Segoe Fluent Icons from Windows.
- Settings go in `KodiakCleaner.ini` next to the exe, always read and written through Core `SettingsFile` (Ted, 0.9.35: written locked, read with retries, so a copy starting mid-save never takes defaults; when it can't be read, `Settings.LoadProblem` blocks `Save` and `Integration.SyncAll`, so defaults never turn off Windows registrations). Backups and logs go in `Settings.Data` (`DataFolders`, Ted 0.8.36):
  `Documents\Kodiak Cleaner` for an installed copy (AppData\Local\Kodiak Cleaner only if Documents can't be written), beside
  the exe for a portable copy, with `Backups\{Drivers, Event Logs, Mass Rename, Programs History, Registry, Scheduled Tasks, Settings, Startup History}`, `Logs\` and `Reports\` (System Information exports, Ted 0.8.46).
  Nothing else in AppData. Never write user data into Program Files (only KodiakCleaner.ini is writable there).
- `ActivityLog` writes one plain-text file per month in Logs (12 kept): counts, sizes and item names only, never file
  contents; Settings > Application > Keep an Activity Log turns it off. Log every user-visible change it makes.
- Uninstall leaves nothing behind (Ted, 0.8.36): the MSI runs `KodiakCleaner.exe --uninstall-user` (as the user: HKCU
  entries, update temp folder, asks whether to delete Documents\Kodiak Cleaner) and `--uninstall-system` (elevated: the
  Task Scheduler folder), only on REMOVE=ALL and never on upgrade (0.8.47: the exe also skips it while two products with our
  upgrade code are registered, `UninstallCleanup.IsUpgrading`, since Wine runs it mid-upgrade). Anything new the app registers with Windows must be
  removed there too. Cleanup must never show an error or block the uninstall.
- Microsoft Store copy (MSIX, 2026-10-26; manifest and build script in the repo's packaging/store/): `Integration.Kind` is
  Portable, Installed (MSI) or Store (package identity via `GetCurrentPackageFamilyName`); the rules are in Core `InstallKinds`.
  The Store copy keeps KodiakCleaner.ini in its package LocalState, backups in Documents\Kodiak Cleaner, never checks or installs
  website updates, has no Skip UAC, administrator schedules or Driver Cleaner Safe Mode restart, and anything Windows starts
  (Run value, tasks, RunOnce, Recycle Bin verb, Restart as Administrator) uses `Integration.LaunchPath` (the app alias), never
  `ExePath`. A Store uninstall never runs --uninstall-user/system, so Settings > Application > Remove Windows Changes does that
  work; anything new registered with Windows must be removed there too.
  No Windows 11 short-menu command: a packaged IExplorerCommand (0.9.3 Beta) never showed on the Recycle Bin (Ted's test,
  2026-10-26), and ExplorerCommandHandler on the verb hid it from Show More Options too. Don't try either again.
- Every registry change is backed up to a `.reg` file first. Removed files go to the Recycle Bin where possible.
- The installed copy's KodiakCleaner.ini is writable by every account (the MSI's PermissionEx on that one file only; nothing else in
  Program Files is), so an administrator copy treats it as untrusted (audit, 2026-12-05): nothing Windows later runs with full rights
  (IFEO, HKLM Run, task commands) may come from it, and Task Manager's remembered priorities only touch programs in this sign-in session.
- Update files are signed (audit, 2026-12-05, Core `UpdateSignature`): the publish workflow signs updates/*.json with the
  UPDATE_SIGNING_KEY secret (`printf '%s\n'` lines = `UpdateSignature.Payload`); once keys/update-public.pem exists the app
  embeds it and ignores an update file without a valid signature (and publish fails if the secret is missing). Ted makes the key
  with `tools/SupporterCodes make-update-key` or the one-click `tools/MakeUpdateKey` exe (2026-12-10, publish it win-x64 single-file and hand it
  to him; it saves the pair beside itself, copies the private key and opens GitHub's New secret page); never make or hold his private key.
  The same key signs updates/linux.json and updates/mac.json (channel "linux"/"mac", AppImage/deb or DMG/ZIP in the msi/portable lines).
- CSV exports go through Core `CsvCell.Of` (formula guard); a test fails on hand-rolled CSV quoting.

## Interface
- Colors only from the Honey (default), Classic, Glacier and Lagoon theme dictionaries in `Themes/` and the accent shades
  (`Core/Appearance/AccentShades.cs`, used by `AccentColors.cs`); no colors anywhere else (a test enforces this). Only colors and corner
  radii differ between themes: every scheme uses the built-in Fredoka (Regular and SemiBold) for all text (Ted, 0.9.7, so switching never changes sizes or boldness). The theme colors match the standard's `tools/design/theme.css` exactly (a test checks; run
  `python3 tools/design/check_contrast.py tools/design/theme.css` after any color change: WCAG 2.2 AA). Honey is free; Classic, Glacier and
  Lagoon are Supporter themes (standard, 0.8.31; Lagoon 0.8.74) and fall back to Honey without a code. Accent colors (theme's own, Windows, Blue, Teal, Green,
  Purple, Pink, Orange, Slate) are free and adjusted per theme and mode; swatches are 28px with a ring and a checkmark when chosen.
  The scheme's own accent is always the first swatch (Ted, 0.8.32); a built-in swatch of the same color (`AccentShades.SchemeSwatch`:
  Classic = Blue) is hidden in that scheme and a saved choice of it means the scheme's own accent.
- About is its own sidebar entry under Settings (Ted's choice), not a page inside the Settings sidebar.
- Settings sidebar (2026-10-23 review; Sort By, Ted 2026-10-23; Tools and Help > Command Line added in 0.9.1 Beta): headings "", Personalize, Protect, Help (Ted removed the Developer heading and Developer Tools page in 0.9.0 Beta: no plan preview, no dev-only hooks; a test checks). Its Sort By dropdown
  is Default (General first, then the most used pages, the order of the `Add` calls) or A to Z under each heading (`SettingsSort` in the ini);
  Settings opens on General.
  Help has FAQ (`faq.md`, questions A to Z): keep its answers true to the code whenever a feature changes. A test (`StaysCurrentTests`) checks the order, that Getting Started lists every sidebar page, and that every
  Backups folder is a `DataFolders.BackupKinds` entry named in both privacy policies (never `Path.Combine(Settings.Data.Backups, "...")`).
  Check for Updates is a large button on About right below the version card (Ted, 0.8.41; on the right with the text beside it, 0.8.42), and also stays under Settings > Updates;
  the automatic-updates switch is only in Settings.
- Slogan (`AppInfo.Slogan`, Ted's exact words): "Not a Crap Cleaner. A Cleaner App, Built Around What Matters."
- `why-it-was-made.md` is Ted's own story. Change its wording only when Ted asks (0.8.4: light edit, no em dashes, "Kodiak Cleaner"
  wherever it said Cleaner; 0.8.13: light wording edit at Ted's invitation, his voice and first person kept; 0.8.25: opens "For well over two decades", Ted's words; 0.8.57: replaced word for word with Ted's new text, heading "Built Around What Matters.", ending with a donation ask; 0.8.120: Ted OK'd "supporting it on Ko-fi" in place of "making a donation"); it shows under Settings > Help > Why It Was Made, in larger text (17, Ted, 0.8.24).
- Tools must stay local and reversible: read-only, or removals go to the Recycle Bin after a confirm. Browser
  Extensions only lists; removal happens in the browser. Empty Folders never searches Windows, program folders or any user's AppData (0.8.48), as a starting point or inside one (`EmptyFolderFinder.Find`/`IsStillEmpty` take the protected list), and never lists Desktop, Documents and the other Windows user folders (the kept list; searched inside). Large Files skips Windows, program folders and hidden/system files. As administrator a whole NTFS drive is listed from its file table (`NtfsFileTable.TryListDrive`, same folders and files left out); otherwise the top folders are walked four at a time (speed review, Ted 2026-12-11).
  Scheduled Tasks turns tasks on or off and hides Windows tasks unless asked. Delete (Ted, 2026-10-23) always saves the task's XML to
  Backups\Scheduled Tasks first (`ScheduledTaskBackups`, index.json keeps each file's task path) and skips a task whose backup fails;
  Restore re-registers it in its old folder (backing up and replacing a task of the same name). Password-logon tasks can't be restored
  from here (the password isn't in the XML); the message points to Task Scheduler's Import Task. Back Up, Delete and Restore warn
  first when a picked task is password-protected (`ScheduledTaskTools.PasswordCaution`, Ted 2026-10-23).
- Drive Wiper (2026-10-12): `DriveMedia` reads each disk's type from the storage stack (NVMe bus, seek penalty, USB/SD bus; no WMI).
  Entire Drive works on whole physical disks (`DriveWiper.ListDisks`/`EraseAsync`): a disk is refused when any letter on it is protected
  (`ProtectedReason`: Windows, Kodiak Cleaner's drive, page file, user folder, programs), when it holds the start-up partition
  (HKLM\SYSTEM\Setup SystemPartition) or a volume spanning disks. It fails closed (`DiskGuard.Judge`, pre-Beta review 2026-10-25): when the disk under
  the Windows, exe, user profile, Program Files or any page-file drive (`DriveWiper.KeptDrives`), or the start-up disk, can't be found, every disk is refused.
  A write error mid-overwrite throws `PartialWipeException` (logged, "Partly Erased", `WipeMethods.PartialWipeText`), never "Not Erased"; diskpart runs
  afterwards only when the same disk (number, model, serial, size) is still attached. Drive names are ASCII only (`DiskFormat.IsLabelChar`); the script is written as ASCII. Every volume on it is locked and dismounted, then hard drives and flash
  drives get `Overwriter` passes (1 Pass (Zeros), DoD 5220.22-M 3, ECE 7; last pass read back) and SSD/NVMe get IOCTL_STORAGE_REINITIALIZE_MEDIA
  (crypto, then block, then default; random overwrite if refused). Wipe Type (Ted, 2026-10-12): Quick = partition data only, Thorough =
  zeros (built-in secure erase on SSD/NVMe), Secure = the Security choice incl. 30 Passes (DoD pattern x10, labelled "not a standard").
  diskpart clean always removes MBR/GPT and boot sectors; Leave It Uninitialized Like a New Drive stops there, otherwise
  `DiskFormat` (GPT/MBR, NTFS/exFAT/FAT32, label; `FormatProblem` refuses MBR over 2 TB and FAT32 over 32 GB). Three checks:
  summary Warn, type each drive's disk number, type ERASE.
  Never test it against a real drive (Wine included). Free space wiping uses the same DoD patterns.
  Progress (Ted, 0.8.113) has its own card at the top of the page, above the scrolling area and only for the wipe: drive, pass/step,
  big bar and percent, elapsed and time left (from the wipe's `RunningTask`), Stop; afterwards the result until the next wipe or Refresh.
  Drive check (Ted, 0.8.114, `DriveHealthCheck`/`SurfaceScan` in Core): Check the Drive Afterwards (default off since 0.8.116) after each wipe and
  setup, Entire Drive only. The same scan without a wipe is Drive Health's Run Surface Test (`DriveHealthViewModel.SurfaceTestAsync`, `DriveHealthCheck.ScanDisk`; Ted 2026-12-06, was Integrity Check's Scan Every Sector since 0.9.37). Health from `IntegrityCheck.ReadStorageRows` (MSFT_PhysicalDisk +
  StorageReliabilityCounter) plus ATA attributes 5/197/198 and PredictFailure from root\wmi, the disk's own System log events
  (`ParseDriveEvents(xml, disk)`, 30 days), and a read-only scan of \\.\PhysicalDriveN (GenericRead only, 1 MB aligned reads, failed
  blocks re-read in 64 KB pieces, slow = 1 s or 10x typical and 200 ms, gives up at 100 areas or 64 MB). A wipe that verified its last
  pass skips the scan (the read-back counts). Verdict Healthy/Warning/Failing with plain reasons, shown in the progress card, logged and
  saved to Reports\Integrity Check. Never write during a check; a test keeps GenericWrite and writes out of DriveHealthCheck.cs.
  Drive Health page (Ted 2026-12-06, key `drivehealth`; Core `DriveHealthTool.cs`, `DriveHealthReader.cs`, `DriveHealthInsights.cs`,
  `DriveHealthLog.cs`): per-drive log `<root>\<Model Serial>\History.jsonl` in %ProgramData%\Kodiak Cleaner\Drive Health (portable:
  data folder\Drive Health Logs). Folder ACL is protected: SYSTEM full, Administrators/Users read + create + AppendData, nobody Delete;
  write only through `DriveHealthLog.AppendText`/`WriteNew`. Each line has Prev + Hash (SHA-256 of the raw line without its Hash
  field); `DriveHealthHistory.Verify` reports changed/removed lines. Never rewrite or trim the log. The only GenericWrite handles are
  in `DriveSelfTest` (0xD4 self-test, 0xD5 READ LOG); a test checks this. Repair Bad Blocks only opens Integrity Check
  (`PrepareBadSectorRepairAsync`); it never writes sectors itself.
  Scans (Ted 2026-12-06): `DriveHealthScanner` (App, no UI) does quick/deep scans, judging, logging and reports for the page, `/drivehealth`
  (`DriveHealthCommand.cs`, partial `Cli`) and the scheduled tasks `<Id>\Drive Health Quick Scan`/`Deep Scan` (`/drivehealthscan:quick|deep`,
  `DriveHealthScan.TaskXml` in Core; deep = administrator only, mains power, P3D). Simple/Advanced is ToolView("drivehealth") ([Layout] ToolViews, Open Tools In); [Drive Health] holds the schedule.
  Layout (Ted, 0.8.115; Step 4 0.8.119): Entire Drive is four numbered step cards (1 Select the Drive, 2 Wipe and Format, 3 After the
  Wipe, 4 Actions: warning, Wipe, Open Reports); Free Space Only keeps one card. Users see `WipeMethod.Firmware` as "Built-In Secure Erase", never
  "firmware erase" (people read it as erasing the firmware); say it wipes the data and the drive keeps working. Open Reports opens
  Reports\Integrity Check (progress card after a check, Step 4: Actions, and Integrity Check's details card). A PaneRows divider ("wiper")
  sits between the progress card and the settings; it and the card hide together and the settings then span all rows.
  Ted, 0.8.118: the progress card has an X (only when nothing is running) that hides the card and the divider; Step 2 has a
  "Giving This Drive Away or Selling It?" tip per drive type, and a Quick confirmation ends with the give-away warning.
  Ted, 0.8.116: defaults (nothing on the page is saved) are Wipe Type Quick, Leave It Uninitialized off, Check the Drive Afterwards off,
  Name the Drive off (0.8.117; was on). The drive name follows the ticked drive's type (`WipeMethods.DefaultLabel`: Flash Drive, Hard Drive, USB Drive, SSD,
  USB SSD; 11 characters at most) until typed over, never "Wiped"; unticking Name the Drive blanks the box and diskpart gets no label=.
  `DiskFormat.SafeLabel`: 32 characters on NTFS, 11 on exFAT/FAT32, capitals on FAT32. Step 1's table grows to ~10 rows (MaxHeight 460)
  and the wheel scrolls the page unless the table itself still has rows to scroll; a click anywhere on a row ticks it (the shared RowActions
  since 0.9.25); two or more ticked shows `WipeMethods.SelectedWarning` in Step 1 and Step 4. Each row's info button
  opens `DriveDetailsWindow` (`DriveDetails` in Core: MSFT_PhysicalDisk/MSFT_Disk/MSFT_Partition, the drive health report,
  ParseDriveEvents; queries only, never opens the disk), with Copy.
- Defrag and TRIM (2026-10-12, `DriveOptimizer`): Windows' own defrag.exe only; hard drives /D (NTFS/FAT), SSD and NVMe /L, unknown /O, flash
  drives Not Needed. Analyze (/A) only for hard drives. One drive at a time; needs administrator rights.
- Every setting is a toggle switch; checkmarks only for batch selections (pick items, then act). One-of-several
  choices (color scheme, accent color, light or dark) use tiles, swatches or segmented buttons.
- Title Case (Ted's rule, stricter than the standard) for page names, card titles, headings, field labels, column
  headers, buttons, switches and option labels. Sentences (help text, captions, hints) stay sentence case. Use the
  `PageTitle`, `SectionTitle` and `SettingTitle` styles; the test also checks every Button/CheckBox/RadioButton label and (0.8.24)
  labels set in code (prompts, folder pickers, Sort By, table values like All Users). Getting Started's Features list stays A to Z and current.
- Main sidebar: Favorites at the top (Ted, 2026-10-23; was the Cleaning heading), fixed, with only the Tools list below scrolling. Default
  favorites, always in this order: Cleaner, Registry, Startup, Programs (`SidebarFavorites.Default`). Any page in Favorites or Tools can be
  pinned or unpinned (right-click, or drag in or out of Favorites) and moved (Move Up/Down, or drag); pinned pages leave Tools, which is
  A to Z until a tool is dragged (`ToolsOrder=<page keys>`; Reset Tools Order under the last tool puts Favorites back to the default four in order, Favorites Order to Default, and Tools A to Z (Ted 2026-10-24), Ted
  2026-10-23). Hidden tools (Ted, 0.9.1 Beta): Settings > Tools (key `tools`, under the "" heading) lists every pinnable page A to Z with a
  switch, all on by default; off (or right-click > Hide from Sidebar) saves the key in `[Layout] HiddenTools` and leaves it out of Favorites,
  Tools and the jump list. Hidden keys stay in Favorites/ToolsOrder (`SidebarFavorites.MergeHidden` puts them back after a pin, unpin or move),
  so turning one on restores its place; Show Every Tool and Reset to Default clear the list. A hidden page still opens (--page=, jump list,
  links) with a Notice saying it's hidden; Home opens the Cleaner, else the first page shown, else Settings > Tools; with every tool hidden the
  sidebar says so with Choose Tools. Hiding never affects the command line, schedules or Clean When Windows Starts. Sidebar dragging tracks the mouse itself, never OLE drag and drop: as administrator `ElevatedFileDrop` revokes the window's
  drop target. Saved as `[General] Favorites=<page keys>` and `FavoritesOrder=Default|AToZ`; Settings > General > Sidebar has Favorites Order
  (Default Order or A to Z) and Restore Default Order; Reset to Default resets them. Tools open by default (Ted, 0.8.11; folding is remembered as `ToolsOpen`).
  Bottom right of the sidebar: the paperclip (on its side = locked at the default 310 width, upright = drag the edge, 240 to 480)
  above the collapse button (icons only, 84 wide, bigger centered icons; every nav entry has its name as a tooltip).
  A divider with space above it separates Settings and About from the scrolling list (Ted, 0.8.29). The standard-user bar uses AccentTint, Line and Text, not Warn colors.
- Tool headings and Find a Tool (clarity review, 0.9.42): `Core/Util/ToolGroups.cs` maps every sidebar key to a heading and everyday
  keywords; a new tool needs both (ToolGroupsTests). With Settings > General > Group the Tools on (default), ArrangeSidebar stable-sorts
  Tools by heading and sets `NavPage.GroupHeader` on each heading's first tool; moves and drags stay inside the heading. Find a Tool
  (`MainViewModel.FindText`, Ctrl+K) filters Favorites and Tools with `ToolGroups.Matches`; dragging and Move Up/Down are off while it filters.
- Administrator rights (Ted, 2026-10-23): running as a standard user, a page that needs administrator rights or runs faster with them shows
  the bar at the top with its own short lists (Needs Administrator Rights / Faster as Administrator, from `AdminNeeds.cs`, pages A to Z) and
  Restart as Administrator, which reopens on the same page (`--page=`); other pages show no bar. A step that can't run without the rights
  calls `Elevation.OfferRestart(why)` (Not Now | Restart as Administrator), never a plain Dialogs.Error that says to restart. `AdminNoticeTests`
  fails when a page checks `IsAdministrator`, says it needs administrator rights or offers the restart without an AdminNeeds entry.
  Width, lock and collapse are saved in the ini. Settings > General > Sidebar: Adjustable Sidebar Width and Show the Paperclip (0.8.12).
- Refer to the app by name ("Kodiak Cleaner", `AppInfo.Name`), never "the app". Since 0.8.7 the shown name never
  includes the channel (Ted's choice); the channel appears in the version ("0.8.7 Dev") and the About chip. Plain hyphens in names.
- Never mention Ted's other apps. Logo (0.8.5, designed at Ted's request, approved by Ted 2026-10-04): a computer with bear ears,
  a bear face on the screen and a sparkle. Source `Assets/logo.svg`; `app.ico`, `logo.png` and the installer's
  `WixUIDialog.bmp`/`WixUIBanner.bmp` are rendered from it. Don't redesign it without Ted. Named PCSweep until 0.8.2.
- The MSI installs every channel to `Program Files\Kodiak Cleaner` (Ted's choice) with one shared upgrade code, so
  channels replace each other rather than sitting side by side.
- Ted's name in the app and docs is "Ted Tabaka" (copyright holder too), never his full name.
- Tables: alternating rows (`RowAlt`), `RowHover`, `RowLine` and a draggable `ColumnDivider` in the header only, all theme
  tokens. Batch actions use a fixed 48px checkbox column (`CanUserResize=False`, `CheckColumnHeader`, no divider; header box
  selects all) plus buttons above the table and a right-click menu; switches go at the right end.
- Settings pages are titled cards of related switches. The logo dances on hover/click (sidebar and Getting Started, `LogoDance`) unless animations are off: the Animations switch (Settings > Appearance > Motion) and Windows animation effects both gate `Motion.Enabled`.
- Uninstall (Ted, 0.8.14, `UninstallFlow`): scan, back up the uninstall entry and found keys (`Before_Uninstall`), run the uninstaller, and only
  when the entry is gone rescan and show `LeftoversWindow` (all ticked; folders/shortcuts to the Recycle Bin, keys and startup entries backed up).
  `LeftoverNames`/`LeftoverFinder` match exact names only, never generic names, protected folders, roots or other programs' folders.
- Programs (0.8.15): program icons (`ProgramIcons`: DisplayIcon, Installer ProductIcon, main exe), tick boxes + Select All; batch uninstall
  runs the full flow per program strictly one at a time, waiting for helper uninstallers (Temp, Un/Au_/_iu/unins) to close.
- Multi-select (Ted, 0.8.49; every list 0.8.90): the shared DataGrid style is `SelectionMode="Extended"` and switches on `Views/ListSelect`
  for every table and ItemsControl (0.8.92: a drag starts anywhere on the list's Card border and always shows an accent outline;
  tables highlight the covered rows by item index, so it scrolls and survives virtualization; tick-box lists tick the covered rows,
  highlight whole rows on hover and when ticked via an adorner, and a click anywhere on a row ticks it, tables too since 0.9.25; Space ticks highlighted rows). Only `ListSelectTests.SingleRowTables` may say `SelectionMode="Single"`; a table or list never gets
  its own Style (it would lose ListSelect). Tables with a right-click menu pass their highlighted rows to the view model's `Highlighted`. Right-click actions act on every highlighted row (`GridRightClick` keeps a
  selection when the clicked row is in it); the buttons act on ticked rows, else the highlighted ones. Repair and Rename need exactly one row.
- Row clicks and list menus (Ted, 2026-12-01, `Views/RowActions`, switched on by ListSelect): a plain click anywhere on a table row with a
  tick column ticks/unticks it (not on its box, buttons, switches, text boxes; double-click keeps its action); Shift-click ticks the range
  from the last clicked row (tick-box lists: in screen order down each column); Ctrl-click only highlights (Ted's choice). Every table's
  right-click menu (one is made for tables without) keeps the page's own entries on top and adds Select All (Ctrl+A) / Select None /
  Invert Selection, Tick/Untick Highlighted (2+ highlighted), Copy (Ctrl+C, highlighted rows as tab-separated text, column names first for
  2+), and Copy Path / Open File Location for rows with a full path (FullPath, Path, FilePath, File.Path, Location) unless the page has its
  own. Tick-box lists on a Card get Select All / Select None / Invert. Select All/None use the table's header box (the page's rules); other bulk
  ticks go through the page's `ITickRows.SetTicks` (CheckTally.Bulk, Duplicate Finder's Bulk; Cleaner skips caution items). Tables set
  `RowActions.SelectAll="False"` where ticking everything is one slip from disaster (Drive Wiper, Driver Cleaner, Duplicate Finder). Menus
  say "Open File Location", never "Show in Folder". `RowActionsTests` checks these.
- Type to find (Ted, 2026-11-28, as in File Explorer): the shared DataGrid and ItemsControl styles also switch on `Views/TypeAhead`
  (matching in Core `Util/TypeAheadSearch`): typing in a focused table or list jumps to the first entry whose name starts with the
  text (letters within 1 s make a word, the same letter again steps through matches, wraps; never filters). Tables highlight that one
  row and focus its cell (Narrator reads it); lists only take part when their rows hold a tick box, radio button or button, which gets the
  focus. Names: `views:TypeAhead.Path`, else the first column with a text header (its SortMemberPath), else Name/Title/Label/Header/
  Text/DisplayName. `views:TypeAhead.Group` joins lists in one window (the main sidebar's three lists are "Sidebar"). Never takes keys
  from text boxes, editable drop-downs or a ComboBox/ListBox inside the list; Space only mid-word (ListSelect's Space tick checks
  `TypeAhead.IsTyping`). `TypeAheadTests` requires every table's first named column to have a SortMemberPath (or Path, or a Name binding).
- Ticking (Ted, 2026-10-24): a table's Select All box reads a running total (`ViewModels/CheckTally.cs`), never `Rows.All(r => r.IsChecked)`;
  re-reading every row on each tick froze the app on long lists. Ticking many rows at once goes inside `Tally.Bulk(...)` so the page updates once.
  Registry, Programs, Large Files, Scheduled Tasks, Hash Checker and Mass Rename use it; Duplicate Finder keeps its own totals (`Ticked`, `Bulk`).
  Short fixed lists (drives, restore points, startup entries) may still count directly, listed in `TickTotalsTests.ShortLists` with why;
  TickTotalsTests fails for any other Select All box that doesn't read `Tally.State`, so every new tool follows this.
- Empty lists (Ted, 2026-10-23): every DataGrid and ItemsControl sets `views:Placeholder.Text` (Views/Placeholder.cs), a full sentence saying
  what shows there and how to fill it ("… show here after you click Search."), drawn faintly in the middle while the list is empty.
  `PlaceholderTests.NeverEmpty` lists the exceptions (fixed choices, lists hidden or explained when empty) with a reason; new lists need one or the other.
  Since 0.9.9 Beta (UI details round, Ted 2026-11-19) a list can also set `Placeholder.Title` (Title Case: what's missing, "No Duplicates Yet")
  and `Placeholder.Action` + `Placeholder.Command` (the one step that fills it, a plain button with the page button's own words).
- UI details (Ted, 2026-11-19, from a video of nine details): digits are tabular everywhere (`Typography.NumeralAlignment="Tabular"` on every
  Window, ContextMenu and ToolTip; Fredoka gets a 'tnum' feature from `tools/design/add_tabular_digits.py`; rerun it if the fonts are ever
  replaced). Nested corners are concentric: ThemeManager adds RadiusInner (segment highlight), RadiusRing (focus ring) and RadiusRingNav from
  the scheme's Radius (`Core/Appearance/Concentric`); use them instead of Radius for a shape drawn a few pixels inside or around another.
  One filled (AccentButton) button per page or decision; the rest plain.
  Cards keep their 1px Line edge without a drop shadow: a WPF Effect on a card holding a table slows scrolling. `UiDetailsTests` checks these.
- Icons (0.8.16): only from files already on the PC (`ProgramIcons`, `FileIcons`: exe icons via ExtractIconEx, others via SHGetFileInfo), never bundled brand logos;
  a plain Segoe glyph when nothing is found. Cleaner groups take the icon from `CleanTarget.AppFiles`, then App Paths.
- Cleaner Advanced Cleaning (Ted, 0.8.16): `CleanTarget.Advanced` items sit in one group, hidden behind the Advanced Cleaning button, never ticked
  by default, unticked again when hidden. After an analysis they are measured quietly and suggested only per `AdvancedAdvice` (1 GB, or 200 MB on a nearly full drive).
- Startup lists startup entries only; scheduled tasks that run at startup are in Scheduled Tasks (Only Tasks That Run at Startup; Startup's Startup Tasks button opens it so, Ted 0.9.37). Startup History still records them (`StartupHistoryStore.RecordTasksNow` after each read).
- Startup (Ted, 0.8.17): Add makes a .lnk in the Startup folder (`ShellLink`; a picked shortcut is moved unless Move the Shortcut is off).
  `StartupHistory` (Backups\Startup History\history.json + shortcut copies) is updated whenever the list is read, never in the background;
  every removal (Startup page or Uninstall leftovers) is backed up and marked; History restores removed entries. Back Up Settings copies it too.
- Programs History (Ted, 0.8.22): `ProgramHistoryStore` (Backups\Programs History\history.json) records every Delete Entry, Rename, uninstall
  and removed leftover. Restore uses the .reg backup (reg.exe import), the Recycle Bin, or the Startup history; uninstalls are record only.
  Every new removal on the Programs page must be recorded there. Back Up Settings copies it.
- Advanced Cleaning shows a warning (Yes/No) every time it is opened (Ted, 0.8.17).
- Driver Cleaner (Ted, 2026-10-12, `DriverCleaner`/`InfReader` in Core, `DriverTools` in the app): picks a maker (AMD, Intel, NVIDIA,
  Realtek Audio) and lists its driver store packages (read from C:\Windows\INF\oem*.inf, only the Display, Sound, Software Component,
  Extension and, for Realtek, Audio Effects classes), leftover folders and registry keys. Display drivers and parts whose device names
  belong to the driver are ticked; other parts from the same maker (chipset, storage, wireless...) are listed unticked. Removal: restore
  point (not in Safe Mode), `pnputil /export-driver` to Backups\Drivers (a package whose backup fails is kept), `pnputil /delete-driver
  /uninstall /force` (done only when its oemNN.inf is gone or pnputil says 3010), keys backed up then deleted, folders to the Recycle Bin,
  then Later / Shut Down / Restart and Get the Latest Driver (the maker's own page, opened only on click). Restart in Safe Mode uses
  `bcdedit /set {current} safeboot minimal` plus a `*` RunOnce entry that opens `--page=drivers`; every restart from Safe Mode, and
  Later, clears safeboot (and safebootalternateshell) from {current} and {default} and reads it back with `bcdedit /enum`; if it's still set or
  can't be read (no admin), it doesn't restart and shows the msconfig steps with an Open System Configuration button (Ted, 2026-10-23); `--uninstall-system` drops the RunOnce entry. Let Windows Update Install Drivers is the live `DriverSearching\SearchOrderConfig` value, backed up first.
  BitLocker (Ted, 2026-10-23, `BitLockerTools`): state of the Windows drive from WMI Win32_EncryptableVolume (admin only; Unknown
  hides the card). Restart in Safe Mode with BitLocker on asks Cancel / Restart Without Suspending / Suspend and Restart; suspend is
  DisableKeyProtectors with DisableCount 2 (into Safe Mode and back), never full decryption: turning it off is left to Windows' own page
  (control /name Microsoft.BitLockerDriveEncryption, or ms-settings:deviceencryption on Home). Show Recovery Key reads the numerical
  passwords and only shows, copies or saves them (warns when saving to the Windows drive); never log or store a key.
  While ConversionStatus is 2/4 (encrypting) or 3/5 (decrypting), ProtectionStatus reads 0 but that is NOT a suspend: the card shows
  Encrypting or Turning Off with GetConversionStatus EncryptionPercentage (polled every 15 s), and Safe Mode suggests waiting.
  Never name or reference any third-party driver removal tool in the app, docs or replies.
- Advanced Cleaning tasks (0.8.18, `CleanTargetKind.Task`, `SystemTasks`): only Windows' own tools from System32 (DISM, powercfg, compact,
  vssadmin, wevtutil, netsh, Disk Cleanup's VolumeCaches handlers, DnsFlushResolverCache); registry changes backed up first; event logs exported and checked before clearing;
  shadow copies keep the newest. One exception (Ted, 2026-12-03): Wipe Free Space (`task.wipefree`) was cipher /w (three passes, hours, no
  progress, kept running after Stop); it now runs Drive Wiper's `FreeSpaceWiper` on the Windows drive (one pass of zeros) and reports
  `TaskProgress` through `TargetRun.Clean(ct, progress)`/`SystemTasks.Run(id, ct, progress)`, worded by Core `WipeMeter` ("Writing zeros:
  12.4 GB of 80.0 GB (pass 1 of 1) · 95 MB/s · about 14 min left"); the Cleaner shows it in the row, summary and bar. It stays a Cleaner and
  Clean Everything option (tickable, /add:task.wipefree, /deepcleaning /all) as well as Drive Wiper's (Ted, 0.9.37 correction). Drive Wiper's
  free-space card uses the same `WipeMeter` (time left is the card's own line). `CleanTarget.Warning` items: caution text, confirm on tick, skipped by Select All and by AutoClean.
  Never add the Windows Installer cache itself (C:\Windows\Installer's .msi/.msp files; only its $PatchCache$, 0.9.14) or the Security
  event log, and never delete Defender or File History files directly.
- Disk Cleanup items (Ted, 0.8.61, `task.dc.*`): items whose files only Windows may judge (Defender, Diagnostic Data Viewer, Feedback Hub,
  Language Resource Files, RetailDemo, Setup Log Files, Temporary Setup Files, Temporary Windows Installation Files, User File History,
  Windows Update Cleanup, Windows Upgrade Log Files). Since 0.9.23 (Ted: everything silent) they never start cleanmgr.exe:
  `VolumeCacheHandler` loads that one VolumeCaches handler's COM object (found by its shown name, then key name) in Kodiak Cleaner's
  own process on an STA thread and calls InitializeEx/Initialize, GetSpaceUsed and Purge, like Disk Cleanup does, so no window opens.
  Never replace these with direct file deletion: several go through the servicing stack or Defender. Since 0.9.23 (Ted's screenshots:
  every listed entry gets its own ID) Disk Cleanup items may sit beside a Kodiak Cleaner item covering similar files (adv.logs).
- Browser edit items (0.9.23, `CleanTargetKind.BrowserEdit`, Core `BrowserData`, Microsoft.Data.Sqlite): Download History, Last Download
  Location, Compact Databases (VACUUM) for Chromium and Firefox browsers, and Firefox Internet History row by row (places with a
  bookmark or keyword, foreign_count > 0, stay). One transaction per database. Never touch download.default_directory (the person's
  setting). Tray Notifications Cache (`task.traynotify`) kills this session's explorer.exe first (it writes the list back on exit),
  clears IconStreams/PastIconsStream (backed up), and starts Explorer if Windows doesn't.
- More cleaning items (Ted, 2026-10-12, from his two screenshot lists): browser Metrics Temp Files (ticked), Session, Bookmarks Backup,
  Firefox Crash Reports/Site Preferences/Saved Form Information; passwords and Chromium's Web Data (it also holds cards and search engines)
  only under Advanced Cleaning with a warning. Programs (AMD, AnyDesk, Discord, FileZilla, OneDrive, Node.js, NVIDIA, Steam, Telegram,
  VLC, WhatsApp, Zoom) are listed only when their folder exists and only offer caches, logs and installer leftovers. Broken Start Menu/
  Desktop shortcuts use `ShellLink.IsBroken` (fixed, ready drives only). Downloads items (by kind, top level only, `CleanRule.Filter`)
  and Jump Lists, Folder views (shellbags), Environment Path and Wipe Free Space ask first. Registry history lists
  (`SystemTasks.RegistryLists`) are backed up to .reg before clearing. Left out on purpose: databases compaction, browsers' last download
  location and separate download history (Chromium's is in History, which Browsing History deletes; Firefox's sits with bookmarks in
  places.sqlite), tray icon cache (Explorer writes its copy back), Sticky Notes' notes, Notepad++ backups (unsaved work), WhatsApp's
  storage (chat media), Custom Files and Folders.
- Clean Everything (Ted, 0.9.14 Beta; reworked 0.9.23): `Core/Cleaning/DeepCleaning.cs`. `Ids` is the recommended list: every Cleaner item
  plus `RegistryId` ("registry" = Fix the Registry) except those in `LeftOut`, each with its reason (sign-ins, passwords, sessions, site
  choices, Telegram media, Prefetch, jump lists, event logs, shellbags, PATH, network passwords/usage, Wipe Free Space, CompactOS,
  Downloads); `DeepCleaningTests` fails when a catalog item is in neither (new items must pick a side). The Cleaner's Clean Everything
  button opens `DeepCleaningWindow` (every item + Fix the Registry, ticks from `[Deep Cleaning] Items`, recommended until saved; Use
  Recommended / Select All (skips caution) / Clear; Save or Start), then asks once naming caution items, cleans, runs every registry
  check with `RegistryScanner.Fix(backup: true)` if ticked, and puts the Cleaner ticks back. `/deepcleaning` (`DeepCleaning.Resolve`)
  = the saved ticks; `/all` = every item + registry; `/add:`/`/remove:` ids on top (remove wins); Downloads only with `/downloads`;
  unknown ids exit 2. It prints "Step n of m" and "[i/n] item" lines, never asks or opens a window. `/help` and `/?` end with
  `Cli.ItemList` (every item id, Cleaner tick and Clean Everything tick). Storage Sense (`task.storagesense`) starts Windows' own
  \Microsoft\Windows\DiskFootprint\StorageSense task (RunEx ignore constraints, waits up to 30 min, never changes the task or the
  person's Storage Sense settings); Windows offers no supported way to press Settings' Temporary Files button, and that page uses the
  same VolumeCaches handlers the `task.dc.*` items run. `SystemTasks.Tool` starts every tool with WindowStyle Hidden.
  Items added in 0.9.14 (CleanCatalog.More.cs), all Advanced Cleaning: Index.dat, Web Cache, Old Prefetch, Installer $PatchCache$ (caution), WebDAV,
  MMC, Media Player, Office Picture Manager, Windows Search, Store apps' AC\INetCache/AC\Temp/TempState only, Apple/Box/Foxit/Nextcloud/
  VMware/WhatsApp logs, Notepad++ session.xml (caution), and tasks Font Cache and Network Data Usage (net stop/start of FontCache/DPS,
  always restarted), MUI Cache (LangID kept), Remote Desktop recent list, IE form history/passwords/last download (registry lists), and
  Network Passwords (cmdkey Domain Password entries only, caution).
- Browser extension control (Ted, 0.8.65): Core/Tools/ExtensionControl.cs. Chrome/Edge/Brave use HKCU\Software\Policies\<vendor>
  ExtensionInstallBlocklist (off) and ExtensionSettings installation_mode "removed" (remove); never edit Preferences/Secure
  Preferences (MAC-protected). Settings [Extensions] Removed lists our remove marks; Tidy clears them once the browser uninstalled
  the extension and deletes empty policy keys. Firefox family: delete profile\extensions\id.xpi with the browser closed.
- Registry keys owned by TrustedInstaller are filtered from scans and never deleted (RegistryScanner.ProtectedByWindows); we never
  take ownership. Empty Folders searches drives via SearchPlaces/PlacesPicker (reusable drive + folder picker); hidden folders
  and drive-root Windows folders are skipped. Scheduled Tasks read each task's first action (exec path, COM handler).
- Launch count (0.8.64): Donation.CountLaunch is called once in App startup; LaunchCounter.CountsAsStart skips self-reopened
  copies (--restarted, --updated). The donation pop-up shows after Getting Started/What's New, from start 1 (a test checks).
- Hash Checker (Ted, 2026-10-23, `HashChecker` in Core, `HashCheckerViewModel`): its own tool, not part of Integrity Check (that one checks
  Windows itself). Every file is read once for all five kinds (MD5, SHA-1, SHA-256, SHA-384, SHA-512, one core each), shared read so open
  files work; a kind Windows refuses (FIPS) is left out. `ParseList` reads sha256sum/md5sum, BSD "SHA256 (name) = hash", certutil,
  PowerShell Get-FileHash (table and list) and bare hashes; the hash length decides the kind. A file the list names must match that entry
  (else Doesn't Match); otherwise any equal hash verifies it. Dropped checksum files (`IsListFile`) become the list and add the files they
  name from the list's folder; folders add at most 5000 files. Read-only: only Save Checksum File writes (where the person picks). Ctrl+F
  (MainWindow `FindShortcut`) focuses the first search box shown on any page. Run as administrator, Explorer can't drop files the normal
  way, so `ElevatedFileDrop` (MainWindow, admin only) revokes WPF's drop target, takes WM_DROPFILES (message filter opened) and hands the
  files to the open page if it is an `IFileDropTarget` (Ted, 2026-10-23). A dropped or added file is highlighted and its details open
  (path, size, dates, all five hashes). Create Hash File writes name.<kind> beside each file (`HashChecker.WriteHashFile`, one
  "hash *name" line), asks before replacing, and offers a Save dialog when the folder can't be written. Buttons inside the table's row
  details are Focusable="False" (the table pulls focus back on the first click, which cancelled it).
- Archives and Discs (Ted, 2026-11-26, Core `Tools/Archives`, `ArchivesViewModel`, key `archives`): phase 1 of a phased plan (2 burning with
  IMAPI2, 3 USB drives, then audio CD tools, a DISM tool, a sector viewer and Install Windows to USB; Ted chose all extras). Never name
  the third-party program it was modeled on. Reads with SharpCompress (ZIP 7Z RAR TAR GZ BZ2 XZ), wimlib (WIM ESD SWM, see Windows images) and DiscUtils (ISO, UDF first, VHD, VHDX,
  NTFS/FAT disk images), both MIT (notices in THIRD-PARTY-NOTICES.txt, appended to Docs\License.txt; Credits lists them); CAB through
  Windows' expand.exe into a private temp folder; BIN/CUE/MDF raw 2352-byte sectors through `RawSectors` (a cue only names a file beside
  it). `ArchiveFormats.Detect` trusts contents over names. Every entry name goes through `ArchiveTree.CleanPath` and every write through
  `SafeTarget` (no "..", drive letters, streams or links: zip slip). Writes only ZIP (System.IO.Compression), TAR/TAR.GZ (System.Formats.Tar)
  and ISO (Windows' IMAPI2FS: ISO 9660 + Joliet + UDF, BIOS + UEFI boot entries from `ElTorito`; DiscUtils CDBuilder fallback, one boot
  entry, under 4 GB); 7Z/RAR are open and extract only (no writer under a fitting licence). `ArchiveSession` keeps adds, new folders and
  deletes until Save; Save/Save As extract kept entries to a temp folder, write `<target>.kodiak-part`, then move it over, so the original
  is never harmed. Extract skips existing files unless replacing is chosen. Passwords are asked (`PasswordNeededException`) and never saved.
  Opening a file from an archive copies it to %TEMP%\Kodiak Cleaner Archives (tidied at start) and opens it with `Shell.OpenFile`
  (unelevated through explorer.exe). Virtual Drives use Windows PowerShell's Storage module (Mount-DiskImage read-only, Dismount-DiskImage,
  Get-DiskImage per volume), script sent -EncodedCommand with paths single-quoted; VHD/VHDX need admin (AdminNeeds + OfferRestart).
  The folder tree is a one-column DataGrid (theme and ListSelect for free), not a TreeView. Untested on real Windows so far: IMAPI2FS ISOs
  (UDF, >4 GB, two boot entries), mounting, CAB, RAR.
  Round 2 (Ted, 2026-11-26, review 0.9.10.3): ISO saves keep the original's file systems (`ElTorito.FileSystems`), go UDF-only when a file is
  4 GB+ or folders are deeper than 8 (IMAPI 0xC0AAB132/131), stream files from the original (`ArchiveReader.StreamOf`) and verify file count and
  boot entries before replacing. Every save, burn and USB job writes `ArchiveLog` (Reports\Archives and Discs, newest 30). Separate tools
  (Ted, 0.9.37: each tool stays separate; they were Archives tabs with pins and More… until then): Disc Burner (key `burner`, `DiscBurnerViewModel`
  with Disc Image | Audio CD segments over `BurnViewModel`/`AudioCdViewModel`), Sector Viewer (`sectors`), USB Writer (`usbwriter`,
  `UsbDrivesViewModel`), Virtual Drives (`virtualdrives`, `VirtualDrivesViewModel`), Windows Image (`windowsimage`). Each is a
  `DiscTabViewModel` (Page = itself, or the Disc Burner page) shown by `*Tab.xaml` inside a page view (`DiscBurnerView`, `UsbWriterView`...).
  Archives' Burn to Disc, Write to USB and Mount call `ArchivesViewModel.BurnImage`/`WriteToUsb`/`MountImage` (set in MainViewModel), which
  open the tool with the image; "Use Image Open in Archives" reads `ArchivesViewModel.OpenImageFile`. Core `Tools/Discs`: `DiscBurner` (IMAPI2 data + audio TAO,
  erase, copy disc, verify), `UsbWriter` (flash with read-back, save drive, bootable USB, Windows To Go; refuses anything `DriveWiper.ListDisks`
  refuses and re-checks the disk right before writing), `UsbPlans` (diskpart scripts, autounattend.xml, Linux persistence lines; tested),
  `Ext2Image` (persistence file; e2fsck-clean), `Dism` (System32 dism.exe /English; editions read from the WIM header), `AudioCd`
  (IOCTL TOC/raw read, WAV), `SectorView` (read-only). Audio conversion uses NAudio.Wasapi (MIT, Media Foundation) in the app only.
  Save Drive as Image (Ted, 2026-11-27, `DiskToVhd`) writes IMG, VHD or VHDX (DiscUtils dynamic; VHD gets the exact size, max 2040 GB),
  read-only (`UsbWriter.ListSources` may list the Windows disk; writing still uses `ListTargets`). NTFS volumes with a letter are read from a
  Win32_ShadowCopy snapshot (ClientAccessible, always deleted afterwards), Copy Only Used Space uses the snapshot's cluster bitmap; the rest
  raw; zero blocks are never written. The file may go on the copied disk only on one of its snapshotted NTFS drives.
  Simple 1-2-3 (Ted, 2026-11-27, app-wide for task jobs: burn, flash, bootable USB, audio CD, clone): three big `StepTile` tiles side by
  side (DiscTabStyles; `Views/StepFlow` State done/now/wait springs the current one in; `StepTrack` fills across with SlideOpen), smart
  defaults, details behind Advanced Settings (`DiscTabViewModel.ShowAdvanced`, `AdvancedToggle`) or, on USB Writer, a Simple | Advanced
  switch (Advanced = Drive Properties, Format Options, Before Writing, Status). Simple picks from the image (`UsbPlans.Auto`, hybrid ISOs
  and drive images flash). Wipe the Drive First (default on, Drive Wiper Quick/Thorough, left uninitialized), Factory Defaults
  (`UsbPlans.FactoryFormat`), Clone Drive (`DiskToVhd.Clone`, target via ListTargets + Recheck), Flash from a Link (`ImageDownload`,
  https only, on click; in PRIVACY.md and the store privacy policy), NTFS/exFAT for UEFI Windows drives via a FAT32 "UEFI START"
  partition (`UsbPlans.NeedsStartPartition`/`IsStartFile`; untested on real PCs). Flash clears the disk's last 1 MB past the image.
  The Archives toolbar (Ted, 2026-11-27) is four groups declared once in `Views/GroupToolbar` (`ToolGroup` Key/Header/Icon + its buttons;
  `ArchivesViewModel.OpenGroup`, one open at a time), plus Close as its own button after Tools (`ToolGroup IsCommand="True"`: the header takes
  its one item's Command binding and runs it, no arrow via `GroupToolbar.Plain`, never opens). Toolbar Style (`Core/Util/ToolbarLayout`, `[Appearance] ArchivesToolbar`, right-click the
  toolbar or Settings > Appearance > Toolbars) lays them out so a narrow window never wraps it or pushes a group off the edge: Pop-Out Panels and
  Icons (default), Pop-Out Panels (panel under the button, kept inside the toolbar, Esc closes), More Button (`OverflowRow`, `FitCount`),
  Shrink to Icons (inherited `GroupToolbar.Compact`), Scrolling Row (arrows, wheel scrolls sideways) and Side Rail (`GroupToolbar.Rail`,
  docked left). Inline styles slide a group open with `Views/SlideOpen` (gated by Motion). Under Wine the pop-out panel isn't see-through
  (a see-through pop-up there closed the app); real Windows always gets it. A button that opens its own list calls `GroupToolbar.AnchorFor`. Records shown in drop-downs override ToString
  (WPF ignored DisplayMemberPath for them; `DiscRecorder` shows "E:  Name  (Blu-ray)").
  Never name the third-party programs these tabs were modeled on. Download Windows only opens Microsoft's page. Never test USB writes,
  burning or erasing against real hardware from a build session.
- Open As (Ted, 2026-12-01): `[General] OpenAs` (Window default, Minimized, Tray) for every start that isn't the sign-in entry
  (that one follows StartAs) or opening a page/file; `--tray`/`--silent`, `--minimized`, `--window` (Core `OpenSwitches`) beat both
  for one start and leave an already open copy alone. A tray start isn't counted as a launch. Start-up pop-ups (`ShowStartPopups`)
  wait until a minimized or tray start's window is opened.
- Update History (Ted, 2026-12-01; the Programs page also starts a check each time it reads the list), Core `Tools/UpdateHistory`, `UpdateHistoryService`, `UpdateHistoryViewModel`, key `updatehistory`;
  `updates` is Settings > Updates): installs, updates and removals of programs, Store apps and Windows updates. Sources: install dates
  (first check only), Windows Installer events 1033/1034/1035 via wevtutil, Windows Update history (Microsoft.Update.Session COM,
  no admin), Store packages from HKCU AppModel\Repository\Packages, and Programs History's uninstalls. Each check saves a list of
  versions (programs.json) and diffs it with the last (`UpdateHistoryReader.Compare`), so self-updating programs show as "between"
  two checks; `ForDisplay` folds a check's record into an exact one (log, Windows Update, Kodiak Cleaner) for the same change.
  Everything found is kept in Update History\history.json (Windows' logs roll over). Two switches, Ted's choice: Check While Kodiak
  Cleaner Is Open (start + hourly, on by default) and Check Once a Day (task `<Id>\Update History Check`, noon, StartWhenAvailable,
  `/updatehistory`, no window; an open copy does it instead; off by default; removed on uninstall and by Remove Windows Changes).
  Defender definition updates are kept but hidden unless [Update History] ShowDefinitionUpdates. Read-only: it never changes a program.
  Kodiak Cleaner's own history (`SelfHistory`, source AppStart, not exact): version changes between "Start" lines of the activity log
  (narrowed by "Installing the update" lines) plus [Update History] SelfLastVersion/SelfUpdate* noted by `UpdateHistoryService.NoteStart`
  at every start, and First Use (settings file creation or first logged start). About shows `SelfSummary` with a link to its records.
- Scheduled Update Check (Ted, 2026-12-01, `ScheduledUpdateCheck`, Settings > Updates, off by default): task `<Id>\Update Check`
  (`/kcupdate`, renamed from /updatecheck in 0.9.36 with no alias, Ted; every 1/3/7/14/30 days at a chosen hour, StartWhenAvailable,
  RunOnlyIfNetworkAvailable). No window: website check for Kodiak Cleaner itself only (no Update History check since 0.9.36), then close; a found version is a tray balloon (app stays in the tray) or, with ScheduledInstall, is downloaded
  and installed on exit with `UpdateService.ReopenAfterInstall = false`, unless nobody has used the PC for `AwayAfter` (3 min, GetLastInputInfo): then it waits in the tray like ScheduledInstall off, so Windows' permission prompt never pops up with nobody there (audit, 2026-12-05). An open copy does it instead. Removed on uninstall.
- Resource Watch (Ted, 2026-11-27, Core `Tools/ResourceWatch`, `ResourceWatchViewModel`, key `resources`): per-program processor, memory,
  disk read/write and GPU history, flags and start alerts. Records ONLY while Kodiak Cleaner is open or in the tray (Ted's choice: no separate
  watcher process or service), off until turned on (`[Resource Watch] Enabled`). `ResourceWatcher` is the app's one sampler (5 s timer, only while
  recording or a page has `Subscribe`d; Task Manager-style pages must subscribe, never add a second NtQuerySystemInformation/PDH reader):
  `ProcessSampler` (one NtQuerySystemInformation call, no handles, no admin), `GpuSampler` (PDH GPU Engine/GPU Process Memory), `DriveCounters`
  (IOCTL_DISK_PERFORMANCE with zero access). Processes group by program path (`AppIds.For`). `UsageAccumulator` makes minute rows (kept 3 days) and
  hour rows (Keep History 7/14/30/90 days), `LimitTracker` writes limits gone over to flags yyyy-MM.csv, all in `Settings.Data.ResourceWatch`
  (only the watcher writes; the page reads). `ResourceFlags.Judge`: flagged after going over a limit in 2 different hours in 7 days; new (file created
  and first seen within 7 days, never Windows' own) or unsigned programs get half the limits and are flagged the first time; Trusted never flagged.
  Signatures: `FileSignature` (WinVerifyTrust with no revocation and cache-only retrieval, then Windows catalogs), never online. Alerts are tray
  balloons (`TrayIcon.Notify`), at most once an hour per program. End Program asks first. Start Kodiak Cleaner When Windows Starts (HKCU Run value
  named after the channel, `--startup`, Start in the System Tray or minimized; not counted as a launch) is off by default and removed on uninstall
  and Remove Windows Changes. Never name third-party monitoring tools.
  Is This Normal? (Ted, 2026-12-07, Core `ResourceTrends`, `UnusualUseWatch`, `UnusualUseWindow`): 30 s after start and hourly, the last day of
  hour rows (scaled to minutes run) is compared with the median of the 14 days before; listed at 3x usual (memory 2x) and over a floor (10% CPU,
  1 GB/hour writes, 10% GPU, 1 GB memory), a new program already over a floor, or one over its Resource Watch limit (half if new or unsigned) in 75% of hours over 3+ days. That's Normal
  stores the level (`[Resource Watch] Normal`), each program is asked once a day at most (`Asked`), Trusted never listed, `Unusual` turns it off.
  Hidden Activity (Ted, 2026-12-09, Core `HiddenActivity`, `HiddenActivityReader`, `HiddenActivityReport`, `ShortRuns`, `OwnUse`; App
  `HiddenActivityService`, `ResourceWatchViewModel.Hidden`): a third segment of Resource Watch. Checks 2 min after start and every 6 h (and Check Now),
  never a second sampler (`watcher.Last` or 2 subscribed samples). Each part is wrapped so one failure lands in Couldn't Read, never a crash.
  New services (event 7045, else program file created + service key written in the 30/60/90 days), on-and-off programs (`runs yyyy-MM.csv`,
  one row per program per hour, kept 90+ days; blinks from WMI process start trace only as admin), hidden PIDs (OpenProcess over every PID vs
  two process lists, rechecked), unseen CPU (`_unseen` = busy - DPC/interrupt - all processes), miners (names, command line signs, pool ports),
  AI tools (known names + ConsentStore screen capture/mic/camera in 7 days + Recall snapshots). Report `Reports\Resource Watch\yyyy-MM-dd
  Hidden Activity.html`, one a day, written .part then moved, HTML-encoded, no scripts. Findings use `WarningBanner` (not `DangerBanner`: nothing
  is deleted). Never name third-party security tools; send people to Windows Security. Own use (`OwnUseGuard`): CPU 2% over 10 min (after a 3 min
  start grace) -> 15 s snapshots; 500 MB -> trim hourly; 900 MB after a trim -> 30 s snapshots, GPU off; writes 64 MB/day -> minute rows paused.
  Minute rows batch every 5 min; programs.json saves LastSeen-only changes every 30 min. Tables pass the wheel to the page (`Inner_PreviewMouseWheel`).
- Task Manager (Ted, 2026-11-27, Core `Tools/TaskManager`, `TaskManagerViewModel`, `TaskManagerTools`, key `taskmanager`, glyph E7C4): its own
  tool. The five summary tiles are toggles (Ted, 2026-12-07, `UsageFocus`): one list sorted by that column, busiest first; Processor, Disk,
  Graphics and Network hide rows at zero, Memory keeps every row; clicking again shows all. It's its own
  tool fed by Resource Watch's sampler (`ResourceWatchService.Watcher.Subscribe`, only while the page is shown: `SetVisible`; never a second
  NtQuerySystemInformation/PDH reader, a test checks). Tree by `ProcessTree.Build` (a parent only if it started before the child, so reused
  numbers never adopt; siblings A to Z), rows updated with `ListSync` (no reset). Every action re-opens the process and checks its start time
  first (`ProcessControl.With`). Never end `ProcessControl.WindowsCritical` or a critical process, never end Kodiak Cleaner, never suspend
  `NeverSuspend` (dwm, LogonUI...), never set or remember Realtime. Remembered priority/cores are `[Task Manager] RuleN=path|priority|hexmask`,
  applied once per new process while Kodiak Cleaner is open (no service). Network: GetExtendedTcpTable/UdpTable, addresses only described
  (`ProcessNetwork.Describe`), never looked up; bytes per connection only as administrator (EStats). Locked Files uses Restart Manager
  (Ask to Close = RmShutdown without force); never close single handles inside another process (it corrupts their work). Ctrl+Shift+Esc
  (off by default, installed copy only, `CanReplaceTaskManager => Integration.IsInstalled`): the IFEO `Debugger` value on taskmgr.exe
  (`TaskManagerKey`), backed up to .reg first; another program's value is kept beside it in the same HKLM key (`TaskManagerKey.PreviousValueName`, never the ini: audit 2026-12-05) and put back, also on uninstall; removed by
  `--uninstall-system` and Remove Windows Changes; `IsTaskManagerArg` drops Windows' extra arguments before the archive-open check. The tray
  readout is a second NotifyIcon (`TaskManagerTray`), off by default. Never name the third-party process tools it resembles.
- Integrity Check (Ted, 2026-10-12, `IntegrityCheck` in Core, `IntegrityCheckViewModel`): cards A to Z, each with Check (read-only)
  and, where Windows can fix it, Repair. Only Windows' own tools from System32: sfc /verifyonly and /scannow (UTF-16 output, English
  messages only, else "Finished, see Details"), DISM /Online /Cleanup-Image /ScanHealth and /RestoreHealth with /English, chkdsk (NTFS /scan
  to check, FAT/exFAT read-only; repair /f or /r, plus /x except on the Windows drive, which is scheduled: answered Y on stdin and
  confirmed from Session Manager BootExecute), mdsched.exe, wevtutil for the System log (drive providers, Level 1-3, 30 days; memory
  results 1201/1202) and WMI MSFT_PhysicalDisk/MSFT_StorageReliabilityCounter for drive health. Repairs ask first and can't be stopped
  (Stop only during checks). Each run's output goes to Reports\Integrity Check and the activity log. DISM repair may use Windows Update
  (stated in PRIVACY.md); nothing else goes online.
- Boot Timer (Ted, 2026-10-12, `BootTimer` in Core, `BootProbe`, `BootTimerViewModel`): Restart and Time saves the click time in
  `Reports\Boot Timer\boot-timer.json`, adds a one-time HKCU RunOnce value ("Kodiak Cleaner Boot Timer", `--page=boottimer`; removed again
  after the report, on Cancel Timing and by `--uninstall-user`) and runs `shutdown /r /t 0`. After sign-in it waits for the processor to stay
  under 15% for 5 s (at most 4 min after sign-in), then records startup programs' processor time and disk use (Task Manager's impact
  thresholds) and, as administrator, Windows' Diagnostics-Performance events 100 to 110 via wevtutil. Only Windows' own information, nothing
  installed; the report table is slowest first (a stated priority, not A to Z). Open in Startup goes to Startup filtered to the program; Boot Timer itself never turns anything off (Ted, 0.9.37: each tool keeps its own job).
- Settings layout (tidied 2026-12-09, Ted: "clean up the toggles and sections"): every setting row is title + help on the left, the
  control docked right (switch, `SettingChoice` dropdown at least 220 wide so their edges line up, segments, button); cards open with
  `IntroText` and a `FirstSettingRow`. A setting that only works when the one above it is on (or a choice that belongs to it) is a
  `SubSettingRow` with `SubSettingTitle` right under it, no line between, bound IsEnabled to the parent; `SettingRow` dims itself at 50%
  when disabled, so never hide a dependent setting. Sub-settings aren't counted in the A to Z order. Cards by job: General = Opening Kodiak
  Cleaner, Pop-Ups and Alerts, Settings Search, Sidebar, System Tray, Windows Integration; Cleaning = Automatic Cleaning (incl. background
  reports, moving icon, command-line progress), Cookies to Keep, Keep Recent Files, Safety; Tools = Reminders for Tools That Are Due,
  Simple and Advanced Views, Tools in the Sidebar (long list last); Application = Backups, Logs and Reports, Before You Uninstall (Store),
  Your Settings. One Start Kodiak Cleaner When Windows Starts switch with Open As When Windows Starts under it (StartInTray stays in the
  view model for Close/Minimize to System Tray).
- Settings cards A to Z (Ted, 0.8.63): every Settings card, and every setting inside a card, is A to Z (a test checks); Reset to
  Default stays the last card in Advanced. Row hover details (0.8.63): Registry, Startup and Programs rows use the DetailsRow style,
  whose tooltip is the item's Details (DetailText.Lines).
- A to Z rule (Ted, 0.8.21): anything added to any list (Cleaner items, tools, menus, options, browsers) goes in A to Z order, unless a
  list has a stated priority (Windows first in the Cleaner; Advanced Cleaning last).
- Cleaner order (Ted, 0.8.20): `CleanCatalog.Order` sorts Windows first, then programs A to Z, Advanced Cleaning last, items A to Z
  in every group (a test checks it). Add new entries anywhere; never hand-order them. Reset to Default ticks only `EnabledByDefault` basic items.
  Sort By: Default (Ted, 0.8.23; the standing order, selected out of the box; 0.8.26: ticked items first in each group, A to Z,
  re-sorted on load, Reset to Default and every click on Default, never on each tick), A to Z (plain, Windows not pinned), Last Cleaned, Most Space Freed, Largest Found (`CleanSort`, saved as `[Cleaner] SortBy`); `CleanerHistory` in
  `[Cleaner History]` records every real clean (Cleaner page, AutoClean, schedules).
- Scheduled Cleaning (Ted, 0.8.21): `CleaningSchedule` in `[Schedule id]` sections, each with a Task Scheduler task `<AppInfo.Id>\Cleaning <id>`
  that runs `KodiakCleaner.exe /schedule:<id>` (no window; an open copy runs it instead). No background service. Caution items can't be
  scheduled; Run as Administrator only for an administrator on the installed copy. Settings > Reset keeps schedules and history.
- Ready Tools and Optimized Mode (Ted, 2026-12-10, Core `Util/ReadyTools`, App `ReadyToolsService`, Settings > Tools > Ready Tools): 4 s after the
  window is first shown, the likely tools (`ReadyTools.Predict`: Open To page, `[Layout] PageUses` fading counts, Favorites; 6) are got ready one at a
  time at ApplicationIdle: `PageHost.Prepare` lays the page out Hidden then collapses it, and `EnsureLoaded` runs inside `BackgroundTasks.Quietly`
  (quiet tasks: no corner card, Running Tasks, close warning or Step Times). Sidebar hover (180 ms) readies a tool first. `ReadyTools.LevelOf`:
  Resource Watch only builds its page (its list read starts a forever timer); Check My PC, Drive Health, Driver Cleaner and Update History read ahead
  only in Optimized Mode (full checks). A new tool whose EnsureLoaded starts a timer, writes, or runs a long check needs a LevelOf entry. Once a
  minute, built tool pages not open, not busy, not likely and unused for `[Performance] FreeAfterMinutes` (default 30, 0 = never) are `Drop`ped
  (view model kept; presenter Content nulled so views unsubscribe) and `IUnloadWhenIdle` pages (Startup, Programs, Services, Fonts) forget their
  lists when `CanUnload` (nothing ticked or running), then `IdleMemory.Trim`. Optimized Mode (`[Performance] OptimizedMode`, off) readies every
  shown tool and never lets go; `RefreshMinutes` re-reads IUnloadWhenIdle lists (not on battery). Tray starts read lists but build pages on first show.
- Analyze speed (speed review, Ted 2026-12-11): `FileCleaner.Analyze` takes size and dates from the folder listing (`FileSystemEnumerable`,
  same simple pattern matching as Directory.EnumerateFiles), never a FileInfo per file. The Cleaner page and `AutoClean.RunItems` read plain
  file items (`TargetRun.CanReadAhead`: Files kind, no Edit) up to four at once through Core `ReadAhead<T>`, taking results in the list's
  order so steps, reports and the Time Guide stay the same; Windows tasks, the Recycle Bin and browser edits run only in their turn.
  Long tick-box lists that can hold thousands of rows (Empty Folders) use a virtualizing ItemsControl, never a plain one inside a ScrollViewer.
- Scan speed (Ted 2026-12-11, same review): searches read folder listings (`FileSystemEnumerable`), never a FileInfo/DirectoryInfo per entry.
  Empty Folders looks through the top two levels four folders at once (`EmptyFolderFinder.Walk`, results sorted, so the same list) and reports
  a folder count. Duplicate Finder walks four folders at once (results sorted by path) and hashes candidates `ReadWidth.For(folders)` files at
  once: 4 on SSD/NVMe/flash, 1 when any chosen place is on a hard drive or an unknown/network drive (seeking makes parallel reads slower);
  files are read in path order. In-Depth picture hashes and likely pairs use the same width (fingerprints computed once each, `Lazy`).
  Hash Checker reads the next 4 MB while hashing the last. Result lists that can be long are replaced whole, not filled one Add at a time.
- Startup speed (Ted, 0.8.33): only the Cleaner page loads at startup. Other pages read their lists on first visit through
  `ILoadOnFirstVisit.EnsureLoaded` (MainViewModel.OnNavigated); never call Refresh in a page view model's constructor. Grouped tables
  keep `VirtualizingPanel.IsVirtualizingWhenGrouping="True"`. Releases are UNCOMPRESSED single files (speed review, Ted 2026-12-11 chose "Yes, unpack them": under Wine ~17% faster start and ~18% less memory; exe ~140 MB, MSI and Portable ZIP still ~64 MB because the Windows build machine's WiX compresses the cabinet). Wine can't start an uncompressed single file (0x8007046C) and a Wine-built MSI's cabinet isn't compressed, so container screenshots and smoke tests publish with -p:EnableCompressionInSingleFile=true (or a folder publish); review MSIs built here are bigger than the release one. ReadyToRun was measured: +12 MB, no faster start; don't use it. While hidden in the tray for 30 s, `IdleMemory` lets Ready Tools go of every tool but Open To's page and the two most used (`ReadyTools.KeepWhileHidden`, `ReadyToolsService.LetGoWhileHidden`, nothing is got ready again until the window shows) and compacts .NET memory, skipped while a background task runs; it logs before/after, and a "Memory 30 s after start" line is logged at every start. NEVER call EmptyWorkingSet or SetProcessWorkingSetSize (0.9.56-0.9.66 did): forcing the whole working set out made the tray menu take ~10 s and the window up to a minute after idle (Ted, 2026-12-11; SlowTrayTests). A tray menu or window slower than 1 s writes a "Speed" log line (`SlowOpen`).
  First paint comes first (0.8.47, Ted's "not responding after an update" report): pop-ups (Beta notice, What's New, Getting Started)
  and the update check run on the main window's first ContentRendered; `Integration.SyncAll` runs at ApplicationIdle. Starts of 5 s
  or more are logged. The copy reopened after an update gets `--updated` and brings itself to the front (Topmost flip).
- System Information (Ted, 0.8.46) is in the bottom sidebar group (Settings, System Information, About), not Tools. Summary | Advanced segments;
  Advanced (`SystemDetails`, read in the background on first open) adds drive/memory/PC serials, per-adapter MAC, IP, gateway, DNS and DHCP,
  memory type/speed/slots, CPU cores/threads/cache, BIOS/UEFI/Secure Boot/TPM, GPU memory/driver, audio, a few Windows settings and temperatures
  where Windows shares them; groups A to Z. Local only (no public IP lookup). Left out on purpose: the product key, nearby Wi-Fi networks,
  per-core and SMART tables; CAS/cache latency needs a driver, so it isn't shown. Export Report saves Summary + Advanced to `Settings.Data.Reports`
  as Text, HTML (self-contained, current theme colors passed in as `ReportStyle`, no scripts) or CSV (formula cells made text), chosen in a
  dropdown remembered as `[System Information] ReportFormat` (default HTML).
  Loading (Ted, 0.8.51): nothing is read on the main thread. Summary reads the basics in the background and every drive at once,
  each given 5 s (`DriveWait`) before it's listed as not answering (a sleeping disk or lost network drive used to freeze the page);
  Advanced reports progress per part (`SystemDetails.Collect(progress, ct)`) and logs parts taking 5 s or more. The list area shows a
  progress panel with Cancel while reading and a plain "Reading Stopped" panel after Cancel; the page can be left and returned to.
- Early hand-off (Ted, 2026-12-13: "several seconds to load up" from the Start menu while in the tray): `Program.Main` calls
  `EarlyHandOff.TryHandOff` before settings, WPF and Skip UAC/Always Admin; a plain start (Core `StartHandOff.IsPlainStart`: no args, open
  switches, --startup, --activate, --page=) goes straight to the open copy with `--launched=<tick>` so SlowOpen times it from the start.
  Skip UAC never runs the task while a copy is open. Anything else still starts App. `StartHandOffTests`.
- Loading screen (Ted, 2026-12-14: "It seems to flash white when it loads ... immediately say loading with the accent color instead of
  white"): `LoadingSplash` is a plain Win32 window drawn with GDI on its own thread (Accent fill, `LoadingScreen.TextOn` picks Bg or Text,
  exe icon, Fredoka via AddFontMemResourceEx, moving dots with Motion). App.Start shows it right after `ThemeManager.Apply` for a
  Window start, at `MainWindowSize.Opening()` (the saved place or first-start size, invisible edges left out), before `new MainWindow`.
  MainWindow cloaks itself in SourceInitialized (DWMWA_CLOAK, never when minimized), moves the splash onto `MainWindowSize.Shown` and above
  itself at Loaded, and on the first ContentRendered uncloaks and calls `LoadingSplash.Done` (5 s failsafe; the splash itself gives up after
  60 s). A first opening from the tray shows it only after `LoadingScreen.ReopenDelayMs`. `LoadingScreenTests`. Linux has the same.
- No-prompt task (Ted, 2026-12-14: "it asks for admin permissions when it starts up"): one task `<Id>\SkipUAC` (HighestAvailable, runs the
  exe with /elevated) serves Skip the User Account Control Prompt (every start) and Start as Administrator Without Asking (`[General]
  StartAsAdminAtSignIn`, sub-setting under Start Kodiak Cleaner When Windows Starts, with a WarnText warning; only the --startup start).
  `Integration.SyncNoPromptTask` keeps it while either uses it; installed (MSI) copy only; changing either needs administrator rights.
  The Run entry stays the start method. Task Scheduler can't pass arguments, so `TryLaunchViaTask(args)` writes them to
  %TEMP%\<Id>-start.txt and the elevated copy takes them (`TakeTaskStartArgs`); Core `ElevatedStartArgs` allows only window-opening ones
  (open switches, --startup, --activate, --updated, --restarted, --page=<key>), 60 s old at most; anything else asks Windows as before
  (another program must never get Kodiak Cleaner's jobs run as administrator through the task). `ElevatedStartArgsTests`.
- Settings audit (Ted, 2026-12-14): Skip the User Account Control Prompt is a sub-setting of Always Start as Administrator and only acts
  with it on (`Settings.Load` turns AlwaysAdmin on for an old SkipUac-only ini); Show Running Tasks First sits under Open To, Restore
  Favorites under Favorites Order. Every settings card opens with an `IntroText` line, never a hand-made Caption (`SettingsAuditTests`).
- Single instance (0.8.48): the hand-off pipe allows this person's account (`WindowsIdentity.User`), never `PipeOptions.CurrentUserOnly`, which only lets in the token owner (Administrators for an elevated copy) and so dropped every normal launch's hand-off.
- Disk Analyzer (Ted, 2026-10-12): `DiskAnalyzerPickWindow` picks All Drives (local only), Individual Drives (ticked, network too) or Folder from a
  dropdown (Ted, 2026-10-22; fixed 760x660 window, the drive cards scroll, Select All/Clear); drives are read in the background with 5 s each. `DiskAnalyzer.Scan` keeps folders only (paths worked out from the parent, per-kind byte totals), reads
  drives and top folders side by side, and the open folder's files are read again on opening (`FilesIn`). `TreemapView` (squarified,
  `Treemap.Layout`, up to 3 levels) and `KindBarView` color by `FileKind` with `DiskColors`, which follow the scheme and accent (Ted, 2026-10-12):
  the current Accent's hue turned per kind (`AccentShades.ChartShade`), lightness fitted so OnPrimary reads on it (4.5:1). Removing a file updates every folder above it (`DiskNode.FileRemoved`). The largest files are Large Files' job: Find Large Files Here (`LargeFilesViewModel.SearchIn`) opens it on the open folder (Ted, 0.9.37; the Largest Files list was removed).
  Fast scan (Ted, 2026-10-13, `NtfsFileTable`): a whole local NTFS drive, as administrator, is read from its master file table through a
  read-only `\\.\X:` handle (whole-cluster reads); records 0-15, reparse points and the short 8.3 names are left out, hard links count once.
  Anything unexpected returns false and `ScanTop` walks the folders instead, so the fast scan must never fail a scan. Tests use the two
  mkntfs/ntfs-3g images in tests/.../Fixtures.
- System Restore page (Ted, Point-in-Time Restore): System Restore | Point-in-Time Restore segments. Create Restore Point uses
  `RestorePoints.CreateNow`, which sets SystemRestorePointCreationFrequency to 0 for that one call (backed up, put back) so it never
  skips quietly. Point-in-Time Restore (`PointInTimeRestore`, Windows 11 24H2/25H2 build x.8737+) reads and writes only the `_UX`
  values Settings uses under `PITR\Settings` (Active, SnapshotInterval, MaxTimespan in minutes, MaxGlobalSize in MB), backed up
  first; `_GPO` values win and lock the controls. Snapshots come from `PITR\Snapshots` (shadow copy IDs) with times from
  Win32_ShadowCopy. Snapshot Now starts Windows' own `\Microsoft\Windows\Setup\PITRTask` with TASK_RUN_IGNORE_CONSTRAINTS
  (undocumented by Microsoft; the task isn't changed). Restoring only happens in WinRE (Restart to Recovery = `shutdown /r /o`).
  Never delete Point-in-Time snapshots directly; Windows manages them.
- Background tasks (Ted, 2026-10-23, `BackgroundTasks`): every page method that sets IsBusy (or IsScanning/IsMeasuring) starts
  `using var task = BackgroundTasks.Start(this, "Title Case Verb Phrase")` and sets `task.Percent` (or `task.Step(done, total)`) when it can
  tell; null means a moving bar (a test checks every busy page). MainWindow shows the newest task of a page that isn't open as a card in the
  bottom right corner (`MainViewModel.CornerTask`, after 1 s so quick reads never flash it; click opens the page, X hides it until the next
  task). Closing, tray Exit, Restart as Administrator and Install Now ask with `MainWindow.ConfirmExit` (Close Anyway | Keep Open, Keep Open
  the default and what Esc means); Close to System Tray and Windows signing out never ask.
  Time (Ted, 2026-10-23): `ProgressClock` (Core) gives "1:05 elapsed · about 3 min left"; time left only after 5 s and 2% since the
  percentage last started over (a drop or a first value), counted down between updates. `RunningTask.TimeText` ticks once a second from one
  timer that runs only while a task does; `Rough` marks a guessed percentage (~42%, "rough guess"). Pages show it with `Views/TaskClock`
  under their own bar (follows the page's newest task, hides itself).
- Time Guide (Ted, 2026-12-09, Core `Util/TaskGuide`, `Util/StepTimes`, `Tools/IntegritySteps`; App `StepTimesStore`, `RunningTask.SetStep`,
  `Views/TaskClock`, `MainViewModel.TimeGuide`): every task says what it's doing in plain words, what that means and how long it usually
  takes. `TaskGuide.Rules` gives each task title (by prefix) a key, page, explanation and estimate; `TaskGuideTests` fails for a title
  passed to BackgroundTasks.Start or a page's Run/RunAsync without one, so a new tool needs a rule. Tools with steps call
  `task.SetStep(new TaskStep(key, now, explain, estimate, scope))` (Integrity Check's chkdsk/sfc/DISM readers, Cleaner items, Drive
  Wiper passes, Defrag and TRIM drives); estimates name what they're based on (drive size, type, used space). chkdsk's Total stops at
  99% before the USN journal check, which has no overall percent: that part turns the card's bar indeterminate. Each finished step and
  whole run is timed into Logs\Step Times.csv (`StepTimes`, newest 5000, local only, in both privacy policies); a cancelled run calls
  `task.Stopped()` so it isn't counted. TaskClock (under every page's own bar) shows step, explanation, estimate + this PC's average,
  then the elapsed/left line; the corner card and Running Tasks show the step too. The Time Guide bar above every tool page
  (`[General] ShowTimeGuide`, Settings > Tools > Time Guide) lists the page's jobs with the usual time and "Yours", and after a run
  `StepTimes.Compare` ("Took 2:50, 22 s faster than your average (3:12)"; the first run says there's nothing to compare yet).
  chkdsk checks run `/scan /perf`.
- Window size (Ted, 2026-11-28, `Core/Util/WindowSize`, `MainWindowSize`): every page was measured at nine sizes; 1600x960 is the first
  where every tool fits without squeezed step tiles, a scrolling page or cut-off choices. A first start opens at 1600x960 (before Text
  Size) when it fits the work area with 24 px to spare, else maximized (restored size 92% of the screen). Closing (or hiding to the tray)
  saves `[Layout] Window=left,top,width,height[,max]` (GetWindowPlacement, pixels); the next start puts it back with SetWindowPlacement in
  SourceInitialized, moved and shrunk onto the nearest screen's work area, and `TextScale.KeepSize` stops Text Size growing it again.
  Re-measure (and change `WindowSize.ComfortableWidth/Height`) when a page gets a lot bigger.
  Screen limits (Ted, 2026-11-28, `MainWindowSize.Guard`): MaxWidth/MaxHeight follow the work area of the screen the window is on
  (plus the maximize overhang; WM_SIZING holds a dragged edge to the work area); the minimum is 960x640 (Text Size in) or, per side,
  half the work area when that doesn't fit (`WindowSize.SmallestOn`); WM_MOVING keeps the middle of the title bar inside a work area
  (`WindowSize.KeepGrabbable`). Re-fitted on WM_EXITSIZEMOVE, WM_DPICHANGED, WM_DISPLAYCHANGE, work-area changes and `TextScale.LimitsChanged`.
  Snap the Window to Screen Edges (Ted, 2026-12-11, Core `WindowSnap`, Settings > General > Window, `[Layout] SnapToEdges` default on,
  `SnapDistance` 6/12/24 px, `SnapHold` Easy 60 / Firm 160 (default) / Locked, all at 100% and scaled by DPI): WM_ENTERSIZEMOVE takes the
  screen the drag starts on as home and measures the invisible resize edges (DWM frame bounds), so the visible edge snaps. WM_MOVING
  (`SnapMove`, before KeepTitleBar) and WM_SIZING (`SnapResize`, before HoldToScreen) put an edge within the distance of the work area's
  edge on it and hold it there until pushed past by more than the hold; once let go it snaps (no hold) to the screen under the pointer.
  Shift (GetKeyState) turns it off for that drag. Mac settles on mouse-up (`WindowSnapper`); Linux can't: GTK 4 can't move windows.
  Tray round trip (Ted, 2026-12-15): WM_WINDOWPOSCHANGED notes the real normal-window rect and which visible edges touch the work area
  (`Limits.LastNormal`/`Flush`, not while `Away`); `TrayIcon` calls `MainWindowSize.Hiding` before Hide and `Returned` after Show, which puts that
  rect back and re-puts flush edges on the current work area. Save writes LastNormal (Windows Snap leaves the old size in normalPosition).
  `Placement.KeptOn(..., hangSide, hangBottom)` lets the ~7 px invisible border hang past the work area, so a snapped window reopens on the edge.
- Small windows (Ted, 2026-11-27): MainWindow MinWidth 960, MinHeight 640 (TextScale scales them). `Views/PageHost` puts every page in a
  vertical ScrollViewer and sizes it to the viewport but never below the page view's own MinHeight (else `PageHost.DefaultFloor`, 480), so
  a short window scrolls the page instead of squeezing lists into each other; set MinHeight on a page whose lists need it (Archives 700,
  860 with stacked panes). Near the minimum width (window content under 1040, back over 1100) the sidebar folds to icons
  (`MainViewModel.SetNarrow`, not saved); opening it by hand keeps it open until the window widens. Archives stacks Folders above the
  file list under 620 px (`ArchivesView.Panes_SizeChanged`) and moves the open file's name under the path.
  `PageHost` also takes the mouse wheel for the page unless the pointer is over an inner ScrollViewer that can still scroll that way, an
  open ComboBox or a multiline TextBox.
- Windows images (Ted, 2026-11-30, `ArchiveReader.Wim.cs`): Archives opens .wim/.esd/.swm (`ArchiveFormat.WindowsImage`, "MSWIM" magic) with wimlib
  1.14.3 via ManagedWimLib 2.5.3 (LGPL-3.0+, its own libwim-15.dll, in THIRD-PARTY-NOTICES and Credits; `WimLibrary.Ensure` loads only the
  bundled copy: beside the exe, runtimes\<rid>\native, else the single-file unpack folder via NativeLibrary.TryLoad + GetModuleFileName).
  Read only. Split sets: `WimParts.Find` matches pieces by header GUID in the same folder, any piece opens the set, a missing piece is named;
  DISM gets `/SWMFile:<dir>\install*.swm` (`WimParts.DismPattern`). Several editions = one folder each ("1 - Name", `WimParts.EditionFolder`),
  read on first opening (`ArchiveReader.IsUnread`/`ReadFolder`, `ArchiveSession.NeedsRead`/`Read`, off the main thread via
  `ArchivesViewModel.ReadThenShowAsync`); Extract and Save As read the editions they cover first. Reparse points (junctions/links) are left out.
  Extraction goes through a hidden .kodiak-wim-* folder beside the targets in batches (2000 files or 1 GB). `ArchiveSession` indexes children
  per folder (`_children`), so never go back to scanning Items per folder. Windows Image: .swm opens from piece 1; Make One WIM File (`JoinCommand`,
  .esd/.swm only) exports every edition into one WIM via `<target>.kodiak-part`. Windows To Go applies a split set with /SWMFile.
- Archives Edit (Ted, 2026-11-27): `ArchivesViewModel.EditRowAsync` copies the file out (ExtractToTemp, or a copy of an added file so
  the person's own file is never changed), opens it with `Shell.EditFile` (text kinds in Notepad, else the shell's edit verb, else Open
  With; never runs it) and watches the copy; each save there is `ArchiveSession.Add`ed into the same folder (shown "Changed, Not Saved",
  `ArchiveItem.IsReplacement`). Watchers stop on Close. Virtual Drives reads the mounted list only on Refresh (Ted: no auto-load).
- Close prompt (Ted, 2026-11-27): `BackgroundTasks.ConfirmStop` lists running tasks and every page's `AddPendingSource` lines (Archives: an
  archive not saved, a file still open in an editor, found by a window title naming it). A page with unfinished work registers a source.
- USB Drives (Ted, 2026-11-27): every write (flash, bootable USB, clone) always removes every partition first (`WipeFirst` is always
  true; Quick or Thorough), says up front the drive will be formatted and everything deleted, and Check the Drive Afterwards (default on)
  reads it back: flash and clone compare sectors, a bootable USB compares every copied file's SHA-256 (`UsbWriter.VerifyFiles`).
  Write mode by image: drive images and hybrid ISOs byte for byte; Windows and other ISOs copied file by file onto a fresh partition;
  .gz/.xz/.bz2/.zip unpacked while flashing (`UsbWriter.OpenImage`).
- Archives tidy (Ted, 2026-11-27, review 0.9.10.11): no archive open = one centered NoSession card. Step tiles are Grids with
  SharedSizeGroup rows (StepHead/StepText/StepMain/StepMore) so the 1-2-3 buttons line up. `PageHost.WheelPage` gives the wheel to an
  inner ScrollViewer while it can still move. Drive pickers use `WipeDisk.PickerTitle`/`PickerDetails` (DiscTabStyles `DrivePickerItem`);
  `Views/DriveInfoButton` (Disk DP) opens a popup of `DriveDetails.QuickLines` (ReadQuick: no health/events) with More Details and Copy.
- USB Writer new letters (Ted, 2026-11-28): diskpart scripts that make partitions run through `DriveWiper.RunDiskpartSteps` (one step per partition via `UsbPlans.SplitDiskpart`; format/assign after `select partition N`, retried while "There is no volume selected", which `WipeMethods.IsNothingSelected` counts as an error). `UsbWriter.Partition` then returns only volumes new since the wipe whose root opens (`ReadyRoots`, up to 45 s; after 10 s an unlettered new volume gets a free letter). Never reuse the letter the drive had before the wipe.
- Windows Setup USB default (Ted, 2026-11-28, "Automatic"): `UsbPlans.Auto("windows", hybrid, biggestFile)` is GPT, UEFI, one FAT32 partition when every file is under 4 GB (`Fat32FileLimit`, as Microsoft's media tool), else NTFS with the FAT32 "UEFI START" partition (`NeedsStartPartition`), so install.wim/esd is never split by default; after verify the start partition is hidden (`UsbPlans.HideStartScript`: letter removed, GPT attribute no-drive-letter; failure only logged). FAT32 + DISM split stays an Advanced choice. No third-party UEFI NTFS driver is bundled: the start partition holds only Microsoft-signed start-up files (and boot.wim, hence ~800 MB), so Secure Boot works.
- Extended Label and Icon Files (Ted, 2026-11-28, `BootableUsbOptions.ExtendedLabel`, default on): bootable USB gets autorun.inf (label = the chosen drive name via `UsbPlans.ExplorerLabel`, Ted 2026-11-28, so Explorer never shows a different name; `UsbPlans.DriveTitle` only when the drive has no name; UTF-16) replacing the image's own; icon = the image's setup.exe for Windows, else autorun.ico from Core/UsbIcons (`UsbPlans.IconFamily`: lettered colored tiles made from Fredoka, never brand logos). Verify skips the replaced autorun.inf. GPT is tried first; a drive that refuses it gets MBR.
- Windows Setup Choices (Ted, 2026-11-28, from his screenshot of another tool; never name it): defaults on = Remove the TPM/Secure Boot/Memory Checks, Don't Require a Microsoft Account, Skip the Privacy Questions; off = local account, region, `NoAutoEncryption` (PreventDeviceEncryption), `LeaveOutExtras` (`UsbPlans.ExtrasCommands`, specialize pass, each delete ends `exit /b 0`), `BlockOldBootManagers` (SkuSiPolicy.p7b copied to the new PC's EFI partition in specialize, KB5042562; warn: can't be undone) and `BootableUsbOptions.Use2023BootFiles` (`UsbWriter.BootFiles2023Folder`: this PC's Windows\Boot\EFI_EX + Fonts_EX, same processor only; replaced files skipped by verify; switch greyed when missing).
- install.esd to install.wim (Ted, 2026-11-28, `BootableUsbOptions.ConvertEsdToWim`, default on, switch shown only when the image has an ESD): `UsbWriter.ConvertInstall` takes install.esd or a split install*.swm set (`UsbPlans.IsConvertedInstall`; never when install.wim exists) to temp and DISM-exports every edition (/Compress:max /CheckIntegrity, /SWMFile for splits) into sources\\install.wim (FAT32: temp WIM, split to .swm at 4 GB); when DISM can't read it (encrypted 2015-16 ESDs; never decrypt with outside keys) it logs why and copies the original. Switch: Make One Install.wim. Simple's plan uses `UsbPlans.EstimatedWimBytes` (1.45x the ESD) to pick NTFS.
- Rainbow Progress (Ted, 2026-11-28, approved mockups): `Views/RainbowProgress` (Part Fill under the content, Edge over the card edge) on `DiscTabStatus`; colors from Core `Appearance/RainbowShades` (the only colors made outside the theme files: Color.FromArgb from hue); drifts and breathes only with `Motion.Enabled`, still otherwise; `[Appearance] RainbowProgress` (default on, Settings > Appearance > Motion) via `Motion.Rainbow`.
- Compatibility first (Ted, 2026-11-28): defaults always favor the most PCs; smaller or faster variants are opt-in Advanced choices with an explanation.
- Start-up partition (Ted, 2026-11-28): last on the drive (main = partition 1, which older Windows shows on removable drives); after the check `UsbPlans.HideStartScript` removes its letter (GPT also hidden + no drive letter, 0xC000000000000000). Never give it the EFI system partition type (Ted, 2026-11-29): with a second ESP on the stick, Windows Setup stopped after applying the image with "The boot configuration data store could not be opened ... multiple indistinguishable devices". `AutoPlayGuard` (QueryCancelAutoPlay) cancels AutoPlay while any DiscTab job runs. Opt-in Small (1 MB) (`BootableUsbOptions.SmallStartPartition`, `UsbPlans.UsesSmallStart`: NTFS only, FAT format): UEFI:NTFS loader + NTFS driver from Core/UefiNtfs (GPLv2, MS third-party-CA signed, unchanged, hashes in its README and a test; notice + written offer in THIRD-PARTY-NOTICES; the loader needs its own EFI\Rufus folder name on the hidden partition, never shown in UI text). Default stays Microsoft's files.
- Arm64 (Ted, 2026-11-28, follows the image): `UsbPlans.ImageArchitecture` (only bootaa64.efi = arm64), shown via `ArchitectureName`; `Auto(..., arch)` makes non-hybrid Arm Linux/other GPT UEFI; LinuxImages has Ubuntu (LTS) for Arm; Download Windows opens the Arm64 page on an Arm PC.
- Bootable USB drive name (Ted, 2026-11-28): defaults to the image's own volume name (`UsbPlans.DefaultLabel`, through `Label` for the file system); WINSETUP/LIVE USB/USB DRIVE only when the image has none. Editable.
- Recent drive names (Ted, 2026-11-28): `[USB Writer] RecentNames` (quoted, | separated, `UsbPlans.RememberName`: newest first, 10) fill the editable Drive Name/Volume Label drop-down after each bootable USB; Clear Names asks first. "Use Image Open in Archives" (was Use the Open Image, then Use Image from Archives Tab) has an i button (`DiscTabViewModel.OpenImageHelp`).
- Type FORMAT (Ted, 2026-11-28, `[USB Writer] TypeFormat`, default on, switch in Advanced > Before Writing): flash, bootable, clone, multi-boot and Factory Defaults end with `UsbDrivesViewModel.ConfirmTypedFormat` (drive details + `TextPrompt.Ask(requiredWord: "FORMAT")`, whose button stays disabled until the word is typed).
- USB Writer non-USB drives (Ted, 2026-11-28): Show Non-USB Drives (`ShowEveryDrive`, a tick box in Simple's Select Target and the switch in
  Advanced) lists every drive `DriveWiper.ListDisks` allows; erasing one that isn't `UsbWriter.IsUsbOrRemovable` (start, Factory Defaults)
  always asks again ("This Is Not a USB Drive"). diskpart: `WipeMethods.DiskpartSucceeded` treats a failure code whose only errors are
  `IsHarmless` ("already online", from `online disk noerr`) as success; callers still check the drive letter. Zorin OS Core is in
  `LinuxImages` (kernel.org mirror, checksum list found by name in the release folder; untested from the cloud: the proxy blocks it).
- Multi-Boot USB (Ted, 2026-11-27): Core `Tools/Discs/MultiBoot` (MBR: FAT32 300 MB "KODIAK BOOT" active + "KODIAK ISOS" FAT32 or NTFS
  with an ISOs folder; Ubuntu's signed shim/GRUB/MokManager embedded unchanged from Core/MultiBoot, hashes in its README and
  MultiBootTests, licences in THIRD-PARTY-NOTICES). GRUB menu globs ISOs/*.iso each start (loopback.cfg, else casper/live/Fedora/openSUSE);
  `grub-script-check` runs in tests when present. `UsbWriter.MakeMultiBoot`/`AddIsos`. UEFI only; Windows ISOs point to Bootable USB.
  Never name other multi-boot tools.
- PageHost centres the page scroll bar in the 32 px gap right of the page (`BarReach`).
- Review builds show the fourth version number (`AppInfo.Revision`, e.g. 0.9.10.8 Beta); releases (revision 0) show three.
  Review builds are numbered from the LAST RELEASED version, never the one they become (Ted, 2026-12-10): work for 0.9.62 is
  reviewed as 0.9.61.1, 0.9.61.2, ... (`tools/release/review-version.sh` prints the next one) and pushed as 0.9.62, so the update
  check offers the release to a review copy and the release MSI's exe (x.y.z.0) replaces the review's. Never number a review
  0.9.62.N: `UpdateManifest.IsNewer` ignores the fourth part, so 0.9.62 would never be offered and its MSI wouldn't overwrite the exe.
- GroupToolbar pop-outs: the window's PreviewMouseDown also sees clicks inside the open panel (it's in this window's logical tree), so
  those are let through; Deactivated ignores a panel under the pointer (Wine activates the panel's window on click).
- Search boxes above tables use `Views/SearchBox`; Select All ticks only what the search shows. Every search box must be a SearchBox (Ted, 0.9.42: it has the clear X, and Esc clears; SearchClearTests fails on a hand-made search TextBox).
- Scroll areas (Ted, 0.9.1 Beta): a ScrollViewer clips what's drawn outside it, focus rings included, so its Padding never insets the left or top
  (Mass Rename's Examples were cut off); put the space on the content's Margin. Right Padding for the scroll bar is fine (a test checks).
- Accessibility (WCAG 2.1 AA audit, 2026-10-24): `Views/AccessibleNames` (registered in App.Start) names every button, check box,
  switch, text box and drop-down for screen readers from its own label, the label beside it (a Settings row's title; caption = help
  text), "Select <row>" for table tick boxes, or its tooltip; set `AutomationProperties.Name` where that guess is wrong. Icon-only
  buttons need a ToolTip. Keyboard focus always shows (table cells `CellFocusVisual`, dividers light up); text boxes and drop-downs
  use `ControlBorder` (3:1); each sidebar list is one Tab stop (arrow keys inside). `AccessibilityTests` checks these.
- Text Size (Settings > Appearance, Ted 2026-10-24): `TextScale` (registered in App.Start) puts a `LayoutTransform` on every window's
  content (80-200%, `[Appearance] TextSize`, `Core/Util/TextSize`), grows the window's size and minimum size with it (capped to the
  screen) and keeps it centered. New windows get it automatically; fonts stay fixed in the styles. The slider sends its value on
  release (`UpdateSourceTrigger=Explicit`), never mid-drag.
- Duplicate Finder (Ted, 2026-10-12): searches folders and whole drives (Fixed and Removable, each given 5 s to answer). It never searches Windows,
  program folders, ProgramData, AppData (any user's), Temp\.net, its own folder, or a drive's Recycle Bin/System Volume Information/Recovery,
  as a starting point or inside one (`DuplicateSearchOptions.Protected` + `DuplicateFinder.AlwaysSkipped`). In-Depth (`SimilarFinder`) lists
  similar files with a likeness score (capped at 99%; identical files stay in Identical): content-defined chunks of the first 8 MB, names
  without copy marks, sizes, and pictures by a 64-bit difference hash (`PictureHasher`, Windows' decoders). Only files whose SHA-256
  matches another can be ticked (Ted, 2026-10-23, `DuplicateFileItem.CanTick`): identical sets until Verify Hashes finds a copy changed,
  and in similar sets only files with the same SHA-256 as another there; one copy of each hash always stays. Every In-Depth search hash checks
  its similar sets (Ted, 2026-10-26, `DuplicateFinder.ConfirmByHash`): same-size files in a set get the 64 KB then full SHA-256 (hashes
  from identical sets reused), giving each file a `HashMatch` (Identical, DifferentSize, DifferentContents, Unreadable), shown in Notes
  and the set's badge ("N Identical"). Same Name Only can put exact copies with different names there. Verify Hashes re-reads the shown
  files in full and compares SHA-256; changed copies are unticked and locked.
  Keep Original (was Check All, renamed 2026-10-24) ticks every copy but `DuplicateFinder.SuggestKeep` (no copy mark, outside
  Downloads/Temp, oldest, shortest path), which is listed first in its set as "Likely the original"; Keep Newest/Oldest only tick too,
  nothing is removed before Remove Selected. Results are one DataGrid (`ShownFiles`, grouped by set, sets by most space gained, one
  row per copy: tick, Name, Folder, Size, Modified, Notes, Show). Ticks keep running totals (`Ticked`), and bulk ticking goes through
  `Bulk` so the summary updates once (Ted, 2026-10-24: a full recount on every tick froze the app with tens of thousands of copies). Remove To: Recycle Bin, or A Folder (`DuplicateMover`): a dated
  "Duplicates yyyy-MM-dd HHmmss" folder per move with files under their old drive and folders, Duplicate Report.csv (kept copy, old place,
  new place) and moves.json for Restore (`DuplicateRestoreWindow`, never overwrites a file at the old place). The folder is never searched.
  The page is three cards: Summary, Actions, Results. The faster-as-administrator note is its AdminNeeds entry (the bar at the top).
  Fast scan (Ted, 2026-10-23): a whole NTFS drive (Fixed or Removable) is listed from its file table when Kodiak Cleaner runs as
  administrator (`NtfsFileTable.TryListDrive`, the Disk Analyzer's reader with `keepFiles`), with the same folders left out through
  `keepFolder`; anything else (folders, FAT32/exFAT, no admin) falls back to the folder walk. Hard-linked files are listed once.
  Matching stays size first, then a 64 KB SHA-256, then full SHA-256, so only same-size files are ever read.
  Name Matching (Ted, 2026-10-12, In-Depth only, `NameRules`): Match Similar Names lists files whose names are alike (edit distance,
  words in any order; Name Similarity %, default 80) even when contents differ; Leave Out of Names (Copy Marks and Version Words on,
  Dates and Times and Numbers off) plus the person's own words; Any File Type compares names across types. Name Patterns (* any text,
  ? one character, # a number) make one set per pattern, shown first with a Name Pattern badge and no percent. Options aren't saved yet.
- Mass Rename (Ted, 2026-10-12, `MassRenamer` in Core, `MassRenameViewModel`): renames files in one folder (subfolders optional,
  `--page=rename`). Rules apply in order: pattern tokens ({created} {ext} {folder} {modified} {name} {num} {taken}, with :format,
  :1-5 slices and :3 padding), Find and Replace (plain or regular expression, 1 s timeout), Letter Case (Title Case follows Ted's rule:
  short joining words stay lower inside a name), Tidy Spaces, Extension. The preview flags names Windows won't take, two files
  getting one name and names already in the folder (from a listing read at load, nothing read per keystroke); those keep their
  names. Only ticked files are numbered. Renames go through a temporary name so swaps and case-only changes work; a file that
  fails keeps its name. The journal (`Backups\Mass Rename\last-rename.json`) is written before renaming and Undo Last Rename
  reverses it, skipping files changed since. Never offers Windows, program folders, ProgramData, AppData, Kodiak Cleaner's own
  folders, a drive root, hidden/system files or linked folders. Rules are remembered in `[Mass Rename]` (values quoted, so spaces survive).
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
- Registry checks (Ted, 0.8.30): 15 categories in `RegistryScanner.Categories` (A to Z, Look For grid of 3 columns, Select All). Only report what is
  definitely gone (`PathChecks.IsMissing`); never files in the Windows folder (`MissingOutsideWindows`), drivers, boot/system-start services,
  or HKLM file extensions. COM classes and type libraries only when every listed file is gone.
- Registry backups keep rare value types (hex(N) via RegQueryValueEx) so restores bring back the same type.
- Command line (Ted, 0.8.53, `Cli` in CommandLine.cs): `/clean [/items:]`, `/list-items`, `/registry [/scan-only] [/categories:]`, `/uninstall:<name|{GUID}> [/quiet]`,
  `/list-programs`, `/help`; `-` and `=` work too. Handled in `App.Start` before single-instance and the Always Admin/Skip UAC relaunch, so it never
  opens a window. Same rules as the GUI: caution items never run, registry fixes always back up, uninstall backs up first, leftovers only from
  Programs. Output attaches to the parent console; exit codes 0 done, 1 some failures, 2 bad switch/not found, 3 uninstall didn't finish.
  `Core/Util/CommandLineHelp` (Ted, 0.9.1 Beta) is the one description: `Cli.Help` (/help), Settings > Help > Command Line (`commandline`,
  Copy puts an example on the clipboard with the exe's full path) and the README's Command Line section. A new switch, exit code, page key or
  Settings page goes in CommandLineHelp and the README; `CommandLineHelpTests` checks them against CommandLine.cs, MainViewModel's
  PageByKey and SettingsViewModel's pages.
- Tool commands (Ted, 2026-12-06, `ToolCommands*.cs`, help in Core `CommandLineHelp.Tools`): every tool page has `KodiakCleaner.exe /KEY [action] [targets] [/options]`, KEY = its page key (`Cli.ToolKey`: only one `/` or `-`, never `--`). No action = read-only list/report; changes are action words and follow the page's own rules (.reg backup, Recycle Bin, refusal lists, AdminNeeds wording via `NeedsAdmin`, ActivityLog line saying "command line"); `/json` prints `CliTable.Json`. `RunTool` clears the SynchronizationContext so waiting on async page code can't deadlock; long jobs call `BeginRun` (run log, bar, moving icon). Entire Drive wipes, USB Writer writes and driver removal stay window-only. A new tool page needs a Tools entry and a Dispatch case (`ToolCommandTests`), or an entry in `ToolCommandTests.NoToolCommand` with why.
- Run logs, /status, terminal bar and the moving icon (Ted, 2026-12-03, 0.9.28): every windowless cleaning (`Cli` jobs /clean
  /deepcleaning /registry /uninstall, `AutoClean.Run`, `ScheduledCleaning.Run`) goes through Core `RunLog`: each item on a timed line in
  Logs\Runs\<date time> <title>.log (kept for [General] KeepReportsDays, see Cleaning Reports; follows Keep an Activity Log; /log: adds a copy), echoed to the terminal, and a status file
  Logs\Status\<pid>-run-xxxx.json (removed at the end; last.json keeps the last result). The open window writes Logs\Status\<pid>.json
  (`WindowStatus`, from BackgroundTasks). `/status [/follow]` reads them (`RunStatus`; exit 4 when nothing is busy). Echo is automatic only
  when started from a terminal (AttachConsole); never open a console unless /console. On a real console `TerminalBar` draws a bar on the last
  line (UTF-8 code page for the run, restored after; braille spinner only in Windows Terminal, plus its OSC 9;4 taskbar progress).
  Each step gets its own bar and clock after `TerminalBar.StepShownAfter` (2 s; `RunStatusEntry.ItemStartedUtc`, 0.9.30); long tools report `TaskProgress` from their own output through `SystemTasks.Tool(..., onPiece)` + Core `ToolProgress` (DISM percent, compact file count, Disk Cleanup PurgeProgress). Progress follows `[General] TerminalBar` (Settings > Cleaning > Show Progress on the Command Line, default on; 0.9.29, renamed 0.9.32) unless /progress or /bar, or /noprogress or /nobar, decides for one run (`Cli.ShowBar`, the no- switches win). A real console gets the bar; captured output (Console.IsOutputRedirected: a launcher such as Ted's Fresh Start, a pipe, a file) gets `TerminalBar.ProgressLine` instead (Ted, 0.9.32): `@progress ` + JSON on every change and at least every `ProgressEvery` (5 s), last line state done/stopped with exitCode, terminal only, not the run log; /progress gives them on a console too. Keep the field names stable: other programs parse them. `WorkingIcon` (own STA thread, scheme Primary/OnPrimary) shows unless `[General] WorkingIcon` is off or /silent or /noicon; Stop After
  This Item cancels `RunLog.Token` between items. /silent with a command = no output, no icon; `--silent` alone still means open in tray.
- Cleaning Reports (Ted, 2026-12-05, 0.9.36, `CleaningReportsViewModel` in `CleaningReportsWindow`, opened by the Cleaner page's Cleaning Reports button; Ted: part of the Cleaner, not its own tool, no page key; keep each tool separate): every cleaning leaves a short JSON record
  (Core `CleaningRecord`/`CleaningRecords`, item names, counts and sizes only, never file names) in Reports\Cleaning Reports\History through
  `CleanReports.Record` (Cleaner page Clean and Clean Everything, schedules, /autoclean, tray Run Cleaner Now and Fix Registry Issues Now, every
  command-line /clean /deepcleaning /registry /scan; page Analyze isn't recorded). `CleaningSource` says where it started. Records, detailed
  reports and run logs are kept for `[General] KeepReportsDays` (Settings > Application > Keep Reports and Logs For: 7/14/30/60/90, default and
  most 90; `ReportRetention`, by the date in the file name, pruned at start, after each record and on a change). The monthly activity log isn't
  part of it. Any new kind of cleaning must call `CleanReports.Finish` or `Record`.
- Kodiak Cleaner never uninstalls itself (Ted, 0.8.54, `SelfGuard`): its own entry (upgrade code's product codes, or "Kodiak Cleaner" by Ted Tabaka,
  or this copy's folder) is left out of Uninstall, batches, Delete Entry and `/uninstall`, with a message pointing to Control Panel.
- Reset to Default for all settings is the last card in Settings > Advanced (Ted, 0.8.59; was on the Developer page in 0.8.55, removed
  in 0.9.0 Beta, and replaces the old Reset Settings row in Application). `Settings.Reset` keeps the supporter code but starts LaunchCount again
  (Ted, 0.8.60), then `Donation.SupporterTurnsPromptOff` keeps Supporters' reminder off.
- Programs: Product Code column (`ProgramItem.ProductCode`, the uninstall key's GUID) with right-click Copy Product Code and Copy Uninstall
  Command (`msiexec /x {GUID} /qn`, Windows Installer programs only) (Ted, 0.8.53).
- New startup programs (Ted, 0.8.53, `NewStartupWatch`): at start (after `Integration.SyncAll`) and every 10 minutes while running, entries not in
  the Startup History (`StartupHistory.NotYetSeen`) pop up in `NewStartupWindow` with Keep/Disable/Delete each; Kodiak Cleaner's own entries are
  skipped and the first look only records. `[General] NotifyNewStartup` (default on) turns it off.
- Programs actions (Uninstall, Repair, Rename, Delete Entry) are buttons and a right-click menu. Rename and Delete Entry
  back up the uninstall entry first; Delete Entry never touches program files. Tools are listed alphabetically.
- Settings footer, two lines: `Copyright © 2026 TED TABAKA.` then `Free and open source under the MIT License.`
  No Terms of Use link there (Ted removed it); Terms of Use and Privacy Policy are pages under Help.
- Dev and Beta builds show the Beta Software notice at every start until it closes with Don't Show This Again at Startup
  on (`ShowBetaNotice`, also a switch under Settings > General). Stable builds never show it.
- Automatic updates (0.8.40): read `updates/<channel>.json` ({channel, version, msi: {url, sha256}}) from the website, accept only an
  .msi on https://www.kodiakcleaner.app (no redirects followed), verify its SHA-256 and start msiexec on exit without waiting (so the exe isn't
  locked); every start deletes .msi/.zip downloads older than 10 minutes from %TEMP%\<Id>-Update for every channel (Core `UpdateDownloads`, Ted 0.9.35); a hidden cmd.exe reopens Kodiak Cleaner when msiexec exits with 0 or 3010 (restart needed) (Ted, 0.8.43; 3010 since the 2026-12-05 audit; Core `UpdateCommand`). Two switches (Ted, 0.8.51): Check for Updates Automatically (`[Updates] AutoUpdate`) only checks and shows a notice; Download and Install Updates Automatically (`AutoInstall`, greyed out while checking is off; defaults to the old AutoUpdate value so earlier opt-ins keep installing) also downloads and installs. With checking on, the check follows `UpdateSchedule` ([Updates] Interval, Ted 0.8.44: On Startup (default), Every Hour, Every 4 Hours, Daily, Every 3 Days, Weekly, Twice a Month (15 days), Monthly; listed in that order, not A to Z), checked at start and by a 5-minute timer while open. Every release must refresh the website's update
  file with the new version and the MSI's SHA-256 (release-<ver>/updates/beta.json). `UpdateManifest.Parse` only accepts a file whose
  "channel" is the app's own, so Dev 0.8.x installs read updates/dev.json with "channel": "dev"; that file points them at the newest Beta MSI
  (Dev 0.8.121 shows it as "0.9.0 Dev is available"; the MSI's name doesn't matter, only https://www.kodiakcleaner.app/...msi and its SHA-256).
  What an update brings (Ted, 2026-12-03, 0.9.29 Beta): a check the person starts that finds a version reads
  https://www.kodiakcleaner.app/updates/changelog.json (`UpdateChanges`; website build.mjs writes it from CHANGELOG.md) and opens
  `WhatsNewWindow.ShowComing` with every version after the installed one up to the offered one (Install Update / Not Now; See What's
  New reopens it). If that file can't be read the update still works. What's New's list keeps its wide, always-shown scroll bar. Changelog text (the shared ReleaseTemplate) is selectable via the `SelectableText` TextBox style (Decorator content host so the wheel still scrolls); What's New has Copy All (`Changelog.ToText`).
  Install Right Away When Running as Administrator (Ted, 2026-12-14: "install updates automatically, turned off by default, and without
  needing admin ... only if it starts and runs as admin"; `[Updates] InstallWhenAdmin`, sub-setting under AutoInstall, greyed out until both
  switches above are on, can be turned on as a standard user with a note that it only acts as administrator): Core `QuietInstall` decides,
  App `QuietUpdateWatch` acts. Only while running elevated (the msiexec it starts inherits the rights, so no UAC prompt), MSI or portable.
  After a download reaches Ready a 1-minute timer (only while an update waits) installs when nothing runs (`BackgroundTasks.Any`/`Pending()`)
  and the window is in the tray, minimized or the PC idle 10 min (GetLastInputInfo): msiexec /qn, reopened with --updated plus --tray/
  --minimized/--window (`UpdateService.QuietReopenSwitch`), and `[Updates] QuietUpdateTo` makes the next start show a Good tray notice
  only if it really is that version. A standard-user copy keeps install-on-close.
  Silent installs everywhere (Ted, 2026-12-14: "fully silent, only show the GUI when needed or asked"): every in-app MSI install is /qn.
  As administrator via hidden cmd.exe (`UpdateCommand.InstallThenReopen(quiet: true)`); as a standard user /qn can't raise UAC, so a hidden
  powershell.exe (`UpdateCommand.ElevatedInstallScript` + `PowerShellArgs`, -EncodedCommand) does Start-Process msiexec -Verb RunAs -Wait and
  reopens as the user (the old copy with only the open switch if UAC is declined or it fails). `UpdateService.ReopenSwitch`: install on close
  (X, tray Exit) = --tray; Restart to Update / Install Now = --window; tray menu = as it was. Never go back to /passive in the app. Linux/Mac never run the GUI as root/admin: no equivalent.
  Portable self-update (Ted, 2026-11-28, 0.9.15 Beta): the update file may also carry `portable: {url, sha256}` (KodiakCleanerPortable.zip;
  the publish workflow writes and checks it). The same two switches apply; `UpdateService.CanInstall` needs that entry and a writable folder,
  else the person is pointed to the website. On exit `PortableUpdate.Apply` (Core) takes only top-level files and Docs\ from the ZIP, never
  KodiakCleaner.ini/Backups/Logs/Reports, renames each replaced file to *.kodiak-old, moves the new one in from the .kodiak-update staging
  folder and rolls everything back on any failure; then the new exe opens with --updated (Claim waits for the closing copy) and the next
  start deletes the *.kodiak-old files (`CleanUpAfterPortableUpdate`). Never overwrite the running exe in place.
  Open To (Ted, 2026-12-09, Core `OpenToPage`): `[Layout] OpenTo` (a page key, default cleaner, or `last` = Last Page Used via `[Layout] LastPage`,
  written in OnNavigated only while `last` is chosen) is the page at start and on every return from the tray (`TrayIcon.Reopen`: tray click,
  Open, or a second start with nothing to open; notification clicks and --page= keep using Restore). A hidden tool falls back to Home. With
  `[Layout] ShowRunningTasks` (Show Running Tasks First, default on) and a task running, `RunningTasksWindow` (modeless, owned by the main
  window) lists every `BackgroundTasks.Running` task with its page, bar, percent, time and Open, plus `BackgroundTasks.Pending()` lines;
  the tray menu's Show Running Tasks opens it any time.
  Close to System Tray never holds back a downloaded update (Ted, 2026-12-09, 0.9.55: 0.9.51 never installed 0.9.54 because the X only hid it): while `UpdateService.PendingVersion` is set the X quits through `MainWindow.ConfirmExit`, installs and reopens (Core `CloseActions.Decide`, `TrayIcon.OnClosing`); after that the X hides to the tray again.
- Pop-ups (0.8.19, Ted): always `Dialogs` (Confirm, Warn with a caution box, YesNoCancel, Info, Error), which shows the themed `MessageWindow`;
  never `MessageBox` directly. Yes/No pop-ups show No on the left and Yes on the right as the default (Enter) button (Ted, 0.8.50,
  replacing No as the default); Esc or closing means No. On a warning, Yes is a `DangerButton`.
- Every menu follows the scheme (Ted, 2026-12-06): tray icons' menus come from `TrayMenu.Create` (a WPF ContextMenu
  carrying its own copy of Controls.xaml's menu look, colors read from the scheme on each open, so the moving icon's own thread can use it).
  The ContextMenu is only the item list: `NativeTrayIcon.ShowMenu` shows it in `TrayMenuWindow` (Ted, 2026-12-14: the see-through pop-up a
  ContextMenu opens in, made and destroyed on every open, still took ~3 s on his PC), one plain (not layered) Topmost window per menu,
  made once and only shown/hidden, rows bound to each MenuItem's Header/IsEnabled/Visibility, a row click raises MenuItem.ClickEvent,
  the menu's Opened is raised before each show. Never open tray menus with IsOpen again.
  No Windows Forms (size review, Ted 2026-12-09: it was ~9 MB of the download): icons by the clock are `NativeTrayIcon` (Shell_NotifyIcon,
  hidden HwndSource for clicks, re-added on TaskbarCreated), pictures from `TrayIconImages` (exe icon via PrivateExtractIcons, WPF drawings
  to HICON); never add UseWindowsForms back (SizeReviewTests). Every TextBox style sets `ContextMenu` to `TextMenu` (Windows'
  own text box menu ignores implicit styles); read-only boxes show only Copy and Select All. `WindowMenu` replaces the title bar's
  window menu (right-click caption/icon, Alt+Space) with a themed ContextMenu that posts the same WM_SYSCOMMANDs. `ThemedMenuTests`
  checks these. Always Show the Tray Icon (`[Advanced] AlwaysShowTrayIcon`, default on, Ted 2026-12-06): `TrayIcon.SyncWithSetting` keeps the
  icon while the app runs; a left click restores the window. Windows' own file/folder pickers, notifications, jump list and Explorer's Recycle Bin menu can't be themed.
- Services (Ted, 2026-12-07, 0.9.54): right-click > Set Start Type, double-click or the Service Options button opens `ServiceOptionsWindow`
  (four start types as ChoiceCards with `WindowsServices.StartHelp`, Start/Stop/Restart); it calls `ServicesViewModel.RunAsync`/`ChangeStartAsync`, so
  admin, protected list, .reg backup and confirms stay in one place. Restart = sc stop, wait for STOPPED (`StateFromQuery`, 30 s), sc start.
  Never bind a nested submenu's generated items with `RelativeSource AncestorType=ContextMenu` (the old Set Start Type submenu never ran: the
  submenu's popup isn't under the ContextMenu); use a top-level item or a pop-up.
- Notices (Ted, 2026-12-10, Core `Util/Notices`): every notice has a `NoticeKind`: Good (green circle with a white checkmark, theme
  `GoodBadge`/`OnGoodBadge`, the `NoticeBadge` style; tray balloons get `TrayIconImages.GoodCheck` as NIIF_USER), Info (no warning sign) or
  Warning (only real problems). Never show the warning sign for good news ("You have the latest version" did until 0.9.64). `App.Notify(text,
  page, topic, kind, asked)`, `NotifyFromTray` and `TrayIcon.Notify` take a `NoticeTopic` (Ted, 2026-12-14: Core `Notices.Topics`, A to Z:
  Cleaning Stopped for Safety, Drive Almost Full, Drive Health Problems, Resource Watch Alerts, Startup Items to Review, Still Running in the
  Tray, Tools That Are Due, Updates; `[General] NoticesOn` = Show Notifications, the one-touch switch on the Settings row and atop the pop-up,
  and `NoticesOff` = turned-off topic keys; the old NoticeGood/NoticeInfo/NoticeWarnings are only read once to migrate). A new background notice
  needs a topic (a new one goes in Notices.Topics; NoticesTests checks the callers). Updates off: `UpdateFlow` keeps the banner hidden for what
  the automatic/scheduled check found (`Found`/`DownloadAsync(asked: false)`), until the person clicks something. The pop-up keeps How Long
  Notices Stay under Advanced (`[General] NoticesAdvanced`). They follow Settings > General > Notifications (`NotificationsWindow`, a pop-up:
  `[General] NoticeSeconds` 120 default, 10 to 3600, -1 = Until I Restart Kodiak Cleaner, 0 = Never Hide Them (the notice bar's notice is saved in
  NoticeKept/NoticeKeptKind and shown again at the next start), NoticeKeepWarnings, NoticeClearWhenAway;
  Ted 2026-12-11); `asked` (an answer to a click) always shows. EVERY notice follows the time (Ted, 2026-12-11: "all notifications in
  general"): dismissible bars (notice bar, update banner while not busy, Ko-fi banner) and TrayNoticeWindow use `Views/AutoHideNotice` (pass
  the notice's kind for Keep Warnings), which counts from when the notice's own Visibility turns Visible, in the tray too, pausing only while the pointer moved onto it in the
  last 15 s (Ted 2026-12-11: banners must go after 2 minutes and when minimized to the tray; Clear When Away is on by default); the update status line
  on About/Settings › Updates clears itself (SettingsViewModel `_statusCountdown`); tray balloons are taken down (`TrayIcon.TakeDownLater`).
  Clear When Away: MainWindow calls `AutoHideNotice.WindowWentAway()` on minimize/hide. A new notice of any kind needs the same. The tray menu's Check for Updates answers in `TrayNoticeWindow` (Kodiak Cleaner's own pop-up above the clock, NoticeBadge + `TrayUpdate.ResultTitle`, AutoHideNotice; Ted 2026-12-10), never a Windows balloon, so it shows even with notifications off.
- Every window uses `UseLayoutRounding="True" TextOptions.TextFormattingMode="Display"` for crisp text (0.8.27).
- README screenshots live in `docs/images/` (never shipped in packages); retake them when pages change.
- Clipboard copies go through `ClipboardHelper` (retries, then a plain message), never `Clipboard.SetText`.

## Feedback and Support
- Never put Ted's email address anywhere: app, docs, installer, tests, website (Ted, 2026-10-10, 0.8.56; a test checks).
  Contact & Feedback buttons open the website's Contact Us form (`AppInfo.ContactUrl`) in the browser with `?topic=` and
  `&version=`. Nothing is sent automatically, no hidden data in links, and Copy Details never includes files, folders or user names.
- Web links always open through `Shell.OpenUrl`: run as administrator it hands http(s) links to explorer.exe (the running shell opens them as the
  signed-in user), so the browser never starts elevated (pre-Beta review, 2026-10-25).
- Security issues are reported privately, never in public issues. Contact & Feedback has four buttons (Ted, 0.8.24):
  Send Feedback, Report a Problem, Request a Feature and Security (the security form); no separate security link. Only Send Feedback is
  filled (AccentButton); the other three and Star on GitHub are plain (one primary per page, 0.9.9 Beta, Ted left it to us 2026-11-19).
  Report a Problem (2026-12-10, was Report a Bug; Core `ProblemReport`, `FeedbackViewModel.ReportProblem`) copies ReportDetails + up to 15
  error lines of the last 14 days' activity log, PC name, user folder and user name replaced, then opens the form on Bug Report. The error
  pop-up for a mistake inside Kodiak Cleaner (`Dialogs.Problem`) offers the same button. Report a Problem itself never sends; sending
  is only Send Log Report, after the preview (see Usage and log reports above).
- Website: https://www.kodiakcleaner.app/ (Ted, 0.8.28; `AppInfo.HomepageUrl`): About > Learn More Website, HOMEPAGE.url and the MSI support/help/update links. Updates come from the website since 0.8.40; release files also go on GitHub releases; source and Star on GitHub stay on the repo.
- The repository (ttabakagroup/kodiak-cleaner) was private 2026-10-06 to 0.9.0 Beta; Ted chose to make it public at 0.9.0 (2026-10-25), so "repositoryPublic" is true. version.json's
  `"repositoryPublic"` (false, and false when missing; `DocsFolder.RepositoryIsPublic(json)`, `AppInfo.RepositoryIsPublic` from the build's
  RepositoryPublic metadata) is the only switch: while false, Download.url, Project Page (website /open-source/) and the MSI's update link point at the
  website and Star on GitHub is hidden, in every channel. Ted flips it when the repository goes public. Rate Kodiak Cleaner points to starring it on GitHub until there's a store listing.
- Never say "donate" or "donation" (or "tip") in text users see (Ted, 0.8.118): Supporter perks make it a purchase, so it's
  "Support on Ko-fi" / "support Kodiak Cleaner". Internal names (Donation class, ini keys) stay. Why It Was Made is Ted's own text.
- Never offer anything in return for a rating. Support link: https://ko-fi.com/s/aabd61b988 (the Kodiak Cleaner supporter item in Ted's Ko-fi Shop; every donate button uses AppInfo.KoFiUrl). The only donation asks are the ones Ted asked for in 0.8.55
  (`Donation`): the startup pop-up (`DonationWindow`, `[General] ShowDonationPrompt`, can't be turned off before 10 launches counted in
  `[General] LaunchCount`, never stacked on Getting Started/What's New) and the banner on every 10th launch. Supporters see neither.
- Supporter tier only (Ted removed Premium). Codes are verified offline; never run `make-key` for Ted or touch his private key.

## Versions and Channels
- `version.json` is the single source: `{ "channel": "beta", "version": "0.9.1", "targetStable": "1.0.0", "repositoryPublic": true }`.
- Dev 0.8.x (ended at 0.8.121 Dev, 2026-10-25), Beta 0.9.x (current: Ted's "Go beta!", 2026-10-25, Windows only; the Linux and
  Mac apps stay Dev), Stable 1.x. Never change channel unless Ted says so ("move to stable" = 1.0.0, "new minor release" raises the stable minor).
- Show `AppInfo.VersionName` ("0.9.0 Beta") wherever a version is shown or sent.
- There is no Developer page or ReleaseBuild switch any more (Ted, 0.9.0 Beta): every build is the same. `build.ps1 -Release` (tagged CI
  builds) and every Beta or Stable build refuse to build with the test supporter key or without a CHANGELOG entry.
- Channel moves: every channel installs to Program Files\Kodiak Cleaner with one upgrade code and product name, so an installed Dev is
  upgraded in place (MajorUpgrade; KodiakCleaner.ini is kept, NeverOverwrite). Windows registrations still carry the channel (`AppInfo.Id`,
  e.g. \KodiakCleaner.Beta in Task Scheduler, "Kodiak Cleaner Beta AutoClean"); `Integration.MoveFromOtherChannels` (SyncAll) moves the
  other channels' entries over and uninstall removes every channel's.

## Commit Routine
After each completed, tested change:
1. Run `dotnet test tests/KodiakCleaner.Core.Tests` (and build the app). Don't commit if anything fails.
2. Bump the patch number in `version.json` (+0.0.1) unless Ted gave a channel or minor instruction.
3. Add the entry to `CHANGELOG.md` under `## [version_name] - YYYY-MM-DD`, grouped by area. CHANGELOG.md started fresh with 0.9.0 Beta
   (Ted): plain user language, no "(Ted)" tags, no internal names. The Dev history is `docs/history/dev-changelog.md` (embedded, shown by
   About > All Changes Since the Start together with CHANGELOG.md); never edit it.
4. Update README.md and this file if behavior or rules changed.
5. Commit as `[version_name]: short summary` with a body listing changes by area.
6. Tag `v[version]-[channel]` (e.g. `v0.9.1-beta`; stable as `v1.0.2`).
7. Every GitHub release carries `KodiakCleaner-<Branch>-Setup.msi` (bare, so Download.url can link it; Ted, 0.8.31) and
   `KodiakCleaner-<Branch>-Portable.zip`, Branch = Dev, Beta or Stable, the same name every release (standard, 0.8.31; replaces
   Ted's 0.8.10 versioned names). No Setup ZIP since 0.8.37 (Ted): the bare MSI is the installer deliverable everywhere,
   including release folders (Ted gets builds through GitHub and the C:\Projects\KodiakCleaner copy). On Windows `build.ps1`
   makes both; on Linux publish the exe, then run `installer/package-linux.sh publish dist` (WiX under Wine; the same files as
   build.ps1, a test checks it). Both take the channel from version.json (KodiakCleaner-Beta-Setup.msi, MakeDocs `beta`). Test the MSI installs before shipping.
   The Portable ZIP also carries, beside the exe (Ted, 2026-11-27, `DocsFolder.PortableFiles`, MakeDocs' third folder): Download Kodiak
   Cleaner.url (direct download of the newest Portable ZIP, `DocsFolder.PortableDownload`), Kodiak Cleaner Homepage.url and `<exact version>.txt`
   (`DocsFolder.VersionFileName`, e.g. 0.9.13.txt or 0.9.13.1.txt for a review build: version, date, links, then CHANGELOG.md's entries only;
   never the Dev history or any mention of it, Ted 2026-11-27). The website's portable download is KodiakCleanerPortable.zip (Ted, 2026-11-27);
   the old KodiakCleaner-Portable.zip redirects to it. The MSI doesn't install them.
8. Docs (standard): `tools/MakeDocs` writes Changelog.txt, Download.url, Homepage.url, License.txt, Privacy.txt, ReadMe.txt
   (from `dist-files/ReadMe.md`, the user-facing read me) and TermsOfUse.txt as plain text with CRLF. Both ZIPs have a `Docs\` folder and the
   MSI installs it to `Program Files\Kodiak Cleaner\Docs`. Download.url: the website's /download/ page while "repositoryPublic" is false (and
   always for Dev and Beta, since build sessions can't make GitHub releases); once it's true, Stable:
   `releases/latest/download/KodiakCleaner-Stable-Setup.msi`. Project Page (About) opens the website's /open-source/ page and Star on GitHub
   is hidden while `AppInfo.RepositoryIsPublic` is false; both switch to GitHub when Ted sets "repositoryPublic": true.
9. Deliver the project-folder layout (`C:\Projects\Kodiak Cleaner`, standard's project-folders.md) as one `Kodiak Cleaner.zip` when
   C:\Projects can't be reached: Source (with .git), Website (+ReadMe.txt, no .dev.vars/.wrangler/node_modules), Assets\Design,
   Assets\Logos, Assets\StoreAssets, Assets\Git (mirror clone), Application\Windows, Application\Linux, Docs, ARCHIVE\ChangelogComplete.txt.
   Every release package also carries the newest Linux app ZIPs (Ted, 2026-10-05): KodiakCleaner-Dev-AppImage.zip and
   KodiakCleaner-Dev-Deb.zip from /mnt/project-files/kodiak-linux/dist (built by the Linux thread; Linux and Mac stay Dev), listed in FILE-LIST.md.
   The changelog resets only when Ted moves to Beta or Stable (it reset at 0.9.0 Beta); ChangelogComplete.txt is the running history.
Never push on your own (Ted, 2026-10-26, replaces the old push-without-asking rule): post a review build for Ted and push only after he says "push"; then have the PC copy synced.

## Testing on Linux
The app builds on Linux (WindowsDesktop SDK copied in) and runs under Wine for screenshots: `sudo tools/container/setup.sh` sets up
the SDK in a fresh container, and `--wine` adds Wine, Xvfb (:97) and stand-in fonts with real icons. Never set TMPDIR for Wine (it crashes). Wine can't check
supporter codes (no ECDSA in its CNG); for Supporter-theme screenshots use a throwaway scratch build (the Developer page preview is gone).

- Motion polish (Ted, 2026-12-06, mockup approved "Build it!"): `Views/MotionFx` (registered in App) runs one-off motions only, all gated by `Motion.Instance.Enabled`: page rise (PageHost calls `EnterPage`: 10 px, 380 ms BackEase 0.3 spring, 220 ms fade, first 8 Card borders staggered 40+45·i ms), pop-up 0.97 to 1 zoom, switch knob slide (300 ms), RadioButton pill/dot, button press 0.97. Only opacity and render transforms; clear animations on Completed. Nothing may loop while idle or hidden. EVERYTHING STAYS IN ITS PLACE: busy ProgressBars use `BoolToVisHidden`, status lines keep a fixed height, controls that depend on a choice are grayed out, never hidden. Choices are `Segment` or `ChoiceCard` RadioButtons (never plain radios); big step buttons use `StepButton`; AccentButton takes no Padding/MinHeight/FontSize overrides; whole-number font sizes. Check for Updates is `Views/UpdateButton` (Phase Idle/Checking/Downloading/Ready/Current, Progress drives the edge). `MotionPolishTests` checks these.
- Smooth motion + one danger warning (Ted, 2026-12-07): no overshooting easing anywhere (BackEase/Elastic/Bounce banned; use `MotionFx.Glide`, QuarticEase out). Sidebar NavButton highlight is the `Hl` part (cross-fades) and the `Pill` glides from the old item. Every Yes/No that deletes, removes, erases, uninstalls or forgets uses `Dialogs.Delete` (MessageKind.Danger: red X, stripes with Strong Danger Warnings, ends with `DangerText.Standard`); in-page delete warnings use `Style="{StaticResource DangerBanner}"` (Tag="Always" for stripes regardless of the setting). Strong Danger Warnings is on by default since 0.9.52 (older LastSeenVersion turns it on once). Tests: MotionPolishTests.
