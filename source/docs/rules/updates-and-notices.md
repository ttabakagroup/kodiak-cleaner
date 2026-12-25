# Updates, Review Builds and Notices

Part of the project rules ([CLAUDE.md](../../CLAUDE.md)). Read before changing: Update History, Scheduled Update Check, automatic updates, review build numbers, Notices.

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
- Review builds show the fourth version number (`AppInfo.Revision`, e.g. 0.9.10.8 Beta); releases (revision 0) show three.
  Review builds are numbered from the LAST RELEASED version, never the one they become (Ted, 2026-12-10): work for 0.9.62 is
  reviewed as 0.9.61.1, 0.9.61.2, ... (`tools/release/review-version.sh` prints the next one) and pushed as 0.9.62, so the update
  check offers the release to a review copy and the release MSI's exe (x.y.z.0) replaces the review's. Never number a review
  0.9.62.N: `UpdateManifest.IsNewer` ignores the fourth part, so 0.9.62 would never be offered and its MSI wouldn't overwrite the exe.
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
- Updates inside the app are a Supporter perk (Ted, 2026-12-25, card "Limit all in-app updates"; Core `UpdatePerk`). Checking, the
  new-version banner and What's New stay free; downloading and installing (Install/Get the Update, the banner's Download Update, tray
  Check for Updates, AutoInstall, InstallWhenAdmin, ScheduledInstall) need `Supporter.IsSupporter`. The one gate is
  `UpdateService.CanInstall` (via `UpdatePerk.InstallsInApp`) plus `QuietInstall.Allowed(..., isSupporter)`; a free copy falls back to the
  website path that already existed for copies that can't install. The saved switches are never changed: the view model shows them off
  and greyed out with the Supporter Perk chip and a Become a Supporter button, and they work again once a code is entered. A free copy
  whose saved settings had any install switch on gets `UpdatePerk.ChangeNotice` once at start (`[Updates] PerkNoticeShown`). Store and
  Steam copies are updated by their store. Linux (core/update_perk.py) and Mac (UpdatePerk.swift) follow the same rule.
