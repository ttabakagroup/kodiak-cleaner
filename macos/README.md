# Kodiak Cleaner for Mac

Not a Crap Cleaner. A Cleaner App, Built Around What Matters.

Kodiak Cleaner for Mac is the Mac edition of Kodiak Cleaner by Ted Tabaka: a small, honest cleaner for caches, logs, temporary files and browser data, plus Triggers, one list of everything that starts by itself on your Mac, and Drive Wiper. No telemetry, no ads, no upsells, no background services. Free and open source under the MIT License.

**Status:** 0.8.27 Dev, beta software. Use at your own risk and keep your own backups.

## Contents

- [What It Does](#what-it-does)
- [Download and Install](#download-and-install)
- [Privacy and Safety](#privacy-and-safety)
- [Look and Feel](#look-and-feel)
- [Supporter](#supporter)
- [Building](#building)
- [Files](#files)

## What It Does

### Cleaner
- **macOS:** crash reports, logs, temporary files, Quick Look thumbnails, saved window state, shell history and the Trash.
- **Browsers:** cache, cookies, history and sessions for Arc, Brave, Chromium, Firefox, Floorp, Google Chrome, Helium, LibreWolf, Microsoft Edge, Opera, Safari, Vivaldi and Zen, and Thunderbird's cache. Bookmarks always stay.
- **Apps and developer tools:** Mail downloads, CocoaPods, Discord, Go, Homebrew, npm, pip, Slack, Spotify, Visual Studio Code, Xcode and Yarn.
- **Advanced Cleaning:** the entire cache folder, Xcode archives and device support files, behind a warning and never ticked for you.
- Only apps found on the Mac are listed, and apps that are open are skipped. Analyze shows what is there before Clean removes anything.
- Drag over the tick boxes to tick or untick many rows at once, and press Cmd+F to jump to the search box.
- Sort By: Default (macOS first, apps A to Z, Advanced Cleaning last, ticked items first), A to Z, Largest Found, Last Cleaned, Most Space Freed.

### Triggers
- Launch agents (yours and everyone's), launch daemons, cron jobs and shell startup files, with Apple's own items available for reference.
- Notes flag missing programs, programs in temporary, Downloads or hidden folders, code that is downloaded and run, recent changes and items that restart themselves. Needs a Look shows just those.
- Turn launch agents, launch daemons and cron jobs off or on, and remove your own. Every change is backed up first and can be restored from Triggers History.
- **Service Options** (a launch agent or daemon's menu, or double-click): Start, Stop and Restart, and the start type (Automatic or Disabled).
- Hover over an entry to see everything about it: its name, kind, program and full command, file, when it runs, who it runs for, whether it's on, and any notes.

### Check My Mac, Undo Center and System Information
- **Check My Mac:** free space, the last cleaning, startup programs, the Trash, restarts and battery health, worst first, with a button to the page that helps. Nothing is changed.
- **Undo Center** (Settings > Undo Center): every way to put back what Kodiak Cleaner changed (Hosts File backups, Mass Rename, Programs History, the Trash and Triggers History), with how many backups each holds.
- **System Information:** model, processor, memory, graphics, drives and battery health, with Copy All. No names or serial numbers are read.
- **Clean Everything** (on the Cleaner): every item in one list with the recommended ones ticked and the reason for the rest.
- **Low Space Alert:** a notification when a drive is almost full (Off, or under 5, 10, 20 or 50 GB free).
- **Sidebar:** Find a Tool (Command-K), Favorites, tools under headings by job, and Settings > Tools to hide the ones you don't use. Text Size from 80% to 200%.

### Scheduled Cleaning and Programs
- **Scheduled Cleaning:** clean on chosen days at a set time, weekly or monthly, with any of the Cleaner's items. Each schedule is a launch agent that cleans without opening a window. Settings > Cleaning > Clean When You Sign In cleans the Cleaner's ticked items at each sign-in.
- **Programs:** every app with its version, source and size. Uninstall moves it to the Trash, then offers the files it left in your Library. History puts an app back while it's still in the Trash.

### Tools: Resource Watch
- Which programs used the most processor time and memory over the last hour, day, week or month, recorded while Kodiak Cleaner is open (off until turned on). Is This Normal? asks about programs using far more than they usually do. Hidden Activity lists new launch daemons and agents, programs that run on and off, hidden processes, unexplained processor use, crypto miners and AI tools, and saves a report.

### Tools: Update History
- Every macOS update, App Store app and installer package, newest first, with search, filters and Save as CSV. Read-only.

### Tools: Task Manager
- The programs running now with processor, memory and disk use, updated every two seconds. Click a tile (Processor, Memory, Disk, Network) to list what uses it most. End Task, Force End and lower priority for your own programs.

### Tools: Browser Extensions
- Every extension in each browser and profile with its version and whether it's on. Read-only: turn extensions off or remove them in the browser itself.

### Tools: Files and Space
- **Mass Rename:** many files renamed by a pattern, with every new name shown first and Undo Last Rename.
- **Choose What Starts** (Startup and Triggers): tick **Allowed** for the launch agents that should start with this Mac, and Turn Off the Rest turns the rest off (never deleted); after 7 days it asks whether anything turned off should come back. A program that came back after being turned off or removed gets a **Startup Guard** tick: every place it starts from is turned off, and Startup Guard turns it off again at each login if it put itself back. **Full Tune-Up** on Check My Mac turns off what isn't Allowed, empties the Trash and runs the Cleaner after one question.
- **Integrity Check:** laid out like the Windows edition: Check Everything runs every check and saves a report. Apps (every app's signature), Drive Error History (drive errors in the system log over 30 days), Drive File System (the startup disk, verified read-only), Drive Health (each drive's self-monitoring) and System Protection (System Integrity Protection and the sealed system volume); problems say how to fix them. `KodiakCleaner --integrity`.
- **Archives:** an archive editor laid out like the Windows edition's: File (New ISO, TAR, TAR.GZ or ZIP, Open, Save, Save As), Edit (Add Files, Add Folder, New Folder, Rename, Edit File, Delete), Extract (Extract, Extract All) and Tools (Compress, Logs, Mount, Write to USB), a folders tree beside the files and a status bar that shows how much of a CD, DVD or Blu-ray it fills. Nothing changes until Save, and the original is replaced only after the new file is checked. `KodiakCleaner --archives`.
- **USB Writer:** make a USB drive or memory card a computer can start from (Linux or Windows Setup), clone a drive or save one as an image, laid out like the Windows edition: Simple's three steps (Select Image, Select Target, Flash) or Advanced, with History. Only external drives unless Show Non-USB Drives is on, three checks like Drive Wiper, one administrator prompt, Stop at any time. `KodiakCleaner --usbwriter` lists the drives.
- **Virtual Drives:** open a disk image (DMG, ISO, IMG, CDR, sparse) as a drive, read-only, and eject it again. `KodiakCleaner --virtualdrives`.
- **Program Updates:** programs with a newer version from Homebrew, the App Store (mas) and Software Update, with Update All. Off until you turn it on, because those tools look versions up online. `KodiakCleaner --programupdates`.
- **Right-Click Menu Cleanup:** Finder extensions and your Quick Actions in one list; turn off the ones you never use (extensions through pluginkit, Quick Actions moved into Backups), and back on. Apple's and everyone's are listed only. `KodiakCleaner --rightclick`.
- **Privacy Switches:** macOS privacy choices from several Settings panels in one list (personalized ads, Siri recordings, recent documents, Dock and Finder recents, Look Up suggestions, saving new documents to iCloud). Tick for the private choice, untick for macOS's default, or Make Everything Private. Your account only, no password. `KodiakCleaner --privacyswitches`.
- **Hosts File:** the entries in /etc/hosts: add one (0.0.0.0 blocks a site), turn entries off and on, or remove them. A copy is kept before each change; needs the administrator password.
- **Big Cleaning Safeguard** (Settings > Cleaning): a cleaning bigger than the size you pick (or 3 times your usual one) asks first, backs its files up to a ZIP first (kept 7 days), or stops. After each cleaning the Cleaner says how it compares with the usual amount.
- **Drive Health:** whether each drive is healthy (Good, Keep an Eye on It, Replace Soon or Replace Now), why, and what to do, with no password (smartctl when installed, else macOS's own verdict). Deep Scan reads every sector (administrator password; nothing written). A permanent hash-chained log per drive gives Changes Since the Last Check, Bad Blocks, Failure Forecast and History. Simple and Advanced views; quick scans every week by themselves; `KodiakCleaner --drive-health` from Terminal (exit code 5 = replace).
- **A command for every tool:** `KodiakCleaner --KEY [action] [targets] [--json]` (see `KodiakCleaner --help-tools`). Read-only unless you type an action word such as `trash`, `remove` or `end`.
- **Fonts:** every font on this Mac, shown in its own letters. Fonts you added can go to the Trash; macOS's stay.
- **Boot Timer** (how long the Mac took to start, recent starts, what started with it), **Crash and Wake History** (panics, sudden shutdowns, app crashes, sleeps and wakes, what keeps it awake), **File Shredder** (write over and delete, also from Finder's Quick Actions), **Move to a New PC** (a record of everything on this Mac, Wi-Fi network names, app list and Kodiak Cleaner's settings and backups in one ZIP, the same kit format as Windows and Linux; Restore Everything on the new computer, Save Kits To a folder and Make a New Kit Automatically), **Troubleshooter** (one click says whether trouble is sleep and power, the network, the graphics or the hardware, with the log entries behind it, and whether the Mac really goes to sleep by itself) and **Network Repair** (a step-by-step network test before and after, DNS cache, new address, restart Wi-Fi, clear the proxy). The Cleaner's **Cleaning Reports** lists every cleaning and what changed. These tools save a report of each run you start; Open Reports on each page shows them.
- **Disk Analyzer**, **Duplicate Finder** (one copy of each always kept), **Empty Folders**, **Large Files** and **Hash Checker** (MD5, SHA-1, SHA-256, SHA-384, SHA-512, checked against a list). Everything removed goes to the Trash.

### Tools: Drive Wiper
- **Free Space Only:** overwrites a drive's free space with 1 Pass (Zeros), DoD 3 Passes, DoD 7 Passes or 30 Passes, so deleted files can't be recovered. Your files stay; filler files are removed after each pass, on Stop and on quit. 1 GB stays free on the startup drive. On SSDs and APFS it mostly adds wear, and the page says so.
- **Entire Drive:** erases whole external drives and memory cards (never the startup disk, internal disks, or the drive with macOS, Kodiak Cleaner or your home folder). Quick removes the partition map; Thorough writes zeros over every sector (one pass of random data on SSDs, since macOS has no firmware erase for external SSDs); Secure runs the chosen passes.
- Afterwards the drive is left uninitialized like a new one, or set up as GPT or MBR with APFS, Mac OS Extended (Journaled), exFAT or MS-DOS (FAT32), with the recommended format for its type picked when you tick it.
- Three checks before erasing: a summary, the drive's disk identifier typed in, then ERASE. diskutil does the erasing; if macOS needs your administrator password, it asks once per job.

## Download and Install

The Dev build comes as **KodiakCleaner-Dev-Mac.dmg** (disk image) and **KodiakCleaner-Dev-Mac.zip**, each with a Docs folder. Kodiak Cleaner needs macOS 26 Tahoe or macOS 27 Golden Gate.

The Dev build isn't signed with an Apple Developer ID or notarized yet, so the first time it opens macOS says it couldn't verify it. Open System Settings, Privacy & Security, click **Open Anyway** next to the message about Kodiak Cleaner and enter your password. Docs/ReadMe.txt walks through it.

## Privacy and Safety

- Nothing leaves the Mac by itself. The only network code is Check for Updates and Send Usage Report / Send Log Report, which send only what you read and press Send on; links open in your own browser.
- Contact and Feedback opens the contact form on the website, https://www.kodiakcleaner.app/contact/, with the topic and version filled in.
- Files are only removed inside your home folder and your own temporary folder, and links are removed, never followed.
- Cleaning never needs your administrator password. Launch daemon changes ask for it through macOS's own prompt, once per batch, and so does Drive Wiper if diskutil needs it for a drive.
- Safari, Mail and the Trash need Full Disk Access, which you grant (and can take back) in System Settings.
- Settings and Triggers History live in ~/Library/Application Support/Kodiak Cleaner.
- **Guards and Lock:** Guard My Choices puts back a privacy switch something turned off, asks before keeping a hosts file another program changed, and tells you about new browser extensions and changed home pages or search engines. Kodiak Lock asks for a PIN or password (or Touch ID) before the risky tools open; it keeps people who share the Mac out and isn't a replacement for your account password. Forgot the PIN? Quit Kodiak Cleaner, delete the `lockOn` and `lockHash` lines in `~/Library/Application Support/Kodiak Cleaner/Settings.json`, and open it again: the lock is off.

## Look and Feel

Honey (default, free), Classic, Glacier and Lagoon (Supporter themes), each in light and dark or matching the Mac. Accent colors for everyone: the scheme's own, macOS (follows the Mac's accent color), Blue, Teal, Green, Purple, Pink, Orange and Slate. Every combination meets WCAG 2.2 AA contrast, which the tests check.

## Supporter

Supporting on [Ko-fi](https://ko-fi.com/s/aabd61b988) is optional. A supporter code (the same one works in the Windows and Linux editions) unlocks Classic, Glacier, Lagoon and a badge, checked offline on the Mac.

Kodiak Cleaner invites you to support it on Ko-fi in a short pop-up at startup, and shows a small banner on every 10th start. The pop-up can be turned off (in the pop-up itself or in Settings > General > Pop-Ups and Alerts) once Kodiak Cleaner has started 10 times. Supporters see neither.

## Building

Needs a Mac with Xcode 26 or newer. The GitHub workflow (`.github/workflows/macos.yml`) does all of this on a GitHub Mac.

```sh
./build.sh test          # source checks and unit tests
./build.sh package       # dist/Kodiak Cleaner.app, KodiakCleaner-Dev-Mac.zip, KodiakCleaner-Dev-Mac.dmg, dist/Docs
./build.sh self-test     # checks the built app on this Mac without changing anything
./build.sh screenshots   # every page in every scheme, light and dark, in dist/screenshots
```

## Files

| Path | What it is |
|---|---|
| `Package.swift` | Swift package: KodiakCore (logic), KodiakCleaner (the app), KodiakCoreTests |
| `Sources/KodiakCore/` | Cleaner catalog and cleaning, Triggers, Drive Wiper (WipeMethods, WipeDisks, DiskEraser, FreeSpaceWiper), themes and accents, settings, supporter codes, changelog, feedback |
| `Sources/KodiakCleaner/` | The SwiftUI app: pages, components, theme, dialogs, self-test and screenshots |
| `Tests/KodiakCoreTests/` | Unit tests (cleaning, Triggers, Drive Wiper with a fake diskutil, contrast, settings, supporter codes) |
| `tests/check_source.py` | Title Case, colors only in the theme files, no network code outside UpdateCheck.swift and UsageReport.swift, docs present |
| `Resources/` | Bundled into the app: logo, Fredoka font (Regular, SemiBold, OFL), supporter keys |
| `packaging/` | Info.plist, app icon and the ReadMe for the Docs folder |
| `tools/make_docs.py` | Writes the seven plain-text Docs files |
| `build.sh` | Test, build, package, self-test and screenshots |
| `CHANGELOG.md`, `PRIVACY.md`, `terms-of-use.md`, `LICENSE`, `SECURITY.md` | Shown in the app and copied into Docs |
| `CLAUDE.md` | Project rules for future work |
| `version.json` | Version and channel |

Copyright © 2026 Ted Tabaka. Free and open source under the MIT License.
