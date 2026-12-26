# Kodiak Cleaner for Linux Changelog

## [0.8.58 Dev] - 2026-12-26

### Changed
- Every tool now has one job, as Windows: where two tools did the same thing, one hands off to the other.
- Tools That Are Due no longer watches Drive Health while Drive Health has its own scan schedule on. Its row says so, with a link to Drive Health.
- The new startup program pop-up no longer asks about programs Startup Guard already keeps off. Its switch is now also in Triggers > Choose What Starts.
- The Troubleshooter and Crash and Wake History share one Look Back choice (1, 7, 30 or 90 days) and one Reports folder. Crash and Wake has a Find the Cause in the Troubleshooter link.
- Settings > Advanced > Background Work lists Everything on a Timer: what runs by itself, whether it's on, and where to change it.
- Kodiak Cleaner's own Safe Mode is now called Safe Start. Programs History is now called Changes Made Here.

## [0.8.57 Dev] - 2026-12-25

### Changed
- Updates that download and install inside Kodiak Cleaner are now a Supporter perk, as Windows. Every copy still checks for free and says when a new version is out; without a Supporter code, Install Update becomes Open Download Page. Settings > Updates says so, with a Supporter Perk chip and Become a Supporter.
- Supporting Kodiak Cleaner on Ko-fi is now $20, as Windows. Codes you already have keep working.

## [0.8.56 Dev] - 2026-12-25

### New
- A shorter sidebar, as Windows: the tools most people use now and then sit under More Tools at the bottom, folded until you open it. Settings > Sidebar > Keep Less-Used Tools Under More Tools turns it off.
- Check My PC shows Your Results So Far, as Windows: the space every cleaning has freed, how many programs start at sign-in now against your first check, and the last start against the first one Boot Timer saw.
- Everything That Starts, as Windows: Startup and Triggers share a switcher at the top (services, timers and cron jobs are all under Triggers on Linux).
- Troubleshooter's Look Closer line under Scan Now opens Crash and Wake History, Integrity Check and Network Repair, and Disk Analyzer has Find Large Files Here.
- Settings > Advanced > Background Work: Pause All Background Work stops every timer and autostart entry of Kodiak Cleaner's at once, and turning it off puts them back.
- Right-click the grip between two panes for set widths, as Windows.

### Changed
- Task Manager is now Running Programs, as Windows.
- Clearer words: Untick All, Open File Location, 3 Passes and 7 Passes in Drive Wiper.
- Drive Wiper uses an NVMe drive's built-in erase only when it can't reach other namespaces on the same drive.

### Fixed
- Shredder refuses files with more than one link, the bootable USB writer mounts with nosuid, nodev and noexec and never removes folders as root, and the settings file is written safely (a damaged one is set aside).

## [0.8.55 Dev] - 2026-12-23

### New
- Troubleshooter's Scan Now shows how far it has got, as Windows: a ring around the button fills as it reads each log, with the percentage on the button, and the magnifier circles gently while it looks (only while scanning, and not with Animations turned off).
- Troubleshooter's events and likely causes each have Dismiss, as Windows: Hide for Now hides one you've fixed or already know about until it happens again, and Never Show Again hides a long-standing issue for good. Advanced lists what you dismissed, with Show Again and Show All Again.
- Check My PC, Crash and Wake History, Drive Health, Large Files, Empty Folders and Duplicate Finder are laid out like the Troubleshooter, as Windows: the question, a short answer and the big glass Scan Now (Check Now) in the middle, and the results below only after a scan. Large Files' At Least and Show Up To, Check My PC's Fix What It Can and Open Reports, and Crash and Wake History's Open Reports are in Advanced.
- The ring around Scan Now fills as the scan goes, with the percentage on the button, on Check My PC, Crash and Wake History, Large Files and Empty Folders, and the time line under a running job starts with its percentage ("42% · 1:05 elapsed").
- Troubleshooter is simpler, as Windows: one centered column (what's happening, a short answer, then a big Scan Now with a larger magnifier), nothing below it until it has run, and Simple shows one list of what happened. The tabs, Open Reports and the settings are in Advanced.
- Opening a tool no longer starts its scan, as Windows: Check My PC, Drive Health and Crash and Wake History wait for their button (Troubleshooter already did). Lists such as Startup and the drive pickers still show on opening.
- Troubleshooter's Scan Now button is glass, as Windows: a lighter top, a soft sheen and a gradient outline, worked out from each theme's own red.
- Troubleshooter's Power and Sleep (was Won't Sleep) covers every power problem, as Windows: the computer losing power or turning off without shutting down, the battery running out or running low, going off while asleep, and not going to sleep by itself. Linux doesn't log a held power button, so that shows as a sudden power-off.
- Troubleshooter (Tools, Repair), as the Windows edition 0.9.80: pick what's happening (All, Power and Sleep, Network Drops, Crashes or Restarts) and press Scan Now. It reads Linux's own logs (sleeps and wakes with why, network drops while the computer was awake, network adapter resets, graphics resets, kernel errors, hardware and drive errors, crashed services, driver and kernel updates) and the sleep settings, then says whether the trouble is most likely sleep and power, the network, a driver or the hardware, with the entries behind each cause and what to try. Network drops as the computer sleeps, wakes, starts or shuts down are normal and aren't counted.
- Does It Really Sleep? answers whether the computer goes to sleep by itself after being left alone: how often, when it last did and for how long, its sleep and screen timers, the kind of sleep, and what keeps it awake right now.
- What Happened lists each event with a red mark (serious: kernel crashes, sudden shutdowns, hardware errors) or a yellow one (warnings: graphics driver resets, drive problems, network drops while in use, adapter resets, address and name lookup problems, crashed services and programs, waking right after sleeping), when it happened, what it means in plain words and its likely causes.
- Scan Now is a large red round button in the middle of the page, under the short answer, with the results below it.
- Simple and Advanced: Simple shows what happened and the likely causes; Advanced adds what to try, the log entries behind each event (with the log's own words), the Timeline and the settings.
- Advanced settings: Watch from Now (read only what happens from now on, for a problem that comes and goes), Look Back 1, 7 or 30 days, Show Routine Entries and Copy Results. Every Scan Now saves a report (Open Reports). `kodiak-cleaner --troubleshoot` does the same from a terminal.

### Fixed
- Empty Folders: a search finishes again. Since 0.8.37 the page stayed busy after the search ended, so nothing was listed.
- Program Updates waits for Check for Updates instead of checking when the page opens, as Windows.

## [0.8.54 Dev] - 2026-12-22

### Fixed
- Settings: searching settings and the Recent and Most Changed lists work again (0.8.53 stopped them with an error).
- Crash and Wake History reads the logs once when the page opens, instead of again on every visit when they hold nothing.

### Changed
- Faster start: the window shows before the Tools list in the sidebar fills in, and Resource Watch, Fonts and Drive Health show their page at once and fill in their lists a moment later.
- The filled main button sits last on the right, as on Windows 0.9.80: Check My PC (Full Tune-Up), Scheduled Cleaning (New Schedule), Integrity Check, Duplicate Finder (Remove Extra Copies; Keep Original is a plain button, as on Windows), Empty Folders (Find and Remove), Network Repair, Defrag and TRIM, Mass Rename, Privacy Switches, Program Updates (Update All), Right-Click Menu (Turn Off), System Information, Crash and Wake History and Move to a New PC. What each page found sits on the left.
- Times under a second read "under a second" instead of 0:00 ("Took under a second, about your usual").
- Accessibility: text stays readable on selected rows, success chips and filled buttons in every scheme, accent and Night Light; screen readers read result lines and notices when they appear.

## [0.8.53 Dev] - 2026-12-22

### Changed
- Settings is laid out like the Windows edition 0.9.79: General, Cleaning, Tools, Triggers, Updates and Advanced, then Personalize (Appearance, Supporter), Protect (Backups, Guards and Lock, Undo Center) and Help. Backups holds Backups, Logs and Reports and Your Settings; the new Advanced page holds Safe Mode and Reset to Default.
- Guards & Lock and Contact & Feedback are now Guards and Lock and Contact and Feedback, like every tool name.
- Triggers: Choose What Starts, the filled main button, sits last on the right, as on every page.
- Hosts File: opening backups is Open Backups, as everywhere else.
- Wording matches the Windows edition: small words in names stay lowercase, American spelling throughout (license, recognize, gray), and counts read "1 file" or "2 files".

## [0.8.52 Dev] - 2026-12-20

### New
- About > Report a Problem, right under Check for Updates: Send Error Report (shows every word first and sends it to Ted only when you press Send), Save as ZIP and Send Feedback, as the Windows edition 0.9.78.
- Safe Mode (Settings > Application > Safe Mode): Restart in Safe Mode opens Kodiak Cleaner with the settings that draw effects or run in the background paused for that run (Window Style, Animations, Night Light, Text Size, Ready the Tools You Use Most, Game Mode, Guard My Choices, new startup program alerts, Resource Watch and Hidden Activity checks). Your settings are kept: Restart Normally turns them all back on, and Paused Settings lets you keep any of them off. The ones you changed since Kodiak Cleaner last closed normally are listed first as the likely cause. Start in Safe Mode keeps every start in Safe Mode until you turn it off. After Kodiak Cleaner closes unexpectedly, its pop-up offers Restart in Safe Mode, and two closes in a row while starting turn Safe Mode on by themselves (Turn On Safe Mode After Crashes). `--safe-mode` starts it from a terminal or a launcher.
- Accent Color: any color you like, as the Windows edition 0.9.78. The + after the swatches opens Add a Color with Hue, Strength and Brightness sliders (or type a Color Code) and a live preview; your color becomes a swatch of its own (up to 8, right-click one to remove it). Where a color would make text or buttons hard to read in a scheme, it's made a little darker or lighter there.
- Liquid Glass Accent (Settings > Appearance > Accent Color), as the Windows edition 0.9.78: one switch turns buttons, switches, chips and card edges into clear, pearly glass tinted with your accent color, any color at all, with a lighter top and an edge that catches the light. Labels stay easy to read on it.
- Guard My Choices (Settings > Guards & Lock), as the Windows edition 0.9.78: the Startup Guard idea for your other choices. Privacy Guard turns a privacy switch you turned on back on when the desktop or an update turns it off; Hosts File Guard tells you when another program changes the hosts file and offers Keep the Change or Put It Back; Browser Guard tells you when a browser gets a new extension, home page, start page or search engine. One switch for all of them, one for each guard, Check Now and Open Reports. They look a minute after Kodiak Cleaner starts and every 10 minutes while it's open or in the tray, and only act on choices made in Kodiak Cleaner.
- Kodiak Lock (Settings > Guards & Lock): Lock Risky Tools asks for a PIN or password before Drive Wiper, File Shredder, Programs and Settings open (Privacy Switches and Startup can be ticked too). Lock Again After (Right Away, 5, 15 or 60 minutes, or When Kodiak Cleaner Closes), Lock Now and Change PIN. Only a salted hash is kept. From the command line a locked tool can only list.
- Game Mode (Settings > General, on), as the Windows edition 0.9.78: while a game or another full-screen program is in front, Kodiak Cleaner steps aside. Pop-ups and notifications wait until the game ends, and so do scheduled cleanings, Drive Health scans and Tools That Are Due. Games from Steam, Heroic, Lutris, itch and Bottles count while they run, and so does anything Feral GameMode is running; Always Count as Games and Never Count as Games take programs of your own. On Wayland the window in front can't be seen, so full-screen programs count only on X11.
- Every color scheme now has the same rounded corners (Honey's), as Windows: switching schemes changes only colors.
- The tray icon's tooltip and About now say which copy is running: Kodiak Cleaner 0.8.52 Dev (Installed) for the .deb, (Portable) for the AppImage, (Source) for a source folder.
- Settings > Appearance > Motion: Animation Speed (Fast, Medium or Slow) and Follow Desktop Animation Effects (on), to keep Kodiak Cleaner's animations even when the desktop's are off.
- New startup programs (as Windows): when a program adds itself to your autostart, a pop-up lists it with Allow, Allow This Publisher, Turn Off or Delete. Settings > General > Pop-Ups and Alerts > Tell Me About New Startup Programs turns it off.
- Allowed publishers: Allow This Publisher lets everything from the same publisher start without asking. The publisher is the package (its Maintainer or Vendor) or Flatpak the program came from. Choose What Starts has a Publisher column, Allow This Publisher on the right-click menu and Advanced > Allowed Publishers.
- Kodiak apps are always allowed: they never pop up as new startup programs and Turn Off the Rest leaves them alone.
- Window Style (Settings > Appearance), as the Windows edition 0.9.78: Solid (as before) and Gradient with soft accent tints. Glass, Gradient Glass and Liquid Glass are shown too, but need Windows 11 or a Mac, since most Linux desktops can't blur what's behind a window.
- Choose What Starts replaces the Keep List, as the Windows edition 0.9.78: tick Allowed for every autostart entry, service and timer of yours that should start with this computer; Turn Off the Rest turns off everything else that's on, and Allow Everything That's On ticks Allowed for all of it. Open it from Startup or Triggers.
- Startup Guard keeps off a program that keeps coming back. Once a program turns itself back on after being turned off or removed, its Startup Guard tick asks whether to keep it from starting again: every place it starts from is turned off now, and Startup Guard, an autostart entry that runs when you sign in and again three minutes later, turns it off again wherever it put itself back. Tick it in Choose What Starts or right-click an entry on Startup or Triggers; untick it to undo. Hover a row to see every place it starts from.
- Settings > Appearance > Light or Dark is now Light, Medium or Dark, as the Windows edition 0.9.78, with Medium in between: softer mid-tone colors and light text (warm brown in Honey, slate blue in Lagoon), for when Light feels too bright and Dark too dark. It works with every color scheme and accent color.
- Night Light (Settings > Appearance), as the Windows edition 0.9.78: a blue-light filter that warms every color in Kodiak Cleaner over Light, Medium or Dark, keeping your color scheme and accent color, with text as readable as before. Choose Gentle, Warm or Warmest, and turn on Only at Night to have it come on by itself from 9 PM to 7 AM, or the hours you pick.
- The header bar stands apart from the page in every mode: a shade darker than the page (a shade lighter on a very dark page), with a line under it.
- Your Own Folders (Settings > Cleaning), as the Windows edition 0.9.78: Also Clean adds a folder in your home folder to the Cleaner as its own item, ticked, that empties it (or only the files matching a pattern such as *.log); Never Clean lists folders no Cleaner item ever deletes anything in.
- Use Defaults at the bottom of the Settings list puts every setting back to its default without deleting anything: backups, reports, logs, your supporter code, history and Your Own Folders stay.
- Keep Backups For (Settings > Application): Forever, 30 Days, 90 Days or 1 Year. Older backups are deleted at start; the newest of each kind always stays.
- Where They're Kept can now move Kodiak Cleaner's backups, logs and reports to another folder (Change…), and back (Use Default).
- Keep Recent Files For (1 Day, 1 Week or 1 Month) and a new Keep Recent Trash Files switch that leaves things you trashed recently in the Trash.
- Settings > Updates > How Often to Check, as the Windows edition: On Startup, Every Hour, Every 4 Hours, Daily, Every 3 Days, Weekly, Twice a Month or Monthly.
- Error reports (as Windows): when something goes wrong inside Kodiak Cleaner or one of its tools, it's saved on your computer with a report you can send in one click. The pop-up offers Send Error Report (you see every word first), Copy Error Report and Save as ZIP, ready to attach to an email or the Contact Us form. If Kodiak Cleaner ever closes unexpectedly, even from a crash in a system library, the next start offers the same. Settings > Contact & Feedback > Error Reports lists every error, with Save Error Report as ZIP. A report holds only what's needed to fix the error (when, which tool, the error, where in the code and the last few pages opened); your files, folder names, user name, computer name, email and network addresses are removed. Nothing is ever sent on its own.

### Improved
- Even spacing everywhere: status lines that have nothing to say yet no longer leave a blank gap (Task Manager, Network Repair, Large Files, Empty Folders, Integrity Check, Move to a New PC, USB Writer), USB Writer's links sit further apart, and Defrag and TRIM's summary stays on one line beside its buttons.
- Clicking the tray icon now shows or hides Kodiak Cleaner, as the Windows edition 0.9.78: when the window is open and in front, a click minimizes it (into the tray when Minimize to the System Tray is on), and when it's hidden, minimized or behind another window, a click brings it forward. A double-click counts as one click.
- Tools remember your choices between starts: Duplicate Finder's place, folder, minimum size and hidden files; Large Files' folder and size, with a new Show Up To (500, 1,000 or 5,000 files); Hash Checker's hash; Task Manager's sort, a new Update Speed (Every 2 Seconds, Every 6 Seconds or Paused) and which columns show. Settings > Tools > Remember How Lists Are Sorted turns the sort memory off.
- Settings > General > System Tray > Clicking the Tray Icon and Double-Clicking the Tray Icon choose what each does, as the Windows edition 0.9.78: Minimizes the Window (a click's default), Closes the Window (into the tray, Kodiak Cleaner keeps running), Only Opens the Window, Runs the Cleaner or Does Nothing. A double-click is Same as One Click unless you give it its own job; then a single click waits a moment to see whether a second click follows.
- More room between buttons everywhere: buttons side by side sit 12 apart, as on Windows and the Mac.

## [0.8.51 Dev] - 2026-12-17

### New
- Move to a New PC keeps a record of everything, as the Windows edition 0.9.77: every kit now holds Everything on This PC, a page (and a text copy) listing what the old computer had: your folders and their sizes, programs, startup programs, timers and cron jobs, services you added, printers, network drives, Wi-Fi networks, browser extensions, fonts you added and the hardware, with a Start Here checklist. Kits also carry Kodiak Cleaner's settings and its hosts file, network, programs and triggers backups (a switch in Advanced). On the new computer, Restore Everything adds the Wi-Fi networks, puts the backups in place (keeping any already there) and restores the settings in one click, and Open the Full Record shows the old computer's record.
- Save Kits To and automatic kits: Advanced can save kits straight into a folder (a USB drive, another drive or a network share) with no questions, keeping the newest 1 to 10 of this computer's kits there, and Make a New Kit Automatically saves a fresh one every week, 2 weeks or month with a systemd user timer. Automatic kits leave Wi-Fi passwords out. --movepc make accepts a folder (or nothing, for Save Kits To), --nokodiak and --keep=N.

### Improved
- Network Repair: Repair the Network now runs the steps ticked under Advanced, as the Windows edition 0.9.77, and remembers the ticks. The button says which set it runs, (Default), (All) or (Custom), and hovering over it lists the steps. Select All replaces Run Ticked Steps; Use Recommended puts the first three back.
- Defrag and TRIM: one Optimize Drives button runs the ticked drives, every drive that can be optimized to start with, and says All or Custom. It replaces Optimize All Drives, which ticked every drive again, and Optimize Selected.

## [0.8.50 Dev] - 2026-12-16

### New
- First Run Check, as the Windows edition 0.9.76: the first time a new version starts, Kodiak Cleaner quietly tries the reading parts of its newer tools (Network Repair's adapters, Drive Speed Test, Crash and Wake History and Boot Timer) and saves what it found in Reports/First Run Check. It changes nothing, uses no internet and runs only while Keep an Activity Log is on.
- Reports for more tools, as the Windows edition 0.9.76: Network Repair, Crash and Wake History, Check My PC, Defrag and TRIM, Program Updates and Move to a New PC save a short report of each check, repair or change you start in the Reports folder, and each page has an Open Reports button.
- Network Repair, as the Windows edition 0.9.76: connected but no internet? Repair the Network saves your network settings, then clears the DNS cache, gets a new address and restarts networking. The page shows your connection and every network adapter with its addresses, router and DNS servers; Advanced lists each step, plus Clear the Proxy. Repair the Network tests the connection first (adapter, address, router, DNS, website names, the internet and proxy), says what it found, and tests again afterwards to show what was fixed; Test the Network runs the test alone. The page scrolls, so Advanced is never cut off.
- Crash and Wake History: Check What Happened lists kernel crashes, sudden shutdowns and program crashes, when the computer slept and woke, and what keeps it awake now, from Linux's own logs. Advanced picks 7, 30 or 90 days and lists the devices allowed to wake the computer (right-click one to stop it, until the next restart) and timers that wake it.
- File Shredder: add or drop files and folders and Shred Files writes over them, renames them to random letters and deletes them, so they can't be brought back. 1 pass, or 3 or 7 in Advanced. Advanced can add Shred with Kodiak Cleaner to the right-click menu in Files, Dolphin and Nemo; it only lists the files here, and nothing is shredded until you click Shred Files.
- Move to a New PC: Make a Move Kit saves your Wi-Fi networks (passwords optional) and the list of your programs in one ZIP. Open a Kit on the new computer adds the networks and lists the programs. Kits are the same as the Windows edition's, so a kit made on Windows opens here and the other way round.
- Cleaning Reports, a button on the Cleaner as on Windows: every cleaning, from the Cleaner page, schedules, Clean When You Sign In and the command line, newest first, with what it freed, how that compares with usual, What Was Cleaned and Compare.
- Closing during a task asks first, as the Windows edition 0.9.76: Pause and Resume Later, Cancel Task and Close, or Keep Running (the default), from the window and from Exit in the tray. Pause and Resume Later saves where a scan or check is and offers to carry on the next time Kodiak Cleaner opens: Hash Checker keeps the files already hashed; Disk Analyzer, Duplicate Finder, Empty Folders, Large Files, Drive Health's Deep Scan and the Cleaner's Analyze start again on the same place. Cleaning, wiping and other tasks that change things can't be paused; Cancel Task and Close stops them cleanly. Settings > General > Running Tasks has the switch, what to do without asking, how long paused tasks are kept and whether they resume right away.
- Commands for the new tools: --crashwake, --movepc make, --network (list or repair) and --shredder (a look only; shredding stays in the window).
- Startup, as the Windows edition: the programs that start when you log in (autostart entries and login scripts) on their own page. Command: --startup.
- Drive Health: Speed Test, as the Windows edition 0.9.76: measures how fast a drive writes and reads, past the cache, and how quickly it finds small files, then says whether that is normal for the drive. Also on the right-click menu.

### Improved
- Settings: Favorites Order, Group the Tools and the switches for which tools show are together in one Sidebar card, last on Settings > Tools, as on Windows and Mac. Defrag and TRIM's Refresh button sits at the right end.
- Drive Health: Open Reports sits right beside Save Report, on each drive and in Advanced, as on Windows. Cleaning Reports' folder button is called Open Reports.
- File Shredder, Privacy Switches and Mass Rename save a report too, each with an Open Reports button, as the Windows edition 0.9.76. File Shredder's report names only files that couldn't be shredded, never the ones it shredded.
- Settings > Application > Keep Reports and Logs For, as the Windows edition: 7, 14, 30, 60 or 90 days for each tool's reports, the Cleaning Reports records and each cleaning's run log (reports were always kept 90 days, run logs by count).
- Right-Click Menu Cleanup shows each entry's real name, the one the menu shows (in your language when the entry has one; a Dolphin service menu with no name of its own shows its actions), with its entry name, the file name, beside it. --rightclick lists both and finds an entry by either, as the Windows edition 0.9.76.
- The sidebar headings now match Windows: Programs and Apps, Privacy and Security, Backup and Moving.
- File Shredder is laid out like the Windows edition.
- Move to a New PC opens on a USB drive when one is plugged in, and warns before saving Wi-Fi passwords to a Dropbox, Nextcloud, Google Drive or other synced folder, which would upload them.

## [0.8.49 Dev] - 2026-12-14


### Improved
- Install Update now does it all in one click, as in the Windows edition 0.9.76: it downloads the new version, checks it, then closes Kodiak Cleaner, updates it and opens it again. An AppImage updates with no window at all. The .deb package now installs itself too, with your system's password prompt as the only window, instead of opening in the software installer (which it still does if you cancel the prompt). Restart to Update replaces Open Installer everywhere.
### New
- Notifications can be turned off in one touch, as the Windows edition 0.9.75: the switch beside Notifications in Settings > General > Pop-Ups and Alerts stops every notification Kodiak Cleaner shows by itself. Answers to something you click, like Check for Updates, still show.
- Choose (was Change) lists each kind of notification with its own switch: Cleaning Stopped for Safety, Drive Almost Full, Drive Health Problems, Resource Watch Alerts, Tools That Are Due and Updates. With Updates off, a new version found by the start-up check no longer shows the banner; Settings > Updates and About still have it. These replace the Good News, Updates and Progress, and Warnings switches; anything you had turned off stays off.

### Improved
- Kodiak Cleaner now says "Loading" straight away, as the Windows edition does: a window in your accent color with the Kodiak Cleaner icon and moving dots shows the moment you start it, while the main window is built, and goes once the main window has drawn itself.
- Settings search: Recent now shows only the 2 settings you opened last, instead of up to 5, as the Windows edition.
- Settings > Application: Open Folder now sits beside the Backups, Logs and Reports title, as the Windows edition 0.9.75. Where They're Kept (the one folder that holds Backups and Logs) stays underneath.
- How long notices stay is now under Advanced in the Notifications pop-up, which remembers whether you left it open, and the pop-up scrolls when it's taller than the screen.

## [0.8.48 Dev] - 2026-12-14

### Improved
- Settings tidy-up, as the Windows edition 0.9.74: Show Running Tasks First now sits under Open To and Restore Favorites under Favorites Order, with the small arrow that shows they belong together.
- The Color Scheme, Danger Warnings, Motion and What to Show cards now start with a short line saying what they're for, like every other card.

## [0.8.47 Dev] - 2026-12-11

### Improved
- Every notice now hides by itself after the time you choose (2 minutes unless you change it), counted from when it appears, even while Kodiak Cleaner is in the tray, as the Windows edition 0.9.70: the line under Check for Updates on About and Settings > Updates, the update banner, the notice bar, the tray answer and desktop notifications.
- Settings > General > Notifications > Change: Hide Notices After is now a drop-down from 10 seconds to 1 hour, plus Until I Restart Kodiak Cleaner and Never Hide Them, which keeps a notice until you close it, even after Kodiak Cleaner restarts.

### New
- Keep Warnings Until I Close Them (off by default) and Clear Notices When the Window Closes or Minimizes (on by default), in the same pop-up.

## [0.8.46 Dev] - 2026-12-11

### New
- Send a Report Directly (Settings > Contact & Feedback), as the Windows edition 0.9.67: if you'd like to help, Send Usage Report sends Ted which pages and tools you use and how often, how many days you've used Kodiak Cleaner, your version, system and a few settings. Send Log Report sends the errors Kodiak Cleaner logged in the last 14 days, and under Advanced you can add this month's whole activity log or the newest run log. Each button first shows the whole report, word for word, with your home folder, user name and computer name replaced; you can add a note and an email address if you'd like a reply. Nothing is sent until you press Send, and nothing is ever sent on its own. Clear Usage Counts (under Advanced) starts the counts again from zero.

### Privacy
- The Privacy Policy explains what a Usage Report and a Log Report hold, where they go and how to have one deleted.

## [0.8.45 Dev] - 2026-12-11

### Changed
- Analyze reads up to four items at once instead of one after another, so analyzing many items finishes sooner (as the Windows edition 0.9.66). Scheduled cleanings do the same.
- Empty Folders searches faster: it only looks up folders, not every file in them.
- Duplicate Finder reads up to four big files at once on SSDs and flash drives (one at a time on a hard drive, which reading several at once would slow down), and reads files in folder order.
- Hash Checker works out all five hashes at once and reads the next part of the file meanwhile, about twice as fast.

## [0.8.44 Dev] - 2026-12-11

### Changed
- A check for updates that finds nothing new no longer flashes the update banner and takes it away. The banner keeps the answer, "You have the latest version" with the green checkmark (or why the check couldn't finish), until you click Dismiss or the Notifications time passes (as the Windows edition 0.9.65).

## [0.8.43 Dev] - 2026-12-10

### Added
- **Notifications** (Settings > General > Pop-Ups and Alerts > Change, as the Windows edition 0.9.64): one pop-up to pick how long notices stay (30 seconds, 1, 2, 5 or 10 minutes, or until you close them; 2 minutes unless you change it) and what Kodiak Cleaner tells you about by itself: good news, updates and progress, and warnings. An answer to something you just clicked always shows.

### Changed
- Check for Updates in the tray menu answers in a pop-up: "You're Up to Date" with the green checkmark, or what it found and how far the update has got. It shows even when desktop notifications are off, and hides by itself after the Notifications time (as the Windows edition 0.9.64).
- Good news now looks like good news: "You have the latest version" and other notices that something went well show a green circle with a white checkmark, at the top of the window and in desktop notifications. Notes show the info sign; only real problems, like a drive almost full, show the warning sign.
- Notices now show in a bar along the top of the page area, like the Windows edition (they were a small note in the sidebar that vanished after 8 seconds). The notice bar, the update banner and the Ko-fi banner hide by themselves after the Notifications time, counting only while you can see them: not while Kodiak Cleaner is hidden or minimized, while your mouse is over the notice, or while an update is checking or downloading.

## [0.8.42 Dev] - 2026-12-10

### Added
- **Tools open instantly** (as the Windows edition 0.9.63): a few seconds after Kodiak Cleaner starts, the tools you're likely to open next (the page it opens to, the tools you use most and your Favorites) are got ready in the background, one at a time, so they open with their list already read. Resting the mouse on a tool in the sidebar gets it ready before you click. Turn it off in Settings > Tools > Ready Tools.
- **Optimized Mode** (Settings > Tools > Ready Tools, off): gets every tool ready and keeps it ready, and can read the lists again on a schedule (never while a tool is working or the computer is on battery). Uses more memory.
- **Unused Tools Give Back Memory** (Settings > Tools > Ready Tools): a tool you haven't opened for 30 minutes (10 minutes, 1 hour or Never) lets go of its page and list, and reads it again when you open it. Tools with results or changes you haven't saved always stay.

## [0.8.41 Dev] - 2026-12-10

### Added
- **Check for Updates in the tray icon's menu** (as the Windows edition 0.9.62): one click checks for a new version, downloads it and checks it, then restarts into the new AppImage (the .deb opens in your software installer). While it works, the menu item says how far it has got, and the update banner shows the same when the window is open. If something is still running, the AppImage waits and is used the next time you open Kodiak Cleaner.

### Improved
- The update banner no longer shows on Settings > Updates or About, where the Check for Updates button does the work and shows it (as the Windows edition 0.9.62).
- Settings: a setting that belongs to the one above it, like When a Cleaning Is Big under Big Cleaning Safeguard, now has a small arrow leading into it, so it's clear the two go together.

### Fixed
- Size > Large is now clearly bigger than Medium at any window size: it starts at 115% and grows with the window up to 150% (a maximized 1920 by 1080 window is about 125%). Before, a normal or maximized window looked the same as Medium.

## [0.8.40 Dev] - 2026-12-10

### Added
- **Size** (Settings > Appearance, as the Windows edition 0.9.61): Compact, Medium or Large. Compact draws everything a little smaller with tighter page edges, keeping the spacing between things, so every page fits a small screen. Medium is the size you have now and stays the default. Large grows the text with the window, so a big or maximized window is filled.
- The Time Guide line at the bottom of each tool page has an X to hide it. Turn it back on in Settings > Tools > Time Guide.

### Improved
- **Update banner** (as the Windows edition 0.9.61): a banner along the top of the page says what the update is doing in full words, with a thin progress bar along its top: checking the website, downloading (how much of how much), then checking the download. When it's ready, Restart to Update (the AppImage) or Open Installer (the .deb) sits next to Dismiss. Dismiss only hides the banner; the download carries on and the banner comes back when it's ready. A new version found by the automatic check shows there with Download Update.
- Check for Updates (About and Settings > Updates) says "Downloading 42%" with a light sweeping across it while an update downloads, however it was started, then Restart to Update.

## [0.8.39 Dev] - 2026-12-10

### Added
- **Check for Updates** (as the Windows edition): a button on About and a new Settings > Updates page. When a new version is out, Install Update downloads it, checks it and, for the AppImage, replaces itself and restarts; the .deb is saved to Downloads and opens in your software installer. Check for Updates Automatically (off until you turn it on) looks once a day at start-up. Downloads are checked against their SHA-256 and Ted's signature before they're used.
- **Report a Problem** (as the Windows edition 0.9.60, was Report a Bug): one click copies a short problem report (your version, system and the recent errors from the activity log, with your home folder, user name and computer name taken out) and opens the contact form, so you only paste it in and press Send. Errors inside Kodiak Cleaner now go in the activity log too.
- **Minimize to the System Tray** (as the Windows edition, off at first, Settings > General > System Tray): minimizing hides Kodiak Cleaner by the clock instead of the taskbar. Works on desktops that report minimizing (X11 ones such as Xfce, Cinnamon and MATE); GNOME and most Wayland desktops don't tell apps, so there it minimizes as usual. Without a tray it also minimizes as usual.

### Improved
- Contact & Feedback looks like the Windows edition: only Send Feedback is filled; the other buttons and Star on GitHub are plain.

## [0.8.38 Dev] - 2026-12-10

### Improved
- **Time Guide** (as the Windows edition 0.9.59): the line that says how long a page's jobs usually take now sits along the bottom of the page instead of the top, with the jobs spaced evenly across it.

## [0.8.37 Dev] - 2026-12-09

### Added
- **Time Guide** (as the Windows edition 0.9.58): every tool page has a line at the top with how long each of its jobs usually takes and, once you've run it, your own average on this computer. After a run it says how long that run took and whether it was faster or slower than usual; the first run just says how long it took. Turn it off with Settings > Tools > Time Guide > Show How Long Tools Take.
- **Each job explains itself while it runs**: under the progress bar (and in Running Tasks) you see what it's doing now, what that means and how long it usually takes. Integrity Check, Defrag and TRIM and USB Writer now show up in Running Tasks too.
- **Step times**: every finished job is timed and kept on this computer in `~/.local/share/kodiak-cleaner/Logs/Step Times.csv` (the newest 5000), to compare over time in a spreadsheet. Settings > Tools > Time Guide > Open Step Times opens it. Stopped or failed runs aren't counted.

### Improved
- **Integrity Check** says what each check is doing under Check Everything, on its own line, instead of just "Checking…".

## [0.8.36 Dev] - 2026-12-09

### Improved
- **Settings are tidier** (as the Windows edition 0.9.57). Every setting has its title and help on the left and its switch, dropdown or button on the right, and the dropdowns line up down each card.
- **Settings > General** has cards by what you want to do: Opening Kodiak Cleaner (Open To, Show Running Tasks First, Start Kodiak Cleaner When You Sign In), Pop-Ups and Alerts (the startup messages and the low space warning), Settings Search, Sidebar (Favorites Order, Group the Tools, Restore Favorites) and System Tray. Start in the System Tray When You Sign In is now called Start Kodiak Cleaner When You Sign In; it still starts in the tray.
- **Settings > Application** is new, as on Windows: Backups, Logs and Reports (Keep an Activity Log and where backups and logs are kept), Your Settings (Back Up Settings, Restore Settings, Settings File) and Reset to Default, which moved there from General.
- **Settings > Tools** now has Reminders for Tools That Are Due and Simple and Advanced Views (Open Tools In) above the list of tools in the sidebar. Each tool's How Often choice sits under the heading Tools and How Often They Run, set in a little.
- **Settings > Cleaning** has cards by job: Administrator Items, Automatic Cleaning, Cookies to Keep, Keep Recent Files and Safety. Safety holds Ask Before Cleaning, the Big Cleaning Safeguard size and, right under it, When a Cleaning Is Big (dimmed when the safeguard is Off), and Skip Programs That Are Open.

## [0.8.35 Dev] - 2026-12-09

### Added
- **Service Options** (as the Windows edition 0.9.54): on Triggers, right-click a service, timer, socket or path unit and choose Service Options, double-click it, or use the Service Options button. One pop-up shows whether it's running, with Start, Stop and Restart, and its start type as three choices with what each means: Automatic (starts by itself), Manual (starts only when asked) and Disabled (can't start at all). It works on every highlighted unit at once. System units ask for the administrator password once per change, and units the system needs are never changed. Start type changes are kept in Triggers > History, and Restore puts the old one back. Not on Linux: Automatic (Delayed), because systemd starts units in the order they need each other, not on a timer after you sign in.

## [0.8.34 Dev] - 2026-12-09

### Added
- **Running Tasks** (as the Windows edition 0.9.56): open Kodiak Cleaner again from the tray while something is still running, like a scan, a clean or a wipe, and a Running Tasks window lists each one with its progress, time left and an Open button that takes you to its page. The tray menu has Show Running Tasks too. Turn it off with Settings > General > System Tray > Show Running Tasks First.
- **Open To** (Settings > General > System Tray): the page Kodiak Cleaner shows when it starts and each time you open it again from the tray. The Cleaner at first; pick any tool, or Last Page Used to pick up where you left off. The very first start still opens Getting Started.
- **Resource Watch > Hidden Activity** (as the Windows edition 0.9.56): looks for things that are easy to miss, two minutes after Kodiak Cleaner starts and every 6 hours while Resource Watch records, or when you click Check Now, and saves a report you can open later (Reports/Resource Watch). Simple shows only what's worth a look; Advanced shows every list. It lists services (systemd) added in the last 30, 60 or 90 days with the program each runs and whether it came from a package; programs that run on and off over several days with why each runs (a service, a timer, a cron job, part of the system or what started it), including ones no timer or autostart entry explains; processes hiding from the process list; processor time no program accounts for; crypto miners; and AI tools and programs that have the camera or microphone open, with a note that they may collect information about the computer. A miner, a hidden process or unexplained use gets one notification a day. Not on Linux: programs that run for under 5 seconds (Linux has no start feed without administrator rights), screen capture use, and past camera or microphone use (Linux keeps no history of either).
- **Kodiak Cleaner's own use** (Resource Watch > Hidden Activity): how much processor, memory and disk Kodiak Cleaner itself uses, with set limits. Over them it takes snapshots less often, hands unused memory back and stops saving the hour so far for the day, and it notes a slow memory climb.

### Improved
- **Search box above the Settings list** (as the Windows edition): type to find a setting. What it finds is listed in its own titled sections above the pages: Recent (settings you opened from the search), Most Changed (the settings you change most), Exact Matches, then Similar Settings, which uses words with a related meaning, so "notification area" also finds the tray settings. With nothing typed, Recent and Most Changed are there for one click. Clicking a result opens its page and shows the setting, and the open page shows only the settings the search lists, with Show All.
- **Settings > General > Settings Search:** turn off Recent, Most Changed or Similar Settings (off = search for the exact words only), and Clear Search History.
- **Resource Watch writes to the drive less:** the hour so far is saved every 5 minutes instead of every minute.

### Fixed
- **Empty lists** showed nothing after their first refresh; they show their note (like "Nothing recorded yet") again.

## [0.8.33 Dev] - 2026-12-09

### Improved
- **Search Settings shows only what matches** (as the Windows edition): when Find a Tool's Search Settings opens a page, that page shows only the settings that hold every word you typed, with their card's title, and hides the rest. A note at the top says so, with Show All to see the whole page again. A card whose title matches keeps all its settings. Not on Linux yet: the Windows edition's search box above the Settings list (on Linux, search from Find a Tool).

## [0.8.32 Dev] - 2026-12-07

### Added
- **Is This Normal?** (as the Windows edition 0.9.53): Resource Watch learns what each program usually uses and, half a minute after Kodiak Cleaner starts and every hour after, asks about any that changed, like a driver that usually writes 200 MB an hour now writing 30 GB. It compares the last day with the two weeks before it, and also lists a new program that's already busy, or one that's heavy almost every hour it runs over several days. Each program shows what changed and its usual level, with That's Normal (remembers this level, so it's only asked about again if it climbs well past it) and Look Into It (opens Resource Watch on it); right-click for Show in Task Manager and Trust This Program. Ask Me Tomorrow waits a day. While Kodiak Cleaner waits in the tray it's a notification instead. Resource Watch > Unusual Use has Warn Me About Unusual Use (on), Check Now and Forget What's Normal. Only reads the history Resource Watch already keeps on this computer, and only while Resource Watch is on. Resource Watch now also records how much each program writes to the drives.
- **Task Manager tiles** (as the Windows edition 0.9.53): the Processor, Memory, Disk, Graphics and Network tiles at the top are buttons. Click one to list only the programs using it now, busiest first (Memory lists every program, most first); click it again to show them all. A Disk column shows what each program reads and writes each second. Not on Linux: Graphics (Linux has no per-program graphics use that works with every driver), and Network lists the programs with network connections open, most first, since Linux doesn't count network use per program without administrator tools. Not on Linux: the Windows edition's Unsigned tag.

## [0.8.31 Dev] - 2026-12-07

### Improved
- **Smooth motion, no bounce** (as the Windows edition 0.9.52): every animation eases out smoothly and never overshoots. Pages fade in while they drift up 6 pixels, their first cards follow, pop-ups open from 98%, switches slide in 220 ms and a picked choice card's dot grows in. Settings > Appearance > Motion > Animations still turns it all off.
- **Sidebar:** the highlight cross-fades to the tool you open, and a thin accent bar glides from the old tool to the new one.
- **One warning for everything that deletes:** every question before deleting, removing, erasing or uninstalling now looks the same, with a red X and a red-bordered box that ends with the same line: it may delete information you can't get back and can limit what some programs or the system can do afterwards. The warnings on Cleaner (Advanced Cleaning), Drive Wiper and USB Writer use the same banner.
- **Strong Danger Warnings is on by default** (Settings > Appearance), so risky steps stand out with red buttons and black-and-yellow stripes. It's turned on once for everyone with this version; turn it off there if you'd rather.
- **Find a Tool:** when no tool matches, Search Settings for "…" looks for the words in Settings instead, opens the page and shows the line it found. Type "animations" to reach the Animations switch.

## [0.8.30 Dev] - 2026-12-07

### Added
- **Start in the System Tray When You Sign In** (as the Windows edition 0.9.51, Settings > General > System Tray): Kodiak Cleaner starts by itself when you sign in and waits by the clock with nothing on screen; click the tray icon to open it. It's an autostart entry (~/.config/autostart/kodiak-cleaner-tray.desktop) that starts Kodiak Cleaner with --tray. On a desktop without a system tray the window opens instead, so it's never lost.
- **Close to the System Tray** (as the Windows edition, off at first): closing the window keeps Kodiak Cleaner running by the clock; right-click the tray icon and choose Exit to close it for good. Turning it on also turns on Start in the System Tray When You Sign In, as on Windows. Not on Linux: Minimize to System Tray (GNOME and other Wayland desktops don't tell apps when a window is minimized).

## [0.8.29 Dev] - 2026-12-06

### Added
- **System tray icon** (as the Windows edition, on at first): while Kodiak Cleaner is open its icon sits by the clock. Click it to open the window; right-click for Open Kodiak Cleaner, Run Cleaner Now and Exit. Settings > General > System Tray > Always Show the Tray Icon turns it off. It uses the desktop tray standard (StatusNotifierItem), so it shows on KDE, Xfce, Cinnamon, MATE and Budgie, and on GNOME with the AppIndicator extension. Not on Linux: Fix Registry Issues Now (no registry).

### Improved
- **Motion** (as the Windows edition 0.9.50): pages glide up softly as you open them, with their first cards following one after another; pop-ups and menus open with a gentle zoom; buttons give a small press. Nothing moves while idle. The Animations switch (Settings > Appearance) or your desktop's own reduce-animation setting turns it all off.
- **Nothing jumps any more:** busy bars, spinners and Stop and Cancel buttons keep their space while hidden.
- **Mass Rename (Simple) and Duplicate Finder (Simple):** the choices are cards with a short line on what each does. Mass Rename's name box and Duplicate Finder's Change Folder… always stay in their cards and are grayed out until their choice is picked.
- **One size for big step buttons:** Drive Health's Scan for Drive Health and Deep Scan and USB Writer's Flash.
- **Every menu follows the color scheme** (as the Windows edition 0.9.48): the Cut, Copy and Paste menu of every text box, drop-down lists and the title bar now use the scheme's colors, hover highlight, separators and muted shortcut text.

## [0.8.28 Dev] - 2026-12-06

### Added
- **Archives is now an editor, as on Windows** (Ted, 2026-12-06): the same toolbar groups (File: New ISO, TAR, TAR.GZ or ZIP, Open…, Save, Save As; Edit: Add Files…, Add Folder…, New Folder, Rename (F2), Edit File, Delete; Extract: Extract…, Extract All…; Tools: Compress, Logs, Mount, Write to USB), an address bar with Up (Backspace), the format and a Bootable Image chip, a folders tree beside the files (Name, Size, Packed, Type, Modified, Status; Ctrl/Shift-click to pick several, double-click to open a folder or file), right-click Delete, Edit, Extract…, Open and Rename, and a status bar with the total, how much of a CD, DVD or Blu-ray it fills and what's picked. Nothing changes until you click Save; the new file is written beside the old one, checked, and only then put in its place. Saves ZIP, TAR, TAR.GZ and ISO (ISO needs xorriso or genisoimage); 7Z, RAR and the others open and extract. Every save is written to Logs/Archives. Not on Linux: Burn to Disc (Linux has no Disc Burner tool yet).
- **Integrity Check laid out like Windows:** a Check and Repair card with Check Everything (runs every check and saves a report in Reports/Integrity Check) and Open Reports, then one card per check with its result, what it found and when it last ran: Drive Error History (drive read and write errors in the system journal over 30 days), Drive Health (each drive's self-monitoring through udisks, no password; Open Drive Health), Package Database (dpkg --audit, rpm -qa or pacman -Dk; Repair runs dpkg --configure -a through the helper's new configure-packages job) and System Files (as before). Right-click menus on every table. Not on Linux: Drive File System (checked at start-up, never while in use) and Memory Test (memtest86+ is in the start-up menu).

## [0.8.27 Dev] - 2026-12-06

### Added
- **Same look and interaction as Windows** (Ted, 2026-12-06): Virtual Drives now has Mount an Image (Refresh, Mount Image…) and Mounted Images (Open Drive, Unmount, Unmount All) over a table you select rows in (Ctrl/Shift-click, drag), with Windows' columns (Drive, Image, Type, Size, Folder) and right-click Browse Image (opens it in Archives), Open Drive, Show Image in Folder and Unmount. Optimize Drives is now Defrag and TRIM, as on Windows: Refresh, Optimize Selected, Optimize All Drives, columns Drive, Type, File System, Size, Used, Action, Status, right-click Optimize Ticked Drives and Refresh, and the What Each Drive Gets card (Linux never defragments: its file systems keep files together themselves).
- **Drive Health right-click menu** (as the Windows edition 0.9.43): right-click a drive in Advanced for Save Report, Open Drive Log, Short Test, Extended Test and Deep Scan (Surface Test).
- **Archives** (Tools, Discs and Images, as the Windows edition's Archives and Discs): open (or drop) a ZIP, TAR (gz, bz2, xz), 7Z, RAR or ISO to see what's inside, Extract All beside it or Extract To a folder, and Create Archive from files (ZIP, TAR, TAR.GZ). Nothing is ever written outside the chosen folder (absolute paths, ".." and links are skipped) and files already there are kept unless Replace Files Already There is ticked. 7Z, RAR and ISO use bsdtar or 7z when installed. `kodiak-cleaner --archives [list|extract|create]`.
- **USB Writer** (Tools, Discs and Images), laid out and working like the Windows edition's (Ted: same look and interaction): Simple is three steps, Select Image, Select Target and Flash, with the way to write picked from the image (a hybrid Linux ISO or a drive image is flashed byte for byte and read back; Windows Setup and other ISOs become a Bootable USB). Drive Name card with names used before, Windows Setup Choices (Don't Require a Microsoft Account, Remove the TPM, Secure Boot and Memory Checks; Advanced adds a local account, privacy questions, BitLocker and extras, written as autounattend.xml). Advanced has Bootable USB, Clone Drive, Flash an Image and Save Drive as Image with Drive Properties (Device, Show Non-USB Drives, Boot Selection, Calculate Hash, Partition Scheme), Format Options, Before Writing (Factory Defaults…) and Status (Check the Drive Afterwards). Download Linux (10 distributions, the newest release from each project's own server, checked against its published SHA-256), From a Link, Use Image Open in Archives, Download Windows (Microsoft's page) and History (Export…, Remove Selected, Clear All, multi-row select, right-click Copy and Remove). Bootable USB is FAT32 with a Windows image over 4 GB split by wimlib-imagex (Windows uses NTFS plus a small start-up partition there). New helper jobs disk-boot, disk-save and disk-clone check every drive again; images are opened and saved with your own rights. Not on Linux: Multi-Boot USB, Windows To Go, Persistent Storage. `kodiak-cleaner --usbwriter [list|write]`.
- **Optimize Drives** (Tools, Drives, as the Windows edition): every mounted drive with its type and whether it takes TRIM; Optimize All (or the ticked ones) runs fstrim through the helper in one password prompt and says how much free space was passed on, and Optimize Every Week turns Linux's own fstrim.timer on or off. Hard drives with ext4, XFS or Btrfs show Not Needed (they don't need defragmenting). Nothing is deleted. `kodiak-cleaner --optimize [list|run|weekly-on|weekly-off]`.
- **Integrity Check** (Tools, Drives, as the Windows edition): checks every installed system file against what its package installed (dpkg --verify, rpm -Va or pacman -Qkk) and lists the missing or changed ones with their package. Repair reinstalls those packages through the helper in one password prompt, which puts the original files back. Settings files are listed only with Show Settings Files and never repaired; files the system was set up to leave out (dpkg path-exclude) aren't counted. `kodiak-cleaner --integrity [list|repair]`.
- **Virtual Drives** (Tools, Discs and Images, as the Windows edition): open an ISO or disk image (IMG, RAW, DMG, VHD, VHDX, QCOW2) as if it were a real disc or drive, read-only, through the desktop's own disk service (udisks, no password), and Unmount or Unmount All to close it. Drop an image on the page or use Open Image; right-click to open the drive or show the image. `kodiak-cleaner --virtualdrives [list|mount|unmount]`.

## [0.8.26 Dev] - 2026-12-06

### Added
- **Program Updates** (Tools, Repair and History, as Windows 0.9.42's Program Updates): the programs with a newer version from APT, DNF, Pacman or Zypper, Flatpak and Snap, with Update All, Update Selected and a right-click menu. Package updates go through the helper (new upgrade-packages: job, one password prompt); Flatpak and Snap use their own. Off until you turn it on, because those tools look versions up online (PRIVACY.md says so). `kodiak-cleaner --programupdates [list|update|update-all]`.
- **Right-Click Menu Cleanup** (Tools, Speed and Startup, as Windows 0.9.42): the entries programs and you add to the file manager's right-click menu: Files (Nautilus) scripts and extensions, Dolphin service menus, Nemo actions and scripts, Caja scripts and file-manager actions. Turn off your own (the file moves into Backups/Right-Click Menus, nothing is deleted) and turn them back on; Show Entries for Everyone lists the ones packages installed, which aren't changed. `kodiak-cleaner --rightclick [list|on|off]`.
- **Keep List** (Triggers > Keep List, as Windows 0.9.42): tick the autostart entries, services and timers of yours that should start with this computer; Keep Everything That's On adds what's on now, and Turn Off What's Not Kept turns the rest off in one click (never deleted: backed up and in Triggers History). Each turn-off is recorded with when and why. After 7 days (or 3, 14, 30, or never) a pop-up asks whether any should be turned back on, sooner when one turned itself back on; Ask Me Later waits a day. The desktop's own entries and system services are always kept.
- **Full Tune-Up** (Check My PC): one click, one question: turn off what isn't on your Keep List (only once it's set up), empty the Trash when Check My PC suggests it, and run the Cleaner with your ticks. Fix What It Can stays as the quick option.
- **Privacy Switches:** a new tool (Tools > Cleaning) with the desktop's own privacy settings in one list, as in the Windows edition: block apps from the camera, microphone and your location, stop remembering recent files and app usage, never send problem reports or usage statistics, keep web results out of search, hide notifications on the lock screen, and empty old Trash and temporary files. Tick to make the private choice, untick to put the default back, or Make Everything Private in one click. Your account only (GNOME settings), no password. `kodiak-cleaner --privacyswitches` from a terminal.
- **Tools That Are Due:** Check My PC (every 14 days) and Drive Health (every 30) keep their reports and history up to date when they run now and then, as in the Windows edition. When one hasn't run within its period, a pop-up says "Hey, these tools haven't run. To generate a report or complete successfully, they need to be run now." with Run Now, Remind Me Tomorrow and Change Reminders (right-click a row to run or open just that one). Settings > General > Tools That Are Due picks each tool's period (or Don't Watch), turns the reminder off, or lets them Run Them Automatically (off at first). Every run only reads.
- **One click for the usual job:** Drive Health, Drive Wiper, Duplicate Finder and Mass Rename have a Simple view with one main button and safe picks, and an Advanced view with every setting, starting from Simple's picks, as in the Windows edition. Settings > General > Open Tools In chooses Simple, Advanced or the way you left each tool.
- **Duplicate Finder Simple:** My Files, Every Drive (your home folder and the drives you've plugged in) or A Folder, then Find Duplicates; every copy but the likely original comes ticked, and Remove Extra Copies sends them to the Trash.
- **Drive Wiper Simple:** Wipe Free Space (one pass), or Erase a Drive to Give Away, with the erase and format picked for the drive's type and a line saying what will happen. Every warning and confirmation stays.
- **Mass Rename Simple:** Number Them, Name by Date Taken or Tidy the Names, with the preview before anything changes.
- **Check My PC: Fix What It Can** empties the Trash and runs the Cleaner, only where the checks suggest it, after one question.
- **Empty Folders: Find and Remove** searches, ticks every empty folder found and moves them to the Trash after one question.
- **Big Cleaning Safeguard:** Settings > Cleaning can stop a cleaning that's much bigger than it should be, as in the Windows edition. A cleaning is big when it would remove more than the size you pick (Off, or over 1 to 50 GB; 5 GB at first) or 3 times your usual cleaning and at least 500 MB more. Then it asks (with the five biggest items), backs every file up first in one ZIP in Backups/Big Cleanings (kept 7 days, also in the Undo Center), or doesn't clean and says why. Cleanings without a window can't ask, so Ask Me First stops them with a notification.
- **Compared With Usual:** after each cleaning the Cleaner says how it compares with your usual cleaning (the median of the last 10), such as "It freed 2.1 GB, 20.5x the usual 100 MB: much more than usual. Check what it removed."
- **Boot Timer:** how long the last start took, step by step (firmware, boot loader, kernel, early start and system services), which services held it up with a High, Medium or Low impact, and Recent Starts with whether starts are getting slower. systemd measures every start by itself, so no timed restart is needed and nothing needs an administrator.
- **Check My PC:** a new page that looks at free space, the last cleaning, startup programs, the Trash, how long since the last restart (and whether one is waiting) and battery health, worst first, with a button to the page that helps. Nothing is changed.
- **Clean Everything:** a new button on the Cleaner. It lists every item on this computer with the recommended ones ticked and the reason each other one is left out, keeps your ticks for next time, and cleans them after one question.
- **Cookies to Keep:** Settings > Cleaning can list sites you stay signed in to. Clearing a browser's cookies then removes every other site's cookies and keeps theirs (subdomains too).
- **Command line for every tool:** `kodiak-cleaner --KEY` for each tool page (Check My PC, Browser Extensions, Boot Timer, Disk Analyzer, Duplicate Finder, Empty Folders, Fonts, Hash Checker, Hosts File, Large Files, Mass Rename, Programs, Resource Watch, System Information, Task Manager, Triggers, Update History, Drive Wiper's free-space wipe), as in the Windows edition. On its own a command only lists or reports; changes are words you add, with the same backups and safety rules as the window, and `--json` prints JSON. `kodiak-cleaner --help-tools` lists them.
- **Drive Health:** how healthy each drive is in plain words (Good, Keep an Eye on It, Replace Soon or Replace Now), with the reasons and what to do, as in the Windows edition. Scan for Drive Health reads every drive's own health record without a password (through udisks); Read Everything (Advanced) reads all of it through smartctl. Deep Scan reads every sector of one drive to find places that can't be read; nothing is written. Each drive keeps a permanent, tamper-evident log, so the page shows Changes Since the Last Check, Bad Blocks, a Failure Forecast from the trend and a History. Simple shows one card per drive; Advanced adds the details, every self-monitoring value and the drive's self-tests (Short, Extended, Stop). Quick scans run by themselves every week (Every Day, Week or Month, or Off) with a notification only when a drive needs attention; the .deb can also start every drive's extended self-test every month or 3 months. From a terminal: `kodiak-cleaner --drive-health`, `--drive-health-deep DEVICE` and `--drive-self-test=short|long|stop DEVICE`, with `--report`, `--json` and exit code 5 when a drive should be replaced.
- **Fit to Screen:** a small button under the Tools list puts the window back at the size every tool was laid out for, or maximizes it on a screen too small for that.
- **Find a Tool:** a search box at the top of the sidebar (Ctrl+K). Type a few letters or what you want to do, such as "erase" or "slow start", and press Enter to open the first match.
- **Mass Rename:** rename many files at once by a pattern ({name}, {num}, {modified}, {created}, {taken}, {folder}, {ext}), with Find and Replace (plain or regular expression), letter case, extension and numbering rules, as in the Windows edition. Every new name is shown first with any problem, unticked files keep their names, files can swap names, and Undo Last Rename (also in the Undo Center) puts the old names back. Only your home folder and removable drives; hidden settings folders are left alone.
- **Low Space Alert:** a notification when a drive is almost full (Settings > General). Pick Off or Under 5, 10, 20 or 50 GB Free; it warns once until the drive has room again.
- **Battery health:** System Information shows the battery's health, capacity, charge cycles and charge on laptops.
- **Fonts:** every font on the computer, each shown in its own letters, with who it is for and its size. Fonts you added (in your own fonts folders) can go to the Trash, and the font list is refreshed after; fonts that came with Linux or your programs are only shown.
- **Hosts File:** the entries in /etc/hosts in a table. Add one (0.0.0.0 blocks a site), turn entries off and on, or remove them; every other line stays as it was. Saving asks for the administrator password once, and a copy of the old file is kept in Backups/Hosts File first (Restore Last Backup, also in the Undo Center). Linux's own localhost lines are shown but never changed.
- **Resource Watch:** which programs used the most processor time and memory over the last hour, 24 hours, 7 days or 30 days, so you can find what slows the computer down. It notes every 5 seconds while Kodiak Cleaner is open and Watch While Kodiak Cleaner Is Open is on (off until you turn it on), keeps one row per program per hour for 7 to 90 days, and Clear History starts it over. Nothing leaves the computer.
- **Task Manager:** the programs running now with their processor and memory use, updated every two seconds (Pause holds the list still), with the computer's totals at the top. End Task asks a program to close, Force End stops it at once, and the right-click menu lowers a program's priority, shows its file or copies its command line. Your own programs only; ones that keep the desktop running are never ended.
- **Update History:** every package APT, DNF or Pacman installed, updated or removed, newest first, with the old and new versions, read from their own logs (rotated ones too). Search it, show only one kind of change or a recent time, and Save as CSV. Read-only.
- **Text Size:** Settings > Appearance can make every word bigger or smaller, from 80% to 200%.
- **Undo Center:** a page in Settings (under Protect, as in the Windows edition) with every way to put back what Kodiak Cleaner changed (Trash, Triggers History, Programs History, Hosts File and Mass Rename backups, settings backups and Duplicate Finder's moved files), with how many backups each holds.

### Changed
- **Open Tools In** is now Last Used or Recommended (Simple); an older Advanced choice reads as Last Used. Each Simple/Advanced switch says "Recommended: Simple" and the view used last time, as on Windows.
- **Drive Wiper:** Entire Drive now looks dangerous on purpose. Its steps sit inside a red frame with black-and-yellow stripes and a red X warning, and the button says Wipe Entire Drive.
- **Strong Danger Warnings:** a new switch in Settings > Appearance > Danger Warnings (off unless you turn it on). Clean Everything turns red, and while Advanced Cleaning is open the lists get a red frame and a striped warning.
- **Sidebar:** tools now sit under headings by job (Cleaning, Discs and Images, Drives, Files and Space, Repair and History, Speed and Startup), as in the Windows edition. Settings > General > Sidebar > Group the Tools turns the headings off. System Information moved down beside Settings and About.
- **Settings > Tools:** a new page to choose which tools show in the sidebar. Right-click a tool and pick Hide from Sidebar to hide it; Show Every Tool brings them all back.
- **Search boxes:** every search box now has an X to clear it, and Escape clears it too.

## [0.8.25 Dev] - 2026-12-03

### Added
- **A log of every cleaning action:** `--clean-now`, scheduled cleanings and Clean When You Sign In now write each item and its result, with the time, to their own run log in `~/.local/share/kodiak-cleaner/Logs/Runs` (the newest 100 are kept), and print the same lines in the terminal they were started from, with a small moving progress bar on the last line (the item it's on, how far along it is and how long it's been going). `--silent` keeps the terminal quiet (the log is still written), and `--log=FILE` writes a copy where you choose. Keep an Activity Log turns the run logs off.
- **Ask what it's doing:** `kodiak-cleaner --status` says what a running cleaning is doing right now (the item it's on, how far along it is, when it started and where its log is), or the last run's result when nothing is running. `--status --follow` prints the cleaning's log live until it ends.

## [0.8.24 Dev] - 2026-11-28

### Added
- **Type to find in every table:** click a table and start typing a name to jump straight to it, like a file manager. Letters typed quickly make a word, and pressing the same letter again steps through every row starting with it. Nothing is filtered or hidden, and screen readers read out the row it lands on. Space on its own still ticks the highlighted rows.

## [0.8.23 Dev] - 2026-10-26

### Changed
- **Settings > Appearance:** each Color Scheme tile is now filled with a soft gradient of its three main colors, with the name and description on a frosted panel so they stay easy to read.
- Every color scheme now uses Fredoka, the Kodiak Cleaner font, for all text, in its real Regular and SemiBold weights, so nothing looks bolder in one scheme than another and switching schemes no longer changes text sizes.

## [0.8.22 Dev] - 2026-10-26

### Changed
- **Settings > Appearance:** each Color Scheme now shows a strip of its three main colors, so you can see what it looks like before you pick it. The schemes sit two to a line.
- **Why These Colors:** now a numbered list (1. Honey, 2. Classic, 3. Glacier, 4. Lagoon), and Classic is described as my thank-you to supporters.

## [0.8.21 Dev] - 2026-10-26

### Changed
- **Terms of Use:** supporting on Ko-fi can be one time or monthly, with a link to the new Refund Policy at kodiakcleaner.app/refunds/; the supporter extras now list the Lagoon theme too; a new Governing Law section (Illinois, USA). Effective October 26, 2026.

## [0.8.20 Dev] - 2026-10-24

### Supporting Kodiak Cleaner
- Friendlier wording, with no more talk of donations: the startup pop-up is now called Support Kodiak Cleaner, its button and the every-10th-start banner's button say Support on Ko-fi, and the banner reads "Kodiak Cleaner is free. If it helps you, you can support it on Ko-fi."
- Settings > General > Ask Me to Donate at Startup is now Remind Me to Support Kodiak Cleaner at Startup. It works just as before.

## [0.8.19 Dev] - 2026-10-24

### Drive Wiper
- New Entire Drive mode beside Free Space Only, like the Windows edition: tick whole drives to erase before you give them away. Each drive shows its type (Hard Drive, SSD, NVMe SSD or Flash Drive), size, mount points, the method it will get and its status. Drives that hold Linux (/, /boot, /boot/efi, /home, /usr, /var), swap, your home folder or Kodiak Cleaner, or that are part of LVM, RAID or an open encrypted drive, can't be ticked, and say why.
- Wipe Type: Quick removes the partition tables and boot sectors only; Thorough writes zeros over hard drives and flash drives; Secure uses your choice of 1 Pass (Zeros), DoD 3 Passes, DoD 7 Passes or 30 Passes, and Verify the Last Pass reads every byte back. SSD and NVMe drives get their own firmware erase on Thorough and Secure (nvme-cli's crypto or block erase; a secure discard on other SSDs); a drive that offers none is overwritten with random data instead, and Kodiak Cleaner says so.
- After Wiping: Leave It Uninitialized Like a New Drive, or one partition (GPT or MBR) formatted exFAT, FAT32, NTFS or ext4 (only the ones whose tools are installed) with the name you choose. Ticking a drive picks the recommended format for its type, shown above the choices with why, and marked Recommended: flash drives MBR with FAT32 (32 GB or smaller) or exFAT, other USB drives GPT with exFAT, SSDs and internal hard drives GPT with ext4. Change it and Use Recommended puts it back. The choices stay visible but grayed out while the drive is to be left uninitialized. MBR stops at 2 TB and FAT32 at 32 GB.
- Three checks before anything is erased: a summary, then each drive's name typed in, then ERASE. One administrator password for the whole batch, and every drive is checked again as administrator right before it's erased (still the same drive, still allowed).
- Progress shows the pass, the percentage, time elapsed and time left. Stop works, and a stopped drive still has its partition data removed. If setting the drive up afterwards fails, the reason is shown, and a drive that won't take GPT is set up as MBR. Each erase is noted in the activity log.
- Free Space Only's Cancel is now Stop, like the Windows edition.

## [0.8.18 Dev] - 2026-10-24

### Accessibility
- Screen readers now name buttons that show an icon with their label, the Select All box, each row's tick box ("Select <name>"), and the search boxes and drop-downs on the Cleaner, Browser Extensions, Programs, Triggers and Scheduled Cleaning pages.

## [0.8.17 Dev] - 2026-10-24

### Sidebar
- Reset Tools Order also puts Favorites back to Cleaner, Triggers, Programs and Scheduled Cleaning (after asking first); any other tools you pinned go back to Tools. It's now a small centered button with a sort icon.

### Duplicate Finder
- Check All is now called Keep Original.
- The likely original (the copy Keep Original keeps) is listed first in each set.

## [0.8.16 Dev] - 2026-10-24

### All Lists
- Drag to select: hold the mouse button anywhere on a list and drag to highlight every row you pass. An outline in your accent color follows the mouse the whole time, and dragging past the top or bottom keeps scrolling. Ctrl-click and Shift-click highlight several rows too.
- Drag over tick boxes: press a tick box and drag across the others, and every box you pass gets the same tick. Space ticks or unticks every highlighted row at once.
- Right-click menus and buttons act on every highlighted row when nothing is ticked (for example Large Files' Move to Trash, Triggers' Turn Off, and Restore in Triggers History).
- Every list says what it shows while it's empty.
- Ticking is instant on long lists: Select All, Clear, Check All and Keep Newest or Oldest no longer freeze Duplicate Finder, Large Files or Empty Folders with thousands of rows (Select All on 15,000 rows went from about two minutes to a tenth of a second). The ticked count and size update as a running total.

### Everywhere
- Ctrl+F jumps to the search box on any page that has one.
- Draggable dividers: where a page has two areas side by side or one above the other, the grip between them can be dragged to give either more room. It's between the Cleaner's items and results, Disk Analyzer's folders and largest files, the Triggers and Programs lists and their details, Duplicate Finder's options and results, Hash Checker's hashes and files, and the Settings list and its pages. The grip turns your accent color under the mouse, Kodiak Cleaner remembers where you left it, a double-click puts it back, and Reset All Settings puts them all back.
- Hover details now use your color scheme, so their text is always readable.

### Sidebar
- The Cleaning heading is now Favorites, which stays put while the tools scroll. Pin any page to Favorites by right-clicking it or dragging it there, and drag or right-click to reorder or unpin. Reset Tools Order under the tools puts everything back A to Z.
- Settings > General > Sidebar: Favorites Order (Default Order or A to Z) and Restore Default Order (Cleaner, Triggers, Programs and Scheduled Cleaning back at the top).

### Settings
- Sort By at the top of the Settings list: Default (General first) or A to Z.
- Appearance: Why These Colors, Ted's reasons for Honey, Classic, Glacier and Lagoon, under the color schemes. The scheme tiles now wrap in a narrow window instead of pushing the page sideways.

### Tools
- New Hash Checker: add or drop files (or folders) to see their MD5, SHA-1, SHA-256, SHA-384 and SHA-512, worked out in one read. Paste hashes from a download page or load a checksum file (.sha256, .md5, SHA256SUMS and others): every file shows Verified, Doesn't Match or Not in the List, and a loaded list adds the files it names. Find a file by name or any part of a hash, copy any hash, open a file's details (double-click, or straight away when you drop one file), Create Hash File saves name.sha256 beside a file, and Save Checksum File writes a list sha256sum can check.

### Duplicate Finder
- New Check All button: ticks every copy except one in each set, keeping the copy without "Copy" or (1) in its name, outside Downloads, and the oldest. Nothing is removed until you click Remove Selected.
- Remove To: send removed copies to the Trash or move them to a folder you choose. Each move gets its own dated folder, sorted by the files' old folders, with Duplicate Report.csv listing the copy that stayed and where each duplicate was.
- Restore puts any moved duplicate back where it was.
- Clearer layout: Summary, Actions and Results each have their own place.

## [0.8.15 Dev] - 2026-10-23

### Interface
- The Cleaner's and Drive Wiper's progress bars now show how long the work has run (1:05 elapsed) and, once there's enough progress to tell, about how long is left (about 3 min left, less than a minute left), like the Windows edition.

## [0.8.14 Dev] - 2026-10-23

### Supporter
- Remove Code now asks first ("Remove Supporter Code?"), like the Windows edition. You can enter the code again at any time.

## [0.8.13 Dev] - 2026-10-23

### Supporter
- The Support on Ko-fi buttons now open the Kodiak Cleaner supporter item in Ted's Ko-fi Shop, so your supporter code comes for Kodiak Cleaner.

## [0.8.12 Dev] - 2026-10-23

### Supporter
- The Support card and the Terms of Use now say that one supporter code covers up to 10 of your computers.

## [0.8.11 Dev] - 2026-10-23

### Supporter
- The Support Kodiak Cleaner card now says that a one-time $10 or more unlocks the Supporter color schemes.

## [0.8.10 Dev] - 2026-10-23

### Supporter
- Supporter codes are now checked with Ted's own key, so real codes from Ko-fi work.

## [0.8.9 Dev] - 2026-10-22

### Appearance
- New Lagoon color scheme for Supporters: deep blue and clear water, in light and dark, next to Honey, Classic and Glacier in Settings > Appearance.

## [0.8.8 Dev] - 2026-10-11

### Donation Reminder
- The reminder now also shows after What's New closes, instead of being skipped on the first start after an update. Each start still counts once, starting at 1 on the very first start (new tests check this).

## [0.8.7 Dev] - 2026-10-10

### Settings
- Every Settings page now lists its cards A to Z, and the settings in each card A to Z. Reset stays the last card on General. Each switch keeps its own label and does what it did before.
- General: Settings Backup, Startup, Your Files, then Reset. Startup starts with Ask Me to Donate at Startup; Your Files lists Activity Log, Backups and History, Keep an Activity Log, then Settings.
- Cleaning: Administrator Items now comes before Before Cleaning, and Clean When You Sign In moved up to second.
- Triggers: Changes and Backups now comes before What to Show.
- Appearance: Accent Color, Color Scheme, Light or Dark, then Motion.
- Supporter: Support Kodiak Cleaner now comes before Supporter Code.

### Triggers
- Hover over an entry to see everything about it: its name, type, status, who it runs for, description, the full command, the program it starts, the service unit, the file it lives in, its notes, a warning for entries that are part of your system, and whether Kodiak Cleaner can change it. Details that are empty are left out.

### Programs
- Hover over a program to see everything about it: name, description, version, publisher (Snaps), where it came from (system package and package manager, Flatpak and its remote, or Snap), when it was installed or last updated, size, where it lives, its menu entry, package name, app ID, the command that removes it, and any note. Details Kodiak Cleaner doesn't know are left out.

## [0.8.6 Dev] - 2026-10-10

### Donations
- Reset All Settings now starts the donation reminder's count again, so the reminder is back on and can be turned off after 10 more starts. Supporters keep their code and still never see it.
- On a start with the Beta Software notice, the donation pop-up now waits until the notice is closed instead of being skipped.

## [0.8.5 Dev] - 2026-10-10

### Donations
- A Help Keep Kodiak Cleaner Free pop-up at startup asks you to consider a donation on Ko-fi. Donate on Ko-fi opens Ko-fi in your browser; Not Now, the window's close button or Esc closes it. It never opens on top of What's New or the Beta Software notice.
- Don't Show This Again at Startup in the pop-up, and Ask Me to Donate at Startup in Settings > General, turn the reminder off. Both stay greyed out until Kodiak Cleaner has started 10 times, and say how many starts are left.
- On every 10th start a slim banner above the page asks for a donation, with Donate on Ko-fi and Dismiss.
- Supporters see neither: the reminder turns off as soon as a supporter code is entered.
- Only starts that open the window count; Clean Now and scheduled cleanings don't. Reset All Settings keeps the count (changed in 0.8.6).

## [0.8.4 Dev] - 2026-10-10

### Contact & Feedback
- Contact & Feedback now opens the contact form on kodiakcleaner.app in your browser instead of an email. Send Feedback, Report a Bug, Request a Feature and Security each pick the matching topic and fill in your Kodiak Cleaner version; nothing is sent until you press Send there. Copy Details copies the details for a bug report to paste into the form.

### Documents
- The Privacy Policy, Terms of Use, ReadMe and Security notes point to the contact form instead of an email address.

## [0.8.3 Dev] - 2026-10-09

### Cleaner
- Old Kernels now orders kernel versions by number, so backported kernels such as 6.12.12+bpo are no longer mistaken for older than 6.12.9+bpo (the newest kernel could have been removed), and a mix of kernel names no longer stops the scan.
- Old Log Files removes only rotated log files again: it no longer deletes empty log folders that programs such as nginx need, or links inside /var/log. Administrator cleanups now remove each file through the folder it was found in, so a folder swapped for a link mid-clean can't redirect a delete.
- A home folder reached through a link (for example /home on another drive) is now cleaned; before, nothing in it was found.
- A link where a Cleaner item points (for example ~/.cache/pip pointing at another folder) now stays in place, like the folders themselves.
- Files are checked again just before they go: one used again since the scan (with Keep Recent Temporary Files on), or no longer a plain file, stays.
- Temporary Files is skipped when Kodiak Cleaner runs as administrator, since every file in /tmp would count as its own, including those of running services.

### Triggers
- Removing a cron job no longer rewrites your crontab when it couldn't be read, or when the job is already gone; you see why instead.
- Service names starting with "-" are refused, and systemctl is told where its options end.

### Scheduled Cleaning
- Clean When You Sign In now works when Kodiak Cleaner's path holds a dollar sign, a double quote or a backtick (the autostart entry is quoted as the desktop file standard asks).

### Settings
- A damaged settings file that isn't UTF-8 no longer stops Kodiak Cleaner from starting; it starts with the default settings.

## [0.8.2 Dev] - 2026-10-06

### Programs
- New Programs page: a searchable list of the apps installed on this computer (system packages, Flatpak, Snap and your own menu entries) with icons, versions and sizes. Tick several and Uninstall removes them, asking for the administrator password only once. Parts of the system and desktop, and anything else that would be removed along with them, are protected.
- After an uninstall, Kodiak Cleaner offers the program's leftover folders in your home folder, matched only by their exact name. Nothing is ticked for you, and ticked folders go to the Trash.
- Programs History records everything uninstalled and can reinstall it, or restore one of your own menu entries. Repair reinstalls a program's system package to put back missing or damaged files.

### Scheduled Cleaning
- New Scheduled Cleaning page: named cleanings that run on chosen weekdays or a day of the month through systemd user timers, even when Kodiak Cleaner is closed. A cleaning missed while the computer was off runs at the next chance, and the timers remove themselves if Kodiak Cleaner is uninstalled. Administrator and Advanced Cleaning items never run on a schedule.
- Clean When You Sign In (Settings > Cleaning) cleans your ticked Cleaner items a minute after you sign in.
- A Clean Now action on Kodiak Cleaner's launcher (right-click it in your app menu or dock) cleans your ticked items without opening a window.

### Tools
- A new Tools section in the sidebar, A to Z.
- Browser Extensions: lists the extensions in Brave, Chrome, Chromium, Edge, Firefox, Floorp, Helium, LibreWolf, Mullvad Browser, Opera and Vivaldi (including Snap and Flatpak copies), with icons, versions and on or off state, so you can spot ones you don't recognize. Read-only.
- Disk Analyzer: see which folders and files take the most space, look inside any folder, and move big files to the Trash.
- Drive Wiper: overwrites the free space on your home drive or another drive you can write to (1, 3 or 7 passes), with a progress bar and Cancel, and warns that TRIM is the better tool on SSDs and btrfs or ZFS.
- Duplicate Finder and Large Files: find identical copies or very big files and move the ones you pick to the Trash. One copy of each file always stays.
- Empty Folders: find folders left behind with nothing in them and move them to the Trash. Your own folders, such as Documents, and hidden folders are never offered.
- System Information: distribution, kernel, desktop, processor, memory, graphics, drives and up time on one page, with Copy to Clipboard.

### Backups and Logs
- New activity log: one plain-text file per month in ~/.local/share/kodiak-cleaner/Logs noting cleanings, trigger and program changes, backups and errors. It stays on this computer, keeps the last 12 months, and can be turned off under Settings > General > Keep an Activity Log.
- Settings > General has Back Up Settings and Restore Settings, and shows where your backups and the activity log are, with Open Folder.

## [0.8.1 Dev] - 2026-10-05

### Appearance
- Honey, Classic and Glacier now use the exact colors from Ted's updated build standard, and every color scheme passes the WCAG 2.2 AA contrast check in light and dark, with its own accent and with every accent color. The keyboard focus ring has its own color in each scheme.
- Classic is now a Supporter theme, like Glacier. Honey stays free for everyone, and a copy without a supporter code that had Classic chosen shows Honey.
- Color Scheme tiles read "Warm cream and gold", "Crisp white and blue" and "Calm blue-grey", and locked tiles show a "Supporter Theme" chip.
- Accent colors are Blue, Teal, Green, Purple, Pink, Orange and Slate (Graphite is now Slate), after the color scheme's own accent. They stay free for everyone. Each one is shifted lighter or darker per scheme and mode so text and buttons stay readable, and the swatch shows the shade you'll get.
- The color scheme's own accent is always the first swatch. Classic's own accent is blue, so Classic has no second Blue swatch; its first swatch is named "Theme Accent (Blue)".
- The Accent Color card now sits right under Color Scheme. Swatches are round with a thin border so they show on any card, and the chosen one has a ring and a checkmark.
- Text boxes use the scheme's control border color, so their edges are easier to see.

### Packages
- The downloads are now named KodiakCleaner-Dev-AppImage.zip (with KodiakCleaner-Dev-x86_64.AppImage inside) and KodiakCleaner-Dev-Deb.zip (with KodiakCleaner-Dev-amd64.deb inside), the same names every release, so a download link always gets the newest build.
- Both ZIPs have a Docs folder with Changelog.txt, Download.url, Homepage.url, License.txt, Privacy.txt, ReadMe.txt and TermsOfUse.txt, all plain text. The .deb installs the same folder in /usr/lib/kodiak-cleaner/Docs, and the AppImage carries it too. They replace CHANGELOG.md, README.md, LICENSE, PRIVACY.md, HOMEPAGE.txt, DOWNLOAD.txt and INSTALL.txt.
- ReadMe.txt explains what Kodiak Cleaner needs, installing, updating without losing settings or history, uninstalling and privacy in plain words.
- Download.url downloads the newest Dev build straight from GitHub.

## [0.8.0 Dev] - 2026-10-05

### Added
- **Cleaner:** system junk (thumbnails, Trash, your own temporary files, recent files list, shell history), journal logs, crash reports and core dumps; APT, DNF, Pacman and Zypper package caches; unused Flatpak runtimes and app caches; old Snap revisions and the Snap download cache; browser cache, cookies, history and sessions for Brave, Chromium, Firefox, Floorp, Google Chrome, Helium, LibreWolf, Microsoft Edge, Mullvad Browser, Opera, Thunderbird (cache) and Vivaldi; Discord, Go, npm, pip, Slack, Spotify, Visual Studio Code and Yarn caches.
- **Advanced Cleaning:** old kernels, unused packages, old log files and the entire cache folder, hidden behind a warning, never ticked for you, each with a caution.
- **Administrator items:** one password prompt per clean, through your desktop's own polkit prompt and a helper that only runs a fixed list of jobs.
- **Triggers:** one list of autostart entries, systemd services, timers, sockets and path units (yours and the system's), cron jobs, shell and login startup files, and device rules that run programs. Notes flag missing programs, temporary or hidden folders, recent changes, code downloaded and run, and jobs that run at every start.
- **Triggers changes:** turn entries on or off, remove your own, add an autostart entry, and restore anything from Triggers History. Every change is backed up first.
- **Look and feel:** Honey (default), Classic and Glacier color schemes, light or dark or match device, accent colors and an Animations switch.
- **Settings, About, Contact & Feedback, Changelog, Privacy Policy and Terms of Use** pages, a Beta Software notice and What's New after updates.
- **Supporter:** offline supporter codes (the same codes as the Windows edition) unlock Glacier and the badge.
- **Packages:** an AppImage and a .deb, each delivered inside a ZIP.
