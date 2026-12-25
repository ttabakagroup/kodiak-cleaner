<div align="center">

<img src="../website/github/images/kodiak-cleaner-logo-512.png" alt="Kodiak Cleaner logo" width="128">

# Kodiak Cleaner

**Not a Crap Cleaner. A Cleaner App, Built Around What Matters.**

A small, honest cleaner for Windows. No telemetry, no ads, no upsells, no bundled offers and no background services.

[![Latest release](https://img.shields.io/github/v/release/ttabakagroup/kodiak-cleaner?include_prereleases&label=release&color=c08a2e)](https://github.com/ttabakagroup/kodiak-cleaner/releases)
[![License: MIT](https://img.shields.io/badge/license-MIT-6b4a2f)](LICENSE)
[![Platform: Windows 10 and 11](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20(x64)-2f6f9f)](#system-requirements)
[![Built with .NET 10](https://img.shields.io/badge/.NET-10-512bd4)](https://dotnet.microsoft.com/)
[![No telemetry](https://img.shields.io/badge/telemetry-none-5b8a3c)](#privacy)

[**Website**](https://www.kodiakcleaner.app/) ·
[**Download**](https://www.kodiakcleaner.app/download/) ·
[Features](#features) ·
[How to Use](#how-to-use) ·
[Screenshots](#screenshots) ·
[Privacy](#privacy) ·
[FAQ](#faq) ·
[Feedback](#feedback-and-support)

<a href="https://www.kodiakcleaner.app/video/kodiak-cleaner-video.mp4"><img src="../website/github/images/video.jpg" alt="Play the short Kodiak Cleaner video: Analyze, Review, Clean" width="720"></a>

**[▶ Watch the short video](https://www.kodiakcleaner.app/video/kodiak-cleaner-video.mp4)**

<img src="../website/github/images/cleaner.png" alt="Kodiak Cleaner's Cleaner page after Analyze, showing 5.9 GB that can be freed" width="900">

</div>

> [!WARNING]
> **Beta software: use at your own risk.** Kodiak Cleaner is in Beta, the last step before the first full release, and more testing is needed before every feature can be confirmed to work as intended. It deletes things by design, so check what's selected before you clean and keep your own backups of anything important.

## Contents

- [Why Kodiak Cleaner](#why-kodiak-cleaner)
- [Highlights](#highlights)
- [Download](#download)
- [Install, Update and Uninstall](#install-update-and-uninstall)
- [How to Use](#how-to-use)
- [Command Line](#command-line)
- [Features](#features)
- [Screenshots](#screenshots)
- [Privacy](#privacy)
- [Built-In Safety](#built-in-safety)
- [FAQ](#faq)
- [Feedback and Support](#feedback-and-support)
- [Building From Source](#building-from-source)
- [License](#license)

## Why Kodiak Cleaner

For more than two decades, Ted Tabaka used the same cleaning app. Then an upgrade made routine tasks harder and familiar
features harder to find, which inspired Kodiak Cleaner: an open source app focused on simplicity, privacy and practical functionality.

The idea is simple: open Kodiak Cleaner, choose what you want to clean, get it done, and get on with your day.
It is private first, local first, and built with security as a top priority. Read the full story in
[Why It Was Made](why-it-was-made.md).

## Highlights

- **Backups before changes.** Every registry fix, startup removal and program entry change is backed up first, and most removals go to the Recycle Bin.
- **Fast and familiar.** Analyze, review, clean. No waiting for a busy interface or hunting for moved buttons.
- **Free and open source.** Every cleaning tool is free, under the [MIT License](LICENSE).
- **Installed or portable.** Use the MSI installer or run the portable version from any folder, even a USB drive.
- **Local first.** Settings live in a plain `KodiakCleaner.ini` file next to the program; backups, the activity log and exported reports go in `Documents\Kodiak Cleaner`. Nothing goes in AppData.
- **No ads, no tracking.** No telemetry, analytics, crash reports or upsells. It only goes online when you ask: to check for updates, or to send a report you've read first.
- **Snaps back where you left it.** Snap the window to a half, a quarter or a screen edge, maximize it, and restoring puts it right back in that spot, even on another screen or after closing it maximized.
- **Your look.** Four color schemes (Honey free, Classic, Glacier and Lagoon for supporters), seven accent colors, your Windows accent or any color you pick with + (free for everyone, adjusted so text stays readable), light or dark mode.

## Download

Get the newest build from the **[download page](https://www.kodiakcleaner.app/download/)** on the website. Each release has two downloads:

| Download | File | Best for |
|----------|------|----------|
| **Installer** | `KodiakCleaner-<Channel>-Setup.msi`, for example `KodiakCleaner-Beta-Setup.msi` | Most people. Adds Start menu shortcuts, installs updates for you with a Supporter code, and can skip the administrator prompt. |
| **Portable** | `KodiakCleaner-<Channel>-Portable.zip`, for example `KodiakCleaner-Beta-Portable.zip` | Running without installing, from any folder or a USB drive. Leaves no trace outside its own folder. |

Both are a single self-contained program, so there's nothing else to install. The file names stay the same every release (the version is in the release name), and the Portable ZIP has a `Docs` folder with the changelog, read me, license, privacy policy, Terms of Use and links to the website and the newest download, as plain text. Beside the program it also has a file named after the exact version, such as `0.9.13.txt` (the version and every change), a `Kodiak Cleaner Homepage` shortcut and a `Download Kodiak Cleaner` shortcut that downloads the newest Portable ZIP (`KodiakCleanerPortable.zip`). The installer puts the same Docs folder in `Program Files\Kodiak Cleaner\Docs`.

### System Requirements

- Windows 10 or Windows 11, 64-bit (x64)
- About 100 MB of free disk space
- Administrator rights only for system-wide items (Kodiak Cleaner asks when it needs them)

### Release Channels

| Channel | Versions | Shown as | Notes |
|---------|----------|----------|-------|
| Beta | 0.9.x | 0.9.0 Beta | Feature-complete builds for wider testing, marked as pre-releases. Current channel. |
| Stable | 1.x | 1.0.0 | Full releases. |

Every channel installs to `Program Files\Kodiak Cleaner`, and installing one replaces another, keeping your settings, backups and Supporter code. In-app updates stay on their own channel.

## Install, Update and Uninstall

### Install

1. Download `KodiakCleaner-Beta-Setup.msi` from the [download page](https://www.kodiakcleaner.app/download/).
2. Double-click the `.msi` and follow the steps.

The installer isn't code-signed yet, so Windows SmartScreen may warn you the first time. Click **More info**, then **Run anyway**.

**Portable:** extract the **Portable** ZIP to any folder and run `KodiakCleaner.exe`.

### Update

- **Installed:** click **Check for Updates** on the **About** page or **Check Now** under **Settings > Updates**, or turn on Check for Updates Automatically there (it tells you when a new version is out). Every copy checks for free; installing the update inside the app (Get the Update, Download and Install Updates Automatically) comes with a Supporter code, and without one Get the Update opens the website's download page. You can always run a newer MSI over the old one. Your settings and backups are kept either way.
- **Portable:** with a Supporter code, the portable copy updates itself with the same switches under **Settings > Updates**: it downloads the new Portable ZIP, checks its SHA-256, and when you close Kodiak Cleaner puts the new files in place of its own (keeping `KodiakCleaner.ini` and the `Backups`, `Logs` and `Reports` folders) and opens again. For an older copy, replace `KodiakCleaner.exe`, the version `.txt` file, the two shortcuts and the `Docs` folder with the new ones, and keep `KodiakCleaner.ini` and the `Backups` and `Logs` folders next to it.

To be extra safe, use **Settings > Backups > Back Up Settings** before updating.

After an update, What's New shows everything that changed since your previous version. [CHANGELOG.md](CHANGELOG.md) lists every change since the first Beta, 0.9.0.

### Uninstall

Uninstall Kodiak Cleaner from **Windows Settings > Apps**. It removes the program, its settings, its scheduled tasks and its other Windows entries, then asks whether to delete your backups, logs and reports in `Documents\Kodiak Cleaner` too. Keep them if you might still want to undo a registry fix. It also asks whether to keep Drive Health's drive logs in `ProgramData\Kodiak Cleaner\Drive Health` (Keep Them is the default, so a reinstall picks up each drive's history). A silent `msiexec /x ... /qn` keeps both unless you add `DELETEUSERDATA=1` and `DELETEDRIVELOGS=1`.

For the portable version, turn off **Clean When Windows Starts**, the Recycle Bin menu and any schedules, then delete its folder.

## How to Use

The first time Kodiak Cleaner starts, **Getting Started** walks you through the basics.

<p align="center"><img src="../website/github/images/getting-started.png" alt="Getting Started window" width="520"></p>

### Clean Your PC

1. Open **Cleaner** in the sidebar.
2. Tick what you want to clean. **Reset to Default** brings back the safe basics.
3. Click **Analyze** to see how much space each item would free. Nothing is deleted yet.
4. Click **Run Cleaner** to clean.

Tips:
- Use the search box to find any item, and **Sort By** to order the list (Default, A to Z, Last Cleaned, Most Space Freed or Largest Found).
- Browsers are skipped while they're open, so close them first.
- Some items need administrator rights. Pages that need them, or run faster with them, say what for at the top with a **Restart as Administrator** button, and a step that can't run offers the restart right away (Kodiak Cleaner opens again on the same page). Or turn on **Always Start as Administrator** under **Settings > Advanced**, or **Start as Administrator Without Asking** under **Start Kodiak Cleaner When Windows Starts** in **Settings > General** (installed copy only: the start when you sign in gets administrator rights without the Windows prompt).

### Fix Registry Problems

1. Open **Registry** and click **Scan Now**.
2. Review the list, untick anything you want to keep, then click **Fix Selected**.

Every fix is saved to a `.reg` backup first. To undo a fix, open `Backups\Registry` (**Settings > Backups > Open Folder**) and double-click the backup.

### Speed Up Start-Up

1. Open **Startup** to see the programs that start when you sign in.
2. Turn a program off with its switch, or tick several (click a row to tick it, Shift-click to tick a range, or Ctrl-click to highlight rows) and click **Disable Selected**.

Turning a program off works exactly like Task Manager's Disable and can be undone at any time. **History** lists every entry Kodiak Cleaner has seen, so removed ones can be restored.

**Choose What Starts** (on the Startup, Scheduled Tasks and Services pages): tick **Allowed** for what should start with Windows, and **Turn Off the Rest** turns off everything else that's on. A program that came back after being turned off or removed gets a **Startup Guard** tick: every place it starts from is turned off and **Startup Guard**, a task that runs at each sign-in (and three minutes later), turns it off again if it put itself back. Startup also lists Run Once entries, policy entries and Store apps' startup tasks.

When a program adds itself to startup, Kodiak Cleaner tells you the next time it starts (or within 10 minutes while it's open or in the tray). The pop-up lists the new entries so you can **Keep**, **Disable** or **Delete** each one. Turn it off in **Settings > General > Pop-Ups and Alerts > Tell Me About New Startup Programs**.

### Uninstall Programs

1. Open **Programs** and tick one or more programs (click a row to tick it, Shift-click to tick a range), or Ctrl-click to highlight several and right-click them.
2. Click **Uninstall**. Kodiak Cleaner backs up the program's registry entries, runs its own uninstaller, then offers to remove the folders, shortcuts and registry keys it left behind.

Kodiak Cleaner never uninstalls itself or deletes its own entry. Remove it from **Control Panel > Programs and Features** (or **Settings > Apps**), as described under [Uninstall](#uninstall).

The **Product Code** column shows each Windows Installer program's GUID. Right-click a program and choose **Copy Product Code**, or **Copy Uninstall Command** for a ready-to-run `msiexec /x {GUID} /qn`.

### Schedule Cleanings

1. On the **Cleaner** page, click **Schedule**, then **New Schedule**.
2. Give it a name, pick the days and time, tick the items, and click **Save Schedule**.

Windows Task Scheduler starts Kodiak Cleaner at that time; it cleans without opening a window and then closes, so nothing runs in the background.

### Command Line

New to it? The website's [Command Line page](https://www.kodiakcleaner.app/command-line/#guide) has a step-by-step guide, every switch and every item ID.

Kodiak Cleaner also runs from Command Prompt, PowerShell or a script, with no window, so it can be part of a batch file, a sign-in script or a remote management tool. The same help is built in: **Settings > Help > Command Line** lists every switch with a **Copy** button for each example (it copies the command with Kodiak Cleaner's full path), and `KodiakCleaner.exe /help` prints it.

Run the commands from Kodiak Cleaner's folder (`C:\Program Files\Kodiak Cleaner` for the installed copy, or wherever you put the portable one), or give the full path:

```bat
cd "C:\Program Files\Kodiak Cleaner"
KodiakCleaner.exe /list-items
```

#### Switches

| Command | What it does |
|---|---|
| `KodiakCleaner.exe /clean [/items:ID,ID]` | Cleans the items ticked on the Cleaner page with no window, or just the items listed in `/items:` (IDs from `/list-items`). Items with a caution never run from the command line, the same as scheduled cleanings. |
| `KodiakCleaner.exe /deepcleaning [/all] [/add:ID,ID] [/remove:ID,ID] [/downloads]` | Clean Everything with no window and no questions, printing each step as it goes. On its own it cleans what's ticked in the Cleaner's **Clean Everything** window (every item that's safe to clean, including Windows' own Storage Sense and Disk Cleanup, and the registry, until you change the ticks). `/all` cleans every Cleaner item, including the ones Clean Everything leaves out (saved passwords, cookies, sessions, event logs, Wipe Free Space...), and fixes the registry. `/add:` and `/remove:` add or take out items by ID after that. Each registry check has its own ID (`registry.fonts`, `registry.helpfiles`...), and `registry` stands for all of them, so `/remove:registry` skips the registry. Item IDs are listed at the end of `/help` and by `/list-items`. Items with a caution run too (asking for them is the go-ahead), every registry fix is backed up to a `.reg` file first, and the ticks on the Cleaner page aren't changed. `/downloads` also deletes the files directly in your Downloads folder (not sent to the Recycle Bin), even with `/all`. Run it as administrator to clean everything. |
| `KodiakCleaner.exe /drivehealth [scan] [/disk:N,N] [/json]`<br>`KodiakCleaner.exe /drivehealth deep [/drives:watch] [/disk:N,N] [/json]`<br>`KodiakCleaner.exe /drivehealth report [/disk:N] [/open]`<br>`KodiakCleaner.exe /drivehealth selftest TEST /disk:N`<br>`KodiakCleaner.exe /drivehealth speed DRIVE:`<br>`KodiakCleaner.exe /drivehealth schedule [quick or deep] [on or off] [/every:HOW-OFTEN] [/hour:0-23] [/drives:all or watch]` | **Drive Health** with no window. On its own (or with `scan`) it reads every drive's health, adds it to each drive's permanent log and prints each drive's recommendation, reasons and how many more drive errors there are since the last scan. `deep` also reads every sector of each drive (or only drives that aren't Good with `/drives:watch`, or the disks in `/disk:`), smallest first; nothing is ever written; run it from a terminal opened as administrator. `report` saves each drive's report in the Reports folder's `Drive Health` folder (`/open` opens them). `selftest` asks an ATA drive to test itself: `TEST` is `short` or `extended`, or `stop` or `status`. `schedule` lists the scheduled scans, or turns the quick or deep scan on or off with how often (`HOW-OFTEN` is `day`, `3days`, `week`, `2weeks` or `30days`), the hour and which drives (a deep scan only as administrator). `/json` prints the drives or the schedule as JSON. Exit code `5` means a drive should be replaced soon or now. |
| `KodiakCleaner.exe /help` | Shows these switches and every Cleaner item ID on this PC (`/?` does the same). Started without a console (from Run or a shortcut), they show in a window instead. |
| `KodiakCleaner.exe /list-items` | Lists every Cleaner item ID for `/items:`, `/add:` and `/remove:`, marking the ones ticked on the Cleaner page and for Clean Everything. |
| `KodiakCleaner.exe /list-programs` | Lists installed programs with their version and product code, for `/uninstall:`. |
| `KodiakCleaner.exe /registry [/scan-only] [/categories:"Fonts,Help Files"]` | Scans the registry (every check, or only the ones listed by name, as on the Registry page) and fixes what it finds. Every fix is backed up to a `.reg` file first. `/scan-only` lists the issues and changes nothing. |
| `KodiakCleaner.exe /scan [/items:ID,ID] [/report[:FORMAT]] [/open]`<br>`KodiakCleaner.exe /scan /deepcleaning [/all] [/report]` | Looks without changing anything: every item is measured the way the Cleaner's **Analyze** does, and the end of the run says what a cleaning would free, the five biggest items and the registry issues it found. Nothing is removed, fixed or counted as cleaned. On its own it scans the items ticked on the Cleaner page (or `/items:`); add it to `/deepcleaning` (with `/all`, `/add:` and `/remove:` as usual) or `/registry` to scan those. `/report` also saves a detailed report (every item, its files biggest first, each registry issue) in the Reports folder's `Cleaning Reports` folder: `FORMAT` is `html` (the default, opens in your browser), `log` or `text`, or a full file path such as `/report:"C:\Reports\scan.html"`. `/open` opens it when the run ends. `/report` works on real cleanings too. |
| `KodiakCleaner.exe /status [/follow]` | Asks every running Kodiak Cleaner what it's doing (a command-line run, a scheduled cleaning, Clean When Windows Starts, or the open window and its tools) and exits at once: the item it's on (`12 of 48: Microsoft Edge: Cache`), how far along it is, when it started and where its log is. With nothing running it prints the last run's result. `/follow` keeps printing each new line of the running job's log until the job ends (Ctrl+C stops following, not the job). |
| `KodiakCleaner.exe /uninstall:"Program Name" [/quiet]`<br>`KodiakCleaner.exe /uninstall:{PRODUCT-CODE-GUID} [/quiet]` | Backs up the program's registry entries, then runs its uninstaller and waits for it. A program's name must match exactly; when two have the same name, use the product code. `/quiet` asks it not to show anything (`msiexec /x {GUID} /qn`, or the program's own quiet uninstall). Leftovers aren't removed from the command line: use **Programs > Uninstall** for that. Kodiak Cleaner never uninstalls itself; remove it from Control Panel. |

Kodiak Cleaner sets these up in Windows by itself (they work typed by hand too):

| Command | What it does |
|---|---|
| `KodiakCleaner.exe /autoclean` | Cleans the ticked items with no window: what **Clean When Windows Starts** and the jump list's **Run Cleaner** run. Each item goes in a run log, and a moving icon by the clock shows while it works. |
| `KodiakCleaner.exe /drivehealthscan:quick`<br>`KodiakCleaner.exe /drivehealthscan:deep` | Drive Health's scheduled scan with no window: what **Drive Health > Scheduled Scans** runs. It adds each drive to its log and speaks up from the system tray only when a drive needs attention. To scan from a script, use `/drivehealth`. |
| `KodiakCleaner.exe /kcupdate` | Kodiak Cleaner update: checks the website for a new version of Kodiak Cleaner itself with no window, then closes, or says from the system tray that one is ready (and, with a Supporter code, installs it when Install Updates the Scheduled Check Finds is on): what **Settings > Updates > Scheduled Update Check** runs. Other programs' and Windows updates are `/updatehistory`. |
| `KodiakCleaner.exe /schedule:ID` | Runs one scheduled cleaning, as Windows Task Scheduler does at the time you picked, with a run log and the moving icon like `/autoclean`. Make schedules on the Cleaner page with **Schedule**. |
| `KodiakCleaner.exe /updatehistory` | Looks for program and Windows updates for **Update History** with no window: what its **Check Once a Day** task runs. |

Switches start with `/` or `-`, and take their value after `:` or `=` (`/items:ID` or `-items=ID`).

#### Examples

```bat
:: Clean what's ticked on the Cleaner page
KodiakCleaner.exe /clean

:: Clean only your temporary files and the Recycle Bin
KodiakCleaner.exe /clean /items:win.usertemp,win.recyclebin

:: Clean Everything: what's ticked in the Clean Everything window, then the registry (run as administrator)
KodiakCleaner.exe /deepcleaning

:: Clean Everything without the registry and without signing out of Chrome
KodiakCleaner.exe /deepcleaning /remove:registry,chrome.cookies

:: Everything: every Cleaner item and the registry
KodiakCleaner.exe /deepcleaning /all

:: List registry issues without changing anything
KodiakCleaner.exe /registry /scan-only

:: See what Clean Everything would do, change nothing, and open a detailed HTML report
KodiakCleaner.exe /scan /deepcleaning /report /open

:: Same, as a plain .log file in a folder of your choice
KodiakCleaner.exe /scan /deepcleaning /report:"C:\Reports\deep-scan.log"

:: Fix only font and help file entries (each fix is backed up first)
KodiakCleaner.exe /registry /categories:"Fonts,Help Files"

:: Find a program's exact name or product code, then uninstall it quietly
KodiakCleaner.exe /list-programs
KodiakCleaner.exe /uninstall:"Program Name" /quiet

:: Clean with no output and no icon at all (the run log is still written)
KodiakCleaner.exe /clean /silent

:: From another window: what is Kodiak Cleaner doing right now? Then watch it live
KodiakCleaner.exe /status
KodiakCleaner.exe /status /follow

:: Read every sector of the drives that aren't Good (exit code 5 when one should be replaced)
KodiakCleaner.exe /drivehealth deep /drives:watch

:: Open Kodiak Cleaner on Mass Rename
KodiakCleaner.exe --page=rename
```

#### Exit Codes

| Code | Meaning |
|---|---|
| `0` | Done. |
| `1` | Done, with some failures (an item that couldn't be fully cleaned, a fix that didn't work). |
| `2` | A wrong switch, nothing found by that name, or Kodiak Cleaner itself. |
| `3` | The uninstall didn't finish: the program is still installed. |
| `4` | /status: nothing is running (an open window with no tool at work doesn't count). |
| `5` | /drivehealth: done, and a drive should be replaced soon or now. |

Kodiak Cleaner is a window program, so Command Prompt doesn't wait for it to finish. To wait and read the exit code:

```bat
start /wait KodiakCleaner.exe /clean
echo %ERRORLEVEL%
```

```powershell
$run = Start-Process KodiakCleaner.exe -ArgumentList '/clean' -Wait -PassThru
$run.ExitCode
```

#### The `kodiak` Command

Turn on **Settings > Command Line > Run Kodiak Cleaner from the Command Line** and Kodiak Cleaner's folder is added to your PATH (backed up first; turning it off, Remove Windows Changes and uninstalling take it out again). Then type `kodiak` from any folder in Command Prompt, Windows Terminal or PowerShell (open a new window first). `kodiak` is a small `kodiak.cmd` beside `KodiakCleaner.exe` (the installer puts it there; a portable copy writes it when you turn the setting on and removes it when you turn it off); it waits for Kodiak Cleaner, so `%ERRORLEVEL%` works straight away, and on its own it opens the window.

```bat
kodiak /deepcleaning /all /remove:task.eventlogs
echo %ERRORLEVEL%
```

#### Output, Logs and Status

- **Output in the terminal, automatically.** Started from Command Prompt, Windows Terminal or PowerShell, `/clean`, `/deepcleaning`, `/registry` and `/uninstall` print each step there as they go. Started any other way (a shortcut, Task Scheduler, a remote tool) there's no terminal and nothing opens: the run stays silent. `/console` opens a window with the output when there's no terminal, only if you ask for it.
- **A log of every cleaning action.** Each run gets its own log, every item on a time-stamped line: `Logs\Runs\2026-12-03 16-50-12 Clean Everything.log` (`Documents\Kodiak Cleaner\Logs` for an installed copy; kept for **Settings > Backups > Keep Reports and Logs For**, 90 days unless you choose 7, 14, 30 or 60). Scheduled cleanings and Clean When Windows Starts get one too. `/log:"C:\path\file.log"` also writes a copy where you choose. **Settings > Backups > Keep an Activity Log** turns the run logs off, and `/nolog` skips the run log for one run (except one you ask for with `/log:`). Logs hold item names, counts and sizes, never the contents of files.
- **First Run Check.** The first time a new version starts, it quietly tries the reading parts of the newer tools (Windows Update Repair, Remove Old Driver Versions, Drive Speed Test, Network Repair, and as administrator restore points and Deleted File Recovery's drive read) and saves `Reports\First Run Check\<date> Version <version>.txt`. It changes nothing, uses no internet and is skipped while Keep an Activity Log is off.
- **A report at the end of every run.** `/clean`, `/deepcleaning`, `/registry` and `/scan` finish with a short report in the terminal and at the end of the run log: what was freed (or would be, with `/scan`), the five biggest items, the registry issues and any problems. Scheduled cleanings and `/autoclean` (Clean When Windows Starts) end their run logs with the same report.
- **An optional detailed report.** **Settings > Cleaning > Save a Detailed Report of Background Cleanings** (Off by default; HTML, Log or Text) saves one after every run in `Reports\Cleaning Reports` (kept as long as the run logs), and after every cleaning that runs without a window: scheduled cleanings (**Open Report** under **Cleaner > Schedule** opens the last one), Clean When Windows Starts and **Run Cleaner** from the taskbar or the tray icon. `/report` saves one for this run even when that's Off, and `/noreport` leaves it out. The HTML page opens in any browser, needs nothing from the internet and folds each item's file list away until clicked. Reports list file and registry names, never what's inside the files. A program reading the `@progress` lines gets the report's path as `report` on the last line.
- **A live progress bar.** On a terminal, the last line is a bar that shows the task it's on, how many are done, the percent and the time so far, with each finished task printed above it. A step that takes more than two seconds also gets its own small bar and clock (`| step [███░░░░░░░] 40%  3:30`): real progress where Windows' tool reports it (DISM's percentage, the files Compress System Installation has done, how much a Disk Cleanup item has freed), and a block moving back and forth where it doesn't. It works in the classic Command Prompt window as well as Windows Terminal. In Command Prompt, use `kodiak` (or `start /wait KodiakCleaner.exe ...`) so the prompt waits until the run ends. When another program runs Kodiak Cleaner and reads what it prints (a launcher, a script or a log file), the bar can't redraw itself there, so that program gets progress lines it can show as its own bar instead, whenever something changes and at least every 5 seconds: `@progress {"state":"running","done":29,"total":98,"percent":29.6,"step":"Advanced Cleaning: Compress System Installation","stepPercent":null,"stepSeconds":210,"detail":"42,310 files compressed","elapsedSeconds":250,"exitCode":null}`, ending with a line whose state is `done` (or `stopped`) and whose `exitCode` and `problems` (what went wrong, one line each) are set. `stepPercent` is null when the step can't say how far along it is. Progress is on by default: turn it off in **Settings > Command Line > Show Progress on the Command Line**, or for one run with `/noprogress` (or `/nobar`); `/progress` (or `/bar`) shows it for one run when the setting is off, and `/progress` also gives the `@progress` lines in a terminal.
- **A moving icon while it works.** A Kodiak Cleaner icon with a spinning ring shows by the clock during a command-line run, a scheduled cleaning or Clean When Windows Starts. Hover over it to see the item it's on; right-click for **Open Log** and **Stop After This Item**. Turn it off in **Settings > Cleaning > Show a Moving Icon While Cleaning Without a Window**, or for one run with `/noicon`.
- **Fully silent.** `/silent` runs with no output and no icon (the log is still written and `/status` still sees it). With a command, `/silent` means this; on its own, `--silent` still opens Kodiak Cleaner in the system tray.
- **Ask what it's doing.** `KodiakCleaner.exe /status` from any terminal says what each running Kodiak Cleaner is doing, and `/status /follow` prints the run's log live.

#### Administrator Rights

Run Command Prompt or PowerShell as administrator to clean, fix or uninstall anything shared by all users (Windows temporary files, all-users startup entries, programs installed for everyone). Nothing asks for the rights from the command line; without them, those items are left as they are. Everything a command does is also written to the activity log in `Logs` (`Documents\Kodiak Cleaner\Logs` for an installed copy).

#### Tools

Every tool has a command named after its page key (the word `--page=` takes), so a script can look at or change the same things the window does:

- **With nothing after the key it only looks.** It lists or reports and changes nothing: `KodiakCleaner.exe /startup`, `KodiakCleaner.exe /services`, `KodiakCleaner.exe /checkup`.
- **Changes are words typed after the key** (`on`, `off`, `remove`, `delete`, `/recycle`, `/apply`...) and follow the window's rules: registry changes are backed up to a `.reg` file first, removed files go to the Recycle Bin, Windows' own entries are refused, and a step that needs administrator rights says so. Each change is written to the activity log.
- **`/json`** prints a list as JSON instead of columns, for scripts.
- Tool commands start with one `/` or `-`, never `--` (`--startup` and `--page=` mean something else).
- Erasing an entire drive (Drive Wiper), writing a USB drive (USB Writer) and removing drivers (Driver Cleaner) stay in the window with their checks. Drive Health has its own `/drivehealth` command.

| Command | What it does |
|---|---|
| `KodiakCleaner.exe /apps [list]`<br>`KodiakCleaner.exe /apps remove "App Name"`<br>`KodiakCleaner.exe /apps updates`<br>`KodiakCleaner.exe /apps update ID\|all` | Apps and Updates. On its own (or list) it lists the Microsoft Store apps that came with Windows, with the ones worth keeping marked. remove takes a Store app off for this account (by its name or package name); the Microsoft Store can put it back. updates lists the programs that have a newer version, from Windows Package Manager (winget); update installs one (by its winget ID) or all of them. These two only work once Apps and Updates' Program Updates is turned on, because winget looks the versions up online. Example: `KodiakCleaner.exe /apps updates` |
| `KodiakCleaner.exe /archives list FILE`<br>`KodiakCleaner.exe /archives extract FILE [/to:FOLDER] [/overwrite] [/password:TEXT]`<br>`KodiakCleaner.exe /archives create NEW-FILE FILE-OR-FOLDER [...]` | Archives and Discs. list shows what's inside a ZIP, 7Z, RAR, TAR, CAB, ISO, VHD(X) or Windows image; extract copies everything out (into a folder named after the file, beside it, unless /to: says where; files already there are kept unless /overwrite). create makes a ZIP, TAR, TAR.GZ or ISO (from the new file's extension) from the files and folders listed. Example: `KodiakCleaner.exe /archives extract "C:\Downloads\photos.zip" /to:"C:\Photos"` |
| `KodiakCleaner.exe /boottimer` | Boot Timer: how long the last timed start took and what slowed it down, slowest first. Time a start from the Boot Timer page (it needs a restart). Example: `KodiakCleaner.exe /boottimer` |
| `KodiakCleaner.exe /builtinapps [list]`<br>`KodiakCleaner.exe /builtinapps remove "App Name"` | Built-In Apps: the same as /apps list and /apps remove. Example: `KodiakCleaner.exe /builtinapps` |
| `KodiakCleaner.exe /burner [list]`<br>`KodiakCleaner.exe /burner burn IMAGE.iso [/drive:E:] [/erase]`<br>`KodiakCleaner.exe /burner erase [/drive:E:] [/full]`<br>`KodiakCleaner.exe /burner eject [/drive:E:]` | Disc Burner. On its own it lists the disc drives and the disc in each. burn writes a disc image to the disc (/erase clears a rewritable disc first); erase clears a rewritable disc (/full for every sector). /drive: picks the drive when there's more than one. Example: `KodiakCleaner.exe /burner burn "C:\Images\backup.iso" /drive:E:` |
| `KodiakCleaner.exe /checkup` | Check My PC: free space, the last cleaning, startup programs, restore points, the Recycle Bin, restarts and the battery, each Good, Notice or Warning. Nothing is changed. Exit code 1 when something needs a look. Example: `KodiakCleaner.exe /checkup` |
| `KodiakCleaner.exe /crashwake [/days:N] [/all]` | Crash and Wake History: crashes, unexpected restarts, sleep and wake from Windows' event logs in the last 30 days (or /days:), each with what to try. /all adds the routine entries. Example: `KodiakCleaner.exe /crashwake /days:7` |
| `KodiakCleaner.exe /disk [FOLDER-OR-DRIVE] [/top:N]` | Disk Analyzer: the biggest folders and files under a folder or drive (the Windows drive when none is named), and how much each kind of file takes. /top: sets how many of each to list (20 unless you say). Example: `KodiakCleaner.exe /disk D:\ /top:30` |
| `KodiakCleaner.exe /driverbackup [list]`<br>`KodiakCleaner.exe /driverbackup backup [/to:FOLDER]`<br>`KodiakCleaner.exe /driverbackup oldversions` | Driver Backup: every driver that didn't come with Windows. backup copies them all with Windows' own pnputil into Backups\Drivers (or /to:), with a list and Restore Drivers.cmd; needs administrator rights. oldversions lists the older copies of drivers no device uses (Remove Old Versions in the window backs them up and removes them). Example: `KodiakCleaner.exe /driverbackup backup /to:E:\Drivers` |
| `KodiakCleaner.exe /drivers [/vendor:nvidia\|amd\|intel\|realtek]` | Driver Cleaner: the graphics and Realtek audio driver packages Windows keeps, marking the ones in use. Removing drivers stays in the window, because it's best done in Safe Mode with a restart. Example: `KodiakCleaner.exe /drivers /vendor:nvidia` |
| `KodiakCleaner.exe /duplicates FOLDER [FOLDER...] [/min:SIZE] [/samename] [/hidden] [/recycle]` | Duplicate Finder: files with exactly the same contents, in sets, biggest first, with the copy it would keep (the oldest, or the one with the plainest name). /min: skips small files (1KB, 10MB...); /samename counts only files with the same name too. /recycle sends every other copy to the Recycle Bin and keeps one of each set. Windows, program folders and AppData are never searched. Example: `KodiakCleaner.exe /duplicates "C:\Users\Alex\Pictures" /min:100KB` |
| `KodiakCleaner.exe /emptyfolders FOLDER [FOLDER...] [/recycle]` | Empty Folders: folders with nothing in them. /recycle sends them to the Recycle Bin. Windows, program folders and AppData are never searched, and Desktop, Documents and the other Windows folders are never removed. Example: `KodiakCleaner.exe /emptyfolders D:\Projects /recycle` |
| `KodiakCleaner.exe /extensions [/browser:name]` | Browser Extensions: every extension in the Chromium and Firefox browsers on this PC, with its browser, profile, version and whether it's on or blocked. /browser: shows one browser. Remove extensions from the browser's own Extensions page. Example: `KodiakCleaner.exe /extensions /browser:edge` |
| `KodiakCleaner.exe /fonts [list] [/windows]`<br>`KodiakCleaner.exe /fonts remove "Font Name"` | Fonts: the fonts you added (/windows lists Windows' own too). remove takes an added font off (its registry entry is backed up, the file goes to the Recycle Bin); Windows' own fonts are never removed. Example: `KodiakCleaner.exe /fonts` |
| `KodiakCleaner.exe /hash FILE [FILE...] [/algorithm:md5\|sha1\|sha256\|sha384\|sha512\|all] [/verify:HASH-OR-LIST-FILE] [/save]` | Hash Checker: the SHA-256 of each file (or the one /algorithm: names, or all five). /verify: checks the files against a hash you paste or a checksum file (SHA256SUMS, .sha256...); exit code 1 when one doesn't match. /save writes a .sha256 (or matching) file beside each. Example: `KodiakCleaner.exe /hash ubuntu.iso /verify:SHA256SUMS` |
| `KodiakCleaner.exe /hosts [list]`<br>`KodiakCleaner.exe /hosts block SITE`<br>`KodiakCleaner.exe /hosts add ADDRESS SITE`<br>`KodiakCleaner.exe /hosts on\|off\|remove SITE` | Hosts File Editor (in Privacy Switches). On its own it lists the entries. block points a site at 0.0.0.0 so nothing on this PC reaches it; add points it at an address you choose; on, off and remove change the entries for that site. The old file is saved to Backups\Hosts File first and Windows' name cache is flushed. Changing it needs administrator rights. Example: `KodiakCleaner.exe /hosts block ads.example.com` |
| `KodiakCleaner.exe /integrity sfc [/repair]`<br>`KodiakCleaner.exe /integrity dism [/repair]`<br>`KodiakCleaner.exe /integrity chkdsk [DRIVE:] [/repair] [/badsectors]` | Integrity Check with Windows' own tools: sfc checks Windows' files, dism checks the store they're repaired from, chkdsk checks a drive's file system (the Windows drive unless you name one). Each only checks unless /repair is added; a repair of a drive in use waits for the next restart. The output is saved to Reports\Integrity Check. Needs administrator rights. Exit code 1 when problems are found. Example: `KodiakCleaner.exe /integrity sfc /repair` |
| `KodiakCleaner.exe /largefiles [FOLDER-OR-DRIVE] [/min:SIZE] [/top:N]` | Large Files: the biggest files under a folder or drive (your user folder when none is named), 100 MB and up unless /min: says otherwise, biggest first (/top:, 100 unless you say). Windows, program folders and hidden files are skipped. Example: `KodiakCleaner.exe /largefiles D:\ /min:1GB` |
| `KodiakCleaner.exe /movepc make [ZIP or FOLDER] [/nopasswords] [/nokey] [/nokodiak] [/keep:N]` | Move to a New PC: saves one ZIP with Everything on This PC (the full record: folders, programs, startup programs, tasks, services, drivers, printers and more), your Wi-Fi networks (passwords need administrator rights; /nopasswords leaves them out), the Windows product key (/nokey leaves it out) and Kodiak Cleaner's settings and backups (/nokodiak leaves them out). Give a folder (or nothing, for Save Kits To) to save a dated kit there and keep the newest /keep:N. Open it on the new PC with --page=movepc and choose Restore Everything. Example: `KodiakCleaner.exe /movepc make "D:\Move Kit.zip"` |
| `KodiakCleaner.exe /network [list]`<br>`KodiakCleaner.exe /network test`<br>`KodiakCleaner.exe /network repair [/steps:dns,renew,winsock,tcpip,proxy,adapters,full]` | Network Repair: each adapter's status, address, router and DNS. test checks the connection step by step (adapter, address, router, DNS, website names, the internet, proxy). repair runs Windows' own fixes (clear the DNS cache, new address, Winsock and TCP/IP reset; /steps: picks), backing up the settings first. Example: `KodiakCleaner.exe /network repair` |
| `KodiakCleaner.exe /optimize [list]`<br>`KodiakCleaner.exe /optimize analyze DRIVE:`<br>`KodiakCleaner.exe /optimize run DRIVE:\|all` | Defrag and TRIM with Windows' own optimizer: list shows each drive and what it gets (defragment for hard drives, TRIM for SSDs); analyze says how fragmented a hard drive is; run optimizes a drive or every one. Needs administrator rights. Example: `KodiakCleaner.exe /optimize run all` |
| `KodiakCleaner.exe /privacyswitches [list]`<br>`KodiakCleaner.exe /privacyswitches on\|off ID\|all` | Privacy Switches: each switch with its ID and whether it's on. on picks the private choice, off puts Windows' default back; each change is backed up to a .reg file first. Switches marked Everyone need administrator rights. Example: `KodiakCleaner.exe /privacyswitches on stop-tailored-experiences` |
| `KodiakCleaner.exe /programupdates [list]`<br>`KodiakCleaner.exe /programupdates update ID\|all` | Program Updates: the same as /apps updates and /apps update. Example: `KodiakCleaner.exe /programupdates update all` |
| `KodiakCleaner.exe /recovery DRIVE [/all]` | Deleted File Recovery: deleted files still listed on an NTFS, FAT32 or exFAT drive, with their chance of coming back (/all adds overwritten ones); needs administrator rights. Recovering is done in the window, onto another drive. Example: `KodiakCleaner.exe /recovery D:` |
| `KodiakCleaner.exe /rename FOLDER [/pattern:TEXT] [/find:TEXT] [/replace:TEXT] [/regex] [/matchcase] [/case:lower\|upper\|title\|sentence] [/start:N] [/digits:N] [/order:name\|modified\|created\|size] [/filter:jpg,png] [/subfolders] [/apply]`<br>`KodiakCleaner.exe /rename undo` | Mass Rename: shows what the files in a folder would be called; nothing changes until /apply. The pattern takes the same tokens as the window ({name}, {num}, {modified}, {taken}, {ext}...); /find: and /replace: change text in the names (/regex for a regular expression); /filter: takes only some kinds of file; /subfolders takes the files in folders inside it too. undo puts the last renaming back. Example: `KodiakCleaner.exe /rename "C:\Photos\Trip" /pattern:"Trip {num}" /digits:3 /apply` |
| `KodiakCleaner.exe /resources [/seconds:N] [/top:N] [/sort:cpu\|memory\|disk]` | Resource Watch: watches for a few seconds (5 unless /seconds: says) and lists the programs using the most processor (or memory or disk, with /sort:), top 15 unless /top: says. Its history and limits are on the page. Example: `KodiakCleaner.exe /resources /seconds:30` |
| `KodiakCleaner.exe /restore [list]`<br>`KodiakCleaner.exe /restore create ["Description"]` | System Restore: list shows the restore points; create makes a new one now (Windows makes at most one a day unless Kodiak Cleaner asks). Needs administrator rights. Example: `KodiakCleaner.exe /restore create "Before the driver update"` |
| `KodiakCleaner.exe /rightclick [list] [/windows]`<br>`KodiakCleaner.exe /rightclick on\|off "Entry Name"` | Right-Click Menu Cleanup: the commands and add-ons programs put on the right-click menus (/windows adds Windows' own). off hides one, on brings it back; each change is backed up to a .reg file first. Explorer shows the change once it restarts. Example: `KodiakCleaner.exe /rightclick off "Add to VLC playlist"` |
| `KodiakCleaner.exe /sectors DISK-NUMBER\|FILE [/sector:N] [/count:N]` | Sector Viewer: the bytes of one sector (or /count: sectors) of a disk or image file, in hex, with what it is (MBR, GPT, boot sector...). It only reads. A disk needs administrator rights. Example: `KodiakCleaner.exe /sectors 1 /sector:0` |
| `KodiakCleaner.exe /services [list] [/windows]`<br>`KodiakCleaner.exe /services start\|stop\|restart NAME`<br>`KodiakCleaner.exe /services set NAME automatic\|delayed\|manual\|disabled` | Services: the services programs added (/windows adds Windows' own), with their start type and whether they run. start, stop, restart and set change one (by its name or display name); set backs up the old start type to a .reg file first. The services Windows can't do without are never changed. Needs administrator rights. Example: `KodiakCleaner.exe /services set "Google Update Service" manual` |
| `KodiakCleaner.exe /shredder PATH [PATH...]` | File Shredder: how many files and how much each path would shred, or why it can't be. Shredding can't be undone, so it's done in the window (--shred=PATH adds a path). Example: `KodiakCleaner.exe /shredder "C:\Users\Alex\Old Taxes"` |
| `KodiakCleaner.exe /startup [list]`<br>`KodiakCleaner.exe /startup on\|off\|remove "Entry Name"` | Startup: what starts with Windows, on or off. off stops one from starting (it stays listed), on starts it again, remove deletes it after backing it up (Startup's History can put it back). Entries for every account need administrator rights. Example: `KodiakCleaner.exe /startup off "Spotify"` |
| `KodiakCleaner.exe /sysinfo [summary\|all] [/save[:html\|text\|csv]] [/open]` | System Information: the Summary of your PC's hardware and Windows; all adds the Advanced details (serial numbers, network, memory slots...). /save writes the full report to the Reports folder (HTML unless you say), and /open opens it. Example: `KodiakCleaner.exe /sysinfo /save /open` |
| `KodiakCleaner.exe /taskmanager [list] [/top:N]`<br>`KodiakCleaner.exe /taskmanager end NAME\|PID` | Task Manager: the running programs with their memory, biggest first (all of them unless /top: says). end closes a program by its process ID or name (every copy of it); Windows' own critical processes are never ended. Example: `KodiakCleaner.exe /taskmanager end notepad.exe` |
| `KodiakCleaner.exe /tasks [list] [/windows]`<br>`KodiakCleaner.exe /tasks on\|off\|backup\|delete "\Folder\Task"`<br>`KodiakCleaner.exe /tasks restore "\Folder\Task"` | Scheduled Tasks: the tasks programs added (/windows adds Windows' own) with what they run and when. on and off turn one on or off, backup saves it to Backups\Scheduled Tasks, delete backs it up and then deletes it, restore puts the newest backup of it back. Tasks are named by their full path or, when only one has it, their name. Example: `KodiakCleaner.exe /tasks off "\GoogleUpdateTaskMachineUA"` |
| `KodiakCleaner.exe /troubleshoot [/days:N] [/power\|/network\|/crashes] [/all]` | Troubleshooter: reads Windows' logs from the last 7 days (or /days:) and says whether the trouble is sleep and power, the network, a driver or the hardware, with the entries behind it and what to try, and whether the PC really goes to sleep. /power (power and sleep trouble: sudden power loss, the power button held, a flat battery, not sleeping; /sleep works too), /network or /crashes puts that problem first; /all lists the routine entries too. Nothing is changed. Exit code 1 when a likely cause was found. Example: `KodiakCleaner.exe /troubleshoot /network` |
| `KodiakCleaner.exe /usbwriter [/all]` | USB Writer: the USB drives it can write to, with their size (/all adds the other drives it may write to, as Show Non-USB Drives does). Writing an image wipes the whole drive, so it stays in the window with its checks. Example: `KodiakCleaner.exe /usbwriter` |
| `KodiakCleaner.exe /virtualdrives [list]`<br>`KodiakCleaner.exe /virtualdrives mount IMAGE [/readonly]`<br>`KodiakCleaner.exe /virtualdrives unmount IMAGE\|DRIVE:` | Virtual Drives: the ISO, VHD and VHDX files open as drives. mount opens one as a drive (ISO files are always read-only) and prints its letter; unmount closes it again. VHD and VHDX files need administrator rights. Example: `KodiakCleaner.exe /virtualdrives mount "C:\Images\tools.iso"` |
| `KodiakCleaner.exe /windowsimage IMAGE` | Windows Image: the editions in an install.wim, install.esd or Windows ISO, with their index and size. Example: `KodiakCleaner.exe /windowsimage "D:\sources\install.esd"` |
| `KodiakCleaner.exe /windowsupdate [status]`<br>`KodiakCleaner.exe /windowsupdate repair [/steps:stop,cache,catroot,uso,start,dism]`<br>`KodiakCleaner.exe /windowsupdate removeold` | Windows Update Repair: status shows the update services, the download cache size and whether Windows waits for a restart. repair stops the services, renames the download cache and signature store to *.kodiak-old and starts the services again (/steps: picks; dism adds Windows' image repair). removeold deletes the copies earlier repairs left. repair and removeold need administrator rights. Example: `KodiakCleaner.exe /windowsupdate repair` |
| `KodiakCleaner.exe /wiper [list]`<br>`KodiakCleaner.exe /wiper freespace DRIVE: [/passes:1\|3\|7]` | Drive Wiper. On its own it lists the drives and whether each can be wiped. freespace overwrites the drive's free space so deleted files can't be brought back (1 pass of zeros unless /passes: asks for the DoD 3 or 7 pass patterns); your files stay. Wiping an entire drive erases everything on it, so it stays in the window with its three checks. Example: `KodiakCleaner.exe /wiper freespace D: /passes:3` |

#### Open a Page

`KodiakCleaner.exe --page=KEY` opens Kodiak Cleaner on a page, or brings the open window there. This is what the jump list, Restart as Administrator and the Safe Mode and Boot Timer restarts use. `KodiakCleaner.exe "C:\path\file.zip"` (or Open With in File Explorer) opens an archive or disc image in Archives and Discs. A tool hidden in **Settings > Tools** still opens, and hiding a tool never stops the command line, scheduled cleanings or Clean When Windows Starts.

To open Kodiak Cleaner without its window on screen, add `--tray` (or `--silent`) to the shortcut: it opens straight to the system tray. `--minimized` opens it minimized on the taskbar and `--window` as a normal window. These beat **Settings > General > Open Kodiak Cleaner As** for that one start, and leave an already open Kodiak Cleaner as it is. Pop-ups such as What's New wait until you open the window.

| Key | Page | Key | Page |
|---|---|---|---|
| `about` | About | `largefiles` | Large Files |
| `apps` | Apps and Updates | `rename` | Mass Rename |
| `archives` | Archives and Discs | `movepc` | Move to a New PC |
| `boottimer` | Boot Timer | `network` | Network Repair |
| `extensions` | Browser Extensions | `privacyswitches` | Privacy Switches |
| `builtinapps` | Built-In Apps | `programupdates` | Program Updates |
| `checkup` | Check My PC | `programs` | Programs |
| `cleaner` | Cleaner | `registry` | Registry |
| `crashwake` | Crash and Wake History | `resources` | Resource Watch |
| `optimize` | Defrag and TRIM | `rightclick` | Right-Click Menu Cleanup |
| `recovery` | Deleted File Recovery | `tasks` | Scheduled Tasks |
| `burner` | Disc Burner | `sectors` | Sector Viewer |
| `disk` | Disk Analyzer | `services` | Services |
| `drivehealth` | Drive Health | `settings` | Settings |
| `wiper` | Drive Wiper | `startup` | Startup |
| `driverbackup` | Driver Backup | `sysinfo` | System Information |
| `drivers` | Driver Cleaner | `restore` | Restore Points |
| `duplicates` | Duplicate Finder | `taskmanager` | Running Programs |
| `emptyfolders` | Empty Folders | `troubleshoot` | Troubleshooter |
| `shredder` | File Shredder | `updatehistory` | Update History |
| `fonts` | Fonts | `usbwriter` | USB Writer |
| `hash` | Hash Checker | `virtualdrives` | Virtual Drives |
| `hosts` | Hosts File Editor | `windowsimage` | Windows Image |
| `integrity` | Integrity Check | `windowsupdate` | Windows Update Repair |

Settings pages open the same way:

| Key | Page | Key | Page |
|---|---|---|---|
| `advanced` | Settings > Advanced | `backups` | Settings > Backups |
| `appearance` | Settings > Appearance | `supporter` | Settings > Supporter |
| `application` | Settings > Backups | `terms` | Settings > Terms of Use |
| `cleaning` | Settings > Cleaning | `tools` | Settings > Tools |
| `commandline` | Settings > Command Line | `undo` | Settings > Undo Center |
| `faq` | Settings > FAQ | `updates` | Settings > Updates |
| `feedback` | Settings > Contact and Feedback | `story` | Settings > Why It Was Made |
| `general` | Settings > General | `guards` | Settings > Guards and Lock |
| `privacy` | Settings > Privacy Policy | | |

The installer and Kodiak Cleaner itself also use a few switches you don't need to type (`--uninstall-user`, `--uninstall-system`, `--elevated`, `/elevated`, `--restarted` and `--updated`).

## Features

### Cleaning

| Page | What it does |
|------|--------------|
| **Advanced Cleaning** | Deeper items, shown only after a warning: more temp folders and caches, old Windows logs, Prefetch, the print queue, Internet Explorer and Windows web caches, the Windows Installer patch cache, saved network passwords, Remote Desktop's recent connections, the logs and temporary files of programs such as Notepad++, VMware, WhatsApp and Store apps (shown only when installed), and Windows tasks run with Windows' own tools (DNS cache, clipboard, Run history, Windows Update cleanup, event logs, older shadow copies, hibernation file, CompactOS, font cache, network data usage). Never ticked by default. Risky items carry a caution, ask before they're ticked and never run on a schedule. |
| **Cleaner** | Windows temp files, Recycle Bin, thumbnail cache, error reports, crash dumps, DirectX shader cache, Windows Update and Delivery Optimization caches, and the recent documents list. Browser cache, history and cookies for Ablaze Floorp, Brave, Google Chrome, Helium, Microsoft Edge, Mozilla Firefox, Mullvad Browser, Opera, Opera GX, Vivaldi and Waterfox, each shown with the browser's own icon. Search, Sort By, a Last Cleaned column, Reset to Default, and **Clean Everything**: one button that cleans a long list of Windows, browser, program and Advanced Cleaning items (cautions included, after one warning that names them) and then fixes the registry with every check, backed up first. **Big Cleaning Safeguard** (Settings > Cleaning) catches a cleaning over a size you pick, or 3 times the usual amount, and asks, backs the files up to a ZIP in Backups\Big Cleanings first, or stops. **Cleaning Reports** lists every cleaning with how it compares with the usual amount, and its Compare tab shows item by item what changed since the cleaning before, or between any two you Ctrl-click. |
| **Cleaning Reports** | The Cleaner's **Cleaning Reports** button: every cleaning, newest first, from the Cleaner page, Clean Everything, scheduled cleanings, the tray icon, Clean When Windows Starts, the jump list and the command line. Shows when it ran, where it started, what it freed and whether anything went wrong; pick one to see each item it cleaned, biggest first, with Open Report (the detailed report, when one was saved) and Open Run Log. Search and filter by where it started or when. Records hold item names, counts and sizes only and are kept for **Settings > Backups > Keep Reports and Logs For** (7, 14, 30, 60 or 90 days, 90 by default), together with the detailed reports and run logs. |
| **Privacy Switches** | Windows' own privacy choices, spread over many Settings pages and policies, in one list A to Z: the advertising ID, tailored experiences, suggestions in Start and Settings, tips, lock screen fun facts, web results in Start search, feedback requests, diagnostic data, activity history, typing and handwriting learning, online speech recognition, Recall snapshots, the language list websites see, app launch tracking and apps using your location. On is the private choice; off puts Windows' default back. Every change is saved to a .reg file in Backups\Registry first; policies for every account need administrator. **Hosts File tab:** Lists the entries in Windows' hosts file (names, what happens to them, note) with an On switch each, and adds or removes entries; 0.0.0.0 blocks a name. Only the changed lines are touched: turning an entry off comments it out. Every save copies the old file to Backups\Hosts File first and flushes Windows' name cache. Saving needs administrator. |
| **Programs** | Searchable list of installed programs with their icons. Uninstall several at once (one at a time, with leftover removal), Repair, Rename (right-click) and Remove from List (takes a leftover entry off the list without uninstalling). A Product Code column with Copy Product Code and Copy Uninstall Command for administrators. History records everything removed or changed and can restore it. |
| **Registry** | Finds entries that point at files or programs that no longer exist, across 15 checks: ActiveX and class issues, applications, application paths, fonts, help files, installer, missing shared DLLs, MUI cache, obsolete software, run at startup, sound events, Start menu ordering, type libraries, unused file extensions and Windows services. Fix all, a selection (click a row to tick it, Shift-click to tick a range), or Ctrl-click to highlight several and right-click them. Every fix is backed up first. |
| **Scheduled Cleaning** | Named cleanings that run on chosen weekdays or a day of the month, through Windows Task Scheduler. A cleaning missed while the PC was off runs at the next chance. |
| **Services** | Lists Windows services with what each does, its start type, whether it runs and its program file; Windows' own services are hidden unless asked. Start, Stop, Restart and Set Start Type (Automatic, Automatic (Delayed), Manual, Disabled) use Windows' own sc.exe and need administrator; right-click or double-click a service for Service Options, one pop-up with the four start types and Start, Stop and Restart; the old start type is saved to a .reg file in Backups\Registry first. Services Windows can't do without are never changed, and disabling one of Windows' own asks first. |
| **Startup** | Programs that start when you sign in (per user and all users), each with its icon. Turn them off or on one at a time or in a batch, add a program to your Startup folder, remove entries (backed up first), and restore removed ones from History. A pop-up tells you when a program adds itself to startup. **Startup Tasks** opens Scheduled Tasks showing only the tasks that start a program when you sign in. |

<table>
  <tr>
    <td><img src="../website/github/images/registry.png" alt="Registry scan results"></td>
    <td><img src="../website/github/images/startup.png" alt="Startup programs list"></td>
  </tr>
  <tr>
    <td align="center"><b>Registry</b></td>
    <td align="center"><b>Startup</b></td>
  </tr>
  <tr>
    <td><img src="../website/github/images/programs.png" alt="Installed programs list"></td>
    <td><img src="../website/github/images/advanced-cleaning.png" alt="Advanced Cleaning items with cautions"></td>
  </tr>
  <tr>
    <td align="center"><b>Programs</b></td>
    <td align="center"><b>Advanced Cleaning</b></td>
  </tr>
</table>

### Tools

| Tool | What it does |
|------|--------------|
| **Apps and Updates** | Two tabs. **Built-In Apps:** Lists the apps that came with Windows, such as Clipchamp, News, Solitaire and Xbox, with a short note on each (apps Windows needs, such as the Store and Calculator, are marked Keep and need a second yes). Tick one or more and remove them for your account; each removal is recorded under Removed Apps with a Get It Again button that opens the app in the Microsoft Store. **Updates:** Lists the installed programs that have a newer version, through Windows Package Manager (winget, part of Windows), and updates one with Update or all with Update All. winget checks Microsoft's online package list, so the page asks once before the first check (off until then). |
| **Archives and Discs** | Opens ZIP, 7Z, RAR, TAR (plain, GZ, BZ2, XZ), GZ, BZ2, XZ and CAB archives, ISO disc images (UDF too, as on DVD and Blu-ray images), BIN/CUE, MDF and IMG images, VHD and VHDX virtual disks, and Windows images (install.wim, install.esd and split install.swm sets, one folder per edition), in a File Explorer style view with a folder tree. Extract everything or just what you pick; double-click a file to open it without extracting. Creates and edits ZIP, TAR, TAR.GZ and ISO files (add files and folders, new folders, delete), and Save As converts between them, keeping a bootable ISO bootable for BIOS and UEFI. 7Z and RAR are open and extract only. A Total bar shows how much of a CD, DVD or Blu-ray the files fill. Files only change when you click Save, and saving builds a new file before replacing the old one, with a step-by-step log. Burn, Write to USB and Mount hand the open image to Disc Burner, USB Writer and Virtual Drives. |
| **Boot Timer** | Restarts the PC and times it: shutting down, Windows starting, and the desktop settling after sign-in. Then lists what slowed the start, slowest first (startup programs with their processor time and disk use, plus drivers, services and devices Windows itself found slow when run as administrator), with Open in Startup, which opens Startup on that program to turn it off there. Keeps the last 10 timings as a chart. |
| **Browser Extensions** | Lists the extensions in Ablaze Floorp, Brave, Google Chrome, Helium, Microsoft Edge, Mozilla Firefox, Mullvad Browser and Vivaldi, with their icons, versions and on or off state. Right-click to turn one off or on, or remove it, or use its On switch. Chrome, Edge and Brave are changed through their own extension policies (needs administrator); Firefox-based add-ons can be removed while the browser is closed. |
| **Check My PC** | A quick, read-only look at what most often slows a PC or puts it at risk: free space on the Windows drive, the last cleaning, how many programs start with Windows, the newest restore point (as administrator), the Recycle Bin, how long since the last restart (and whether Windows is waiting for one), and a laptop's battery health. Worst first, each with a button to the tool that deals with it. Nothing is changed and nothing leaves the PC. |
| **Crash and Wake History** | One button reads Windows' event logs for blue screens (with the stop code in plain words and what to try), unexpected restarts and shutdowns, program crashes and hangs, sleep and wake (with what woke the PC). Segments for Crashes, Sleep and Wake, and Keeping It Awake (what stops the PC sleeping right now, administrator). Advanced: look back 7, 30 or 90 days, show program crashes, the devices that can wake the PC (each a switch, administrator) and wake timers. Read-only apart from those switches. |
| **Defrag and TRIM** | Lists your drives with their type (Hard Drive, SSD, NVMe SSD, Flash Drive) and gives each the right step with Windows' own optimizer: hard drives are defragmented (Analyze shows how fragmented they are first), SSDs are trimmed, flash drives are left alone. Tick one drive or all of them. Needs administrator rights. |
| **Deleted File Recovery** | Pick a drive (NTFS, or a FAT32 or exFAT camera card or USB stick) and click Find Deleted Files: the drive's file table or folders are read (administrator, read-only) for files marked deleted, each with its folder and its chance (Good, Partly Overwritten, Overwritten, judged from the drive's cluster map). Tick files and Recover Ticked Files copies them into a folder on another drive, never the one being searched. Files split over several records, compressed and encrypted files can't be recovered and aren't listed. |
| **Disc Burner** | Writes ISO images to CDs, DVDs and Blu-ray discs with Windows' own disc burning and reads them back, erases rewritable discs and copies data discs to ISO files. Its Audio CD part rips CDs to WAV, MP3, AAC or WMA, converts audio files and burns audio CDs. |
| **Disk Analyzer** | Pick one drive, several, all of them or a folder, then explore a map of what's using the space, colored by kind of file. Click any folder to look inside, see which kinds of files fill it, and send a file to the Recycle Bin. **Find Large Files Here** opens Large Files on the folder you're looking at. Run as administrator, whole NTFS drives are read from the drive's file table in seconds. |
| **Drive Health** | Every drive in one table with a plain recommendation (Good, Keep an Eye on It, Replace Soon or Replace Now) and the reasons, worst first. Details: model, make, serial number, firmware, type, connection, size, drive letters, Windows' health, powered-on time, times turned on, temperature, wear, spare space, replaced, pending and unreadable sectors, error counts, unsafe shutdowns and data written and read. ATA drives show every self-monitoring value (current, worst, threshold, raw) with what it means; NVMe drives show their health log (critical warnings, spare space, life used, data integrity errors). Short Test and Extended Test ask an ATA drive to test itself; Run Surface Test reads every sector of any drive for unreadable or slow areas. Nothing is ever written. Each check is kept in the drive's permanent log (ProgramData\Kodiak Cleaner\Drive Health, one folder per drive; the portable version keeps it in Drive Health Logs beside its data): the folder can only be added to, so deleting or changing it means taking ownership first, and each line is chained to the one before so the page says if anything was changed or removed. Changes Since the Last Check compares a check with the last one, or any earlier one under Compare With, and a banner says how many more drive errors there are, with Check Again and Run Surface Test. Bad Blocks lists the places the drive's own error and self-test logs (ATA) or error log (NVMe) say couldn't be read, plus the Surface Test's; Repair Bad Blocks opens Integrity Check with the drive ticked and Look for Bad Sectors on. Failure Forecast gives a risk level and, after two checks at least a week apart, the month a value reaches the maker's failure threshold, 100% wear or the spare-space limit if its trend holds; SSDs also get an estimate of when their rated life runs out. When a drive should be replaced, a report (web page and text file) is saved by itself in Reports\Drive Health with every detail and the history; Save Report saves one any time. **Scan Now** (the big button) runs a quick scan of every drive; **Deep Scan** also reads every sector (smallest drive first). **Simple** shows the scans, each drive's recommendation, the forecast and the schedule; **Advanced** adds the tests, every value, the details, changes, bad blocks and the log. **Scheduled Scans**: a quick scan (every day to every 30 days) and a deep scan (every week to every 30 days, on mains power only, every drive or only drives that aren't Good), run by Windows without a window; the system tray speaks up only when a drive needs attention. Also on the command line as `/drivehealth`. Most values need administrator rights; USB enclosures often share none. Speed Test (Advanced's Tests, or right-click a drive) writes a test file of up to 1 GB into free space, reads it back and times small random reads, then deletes it and says what kind of drive the speeds are typical of. |
| **Drive Wiper** | Overwrites free space, or wipes whole drives (tick one or several). Wipe Type: Quick (the default) removes only the partition data, Thorough writes zeros over every sector, Secure uses DoD 5220.22-M (3 passes), DoD 5220.22-M ECE (7 passes) or 30 passes (the DoD pattern ten times; not a published standard); with Verify the Last Pass on, the last pass is read back and checked. SSDs and NVMe drives run their own Built-In Secure Erase (crypto or block erase, NIST SP 800-88 Purge) on Thorough and Secure: it wipes the data, not the drive's firmware, and the drive keeps working (a random overwrite when the drive doesn't offer one). Every wipe removes all partitions and the MBR or GPT; the drive is then left uninitialized like a new one, or set up as GPT or MBR with NTFS, exFAT or FAT32, named after the drive type (Flash Drive, SSD, Hard Drive, USB Drive) or with no name at all (Name the Drive is unticked by default; names keep to A to Z, numbers, spaces, hyphens and underscores). Three checks before anything starts: a summary, each drive's disk number, then the word ERASE. Refuses any disk that holds Windows, its start-up partition, the page file, Kodiak Cleaner, your user folder or programs, and refuses every disk when Windows doesn't say which disk one of those is on. A wipe that stops partway (a drive unplugged or a write error) says the drive was partly overwritten and needs wiping again. Check the Drive Afterwards (off by default) checks each wiped drive's health: its own report through Windows, the disk errors Windows logged for it and a read of every sector for unreadable or slow areas (the wipe's read-back counts when Verify the Last Pass ran), with a Healthy, Warning or Failing verdict; Open Reports opens the saved reports. To check a drive without wiping it, use **Drive Health**. Entire Drive is laid out in four steps (Select the Drive, Wipe and Format, After the Wipe, Actions: the Wipe and Open Reports buttons), and a divider between the progress section and the settings can be dragged; once a wipe or check is done, the X in the progress section's corner hides it and the divider. Step 2 says which Wipe Type to choose for a drive you're giving away or selling (Secure or at least Thorough for hard drives, Thorough or Secure for SSDs, Secure for flash drives and memory cards), with Use Recommended for Giving Away. Click anywhere on a drive's row to tick it; ticking two or more shows a warning. The info button on each row opens Drive Details: model, serial number, type, connection, size, firmware, partition style and partitions, the drive's own health report (SMART values, temperature, wear, error counts) and the disk errors Windows logged, with Copy. |
| **Driver Backup** | Lists every driver that didn't come with Windows. Back Up Every Driver copies them all with Windows' own pnputil into Backups\Drivers\Driver Backup <date> with Driver List.csv and Restore Drivers.cmd (works on a fresh Windows). Advanced: back up only the highlighted drivers, save to another folder, and restore from a backup (Windows keeps a newer driver it already has). Administrator. Advanced also lists Old Driver Versions: the older copies Windows keeps after each driver update that no device uses. Remove Old Versions backs them up, then asks Windows to delete them; the newest version of each driver and any a device uses stay, and a copy counts as old only when newer versions cover every device it was made for. |
| **Driver Cleaner** | Removes an old AMD, Intel or NVIDIA graphics driver (or a Realtek audio driver) completely before a fresh install: its driver store packages (with Windows' own `pnputil`), leftover folders (to the Recycle Bin) and registry keys (backed up first). Makes a restore point and backs up each package first, can restart into Safe Mode and open itself there, can stop Windows Update from putting a driver back, checks for BitLocker (shows or saves the recovery key, suspends protection for the Safe Mode restarts, opens Windows' BitLocker page), then offers Restart or Shut Down (to swap the card) and links to the maker's own driver page. |
| **Duplicate Finder** | Finds files with identical contents (size, quick hash, then full SHA-256) in folders or on whole drives (one, several or all; Windows, program folders and AppData are skipped). Run as administrator, a whole NTFS drive is listed straight from its file table, which is much faster than opening every folder, and only files of the same size are ever hashed. In-Depth also finds files that are alike (edited copies, re-saved pictures, older drafts), ranked by how alike they are. Name Matching can also list files by similar names alone, leave out copy marks, version words, dates, numbers or your own words, and gather files by name patterns you type (for example `Invoice #.pdf`). Every similar set is hash checked as part of the search: files with the same SHA-256 as another file in their set are marked Identical and can be ticked. Verify Hashes reads the files again and confirms each set by SHA-256. Only files with a matching SHA-256 can be ticked, and Keep Original ticks every copy but the likely original, which is listed first in each set. Results are a table with one row per copy (name, folder, size, modified, notes) under a heading for each set, the sets that free the most space first. Removed copies go to the Recycle Bin or to a folder you choose, sorted by their old folders with a report of where each came from and which copy stayed, and Restore puts any of them back. The last copy is never removed. |
| **Empty Folders** | Finds folders with nothing inside on whole drives (one, several or all) or in folders you pick, and moves the ones you choose to the Recycle Bin. Windows, program, AppData and hidden folders are never searched, and every account's personal folders are never offered. |
| **File Shredder** | Drop or add files and folders (or right-click them in File Explorer > Shred with Kodiak Cleaner, a switch under Advanced, off by default), then Shred Files writes over each file (1 pass of random data; Advanced: 3 or 7 DoD passes), renames it to random letters, empties and deletes it. Windows, program folders, profile folders themselves and Kodiak Cleaner's own files are refused. Says plainly that SSDs and flash drives may keep a hidden copy and points to Drive Wiper. |
| **Fonts** | Lists the installed fonts (for everyone and for your account) with a preview in each font's own letters (type your own preview text), who it's for, whether it came with Windows, size and file. Windows' own fonts (owned by TrustedInstaller) are hidden unless asked and never removed. Remove backs up the font's registry entry to a .reg file, takes it out of Windows and moves the file to the Recycle Bin; fonts for everyone need administrator. |
| **Hash Checker** | Works out the MD5, SHA-1, SHA-256, SHA-384 and SHA-512 of any files you add or drop on the page (folders too), in one read per file, and checks them against hashes you paste from a download page or load from a checksum file (.sha256, .md5, SHA256SUMS and the formats sha256sum, macOS, certutil and PowerShell write). Each file shows Verified, Doesn't Match or Not in the List; a loaded list adds the files it names from its folder. Dropping or adding a file opens everything about it (path, size, dates and all five hashes), also when Kodiak Cleaner runs as administrator. Ctrl+F finds a file by name or any part of a hash, the right-click menu copies any hash of the highlighted files, Create Hash File saves name.sha256 (or the shown kind) beside each file so it can be checked later or by whoever receives it, and Save Checksum File writes one list sha256sum can check. Files are only read, never changed or sent anywhere. |
| **Integrity Check** | Checks and repairs Windows and your drives with Windows' own tools, one card per check (A to Z): Drive Error History (drive and file system errors Windows logged in the last 30 days, explained in plain words), Drive File System (checks ticked drives while you work; Repair fixes them, the Windows drive at the next restart, with an optional Look for Bad Sectors), Drive Health (a quick look at each drive's own report: failing or not, temperature, wear, uncorrected errors; Open Drive Health goes to the Drive Health tool for full details, self-tests, a surface test, history and reports), Memory Test (opens Windows' Memory Diagnostic and shows its last result), Windows Component Store (check, and repair from Windows Update) and Windows System Files (check, and repair damaged or changed Windows files; if that fails it offers to repair the Component Store and try again). Check Everything runs every check without changing anything. Repairs ask first and can't be stopped halfway. Windows' messages show under Details and are saved in Reports\Integrity Check; Open Reports (at the top and beside the details) opens that folder. Most checks need administrator rights. |
| **Large Files** | Lists the biggest files in a folder (50 MB and up, your choice) and moves the ones you pick to the Recycle Bin. Windows, program folders, and hidden or system files are skipped. |
| **Mass Rename** | Renames a set of files in a folder (and its subfolders, if you like) by a pattern you set: the old name, a counting number, the folder name, date created, modified or taken, parts of the old name, plus Find and Replace (with regular expressions), letter case, a new or tidied extension and tidy spaces. Every new name is shown next to the old one before anything changes, names Windows wouldn't accept or that two files would share are flagged and skipped, and Undo Last Rename puts the names back. Windows, program folders and AppData are never offered. |
| **Move to a New PC** | Make a Move Kit saves one ZIP with Everything on This PC (a full record of the old PC as a web page and text: your folders and their sizes, programs, startup programs, scheduled tasks and services from other makers, drivers, printers, network drives, Wi-Fi networks, browser extensions, fonts you added and the hardware), your saved Wi-Fi networks (passwords as plain text, administrator; Advanced can leave them out), the Windows product key (Advanced can leave it out), the list of installed programs (CSV and a web page), Kodiak Cleaner's settings and its registry, scheduled task, startup, programs and hosts file backups, plus a script that adds the networks without Kodiak Cleaner. Advanced > Save Kits To saves kits straight into a folder (USB drive, other drive or network share) keeping the newest few, and Make a New Kit Automatically saves a fresh one every week, 2 weeks or month. Open a Kit on the new PC: Restore Everything adds the networks, puts the backups in place (keeping any already there) and restores the settings; Open the Full Record shows the old PC's record; Copy Key and Open Activation Settings. Nothing goes online. |
| **Network Repair** | Lists the network adapters with address, router and DNS. Test the Network checks the adapter, address, router, DNS server, website names, the internet and proxy. Repair the Network tests first, then runs Windows' own fixes in order: clear the DNS cache, get a new address, reset Winsock and TCP/IP (administrator), after backing up the network settings to a .reg file. Advanced ticks each step, including turning off a proxy, restarting the adapters and Windows' full Network Reset, and says which need a restart; the button runs the ticked steps, says Default, All or Custom and remembers them (never Network Reset). After a repair it tests again and says what was fixed. |
| **Resource Watch** | Which programs use the processor, memory, disk reads and writes and GPU, how much and when: Last Hour, Today, 7 Days or 30 Days, with a chart per program, a Busiest Hour of Writes column and the drives' own write counts (so writes Windows can't put on a program still show). Programs that go over limits you can change (10 GB of writes in an hour, 50% of the processor or 60% of the GPU for 10 minutes, 4 GB of memory) are flagged; new or unsigned programs are held to half and flagged the first time. A notification when a flagged program starts (at most once an hour), Trust, Open File Location and End Program. Records only while Kodiak Cleaner is open or in the tray, off until turned on; minute details are kept 3 days and hourly totals 30 days by default, on this PC only. |
| **Right-Click Menu Cleanup** | Lists the entries programs add when you right-click a file, a folder, the desktop or a drive (Windows 11: under Show More Options), with where each shows, whether it's a command or an add-on, and its program file. Windows' own entries are hidden unless asked. Each has an On switch: a command gets Windows' LegacyDisable value, an add-on is blocked for this account (Shell Extensions\Blocked); nothing is deleted and each change is saved to a .reg file in Backups\Registry first. Restart Explorer shows the change at once. |
| **Scheduled Tasks** | Lists the programs Windows runs on a schedule, each with the program it starts and its icon (click to see it in File Explorer), and turns them off or back on. Delete backs each task up first, Back Up saves tasks on request, and Restore puts deleted tasks back. Windows' own tasks are hidden unless you show them, and **Only Tasks That Run at Startup** lists just the ones that start a program when you sign in or Windows starts (Startup's **Startup Tasks** button opens it that way). |
| **Sector Viewer** | Shows the raw sectors of an image or disk in hex, read-only, and explains boot records and partition tables. |
| **System Restore** | Lists, creates and removes restore points, and opens System Restore to roll back. The newest point can't be removed. Create Restore Point works even when Windows already made one that day, so you can make one right before a big install. The Point-in-Time Restore tab (Windows 11 24H2/25H2, June 2026 update or later) turns that feature on or off, sets how often Windows takes snapshots, how long it keeps them (72 hours at most) and how much space they may use, lists the snapshots, takes one now with Windows' own snapshot task, and restarts into Windows Recovery, where the restore itself happens. |
| **Task Manager** | Everything running, as a tree under what started each process or as one list, with processor, memory, disk, graphics and network use updated every 2 seconds (Update Speed: every second to every 6 seconds, or paused) while the page is open (one shared sampler with Resource Watch). Search by name, path, command line, publisher or process number. The details pane shows the file's description, publisher, version, location, command line, account, start time, threads and handles, the Windows services inside it and whether it starts with Windows (with Boot Timer's impact), plus recent use and a link to Resource Watch's history. End Process and End Process Tree (deepest first; Windows' critical processes and Kodiak Cleaner itself are refused), Suspend and Resume, Priority (Low to High; never Realtime) and Processor Cores, each with Remember for This Program (set again whenever it starts while Kodiak Cleaner is open). Locked Files shows which programs hold a file or folder open (Windows' Restart Manager) and asks them to close or ends them. Network lists every TCP and UDP connection and listening port by program, marked This PC, Local network or Internet (never looked up online); as administrator it also measures how much each program sends and receives. Options: Open with Ctrl+Shift+Esc (installed copy, administrator, off by default, backed up and undone on uninstall) and Show CPU and Memory by the Clock. |
| **Troubleshooter** | Pick what's happening (All, Power and Sleep, Network Drops, Crashes or Restarts) and click Scan Now. It reads Windows' System, Application, network and Wi-Fi logs and the sleep settings, and ranks the likely causes (Sleep and Power, Network, Drivers, Hardware, Windows Files, Programs), each with what the logs show, what to try and a button to the tool that helps. Network drops as the PC sleeps, wakes or restarts don't count, and a graphics driver that keeps resetting is tied to the driver installed just before. Does It Really Sleep? says whether the PC sleeps by itself, how long, what woke it and what keeps it awake now (as administrator). Timeline lists every entry. Advanced: Watch from Now (read only what happens after pressing it), look back 1, 7 or 30 days, routine entries, Copy Results. Read-only; every run saves a report. |
| **Update History** | When each program, Store app and Windows update was installed, updated or removed, newest first, with the old and new version and Windows updates' KB numbers. Reads Windows Update's history, Windows Installer's log and install dates, then notes every program's version when Kodiak Cleaner starts and hourly (and once a day from a Windows task, if you turn it on), so programs that update themselves show too. Per-program history (also from the Programs page's right-click menu), search, filters and a CSV report. Kept on your PC only. |
| **USB Writer** | Makes bootable Windows and Linux USB drives (GPT or MBR, UEFI or BIOS, file system (Windows Setup is NTFS by default, so install.wim or install.esd stays one file), a drive name and icon that match the image, cluster size, bad-block check, Linux persistent storage, and Windows Setup choices such as removing the TPM, Secure Boot and memory checks, no Microsoft account, no privacy questions, a local account and this PC's region), installs Windows To Go, puts several ISOs on one drive with a boot menu (Multi-Boot USB), flashes any image (compressed too) byte for byte with a read-back check, and saves a whole drive (even the running Windows drive, from a Windows snapshot) as an .img, VHD or VHDX file. |
| **Virtual Drives** | Mounts ISO, VHD and VHDX files as drives with Windows' own mounting (VHD and VHDX need administrator rights) and unmounts them; drop an image on the page to mount it. The list is read when you click Refresh. Browse Image opens a mounted image in Archives and Discs. |
| **Windows Image** | Lists, exports, removes and adds drivers to the editions in install.wim/esd/swm with Windows' own DISM, and makes one install.wim from an install.esd or a split install.swm set. |
| **Windows Update Repair** | For updates that won't download or install. Repair Windows Update makes a restore point, stops Windows' update services, renames the download cache (SoftwareDistribution), signature store (catroot2) and update schedule (UpdateStore) so Windows makes fresh ones, starts the services again and asks Windows to refresh its update settings (administrator). The page shows whether each service runs, how big the cache is and whether Windows waits for a restart. Advanced ticks each step (the button then runs the ticked steps and says Default, All or Custom; the ticks are remembered), adds Windows' DISM image repair and removes the old copies once updates work again. Nothing is deleted until you ask. |

While a tool works you can open any other page: a small card in the bottom right corner shows what it's doing, how far along it is, how long it has run and about how long is left (click it to go back). Closing Kodiak Cleaner while a task is running asks first, with Keep Open as the default.

<p align="center"><img src="../website/github/images/disk-analyzer.png" alt="Disk Analyzer showing a map of folder sizes colored by kind of file" width="760"></p>

<p align="center"><img src="../website/github/images/archives-and-discs.png" alt="Archives and Discs with a ZIP file open, its folder tree and the files inside" width="760"></p>

<p align="center"><img src="../website/github/images/task-manager.png" alt="Task Manager showing running processes in a tree with their use and one process's details" width="760"></p>

### System Information

System Information sits at the bottom of the sidebar, between Settings and About. It is read-only, and nothing it reads leaves your PC. It reads in the background with a progress bar and a Cancel button, so you can use other pages while it works.

- **Summary**: Windows edition, version and build, up time, processor, memory, drives, and how Kodiak Cleaner is running.
- **Advanced**: drive models, serial numbers, health and connection; memory type, speed, slots and each module's maker, part and serial number; processor cores, threads, speeds and L1/L2/L3 cache; PC model and serial number, motherboard, BIOS, UEFI, Secure Boot and TPM; graphics memory, driver and resolution; each network adapter's MAC, IPv4 and IPv6 addresses, gateway, DNS and DHCP; audio devices; a few Windows settings (antivirus, firewall, power plan, page file, Remote Desktop, UAC and more); and temperatures where Windows shares them.
- **Export Report** saves both views as a Text document, a themed HTML page or a CSV spreadsheet (pick one from the dropdown; the choice is remembered) in the `Reports` folder beside `Backups` and `Logs`. Reports include serial numbers and network addresses, so share them only with people you trust.

Left out on purpose: the Windows product key, nearby Wi-Fi networks, and per-core and SMART tables. Memory timings such as CAS latency can't be read without installing a driver, so they aren't shown.

<p align="center"><img src="../website/github/images/system-information.png" alt="System Information with Summary and Advanced views and Export Report" width="760"></p>

### Settings and Personalization

Every setting is a switch and is saved straight away. Pages are A to Z under each heading in the Settings sidebar, and Settings opens on General. Type in the search box above the pages to find a setting by name.

| Area | What's there |
|------|--------------|
| **Advanced** | Always start as administrator, and skip the User Account Control prompt (installed copies only). |
| **Appearance** | Honey, Classic, Glacier or Lagoon color scheme, an optional accent color (a swatch, your Windows accent or any color you add with +), Match Device, Light, Medium (in between) or Dark, Night Light (a blue-light filter over any of them: Gentle, Warm or Warmest, all the time or only at night), an Animations switch, and a Text Size slider (80% to 200%, on top of Windows' display scaling). |
| **Cleaning** | Clean when Windows starts, ask before cleaning, and keep recent temp and Recycle Bin files from the last 24 hours. |
| **Command Line** | Every command-line switch, exit code and `--page=` key, with a Copy button for each example (see [Command Line](#command-line)). |
| **Contact and Feedback** | Send Feedback, Report a Problem (copies a short report with recent errors), Request a Feature and Security, each opening the Contact Us form on the website in your browser with the topic picked. Send Usage Report and Send Log Report show a whole report (which tools you use and how often, or recent errors and, under Advanced, whole logs) and send it to Ted only when you press Send. |
| **FAQ** | Plain answers about going online, moving to a new PC, undoing a change, Supporter codes, updates, safety, Reset to Default and where backups are. Works offline. |
| **General** | What's New after updates, the Beta notice, minimize or close to the system tray, the page it opens to (Open To) and the Running Tasks window when you come back from the tray, starting with Windows (and Start as Administrator Without Asking), the sidebar width and paperclip lock, the Recycle Bin menu and Jump List tasks. |
| **Protect** | Back Up Now saves the registry areas Kodiak Cleaner can change into one `.reg` file (the very large ones are backed up with each fix instead), with an optional prompt before each registry fix. Back up, open or reset the settings file. |
| **Tools** | Every tool A to Z with a switch. Turn one off to hide it from Favorites and Tools in the sidebar; turn it back on and it returns to the same place. **Show Every Tool** brings them all back, and so does Reset to Default. A hidden tool leaves the jump list too, but still opens with `--page=`. |
| **Updates** | Check Now (also on the About page as Check for Updates). Check for Updates Automatically (off by default) looks for a new version as often as you pick (On Startup, Every Hour, Every 4 Hours, Daily, Every 3 Days, Weekly, Twice a Month or Monthly) and tells you when one is out. With a Supporter code (a free copy shows these switches greyed out with a Supporter Perk chip and downloads new versions from the website), Download and Install Updates Automatically (off by default) also downloads it and installs it silently when you close Kodiak Cleaner (no installer window; only Windows' permission prompt when not running as administrator), then starts Kodiak Cleaner again in the system tray. Under it, Install Right Away When Running as Administrator (off by default) installs it on its own, without a permission prompt, when Kodiak Cleaner runs as administrator and nothing is running and the window is in the tray, minimized or unused for 10 minutes; it then opens again the way it was. |

The sidebar can be widened, locked with the paperclip, or collapsed to icons only. Right-click a tool and pick **Hide from Sidebar**, or use **Settings > Tools**, to hide the tools you don't use.

<p align="center"><img src="../website/github/images/appearance.png" alt="Appearance settings with Honey, Classic, Glacier and Lagoon color schemes" width="760"></p>

## Screenshots

<table>
  <tr>
    <td><img src="../website/github/images/cleaner.png" alt="Cleaner in Honey light"></td>
    <td><img src="../website/github/images/cleaner-dark.png" alt="Cleaner in Honey dark"></td>
  </tr>
  <tr>
    <td align="center"><b>Honey</b> (light)</td>
    <td align="center"><b>Honey</b> (dark)</td>
  </tr>
  <tr>
    <td><img src="../website/github/images/programs-classic.png" alt="Programs in Classic"></td>
    <td><img src="../website/github/images/cleaner-glacier.png" alt="Cleaner in Glacier"></td>
  </tr>
  <tr>
    <td align="center"><b>Classic</b> (Supporter theme)</td>
    <td align="center"><b>Glacier</b> (Supporter theme)</td>
  </tr>
  <tr>
    <td><img src="../website/github/images/schedule.png" alt="New Schedule window"></td>
    <td><img src="../website/github/images/advanced-cleaning-warning.png" alt="Advanced Cleaning warning"></td>
  </tr>
  <tr>
    <td align="center"><b>Scheduled Cleaning</b></td>
    <td align="center"><b>Advanced Cleaning warning</b></td>
  </tr>
  <tr>
    <td><img src="../website/github/images/appearance-dark.png" alt="Appearance settings in dark mode"></td>
    <td><img src="../website/github/images/about.png" alt="About page"></td>
  </tr>
  <tr>
    <td align="center"><b>Appearance</b> (dark)</td>
    <td align="center"><b>About</b></td>
  </tr>
</table>

## Privacy

Everything stays on your PC.

- **Feedback** opens the Contact Us form on the website in your browser. Nothing is sent until you press Send Message there.
- **No remote resources.** The Fredoka font (SIL Open Font License) is built in, and icons come from Windows' own icon font.
- **No telemetry**, analytics, crash reports, accounts or ads. Nothing is sent automatically, ever; a usage or log report goes only when you read it and press Send.
- **Settings, backups and logs** are plain files: `KodiakCleaner.ini` next to `KodiakCleaner.exe`, and the `Backups`, `Logs` and `Reports` folders in `Documents\Kodiak Cleaner` (beside the exe for the portable version). The activity log stays on your PC and can be turned off.
- **Updates are the only network use.** Kodiak Cleaner reads one small update file from its website, www.kodiakcleaner.app, only when you click **Check for Updates** on the About page or **Check Now** in Settings, or on the schedule you pick if you turn on Check for Updates Automatically (off by default; on startup, every hour up to monthly). The installer comes from the same website and is checked against the SHA-256 checksum in that file before it's installed.

Read the full [Privacy Policy](PRIVACY.md) and [Terms of Use](terms-of-use.md).

## Built-In Safety

- Browsers are skipped while they're open, and files in use are skipped.
- Cleaning folders are sanity-checked before anything is deleted.
- Kodiak Cleaner runs as a normal user and asks for administrator rights only for system-wide items.
- The registry scanner never reports files in the Windows folder, drivers, or services that start with Windows' core.
- Program changes, registry fixes and startup removals are backed up first, and can be restored from History or by double-clicking the `.reg` backup.
- Risky Advanced Cleaning items carry a caution, ask before they're ticked, and never run on a schedule.
- Symbolic links and junctions are never followed.
- The registry scanner only reports a file as missing when it's on a present, fixed local drive.

## FAQ

**Can Kodiak Cleaner break my PC?**
It's designed to be careful (see [Built-In Safety](#built-in-safety)), but it's beta software that deletes things by design. Use the default items if you're unsure, read each description before ticking, and keep your own backups.

**Does it run in the background?**
No. There's no service and nothing running unless you open it. Scheduled cleanings are started by Windows Task Scheduler and close when they're done.

**Is it really free?**
Yes, with every cleaning tool and feature. If it helps you, an optional one-time thank-you of $10 or more on [Ko-fi](https://ko-fi.com/s/aabd61b988) gets a supporter code that unlocks updates that download and install inside the app, the Classic, Glacier and Lagoon color schemes and a Supporter badge. Without one, Kodiak Cleaner still checks for updates and tells you when one is out; you download it from the website. When it starts, Kodiak Cleaner shows a short, optional reminder that you can support it on Ko-fi, and a small banner on every 10th start. The pop-up can be turned off after 10 starts (in the pop-up or in **Settings > General**), and supporters never see either.

**Why does Windows show a SmartScreen warning?**
The installer isn't code-signed yet. Click **More info**, then **Run anyway**. You can check the source in this repository and build it yourself.

**Where are my settings?**
In `KodiakCleaner.ini` next to `KodiakCleaner.exe`. Backups, the activity log and reports are in `Documents\Kodiak Cleaner` (the portable version keeps them beside the exe). **Settings > Backups** shows both places.

**Can I hide tools I don't use?**
Yes. Right-click a tool in the sidebar and pick **Hide from Sidebar**, or turn it off under **Settings > Tools**. It only leaves the sidebar: turn it back on and it returns to the same place, and the command line and scheduled cleanings keep working.

**Can I jump to an item by typing its name?**
Yes, like in File Explorer. Click a list or table and type: Kodiak Cleaner highlights the first entry whose name starts with what you typed. Letters typed quickly make a word, and pressing the same letter again steps through the entries starting with it. It works in the sidebar too.

**Can I run it from a script?**
Yes. See [Command Line](#command-line) for every switch, the exit codes and the `--page=` keys, or **Settings > Help > Command Line** in Kodiak Cleaner.

**Do I need administrator rights for backups?**
No. Backups and logs go in your Documents folder, which you can always write to. Only some cleaning and registry areas need administrator rights.

## Feedback and Support

- **Feedback, bug reports and feature requests:** use **Settings > Contact and Feedback** in Kodiak Cleaner, or the [Contact Us form](https://www.kodiakcleaner.app/contact/) on the website.
- **Website:** [www.kodiakcleaner.app](https://www.kodiakcleaner.app/)
- **Say thanks:** [Support Kodiak Cleaner on Ko-fi](https://ko-fi.com/s/aabd61b988).
- **Security problems:** please report them privately. See [SECURITY.md](SECURITY.md).

Ideas, guidance and contributions are welcome. Kodiak Cleaner is open source so it can grow with the people who use it.

## Building From Source

You need Windows with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). WiX v5 comes from NuGet.

```powershell
.\build.ps1            # the Setup MSI and Portable ZIP in dist\, named after the channel in version.json
.\build.ps1 -Release   # release build (tagged CI builds); Beta and Stable builds always need the supporter key and a CHANGELOG entry
dotnet test tests/KodiakCleaner.Core.Tests   # tests (run on any OS)
python3 tools/design/check_contrast.py tools/design/theme.css   # WCAG 2.2 AA check for every theme and accent
```

GitHub Actions builds every push. For a tag that matches `version.json`, it makes a release build and attaches the Setup MSI and the Portable ZIP to a GitHub release. Beta builds also replace the files in a fixed `latest-beta` release. While the repository's `version.json` says `"repositoryPublic": false`, `Docs\Download.url`, Project Page and Star on GitHub point at the website instead.

On Linux, publish the exe and run `bash installer/package-linux.sh publish dist`: it builds the same MSI under Wine and names both files after the channel.

### Project Layout

```
dist-files/             ReadMe.md, the source of the packages' Docs\ReadMe.txt
docs/history/           the changelog from before the Beta, shown in About
installer/              WiX v5 MSI project (build-msi-wine.sh and package-linux.sh build on Linux)
keys/                   supporter public keys and withdrawn code list
src/KodiakCleaner.App/  WPF app: views, view models and the Honey, Classic, Glacier and Lagoon themes
src/KodiakCleaner.Core/ cleaning, registry, startup, tools, updates and supporter logic (no UI)
store-assets/           privacy-policy.html (ready to host) and store screenshots
tests/                  unit tests and project checks
tools/container/        sets up a Linux container to build, test and screenshot under Wine (never shipped)
tools/design/           the build standard's theme.css, accent.js and check_contrast.py (never shipped)
tools/MakeDocs/         writes the seven Docs files for the packages (never shipped)
tools/SupporterCodes/   supporter code tool (never shipped)
build.ps1               builds the exe, the MSI and the portable ZIP
CHANGELOG.md            version history since the first Beta
CLAUDE.md               project rules for development sessions
Directory.Build.props   reads version.json for every project
KodiakCleaner.sln       solution file
LICENSE                 MIT License
PRIVACY.md              privacy policy
README.md               this page
SECURITY.md             how to report a security problem privately
faq.md                  FAQ (built into Settings > FAQ)
terms-of-use.md         Terms of Use
version.json            version, release channel and repositoryPublic (single source)
why-it-was-made.md      the story behind Kodiak Cleaner
```

## License

Kodiak Cleaner is free and open source under the [MIT License](LICENSE).
Copyright © 2026 Ted Tabaka.

<p align="center"><sub>Made by Ted Tabaka, independent developer.</sub></p>

