# Kodiak Cleaner for Mac: Project Rules

Kodiak Cleaner for Mac is Ted Tabaka's Mac cleaner and the Mac edition of Kodiak Cleaner (Windows: `source/` in the repo, the folder `KC_WINDOWS_APP` names in the project files,
Linux: `/mnt/project-files/kodiak-linux/`; leave those alone from here). Swift with SwiftUI, a Swift package with no Xcode project:
logic in `Sources/KodiakCore` (Foundation only, unit tested), the app in `Sources/KodiakCleaner`. It follows Ted's app standard
(the appbuilder skill): privacy first, local first, security paramount, convenient, practical and useful to everyone.

## Why This Stack
SwiftUI is the Mac's own toolkit, so Kodiak Cleaner looks and behaves like a Mac app, starts fast and needs nothing installed.
A plain Swift package (no .xcodeproj) builds the same way from Terminal and on GitHub's Macs. Don't switch toolkits without Ted.

## Target
- macOS 26 Tahoe and newer (`LSMinimumSystemVersion` 26.0, `.macOS(.v26)`), built for macOS 27 Golden Gate (the newest, released
  2026-09-14). Universal binary (Apple silicon and Intel). Raise the minimum only when Ted asks.
- Builds need Xcode 26 or newer. This cloud container can't build Swift for the Mac: push to the `macos-dev` branch of
  ttabakagroup/kodiak-cleaner (folder `macos/`) and the workflow builds, tests, self-tests, screenshots and packages it on a
  GitHub Mac, then force-pushes the results (ZIP, DMG, screenshots, logs) to the `macos-dev-builds` branch.

## Privacy and Safety
- No telemetry, analytics, crash reporting, ads, upsells, accounts or background services. No network code at all except
  `KodiakCore/UpdateCheck.swift` and `KodiakCore/UsageReport.swift` (`tests/check_source.py` fails on URLSession and friends anywhere else).
- Usage and log reports (Ted, 2026-12-11, as Windows 0.9.67 / Linux 0.8.46): Contact and Feedback > Send a Report Directly opens
  `ReportView` (SheetKind.report) with every word that will be sent; only its Send button calls `UsageReport.send` (POST JSON to
  www.kodiakcleaner.app/api/report, platform "Mac", which emails Ted and keeps nothing). Counts (pages, tools via DueTools.record,
  days) live in Usage.json and are never sent on their own. Keep the wording and report layout the same as Windows and Linux. Links open in the
  person's own browser. Check for Updates (2026-12-10, as Windows/Linux): updates/mac.json on click or once a day at start with
  `checkUpdatesAutomatically` (off by default); once Resources/keys/update-public.pem exists only a file signed with Ted's update
  key (Windows' 7 payload lines, channel "mac", DMG then ZIP) is trusted; the download's SHA-256 is checked and it is saved to
  ~/Downloads. Install Update / Restart to Update (Ted 2026-12-15, as Windows 0.9.76) then quits and `SelfUpdate.script` (KodiakCore, /bin/sh
  with pid, DMG and .app as arguments) swaps the new .app in and opens it, only when `SelfUpdate.canReplace` (writable folder and
  bundle, not /Volumes or AppTranslocation); otherwise Download and Open opens the DMG to drag in. `ActivityLog` (Logs/Kodiak Cleaner yyyy-MM.log, 12 kept) notes update checks and errors;
  Report a Problem (`ProblemReport`, `AppModel.reportProblem`) copies details + up to 15 recent error lines (home, computer and
  user names replaced) and opens the form on Bug Report. Never send it from the app.
- Room between buttons (Ted, 2026-12-20, as Windows' SpacingTests): a row of two or more buttons is HStack(spacing: 12) or more
  (tests/check_source.py checks it). About > Report a Problem (`ReportProblemCard`) sits right under Check for Updates.
- Error reports (Ted, 2026-12-20, standing rule for every app, as Windows 0.9.78 / Linux 0.8.52): KodiakCore/ErrorLog.swift keeps one
  JSON record per error in Logs/Errors (always on; newest 100, 90 days; same mistake within a day counted once). Records: every
  `ActivityLog.error` whose error isn't Cocoa/POSIX/URL/OSStatus (caught), Objective-C exceptions (crash, NSSetUncaughtExceptionHandler),
  and macOS crash reports ~/Library/Logs/DiagnosticReports/KodiakCleaner*.ips since Logs/Errors/checked.txt (system). Steps from page
  changes (memory only). `ErrorLog.clean` removes home, user, computer, non-system paths, emails and IPv4. ErrorReportsView.swift:
  ErrorOfferView (Send Error Report -> ReportView kind "error", Copy, Save as ZIP to the Desktop, Close), the next-start offer once
  no other sheet shows, ErrorReportsView (KCTable, right-click, preview, Delete through DialogRequest), Settings card. Never send on its own.
- The one exception to "no nags" is the support reminder (Ted, 2026-10-10; same as Windows 0.8.55): see Interface.
  Nothing else may ask for money or nag.
- No remote resources. Fredoka Regular + SemiBold (with the OFL) are bundled and registered for this process only; every color scheme uses Fredoka for all text (Ted, 0.8.16); icons are SF Symbols or the apps' own icons.
- Settings: `~/Library/Application Support/Kodiak Cleaner/Settings.json`. Backups and Triggers History: `.../Backups`.
  Where They're Kept (missing-settings audit 2026-12-19, `MoreSettings.swift`): `Paths.data` (dataOverride, set by
  `AppSettings.applyToCore()` in main and AppModel) holds `Paths.dataFolders` (Backups, Logs, Reports, Cleaning Records,
  Drive Health Logs, Resource Watch); settings, schedules and other state stay in appSupport. New data goes under Paths.data.
  Also there: OwnFolders (Also Clean items ranked after the apps, Never Clean checked by find and removeFiles), KeepRecent,
  BackupRetention, UpdateEvery, toolChoices/choice()/AppModel.remember, sorts/rememberSort. DuplicateMover = Remove To a folder.
- The Cleaner only removes files inside the home folder and the person's own temporary folder (`Cleaner.allowed`), never
  follows links, skips sockets, pipes and devices, and leaves the folders the patterns point at in place. Every pattern starts
  with `~/` or `$TMPDIR` (a test checks). Nothing in the Cleaner needs the administrator password.
- Items macOS protects (Safari, Mail, Trash) are marked `needsFullDiskAccess`; without access they show "Needs Full Disk
  Access" instead of failing. Never ask for Full Disk Access by any trick; point to System Settings.
- Administrator work (launch daemons only) goes through `osascript ... with administrator privileges`, one prompt per batch,
  with fixed `launchctl` commands, a strict label pattern and a /Library/LaunchDaemons path pattern. Apple's own items
  (/System) are never changed.

## Cleaner
- Order (Ted's rule): `Cleaner.ordered` sorts macOS first, then programs A to Z, Advanced Cleaning last, items A to Z in every group
  (Default puts ticked items first, re-sorted only when the page opens, on Reset and when Default is picked). Add targets
  anywhere in `catalog()`; never hand-order them. Tests check it.
- Sort By: Default (first, selected out of the box), A to Z, Largest Found, Last Cleaned, Most Space Freed.
- Only programs found on the Mac are listed (`present`). Open programs are skipped while Skip Programs That Are Open is on
  (`processes` are bundle IDs).
- Advanced Cleaning: behind a warning each time it opens, never ticked by default, unticked when hidden. `warning` items
  confirm on tick and are skipped by Select All.
- Never delete bookmarks or anything a browser needs to start.

## Triggers
- Sources: ~/Library/LaunchAgents, /Library/LaunchAgents, /Library/LaunchDaemons, the user's crontab, shell startup files
  (yours and /etc), and Apple's /System/Library/Launch* for reference (hidden while Hide Protected Items is on).
- Off/on: launch agents with `launchctl disable|enable gui/<uid>/<label>` (all-users agents are turned off just for this
  person), daemons with `system/<label>` through the admin prompt, cron lines with the `#kodiak-off# ` marker (same as Linux).
  Remove: only the person's own launch agents and cron lines.
- Every change goes through `Triggers.record` with a backup copy first (`Triggers.backup`); History restores it. New change
  types must do the same.
- Choose What Starts (Ted, 2026-12-19, as Windows 0.9.78 / Linux 0.8.52; KeepListView): Allowed (Keep List) and Startup Guard check marks
  per launch agent; Startup Guard only for programs that came back (Program.cameBackBefore), Advanced only Tell Me + Ask After; never call
  either list "keep" in user text again. Startup Guard's engine (Ted, 2026-12-18): KodiakCore/StartupGuard.swift (tested) groups agents,
  daemons and cron jobs by program (`matchName`: app name, else file name; shells stay per entry), now and past (History backups).
  Blocks in Triggers History/blocked.json. Startup Guard = launch agent app.kodiakcleaner.startup-guard (RunAtLoad) running
  `--startup-guard` (two looks 180 s apart, never asks for a password). Triggers loading runs `enforce(signIn: false, askAdmin: false)`.
  SMAppService Login Items can't be changed by apps: the window links to System Settings.
- Notes: missing program, temporary/Downloads/hidden folder, downloads or unpacks code and runs it, changed in the last 7 days
  (all count toward Needs a Look), and "starts again whenever it stops" (information only).
- Hover details (Ted, 0.8.3; same as Windows 0.8.63): each row's `.help` is `DetailText.lines(item.detailFields)`, one
  "Label: value" line per field with empty ones skipped (`Sources/KodiakCore/DetailText.swift`, tested). New Trigger fields go
  into `detailFields` (an extension at the end of Triggers.swift, outside the groupNames block the Title Case check reads).

## Drive Wiper (Tools)
- Logic in KodiakCore (`WipeMethods.swift`, `WipeDisks.swift`, `DiskEraser.swift`, `FreeSpaceWiper.swift`), tested with a fake
  diskutil (`WipeDisks.diskutil`, `DiskCommandRunner`). Never erase anything for real in tests or CI; the self-test only reads
  disks and prints diskutil's usage lines. Wording follows the Windows edition's Drive Wiper (0.8.112).
- Entire Drive: only external or removable disks can be ticked; the disk behind `/`, the app and the home folder (followed through
  APFS containers to their physical stores) and internal disks are refused with a reason, and every disk is refused if the
  startup disk can't be found. Re-checked (identifier, size, media name) right before erasing. Identifiers must match `^disk[0-9]+$`.
- Three checks (Ted's rule): summary, typed disk identifier, typed ERASE. diskutil runs as the person first; if it needs root,
  the rest of the job runs through one `osascript ... with administrator privileges` prompt with every word single-quoted.
- Passes use `diskutil zeroDisk` and `randomDisk 1` (no ones pass on a whole drive; SSDs get one random pass). There's no
  Verify the Last Pass on Mac: diskutil can't read a pass back. Leave It Uninitialized is `eraseDisk free EMPTY GPT` then
  `zeroDisk short`. Setup is `eraseDisk <FS> <name> GPT|MBR`, falling back from GPT to MBR once.

## Interface
- One job, one owner; every action is also a reaction (Ted, 2026-12-26). Each job (a scan, a fix, a schedule, a history, a
  report) has one owning tool, engine, setting and history. Another tool that offers the same job either hands off (its button
  runs the owner's action or opens the owner's page, and the result lands in the owner's history) or steps aside (when the owner
  already does it, it turns its copy off or gray and says why, with a link). Nothing is removed from the user: the second way
  stays as a shortcut or an option switch, never as a second, separate way of doing it. Check every new tool or setting against
  the existing ones before adding it. Overlap list: Claude Doc "Kodiak Cleaner: one job per feature".
- Lists (Ted, 2026-10-23/24, same as Windows and Linux): rows with tick boxes take `.tickDragRow` and their LazyVStack
  `.tickDragOutline` (Components.swift `TickDrag`): drag paints ticks under an accent outline. Ticks change in one step per
  batch (`AppModel.paint`, `selectAll`, Set operations), never by re-reading every row per tick; new tools do the same.
  Every list says what it shows while empty or loading. Cmd+F (`findRequest`) focuses the page's search field.
- Settings Sort By (`settingsSort`): Default or A to Z, sorting each heading's pages.
- Colors only in `Sources/KodiakCore/Themes.swift` (the standard's exact tokens, same tables as Linux) and turned into SwiftUI
  colors in `Sources/KodiakCleaner/Theme.swift`. Pages use theme names only; `tests/check_source.py` fails on any other color.
- Accents in the standard's order: scheme's own, macOS (follows the Mac's accent color; the Mac's equivalent of the Windows
  swatch), Blue, Teal, Green, Purple, Pink, Orange, Slate, shaded by `accentTokens` (port of accent.js, checked against the
  Linux values). Classic hides its duplicate Blue. `ThemeTests` checks WCAG 2.2 AA for every scheme, mode and accent.
- Classic, Glacier and Lagoon are Supporter themes (fall back to Honey without a code); Honey and all accents are free.
- Settings order (Ted, 0.8.3; same as Windows 0.8.63): on every Settings page the cards are A to Z by title and the switches
  inside each card are A to Z; a Reset card stays last. Supporter's Free and Supporter cards stay side by side as one comparison.
  Add new cards and switches in their A to Z place; `tests/check_source.py` checks it. Captions never point "above" or "below".
- Every setting is a switch (`SwitchRow`/`KCSwitchStyle`); checkmarks (`KCCheckboxStyle`) only for batch selections. One-of-several
  choices use tiles, `Segmented` or swatches. The focus ring is drawn in the theme's focus color (`FocusRing`).
- Title Case for page names, card titles, headings, labels, column headers, buttons, switches, options and chips; help text
  stays sentence case. `tests/check_source.py` checks it.
- Pop-ups go through `DialogRequest`/`DialogView` (themed); risky choices use the danger style and Cancel stays the default.
- Main sidebar (0.8.17, same as Windows 0.9.42 and Linux): logo and two-tone wordmark (home), Find a Tool (Cmd+K,
  `ToolGroups.matches`), Favorites (`SidebarOrder`, right-click to add/remove), Tools under `ToolGroups` headings A to Z
  (Group the Tools off: A to Z), right-click Hide from Sidebar (Settings > Tools brings them back), then System Information,
  Settings and About. New pages go in `Page.tools` with a key in `ToolGroups.byKey` and keywords. Settings has
  its own sidebar: General, Cleaning, Triggers, Tools, Appearance, Supporter, Contact and Feedback, Help (Changelog, Privacy Policy,
  Terms of Use), Developer last in development builds only.
- Settings footer: `Copyright © <year> TED TABAKA.` then `Free and open source under the MIT License.`
- Name: "Kodiak Cleaner for Mac" in full, "Kodiak Cleaner" in running text and as the app's name in Finder and the Dock; never
  with the channel. "Ted Tabaka" only. Plain hyphens. Never mention Ted's other apps.
- Logo: Ted-approved bear logo (`Resources/logo.svg`); the app icon puts it on a Honey cream rounded square for macOS's icon
  shape. Don't redesign it.
- Slogan (Ted's exact words): "Not a Crap Cleaner. A Cleaner App, Built Around What Matters."
- Dev and Beta builds show the Beta Software notice at each start until Don't Show This Again at Startup is on. What's New opens
  after an update.
- Support reminder (Ted, 2026-10-10, the only nag allowed; logic in `Sources/KodiakCore/Donation.swift`, tested): `launchCount`
  goes up each time the main window opens (not `--screenshots` or `--self-test`). The startup pop-up (`SheetKind.donation`,
  `DonationView`) shows while `showDonationPrompt` is on, never for Supporters, never with What's New, and after the
  Beta notice closes when that shows (never stacked). Its Don't Show This Again switch and Settings > General > Remind Me to Support Kodiak Cleaner at Startup stay greyed
  until 10 starts. A banner (`DonationBanner`) shows on every 10th start. Supporters see neither, and a code turns the reminder
  off. Reset All Settings starts `launchCount` again (Ted, 0.8.2); Supporters stay off. Keep the wording identical to Windows and Linux. Never say "donate" or "donation" in user-facing text (Ted, 2026-10-24, 0.8.13): Supporter perks make it a purchase, not a gift; say "Support on Ko-fi", "please consider supporting Kodiak Cleaner". Internal names (`Donation`, `showDonationPrompt`) stay. Getting Started's features list (`features` in HomeAbout.swift) stays A to Z and current.

## Feedback and Support
- Contact and Feedback: four accent buttons (Send Feedback, Report a Bug, Request a Feature, Security) open the website's
  contact form in the browser (`Feedback.link`): https://www.kodiakcleaner.app/contact/?topic=<General Feedback | Bug Report |
  Feature Request | Security>&version=<"0.8.1 Dev (Mac)">, percent-encoded. Copy Details copies the Details, which never
  contain files, folders, user names or findings.
- Never put Ted's email address anywhere (app, docs, tests, packaging, store text). All contact goes through the website's
  contact form (Ted, 2026-10-10). Security reports use the Security topic, never public issues.
- Supporter codes: the same ECDSA P-256 codes as Windows and Linux, verified offline with CryptoKit. Put Ted's
  `supporter-public.pem` in `Resources/keys/` once he has made it. Never handle his private key.

## Versions and Channels
- `version.json` is the single source; build.sh writes it into Info.plist. Dev 0.8.x, Beta 0.9.x, Stable 1.x. Never change
  channel unless Ted says so. `AppInfo.versionName` ("0.8.1 Dev") wherever a version shows or is sent.
- `./build.sh package --release` refuses the test key and a version with no CHANGELOG entry, and turns off the Developer page.

## Commit Routine
After each completed, tested change:
1. Push to `macos-dev` and check the workflow run: tests, self-test and screenshots (look at them) must pass.
2. Bump the patch number in `version.json` (+0.0.1) unless Ted gave a channel or minor instruction.
3. Add the entry to `CHANGELOG.md` under `## [version_name] - YYYY-MM-DD`, grouped by area.
4. Update README.md and this file if behavior or rules changed.
5. Commit as `[version_name]: short summary` with a body listing changes by area.
6. Every release ships `KodiakCleaner-<Branch>-Mac.dmg` and `KodiakCleaner-<Branch>-Mac.zip` (fixed names; the version lives
   in the release tag), each with the `Docs/` folder (seven plain-text files from `tools/make_docs.py`). The Windows project
   folder's `Application\Mac` holds both.
Never publish a release unless Ted asks.

## Notices
Windows 0.9.64 (Ted 2026-12-10): `AppModel.showNotice(text, kind:, asked:)` and `postNotification(..., kind:, asked:)` take a
NoticeKind (good = green circle + white check, info, warning = warning sign; KodiakCore/Notices.swift, tested). asked (default
true for in-window notices) always shows; notices that come by themselves follow Settings > General > Notifications
(noticeSeconds 10..3600, -1 Until I Restart, 0 Never Hide Them = noticeKept across restarts; noticeGood/Info/Warnings, noticeKeepWarnings, noticeClearWhenAway; NotificationsView sheet). Every notice follows the time (Ted 2026-12-11): bars and MenuBarAnswer take `.autoHide(kind:)`, the update status line clears itself (AppModel.followStatus), macOS notifications go through `SystemNotices.takeDownLater`; `AppModel.windowWentAway()` on minimize/hide to the menu bar. The time runs from when a notice appears, also while minimized or in the menu bar; it waits only for a pointer moved onto it in the last 15 s or mayHide false. noticeClearWhenAway defaults to true (Ted 2026-12-11).
Never use the warning sign for good news.

## Ready Tools

Ready Tools (Ted 2026-12-10, as Windows 0.9.63): rules in KodiakCore/ReadyTools.swift (tested); ReadyToolsRunner.swift reads
the lists of likely tools ahead into the shared page states, one at a time, and lets go of plain-read lists after
readyFreeAfterMinutes. A new tool whose page reads a list in `.onAppear { if !state.loaded { state.load() } }` gets an entry
there (with `free` only when letting go loses nothing). Settings: optimizedMode, readyAhead, readyRefreshMinutes,
readyFreeAfterMinutes, pageUses.

## Running Tasks and Open To
Windows 0.9.56 (Ted, 2026-12-09): opening from the menu bar (MenuBarIcon.open while no window shows) goes to `openTo`
(OpenTo in KodiakCore; "last" = Last Page Used, kept in `lastPage`) and shows RunningTasksView while a long job runs.
RunningTasks.current() reads each page's busy state: a new long job must be added there, with a TaskGuide rule for its title (KodiakCore/TaskGuide.swift, TaskGuideTests). RunningTasks.poll() (once a second) times each job into Logs/Step Times.csv (StepTimes) and fills lastResults for the Time Guide line (TimeGuideBar in RootView.swift, Settings > Tools > Time Guide, `showTimeGuide`).

## Resource Watch Hidden Activity
Core `HiddenActivity.swift` (pure: miners, AI list, unseen use, ShortRuns, runs files, OnAndOff, explain, findHidden, newServices, OwnUseGuard, report HTML), app `HiddenActivityView.swift` (HiddenActivityWatch reads launchctl/lsof/codesign off the main thread; checks 2 min after start and every 6 h) and the ResourceRecorder in `ResourceWatchView.swift`. Same design as Windows `HiddenActivity*` and Linux `core/hidden_activity.py`; change all three together. Rows whose program starts with "_" (like `_unseen`) are special and skipped by program lists and trends.

## Guards and Lock
Ted 2026-12-20 (as Windows 0.9.78 and Linux 0.8.52): KodiakCore/Guards.swift (ChoiceGuards, GuardState in Backups/Guards/guards.json,
HostsGuard, BrowserGuard, KodiakLock with CommonCrypto PBKDF2 in the Windows/Linux hash format; GuardsTests) and GuardsView.swift
(ChoiceGuardWatch: 60 s then every 10 min; LockGate in AppModel.page's didSet and startPage; LockView sheet with Touch ID / Mac password
through LAContext .deviceOwnerAuthentication; GuardsSettings, indexed by tools/make_settings_index.py). Privacy choices are recorded by
PrivacySwitchesState.set and the command line, hosts by HostsFile.save. Use Defaults keeps the lock* settings; a change that weakens the
lock asks the PIN (LockGate.confirmChange). Locked tools refuse command-line changes (ToolCommand.run). No Built-In Apps Guard on Mac.

## Signing
Dev builds are ad-hoc signed (Apple silicon needs a signature to run), not notarized, so Gatekeeper asks the person to use
Open Anyway in Privacy & Security the first time. A Developer ID certificate and notarization (Ted's Apple Developer account,
US$99 a year) remove that; only Ted can set that up.

## Window Snapping
Snap the Window to Screen Edges (Windows 0.9.69, Ted 2026-12-11): rules in KodiakCore/WindowSnap.swift (tested, same numbers and
labels as Windows), `WindowSnapper` watches NSWindow move/live-resize notices and settles the window once the mouse is up (macOS
moves windows itself mid-drag, so it can't hold one there). Settings snapToEdges, snapDistance, snapHold; Shift on release skips it.

## December Tools (Windows 0.9.76, Ted 2026-12-15)
Boot Timer (BootTimer.swift: kern.boottime + ps lstart of loginwindow/Dock, history Boot Timer.json), Crash and Wake History
(CrashHistory.swift: DiagnosticReports, `log show` shutdown causes, pmset log/assertions/sched; macOS can't stop one device waking
it), File Shredder (FileShredder.swift: refusal list, passes 1/3/7, Finder Quick Action ~/Library/Services/Shred with Kodiak
Cleaner.workflow runs the app with --shred=; the paths go to the Shred Queue file and a copy already open takes them through the
app.kodiakcleaner.shred distributed notice; never shred without the page's question), Move to a New PC (MoveKit.swift: the
Windows kit format; Wi-Fi names only on Mac, passwords stay in the keychain; Ted 2026-12-17: PcRecord.swift's Everything on This PC
page in every kit, Settings.json + carried backups, Restore Everything, Save Kits To + Kits to Keep, automatic kit launch agent
app.kodiakcleaner.move-kit running --movepc make --scheduled; never put a password in the record), Network Repair (NetworkRepair.swift: dns + renew in
one admin prompt, back up first) and Cleaning Reports (CleaningReports.swift; every cleaning is recorded through BigCleaning.add
with its source and item results). One-touch button first, details under `AdvancedSection`. Change all three editions together.

## Quitting During a Task
Ted 2026-12-16 (as Windows 0.9.76 and Linux 0.8.50): `CloseGuard.mayQuit()` runs first in applicationShouldTerminate (closing the
last window ends up there too; the window is brought back for the question). It asks Pause and Resume Later | Cancel Task and Close
| Keep Running (Esc) from `ClosePrompt.question` (KodiakCore/PausedTasks.swift, tested); settings askBeforeClosingTask,
closeTaskChoice, pausedKeepDays, resumePausedRightAway. Cancel calls each page's stop and waits up to 10 s. Only reading tasks are
in `CloseGuard.pausable` (PausedTasksTests checks): Analyzing, the ToolScan pages (`resumePending` + `.resumesScan`) and Hash Checker
(`HashState.saveForLater`/`resume`). Paused Tasks.json in Application Support; `CloseGuard.offer` asks Resume | Not Now | Forget
Them at start. Never make a changing or removing task pausable. Drive Wiper's whole-drive question (WiperModel.shouldQuit) still runs after.

## Safe Mode
Ted 2026-12-20 (as Windows 0.9.78 Core SafeMode/App SafeModeRun and Linux 0.8.52 core/safe_mode.py): KodiakCore/SafeMode.swift (items by
key path, pause/saveable/decide, SafeModeRun marker files Safe Mode/Last Run.json + Settings That Worked.json in appSupport; SafeModeTests)
and SafeModeView.swift (SafeModeApp: begin in AppModel.init, settle after 60 s, willTerminate = normal quit + restart through a /bin/sh
waiter; SafeModeBar; SafeModeView sheet). AppModel saves `SafeMode.saveable(settings)` so paused values are never written. Never pause a
macOS registration (login item, launch agents). A new effect or background setting goes into `SafeMode.items` on all three editions.

