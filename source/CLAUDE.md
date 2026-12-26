# Kodiak Cleaner: Project Rules

Kodiak Cleaner is Ted Tabaka's Windows cleaner: C# .NET 10 (LTS) WPF app (`src/KodiakCleaner.App`), logic in
`src/KodiakCleaner.Core`, xunit tests in `tests/`, WiX v5 MSI in `installer/`. It follows Ted's app standard:
privacy first, local first, security paramount, convenient, practical and useful to everyone.

## Privacy and Safety
- No telemetry, analytics, crash reporting, ads, upsells or background services. Nothing is sent automatically (a usage or log report goes
  only when the person reads it and presses Send).
- The only network uses are Network Repair's Network Test (pings the router, DNS server, 1.1.1.1 and 8.8.8.8 and looks up one name, only on click), Flash from a Link and Download Linux (Archives and Discs, downloads the person starts; `LinuxImages` reads only the project's own listing and checksum list, https, and deletes a download whose SHA-256 doesn't match) and the update check on the website (`UpdateManifest`, https://www.kodiakcleaner.app/updates/<channel>.json, beta.json for the Beta, since 0.8.40
  because the GitHub repo went private; Ted), off by default and only on request. Any new online feature
  must be off until turned on, explained where it's turned on, and added to PRIVACY.md and store-assets/privacy-policy.html.
- Usage and log reports (Ted, 2026-12-11: "send usage reports directly to me, if they wish ... opt-in, with the user explicitly requesting it"):
  the only thing Kodiak Cleaner sends about the PC. Settings > Contact and Feedback > Send a Report Directly has Send Usage Report and Send Log
  Report; the error pop-up (`Dialogs.Problem`) offers Send Log Report too. Each opens `ReportWindow`, which shows every word (user folder, user
  name and PC name replaced), takes an optional note and reply address, and posts only on Send (`SendReports.SendAsync` -> Core
  `ReportSender`, https://www.kodiakcleaner.app/api/report, website/functions/api/report.js, which emails Ted through Resend and stores
  nothing). Never send one on a timer, at start, from the command line or without the window (`UsageReportTests` checks the callers).
  Usage counts are Core `UsageCounts` in `[Usage]` (pages opened from OnNavigated, tools from `DueToolsWatch.Ran`, days used from
  `Donation.CountLaunch`); cleanings come from Cleaning Reports' records. A Usage Report holds `AppInfo.Details`, counts and choice-only
  settings (`SendReports.SettingsList`), never paths, names or codes. Log Report = recent errors; Advanced adds this month's activity log and
  the newest run log (newest lines kept, 190,000 characters at most). Linux and Mac have the same window and endpoint.
- Error reports (Ted, 2026-12-20, a standing rule for every app: "if the app or system detects an error caused by Kodiak Cleaner or one of
  its tools, it should log the error and allow the user to copy it for submission ... only the specific information related to the error ...
  no data that could compromise the user's privacy ... as a zip file"). Core `ErrorLog` keeps one JSON record per error in Logs\Errors (always
  on, even with the activity log off; newest 100, 90 days; the same mistake within a day is counted on one record). What records: every
  unhandled error (`Dialogs.Problem`, kind Unhandled), background crashes (`App.OnBackgroundCrash`, Crash), unobserved task errors, every
  `ActivityLog.Error` whose exception `IsUnexpected` (Caught; pass `ErrorKind` to record others), and Kodiak Cleaner's own Application Error /
  Application Hang / .NET Runtime events in Windows' Application log (`SystemCrashes`, read 8 s after start since Logs\Errors\checked.txt).
  A record holds tool, what it was doing, type, message, causes, code locations (method + IL offset, no source paths), the last 12 pages
  and tools opened (`ErrorLog.Step`, memory only), version, Windows and admin. `ErrorPrivacy.Clean` runs on every text: user folder, user name,
  PC name, any non-system path (kept as drive + <folder>\<file>.ext), email and IPv4 addresses. Every error pop-up uses `ErrorReports.Offer`:
  Send Error Report (ReportWindow kind "error", preview + Send), Copy Error Report, Save as ZIP (Desktop, Error Report.txt + errors.json,
  shown in Explorer), Close. A crash is offered once at the next start (`UnseenClosings`, after the window is shown). Settings > Contact and
  Feedback > Error Reports: Save Error Report as ZIP + Open Error Reports (`ErrorReportsWindow`: table, multi-select, right-click, preview,
  Copy/Send/Delete/Open Folder). Never send one on its own; `ErrorLogTests` checks the privacy cleaning. Linux and Mac have the same.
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

The detailed interface and tool rules live in `docs/rules/` (split from this file 2026-12-15, Ted: it had grown past 130 KB).
**Before changing an area, read its file**; when you add or change a rule, put it in the file for its area (keep each under ~25 KB;
start a new file for a new area and list it here). The always-on rules:

- Every tool is simple and one-touch first, with an Advanced section for the details; Linux and Mac get the same change in the
  same release wherever the system allows (Ted, 2026-12-06). Same layout, labels and Simple/Advanced split on all three.
- One job, one owner; every action is also a reaction (Ted, 2026-12-26). Each job (a scan, a fix, a schedule, a history, a
  report) has one owning tool, engine, setting and history. Another tool that offers the same job either hands off (its button
  runs the owner's action or opens the owner's page, and the result lands in the owner's history) or steps aside (when the owner
  already does it, it turns its copy off or gray and says why, with a link). Nothing is removed from the user: the second way
  stays as a shortcut or an option switch, never as a second, separate way of doing it. Check every new tool or setting against
  the existing ones before adding it. Overlap list: Claude Doc "Kodiak Cleaner: one job per feature".
- Colors only from the theme dictionaries and accent shades (a test enforces it). Title Case for names, titles, buttons,
  switches, columns and chips; help text in sentence case (a test checks it). Every setting is a switch; checkmarks only for batch selections.
- Lists A to Z; ticking uses running totals (never re-reading every row); every list says what it shows while empty.
- Pop-ups always through `Dialogs`; risky choices use the danger style. Never say donate/donation/tip in user text.
- New pages: a sidebar entry, a `ToolGroups` heading and keywords, Getting Started features, FAQ when it matters, a TaskGuide rule
  for each long job, a Ready Tools level, and a tool command when it can run from the command line.
- Tool reports (Ted, 2026-12-15): every check, repair or change a person starts saves a text report through `ToolReports.Save` (Core
  `ToolReport`, Reports\<Tool>\, pruned by Keep Reports and Logs For) and its page has Open Reports (`ToolReportTests` lists them). Never on
  the automatic read when a page opens; never passwords, keys or file contents; Open Reports (always that name, folder icon) sits right beside
  Save Report or Export Report wherever a page has one (Ted 2026-12-16, `Open_reports_sits_beside_save_report`); File Shredder's report names only files it couldn't shred, never the shredded ones (names would outlive the files; Ted 2026-12-16).

| File | Read before changing |
|---|---|
| [Look, Wording and Pop-Ups](docs/rules/look-and-wording.md) | colors, themes, Title Case, names, logo, sidebar, window size, accessibility, text size, pop-ups, menus, notices' look |
| [Lists and Tables](docs/rules/lists-and-tables.md) | tables, multi-select, row clicks, right-click menus, type to find, ticking totals, empty lists, search boxes |
| [Settings Pages](docs/rules/settings-pages.md) | Settings sidebar, card layout, A to Z cards, Settings search, Reset to Default, footer |
| [Cleaner and Cleaning](docs/rules/cleaner.md) | Cleaner items and order, Advanced Cleaning, tasks, Disk Cleanup items, browser edits, Clean Everything, schedules, Analyze speed, registry checks, Cleaning Reports |
| [Programs, Startup and Services](docs/rules/programs-startup-services.md) | Uninstall, Programs and its History, Startup entries, new startup programs, Services |
| [Drive and File Tools](docs/rules/drive-and-file-tools.md) | Drive Wiper, Defrag and TRIM, Driver Cleaner, Integrity Check, Boot Timer, Disk Analyzer, System Restore, Duplicate Finder, Mass Rename, Hash Checker |
| [Archives, Discs and USB Writer](docs/rules/archives-and-usb.md) | Archives, Windows images, Archives Edit, USB Writer, bootable USB options, Multi-Boot USB |
| [Start, Speed and Background Work](docs/rules/start-speed-and-background.md) | administrator rights, MSI install folder, launch count, Open As, Ready Tools, startup speed, early hand-off, loading screen task, single instance, background tasks, Time Guide, close prompt, self-guard |
| [Updates, Review Builds and Notices](docs/rules/updates-and-notices.md) | Update History, Scheduled Update Check, automatic updates, review build numbers, Notices |
| [Command Line](docs/rules/command-line.md) | /clean and other switches, tool commands, run logs, /status, the terminal bar |
| [System Information, Resource Watch and Task Manager](docs/rules/system-tools.md) | System Information, Resource Watch, Task Manager |
| [Testing on Linux](docs/rules/testing-on-linux.md) | building and testing in a Linux container, Wine screenshots |

## Feedback and Support
- Never put Ted's email address anywhere: app, docs, installer, tests, website (Ted, 2026-10-10, 0.8.56; a test checks).
  Contact and Feedback buttons open the website's Contact Us form (`AppInfo.ContactUrl`) in the browser with `?topic=` and
  `&version=`. Nothing is sent automatically, no hidden data in links, and Copy Details never includes files, folders or user names.
- Web links always open through `Shell.OpenUrl`: run as administrator it hands http(s) links to explorer.exe (the running shell opens them as the
  signed-in user), so the browser never starts elevated (pre-Beta review, 2026-10-25).
- Security issues are reported privately, never in public issues. Contact and Feedback has four buttons (Ted, 0.8.24):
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
