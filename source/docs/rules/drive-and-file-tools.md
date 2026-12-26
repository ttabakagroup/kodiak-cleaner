# Drive and File Tools

Part of the project rules ([CLAUDE.md](../../CLAUDE.md)). Read before changing: Drive Wiper, Defrag and TRIM, Driver Cleaner, Integrity Check, Boot Timer, Disk Analyzer, System Restore, Duplicate Finder, Mass Rename, Hash Checker.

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
  handed to Drive Health (`DriveHealthScanner.RecordWiperCheck`, Ted 2026-12-26 one job, one owner): the check is added to the
  drive's Drive Health history and its report goes to Reports\Drive Health. Never write during a check; a test keeps GenericWrite and writes out of DriveHealthCheck.cs.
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
  Reports\Drive Health (progress card after a check, Step 4: Actions, and Integrity Check's details card). A PaneRows divider ("wiper")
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
- File Shredder, Driver Backup and Deleted File Recovery (Ted, 2026-12-15, 0.9.76): Core `Tools/FileShredder` (passes 1/3/7,
  random rename, truncate, delete; refuses system, program and Kodiak Cleaner folders and the standard folders themselves).
  Right-click Shred (`--shred=`, HKCU verb, `[File Shredder] RightClickMenu` off by default, removed on uninstall and Remove Windows
  Changes) only puts files on the list: nothing is shredded without the page's question. Driver Backup: `pnputil /export-driver`
  of every oem*.inf into Backups\Drivers with a list and Restore Drivers.cmd (Windows only). Deleted File Recovery reads the NTFS
  file table (`NtfsFileTable`, unused records, $Bitmap says whether clusters were reused), and FAT32/exFAT cards and sticks through
  `FatRecovery` (audit 2026-12-15: deleted folder entries; FAT32 reads one piece from the first cluster, exFAT follows its chain or
  NoFatChain; the FAT or allocation bitmap judges the chance). It copies only to another drive, compared by Windows' volume name
  (`VolumeIds`: subst letters and folder mounts resolved; a drive it can't tell is refused), and deletes its .kodiak-part on stop or
  failure (Windows only). Linux and Mac have File Shredder (Files/Dolphin/Nemo actions; Finder Quick Action).
