# Programs, Startup and Services

Part of the project rules ([CLAUDE.md](../../CLAUDE.md)). Read before changing: Uninstall, Programs and its History, Startup entries, new startup programs, Services.

- Uninstall (Ted, 0.8.14, `UninstallFlow`): scan, back up the uninstall entry and found keys (`Before_Uninstall`), run the uninstaller, and only
  when the entry is gone rescan and show `LeftoversWindow` (all ticked; folders/shortcuts to the Recycle Bin, keys and startup entries backed up).
  `LeftoverNames`/`LeftoverFinder` match exact names only, never generic names, protected folders, roots or other programs' folders.
- Programs (0.8.15): program icons (`ProgramIcons`: DisplayIcon, Installer ProductIcon, main exe), tick boxes + Select All; batch uninstall
  runs the full flow per program strictly one at a time, waiting for helper uninstallers (Temp, Un/Au_/_iu/unins) to close.
- Startup lists startup entries only; scheduled tasks that run at startup are in Scheduled Tasks (Only Tasks That Run at Startup; Startup's Startup Tasks button opens it so, Ted 0.9.37). Startup History still records them (`StartupHistoryStore.RecordTasksNow` after each read).
- Startup (Ted, 0.8.17): Add makes a .lnk in the Startup folder (`ShellLink`; a picked shortcut is moved unless Move the Shortcut is off).
  `StartupHistory` (Backups\Startup History\history.json + shortcut copies) is updated whenever the list is read, never in the background;
  every removal (Startup page or Uninstall leftovers) is backed up and marked; History restores removed entries. Back Up Settings copies it too.
- Programs History (Ted, 0.8.22): `ProgramHistoryStore` (Backups\Programs History\history.json) records every Delete Entry, Rename, uninstall
  and removed leftover. Restore uses the .reg backup (reg.exe import), the Recycle Bin, or the Startup history; uninstalls are record only.
  Every new removal on the Programs page must be recorded there. Back Up Settings copies it.
- Programs: Product Code column (`ProgramItem.ProductCode`, the uninstall key's GUID) with right-click Copy Product Code and Copy Uninstall
  Command (`msiexec /x {GUID} /qn`, Windows Installer programs only) (Ted, 0.8.53).
- Choose What Starts (Ted, 2026-12-19, 0.9.78: one window for the Keep List and Keep Programs Off; `KeepListWindow`). Two plain check-mark
  columns (Ted asked for check marks; an exception to "every setting is a switch"): Allowed = Keep List (`KeepList.Kept`), Startup Guard =
  `StartupGuard.Block(.., Both, false, false)` of the row's program group (`StartupGuard.GroupOf`/`PlaceKeyOf`). Startup Guard is enabled ONLY
  for a program that came back (`StartupProgram.CameBackBefore`, or a Keep List record that came back) and asks `GuardQuestion` (Ted: "it looks
  like this has already been turned off once before..."); services never. Allowed and Startup Guard exclude each other. Advanced has only Tell Me
  and Ask About Turned-Off Items After (Ted: "simplify it as much as possible"; the way, remove and close options are gone from the window).
  Never use the word "keep" for either list again.
- Startup Guard's engine (Ted, 2026-12-18, 0.9.78): Core `Startup/StartupBlocks.cs` (`StartupGroups.Group` groups current entries,
  startup tasks and Startup History's removed records by program file name, never by shared hosts like rundll32/wscript (`StartupBlocks.SharedHosts`);
  `StartupBlocks` = Backups\Startup History\blocked.json; `Plan` decides turn off/remove). App `StartupGuard` (blocks, Unblock, sign-in task
  `<Id>\Startup Guard` running `/startupguard` at logon + 3 min, HighestAvailable only when made by an administrator copy; `SyncTask` in SyncAll,
  `RemoveTask` in uninstall; `[Startup] GuardTaskFor`) (the Keep Programs Off window was folded into Choose What Starts). Two ways (`BlockWay`): Windows' switch now (Keep It Turned Off) and
  Startup Guard; default Both. Remove instead and Close If It Starts Anyway are Advanced, off. The Startup page's read also turns blocked programs off again.
- Startup sources (0.9.78): RunOnce and Policies\Explorer\Run (HKCU + HKLM) have no StartupApproved switch: `StartupItem.CanTurnOff` false, the
  page's switch is grayed and they can only be removed (backed up). Store apps' startup tasks (HKCU ...\AppModel\SystemAppData\<package>\<task>
  State: 1 = turned off by the person, 2 = on): on/off only, `CanRemove` false. `SetEnabled` throws InvalidOperationException for no-switch entries:
  every caller catches it.
- Scheduled tasks are never read on the main thread (Ted, 2026-12-18, Keep List stutter): `ScheduledTaskTools.ReadAll` builds every task's actions,
  triggers and program file details, which paused windows. Read with `Task.Run` (Choose What Starts reads startup, tasks and services together;
  `StartupHistoryStore.RecordTasksInBackground`, `StartupGuard.ReadCurrentAsync`/`EnforceAsync`, Scheduled Tasks' Refresh) and record on the
  main thread. `ScheduledTaskItem.Live` reopens the task on the main thread before a switch, backup or refresh there (no cross-apartment calls).
- New startup programs (Ted, 0.8.53, `NewStartupWatch`): at start (after `Integration.SyncAll`) and every 10 minutes while running, entries not in
  the Startup History (`StartupHistory.NotYetSeen`) pop up in `NewStartupWindow` with Allow / Allow This Publisher / Turn Off / Delete each (never "keep"); Kodiak Cleaner's own entries are
  skipped and the first look only records. `[General] NotifyNewStartup` (default on) turns it off.
- Allowed publishers and Kodiak apps (Ted, 2026-12-20): the publisher is the program file's checked signature (`ProgramPublisher` ->
  `FileSignature`, offline), never its version text. `KeepList.Publishers` (keep-list.json) allows everything a publisher signed:
  Choose What Starts ticks it Allowed (tick locked, Publisher column, Advanced > Allowed Publishers with Remove, right-click Allow This
  Publisher / Stop Allowing This Publisher) and the new-program pop-up skips it. Kodiak apps (`KeepList.IsKodiakProgram`: file name starts
  with Kodiak AND company Ted Tabaka or product "Kodiak ...") are always allowed and never pop up. Startup Guard still wins over both.
- Programs actions (Uninstall, Repair, Rename, Delete Entry) are buttons and a right-click menu. Rename and Delete Entry
  back up the uninstall entry first; Delete Entry never touches program files. Tools are listed alphabetically.
- Services (Ted, 2026-12-07, 0.9.54): right-click > Set Start Type, double-click or the Service Options button opens `ServiceOptionsWindow`
  (four start types as ChoiceCards with `WindowsServices.StartHelp`, Start/Stop/Restart); it calls `ServicesViewModel.RunAsync`/`ChangeStartAsync`, so
  admin, protected list, .reg backup and confirms stay in one place. Restart = sc stop, wait for STOPPED (`StateFromQuery`, 30 s), sc start.
  Never bind a nested submenu's generated items with `RelativeSource AncestorType=ContextMenu` (the old Set Start Type submenu never ran: the
  submenu's popup isn't under the ContextMenu); use a top-level item or a pop-up.
- Move to a New PC (Ted, 2026-12-15, 0.9.76): Core `Tools/MoveKit` makes one ZIP (Kit.xml, Wi-Fi\*.xml WLANProfiles from netsh,
  Programs.csv/.html, Add Wi-Fi Networks.cmd, Read Me.txt); the product key comes from the firmware or DigitalProductId and is
  never logged. Include Wi-Fi Passwords (plain text) is under Advanced. Linux and Mac read and make the same format (Mac: names
  only, the keychain keeps passwords).
- Move to a New PC round 2 (Ted, 2026-12-17, 0.9.77): every kit has Everything on This PC (Core `Tools/PcRecord`, HTML + TXT,
  built by App `MoveKitBuilder` for the page, /movepc and the automatic kit). The record NEVER holds a password or the product
  key. Kits carry Settings.ini (every *TaskFor emptied by `MoveKit.ForNewPc`) and the backups in `MoveKit.CarriedBackups` only;
  restore never overwrites a file already there and checks every path with PathSafety. Save Kits To deletes only this PC's own
  kits (`OldKits`). The automatic kit (`MoveKitSchedule`) runs LeastPrivilege, so it has no Wi-Fi passwords. Same on Linux/Mac.
