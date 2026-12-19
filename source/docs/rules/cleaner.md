# Cleaner and Cleaning

Part of the project rules ([CLAUDE.md](../../CLAUDE.md)). Read before changing: Cleaner items and order, Advanced Cleaning, tasks, Disk Cleanup items, browser edits, Clean Everything, schedules, Analyze speed, registry checks, Cleaning Reports.

- Cleaner Advanced Cleaning (Ted, 0.8.16): `CleanTarget.Advanced` items sit in one group, hidden behind the Advanced Cleaning button, never ticked
  by default, unticked again when hidden. After an analysis they are measured quietly and suggested only per `AdvancedAdvice` (1 GB, or 200 MB on a nearly full drive).
- Advanced Cleaning shows a warning (Yes/No) every time it is opened (Ted, 0.8.17).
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
  storage (chat media). Custom folders came later as Your Own Folders (below).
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
- Registry checks (Ted, 0.8.30): 15 categories in `RegistryScanner.Categories` (A to Z, Look For grid of 3 columns, Select All). Only report what is
  definitely gone (`PathChecks.IsMissing`); never files in the Windows folder (`MissingOutsideWindows`), drivers, boot/system-start services,
  or HKLM file extensions. COM classes and type libraries only when every listed file is gone.
- Registry backups keep rare value types (hex(N) via RegQueryValueEx) so restores bring back the same type.
- Cleaning Reports (Ted, 2026-12-05, 0.9.36, `CleaningReportsViewModel` in `CleaningReportsWindow`, opened by the Cleaner page's Cleaning Reports button; Ted: part of the Cleaner, not its own tool, no page key; keep each tool separate): every cleaning leaves a short JSON record
  (Core `CleaningRecord`/`CleaningRecords`, item names, counts and sizes only, never file names) in Reports\Cleaning Reports\History through
  `CleanReports.Record` (Cleaner page Clean and Clean Everything, schedules, /autoclean, tray Run Cleaner Now and Fix Registry Issues Now, every
  command-line /clean /deepcleaning /registry /scan; page Analyze isn't recorded). `CleaningSource` says where it started. Records, detailed
  reports and run logs are kept for `[General] KeepReportsDays` (Settings > Backups > Keep Reports and Logs For: 7/14/30/60/90, default and
  most 90; `ReportRetention`, by the date in the file name, pruned at start, after each record and on a change). The monthly activity log isn't
  part of it. Any new kind of cleaning must call `CleanReports.Finish` or `Record`.
- Your Own Folders (Ted, 2026-12-19, missing-settings audit): Settings > Cleaning > Your Own Folders. Also Clean (`[Cleaning] AlsoClean`,
  "path>pattern|...") makes one Cleaner item per folder (`OwnFolders.Targets`, group Your Own Folders, id `own.<hash of path+pattern>`, ticked when
  added), added in `TargetRun.Catalog()` so the Cleaner, schedules, the tray, /autoclean and the command line all see them; not in Clean
  Everything's recommended list. `OwnFolders.Refusal`: full path, at least two levels down (PathSafety), never Windows/program folders/the
  profile's main folders themselves (FileShredder.Refusal) or the Backups folder. Never Clean (`[Cleaning] NeverClean`) is checked inside
  `FileCleaner.Analyze` for every Files item, so nothing in it is ever listed. Use Defaults keeps both lists.
- Skip Programs That Are Open (`[Cleaning] SkipOpenPrograms`, on, as Linux/Mac): off, `TargetRun.RunningBlocker` lets plain Files items run while
  their program is open; BrowserEdit and Cookies-to-Keep edits still always wait. Keep Recent Files For (`[Advanced] KeepRecentDays` 1/7/30,
  Core `RecentFiles`) sets both Keep Recent switches' age (ini keys TempOlderThan24h/RecycleBinOlderThan24h kept).
