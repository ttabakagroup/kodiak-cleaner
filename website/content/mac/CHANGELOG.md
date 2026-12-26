# Kodiak Cleaner for Mac Changelog

## [0.8.51 Dev] - 2026-12-26

### Changed
- Every tool now has one job, as Windows: where two tools did the same thing, one hands off to the other.
- Tools That Are Due no longer watches Drive Health while Drive Health has its own scan schedule on. Its row says so, with a link to Drive Health.
- The new startup program pop-up no longer asks about programs Startup Guard already keeps off. Its switch is now also in Triggers > Choose What Starts.
- The Troubleshooter and Crash and Wake History share one Look Back choice (1, 7, 30 or 90 days) and one Reports folder. Crash and Wake has a Find the Cause in the Troubleshooter link.
- Settings > Advanced > Background Work lists Everything on a Timer: what runs by itself, whether it's on, and where to change it.
- Kodiak Cleaner's own Safe Mode is now called Safe Start. Programs History is now called Changes Made Here.

## [0.8.50 Dev] - 2026-12-25

### Changed
- Updates that download and install inside Kodiak Cleaner are now a Supporter perk, as Windows. Every copy still checks for free and says when a new version is out; without a Supporter code, Install Update becomes Open Download Page. Settings > Updates says so, with a Supporter Perk chip and Become a Supporter.
- Supporting Kodiak Cleaner on Ko-fi is now $20, as Windows. Codes you already have keep working.

## [0.8.49 Dev] - 2026-12-25

### New
- A shorter sidebar, as Windows: the tools most people use now and then sit under More Tools, folded until you open it. Settings > Sidebar > Keep Less-Used Tools Under More Tools turns it off.
- Check My Mac shows Your Results So Far, as Windows: the space every cleaning has freed, how many programs start at login now against your first check, and the last start against the first one Boot Timer saw.
- Everything That Starts, as Windows: Startup and Triggers share a switcher at the top.
- Troubleshooter's Look Closer line under Scan Now opens Crash and Wake History, Integrity Check and Network Repair, and Disk Analyzer has Find Large Files Here.
- Settings > Advanced > Background Work: Pause All Background Work sets every launch agent of Kodiak Cleaner's aside at once, and turning it off puts them back.

### Changed
- Task Manager is now Running Programs, as Windows.
- Untick All everywhere, and links and tick boxes have a larger click area.
- Drive Wiper checks again as administrator that it's the same whole drive before erasing, and Stop ends a pass right away.

### Fixed
- Shredder refuses files with more than one link, and USB Writer checks the drive can be wiped again before writing.

## [0.8.48 Dev] - 2026-12-23

### New
- Troubleshooter's Scan Now shows how far it has got, as Windows: a ring around the button fills as it reads each log, with the percentage on the button, and the magnifier circles gently while it looks (only while scanning, and not with Animations turned off).
- Troubleshooter's events and likely causes each have Dismiss, as Windows: Hide for Now hides one you've fixed or already know about until it happens again, and Never Show Again hides a long-standing issue for good. Advanced lists what you dismissed, with Show Again and Show All Again.
- Check My Mac, Crash and Wake History, Drive Health, Large Files, Empty Folders and Duplicate Finder are laid out like the Troubleshooter, as Windows: the question, a short answer and the big glass Scan Now (Check Now) in the middle, and the results below only after a scan. Large Files' At Least and Show Up To, Check My Mac's Fix What It Can and Open Reports, and Crash and Wake History's Open Reports are in Advanced.
- The ring around Scan Now fills as the scan goes, with the percentage on the button, on Crash and Wake History, Large Files and a Drive Health Deep Scan.
- Check My Mac and Program Updates no longer check when the page opens, as Windows: they wait for their button.
- Troubleshooter is simpler, as Windows: one centered column (what's happening, a short answer, then a big Scan Now with a larger magnifier), nothing below it until it has run, and Simple shows one list of what happened. The tabs, Open Reports and the settings are in Advanced.
- Opening a tool no longer starts its scan, as Windows: Drive Health and Crash and Wake History wait for their button (Troubleshooter already did).
- Troubleshooter's Scan Now button is glass, as Windows: a lighter top, a soft sheen and a gradient outline, worked out from each theme's own red.
- Troubleshooter's Power and Sleep (was Won't Sleep) covers every power problem, as Windows: losing power, the power button held, the battery running out or running low, overheating, a power adapter or battery fault, a freeze and restart, going off while asleep, and not going to sleep by itself. The power button, battery and heat causes come from the Mac's shutdown cause, which Intel Macs record; Apple silicon Macs often don't, so there it shows as a sudden power-off.
- Troubleshooter (Tools, Repair), as the Windows edition 0.9.80 and Linux 0.8.55: pick what's happening (All, Power and Sleep, Network Drops, Crashes or Restarts) and press Scan Now. It reads macOS's own records (the power log of each sleep with why and each wake, dark wakes, crash reports, graphics restarts, Sleep Wake Failure reports, why the Mac last shut down, network link drops) and the sleep timers, then says whether the trouble is most likely sleep and power, the network, the graphics or the hardware, with the entries behind each cause and what to try. Network drops as the Mac sleeps, wakes or starts are normal and aren't counted.
- Does It Really Sleep? answers whether the Mac goes to sleep by itself after being left alone: how often, when it last did and for how long, its sleep and display timers, Power Nap, and what keeps it awake right now.
- What Happened lists each event with a red mark (serious: kernel panics, sudden shutdowns, not waking from sleep) or a yellow one (warnings: graphics restarts, network drops while in use, crashed programs, waking right after sleeping), when it happened, what it means in plain words and its likely causes.
- Scan Now is a large red round button in the middle of the page, under the short answer, with the results below it.
- Simple and Advanced: Simple shows what happened and the likely causes; Advanced adds what to try, the log entries behind each event, the Timeline and the settings.
- Advanced settings: Watch from Now, Look Back 1, 7 or 30 days, Show Routine Entries and Copy Results. Every Scan Now saves a report (Open Reports). `KodiakCleaner --troubleshoot` does the same from Terminal.

## [0.8.47 Dev] - 2026-12-22

### Changed
- The filled main button sits last on the right, as on Windows 0.9.80: Check My Mac (Full Tune-Up), Crash and Wake History, Integrity Check, Empty Folders (Find and Remove), Mass Rename, Move to a New PC, Network Repair, Privacy Switches, Program Updates, Right-Click Menu (Turn Off) and Choose What Starts (Turn Off the Rest). What each page found sits on the left.
- Times under a second read "under a second" instead of 0:00 ("Took under a second, about your usual").
- Accessibility: text stays readable on selected rows and filled buttons in every scheme, accent and Night Light; VoiceOver reads status lines and notices when they appear, and rows you click work with VoiceOver's actions.

## [0.8.46 Dev] - 2026-12-22

### Changed
- Settings is laid out like the Windows edition 0.9.79: General, Cleaning, Tools, Triggers, Updates and Advanced, then Personalize (Appearance, Supporter), Protect (Backups, Guards and Lock, Undo Center) and Help. Backups holds Backups, Logs and Reports and Your Settings; the new Advanced page holds Safe Mode and Reset to Default.
- Guards & Lock and Contact & Feedback are now Guards and Lock and Contact and Feedback, like every tool name.
- Triggers: Choose What Starts, the filled main button, sits last on the right, as on every page.
- Hosts File: opening backups is Open Backups, as everywhere else.
- Wording matches the Windows edition: small words in names stay lowercase, American spelling throughout (license, recognize, gray), and counts read "1 file" or "2 files".

## [0.8.45 Dev] - 2026-12-20

### New
- About > Report a Problem, right under Check for Updates: Send Error Report (shows every word first and sends it to Ted only when you press Send), Save as ZIP and Send Feedback, as the Windows edition 0.9.78.
- Safe Mode (Settings > Application), as the Windows edition 0.9.78: Restart in Safe Mode starts Kodiak Cleaner once with the settings that draw effects or run in the background paused (Window Style, Animations, Night Light, Text Size, window snapping, Ready Tools, Game Mode, Guard My Choices, new startup program pop-ups and Resource Watch), so you can find what makes it close unexpectedly. Your settings are kept: a bar at the top says why it's in Safe Mode, Paused Settings lists each one with the ones changed just before the problem first and Keep It Off, and Restart Normally brings the rest back. Start in Safe Mode makes every start a Safe Mode start, and Turn On Safe Mode After Crashes (on) starts in Safe Mode by itself after two starts in a row that closed unexpectedly. After an unexpected close, the pop-up offers Restart in Safe Mode too. From Terminal: --safe-mode.
- Accent Color: any color you like, as the Windows edition 0.9.78. The + after the swatches opens Add a Color with Hue, Strength and Brightness sliders (or type a Color Code) and a live preview; your color becomes a swatch of its own (up to 8, right-click one to remove it). Where a color would make text or buttons hard to read in a scheme, it's made a little darker or lighter there.
- Liquid Glass Accent (Settings > Appearance > Accent Color), as the Windows edition 0.9.78: one switch turns buttons, switches, chips and card edges into clear, pearly glass tinted with your accent color, any color at all, with a lighter top and an edge that catches the light. Labels stay easy to read on it.
- Guard My Choices (Settings > Guards & Lock), as the Windows edition 0.9.78: the Startup Guard idea for your other choices. Privacy Guard turns a privacy switch you turned on back on when macOS or an update turns it off; Hosts File Guard tells you when another program changes the hosts file and offers Keep the Change or Put It Back; Browser Guard tells you when a browser gets a new extension, home page, start page or search engine. One switch for all of them, one for each guard, Check Now and Open Reports. They look a minute after Kodiak Cleaner starts and every 10 minutes while it's open or in the menu bar.
- Kodiak Lock (Settings > Guards & Lock): Lock Risky Tools asks for a PIN or password, or Touch ID, before Drive Wiper, File Shredder, Programs and Settings open (Privacy Switches and Startup can be ticked too). Lock Again After, Lock Now, Change PIN and Unlock With Touch ID. Only a salted hash is kept. From the command line a locked tool can only list.
- New startup programs (as Windows): when a launch agent is new since the last look, a pop-up lists it with Allow, Allow This Publisher, Turn Off or Delete. Settings > General > Tell Me About New Startup Programs turns it off.
- Allowed publishers: Allow This Publisher lets everything signed by the same developer start without asking. The publisher is read from the app's checked code signature. Choose What Starts has a Publisher column, Allow This Publisher on the right-click menu and Advanced > Allowed Publishers.
- Kodiak apps are always allowed: they never pop up as new startup programs and Turn Off the Rest leaves them alone.
- Error reports (as Windows): when something goes wrong inside Kodiak Cleaner or one of its tools, it's saved on your Mac with a report you can send in one click: Send Error Report (you see every word first), Copy Error Report or Save as ZIP, ready to attach to an email or the Contact Us form. If Kodiak Cleaner ever quits unexpectedly, the next start finds macOS's crash report and offers the same. Settings > Contact & Feedback > Error Reports lists every error, with Save Error Report as ZIP. A report holds only what's needed to fix the error (when, which tool, the error, where in the code and the last few pages opened); your files, folder names, user name, computer name, email and network addresses are removed. Nothing is ever sent on its own.
- Window Style (Settings > Appearance), as the Windows edition 0.9.78: Solid (as before), Gradient with soft accent tints, and with a Supporter code, Glass, Gradient Glass and Liquid Glass, which let your desktop show softly through macOS's frosted material, title bar included. Liquid Glass adds rounder corners, bright edges and a soft light on the card under the pointer. Glass Backdrop picks Mica (soft) or Acrylic (more see-through). Text stays easy to read in every style; with Reduce Transparency on, the glass styles fall back.
- Choose What Starts replaces the Keep List, as the Windows edition 0.9.78: tick Allowed for every launch agent of yours that should start with this Mac; Turn Off the Rest turns off everything else that's on, and Allow Everything That's On ticks Allowed for all of it. Open it from Startup or Triggers.
- Startup Guard keeps off a program that keeps coming back. Once a program turns itself back on after being turned off or removed, its Startup Guard tick asks whether to keep it from starting again: every place it starts from is turned off now, and Startup Guard, a launch agent that runs when you log in and again three minutes later, turns it off again wherever it put itself back. Tick it in Choose What Starts or use an entry's menu on Startup or Triggers; untick it to undo. Hover a row to see every place it starts from.
- Settings > Appearance > Light or Dark is now Light, Medium or Dark, as the Windows edition 0.9.78, with Medium in between: softer mid-tone colors and light text (warm brown in Honey, slate blue in Lagoon), for when Light feels too bright and Dark too dark. It works with every color scheme and accent color.
- Night Light (Settings > Appearance), as the Windows edition 0.9.78: a blue-light filter that warms every color in Kodiak Cleaner over Light, Medium or Dark, keeping your color scheme and accent color, with text as readable as before. Choose Gentle, Warm or Warmest, and turn on Only at Night to have it come on by itself from 9 PM to 7 AM, or the hours you pick.
- The title bar stands apart from the page in every mode: a shade darker than the page (a shade lighter on a very dark page), with a line under it.
- Your Own Folders (Settings > Cleaning), as the Windows edition 0.9.78: Also Clean adds a folder in your home folder to the Cleaner as its own item, ticked, that empties it (or only the files matching a pattern such as *.log); Never Clean lists folders no Cleaner item ever deletes anything in.
- Use Defaults at the bottom of the Settings list puts every setting back to its default without deleting anything: backups, reports, logs, your supporter code, history and Your Own Folders stay.
- Keep Backups For (Settings > Application): Forever, 30 Days, 90 Days or 1 Year. Older backups are deleted at start; the newest of each kind always stays.
- Where They're Kept can move Kodiak Cleaner's backups, logs and reports to another folder (Change…), and back (Use Default). Settings stay in Application Support.
- Keep Recent Files For (1 Day, 1 Week or 1 Month) and a new Keep Recent Trash Files switch that leaves things you trashed recently in the Trash.
- Settings > Updates > How Often to Check, as the Windows edition: On Startup, Every Hour, Every 4 Hours, Daily, Every 3 Days, Weekly, Twice a Month or Monthly.
- Game Mode (Settings > General), on at first, as the Windows edition 0.9.78: while a game, or any app filling the screen, is in front, pop-ups and notices wait until it ends, and scheduled cleanings, Drive Health scans and Tools That Are Due wait too (up to 4 hours, then that run is skipped). Sub-settings: Full-Screen Programs Count as Games, Games Installed by Game Stores (Steam, Epic Games, GOG and App Store games), and Always and Never Count as Games lists.
- Animation Speed (Settings > Appearance > Motion): Fast, Medium (as before) or Slow. Follow System Animation Effects turns Kodiak Cleaner's animations off while Reduce Motion is on (it did so before without a switch).
- The menu bar icon's tip and About say which copy this is: Installed (in Applications) or Portable.
- Duplicate Finder's Advanced view can remove copies to a folder instead of the Trash, as the Windows and Linux editions: each removal gets its own Duplicates folder with a report of where each copy was, and Restore… puts them back.

### Improved
- Even spacing everywhere: a status line or note with nothing to say yet no longer leaves a blank gap between the items around it.
- Every color scheme now has the same rounded corners (Honey's), so changing the scheme changes only the colors.
- Tools remember your choices between starts: Duplicate Finder's place, folders, minimum size and hidden files; Large Files' folder and size, with a new Show Up To (500, 1,000 or 5,000 files); Hash Checker's hash; Task Manager's sort, a new Update Speed (Every 2 Seconds, Every 6 Seconds or Paused) and Columns; Resource Watch's sort. Settings > Tools > Remember How Lists Are Sorted turns the sort memory off.
- More room between buttons everywhere: buttons side by side sit 12 apart, as on Windows and Linux.

## [0.8.44 Dev] - 2026-12-17

### Improved
- Network Repair: Repair the Network now runs the steps ticked under Advanced, as the Windows edition 0.9.77, and remembers the ticks. The button says which set it runs, (Default), (All) or (Custom), and its help lists the steps. Select All replaces Run Ticked Steps; Use Recommended puts the first three back.

### New
- Move to a New PC keeps a record of everything, as the Windows edition 0.9.77: every kit now holds Everything on This PC, a page (and a plain text copy) listing your folders and how big they are, your apps, what starts when you log in, scheduled jobs, services you added, printers, network drives, Wi-Fi networks, browser extensions, fonts you added and the hardware, with a short checklist at the top. It never holds a password. Kits also carry Kodiak Cleaner's settings and the hosts file, network, programs and triggers backups (Advanced > Include Kodiak Cleaner's Settings and Backups).
- Move to a New PC on the new computer: Restore Everything adds the Wi-Fi networks, puts the backups back (keeping any already there) and restores the settings after backing up yours, in one go. Open the Full Record opens the old computer's record in your browser. Add the Wi-Fi Networks Only does just the networks.
- Move to a New PC > Advanced > Save Kits To: choose a folder (a USB drive, another drive or a network share) and Make a Move Kit saves straight there with no questions, keeping the newest 3 (Kits to Keep) and never touching other files. Make a New Kit Automatically saves a fresh kit there every week, 2 weeks or month at noon, even while Kodiak Cleaner is closed. `KodiakCleaner --movepc make` takes a folder too, with `--keep=N` and `--nokodiak`.

## [0.8.43 Dev] - 2026-12-16

### Improved
- Settings: Group the Tools and the switches for which tools show are together in one Sidebar card, last on Settings > Tools, as on Windows and Linux.
- Drive Health: Open Reports sits right beside Save Report, on each drive and in Advanced, as on Windows. Cleaning Reports' folder button is called Open Reports.
- File Shredder, Privacy Switches and Mass Rename save a report too, each with an Open Reports button, as the Windows edition 0.9.76. File Shredder's report names only files that couldn't be shredded, never the ones it shredded.
- Settings > Application > Keep Reports and Logs For, as the Windows edition: 7, 14, 30, 60 or 90 days for each tool's reports and the Cleaning Reports records (was always 90 days).
- Drive Health's Deep Scan can be paused when you quit, like the scans and Hash Checker: Pause and Resume Later starts it again on the same drive the next time Kodiak Cleaner opens (macOS asks for the password again).
- Right-Click Menu Cleanup shows each entry's real name, the one Finder shows (the name the extension or Quick Action gives itself), with its entry name, the bundle ID or file name, beside it. The right-click menu has Copy Name and Copy Entry Name. As the Windows edition 0.9.76.
- Install Update now does everything in one click, as in the Windows edition 0.9.76: it downloads the new version, checks it, closes Kodiak Cleaner, puts the new copy in place of the old one and opens it again. Nothing to drag to Applications. The banner, the Check for Updates buttons and the menu bar's Check for Updates say Restart to Update once it's downloaded. A copy running from the disk image or from a folder it can't change still opens the update to drag in, as before.
- The sidebar headings and names now match Windows: Programs and Apps, Privacy and Security, Backup and Moving; Apps and Updates; Archives and Discs.
- File Shredder is laid out like the Windows edition, Advanced opens from the same pill button, empty tables say what they show, and the title stays on one line with the Cmd+K search hint.
- Time Guide estimates match the Windows edition.

### New
- First Run Check, as the Windows edition 0.9.76: the first time a new version starts, Kodiak Cleaner quietly tries the reading parts of its newer tools (Network Repair's adapters, Drive Speed Test, Crash and Wake History and Boot Timer) and saves what it found in Reports/First Run Check. It changes nothing and uses no internet.
- Kodiak Cleaner no longer quits in the middle of a task, as the Windows edition 0.9.76. Quitting, or closing the window, while a tool is still working asks first: Pause and Resume Later saves where a scan or check is and offers to carry on the next time Kodiak Cleaner opens (Resume, Not Now or Forget Them), Cancel Task and Close stops it cleanly, and Keep Running (Esc) leaves it open. Hash Checker picks up where it left off; Analyze, Disk Analyzer, Duplicate Finder, Empty Folders, Large Files and Drive Health's Deep Scan start again with the same choices. Tasks that are changing things, like cleaning, shredding or wiping, can't be paused. Settings > General > Running Tasks has the switch, what quitting does without asking, how long paused tasks are kept (7 days) and Resume Paused Tasks Right Away.
- Boot Timer, now on the Mac too: how long the last start took to reach the login window and your desktop, the last 8 starts with whether this one was slower than usual, and the programs that started with the Mac. Open Triggers turns off the ones you don't need.
- Crash and Wake History, as the Windows edition 0.9.76: Check What Happened lists kernel panics, sudden shutdowns and app crashes, each with what to try, when the Mac slept and what woke it, and what keeps it awake right now. Advanced has how far back to look, Show Program Crashes and the wake timers.
- File Shredder, as the Windows edition 0.9.76: add or drop files and folders, then Shred Files writes over them and deletes them so they can't be brought back. Nothing is shredded without its question. Advanced has the passes (1 recommended, 3 or 7) and Add Shred to the Right-Click Menu, which adds Quick Actions > Shred with Kodiak Cleaner to Finder.
- Move to a New PC, as the Windows edition 0.9.76: Make a Move Kit saves your Wi-Fi network names and your app list in one ZIP; Open a Kit on the new computer lists the apps to reinstall and adds the Wi-Fi networks. Kits from the Windows and Linux editions open here too, passwords included.
- Network Repair, as the Windows edition 0.9.76: Repair the Network clears the DNS cache, gets a new address and restarts Wi-Fi in one click, after backing up the settings. Advanced lets you pick the steps, including Clear the Proxy. Repair the Network tests the connection first (adapter, address, router, DNS, website names, the internet and proxy), says what it found, and tests again afterwards to show what was fixed; Test the Network runs the test alone.
- Cleaning Reports on the Cleaner page, as the Windows edition: every cleaning from the Cleaner page, Scheduled Cleaning, Clean When You Sign In and the command line, what it freed compared with usual, item by item, anything that couldn't be removed, and Compare for what changed between two cleanings.
- Tool reports, as the Windows edition 0.9.76: Network Repair, Crash and Wake History, Check My Mac, Program Updates and Move to a New PC save a report of each check, repair or change you start, and each page has Open Reports. Move to a New PC never writes a password into its report. Reports are kept as long as Keep Reports and Logs For says.
- Command line: --boottimer, --crashwake, --movepc make|open, --network and --shredder preview (KodiakCleaner --help-tools).
- Startup, now on the Mac too, as the Windows edition: the programs that start when you log in, with Turn Off and Remove, on its own page.
- Drive Health: Speed Test, as the Windows edition 0.9.76: measures how fast a drive writes and reads, past the cache, and how quickly it finds small files, then says whether that is normal for the drive. Also on the right-click menu.

## [0.8.42 Dev] - 2026-12-14

### New
- Notifications can be turned off in one touch, as the Windows edition 0.9.75: the switch beside Notifications in Settings > General > Pop-Ups and Alerts stops every notification Kodiak Cleaner shows by itself. Answers to something you click, like Check for Updates, still show.
- Choose (was Change) lists each kind of notification with its own switch: Cleaning Stopped for Safety, Drive Almost Full, Drive Health Problems, Resource Watch Alerts, Tools That Are Due and Updates. With Updates off, a new version found by the automatic check no longer shows the banner; Settings > Updates and About still have it. These replace the Good News, Updates and Progress, and Warnings switches; anything you had turned off stays off.

### Improved
- Kodiak Cleaner now says "Loading" straight away, as the Windows edition 0.9.75 does: a window in your accent color with the Kodiak Cleaner icon and moving dots shows the moment you start it, while the main window gets ready, instead of an empty window.
- Settings > Application: Open Folder now sits beside the Backups, Logs and Reports title, as the Windows edition 0.9.75. Where They're Kept stays underneath.
- How long notices stay is now under Advanced in the Notifications pop-up, which remembers whether you left it open, and the pop-up scrolls when it's taller than the screen.
- Settings search: Recent now shows only the 2 settings you opened last, instead of up to 5, as the Windows edition.

## [0.8.41 Dev] - 2026-12-14

### Improved
- Settings tidy-up, as the Windows edition 0.9.74: Show Running Tasks First now sits under Open To, with the small arrow that shows they belong together.
- The Color Scheme, Danger Warnings, Light or Dark, Motion and What to Show cards now start with a short line saying what they're for, like every other card.

## [0.8.40 Dev] - 2026-12-11

### Improved
- Every notice now hides by itself after the time you choose (2 minutes unless you change it), as the Windows edition 0.9.70: the line under Check for Updates on About and Settings > Updates, the update banner, the notice bar, the pop-up by the menu bar and macOS notifications. The time runs from when a notice appears, also while Kodiak Cleaner is minimized or in the menu bar; a pointer left resting on a notice no longer holds it.
- Settings > General > Notifications > Change: Hide Notices After is now a menu from 10 seconds to 1 hour, plus Until I Restart Kodiak Cleaner and Never Hide Them, which keeps a notice until you close it, even after Kodiak Cleaner restarts.

### New
- Clear Notices When the Window Closes or Minimizes (on by default, so notices are gone when you minimize or hide to the menu bar) and Keep Warnings Until I Close Them (off), in the same pop-up.

## [0.8.39 Dev] - 2026-12-11

### New
- Snap the Window to Screen Edges (Settings > General > Window, on by default, as the Windows edition 0.9.69): when you let go of the window, or one of its edges, close to the edge of the screen, it snaps right onto it, clear of the menu bar and Dock. A window pushed only a little past onto another screen goes back to the screen it came from; push well past to move it, or hold Shift as you let go to leave it where it is. Snap Distance and Moving to Another Screen are under it.

## [0.8.38 Dev] - 2026-12-11

### New
- Settings > Contact & Feedback > Send a Report Directly: Send Usage Report and Send Log Report (as the Windows edition 0.9.67 and the Linux edition 0.8.46). Each opens the whole report first, with an optional note and email for a reply, and sends nothing until you press Send. A usage report holds your version, macOS, a few settings and how many times you've opened each page and run each tool; a log report holds the errors from the last 14 days, and under Advanced this month's whole activity log. Never your files, folders, name or anything that was found.

### Privacy
- Usage counts (pages opened, tools run, days used) are kept in Usage.json on this Mac and only leave it in a report you read and send yourself. Advanced > Clear Usage Counts starts them again from zero.

## [0.8.37 Dev] - 2026-12-11

### Improved
- Analyze reads up to four items at once instead of one after another, so analyzing many items finishes sooner (as the Windows edition 0.9.66). Scheduled cleanings do the same.
- Empty Folders searches faster: it lists several folders at once and only looks up folders, not every file in them.
- Duplicate Finder compares up to four files at once on your Mac's own drive. Other drives are still read one file at a time, since a Mac can't easily tell an external SSD from a hard drive, which reading several files at once would slow down.
- Hash Checker works out all five hashes at once.

### Fixed
- The file tools no longer stop with an error on a drive whose device number macOS reports as negative (such as /dev).

## [0.8.36 Dev] - 2026-12-11

### Improved
- A check for updates that finds nothing new no longer flashes the update banner and takes it away. The banner keeps the answer, "You have the latest version" with the green checkmark (or why the check couldn't finish), until you click Dismiss or the Notifications time passes (as the Windows edition 0.9.65).

## [0.8.35 Dev] - 2026-12-10

### Added
- **Notifications** (Settings > General > Pop-Ups and Alerts, as the Windows edition 0.9.64): Change opens a pop-up where you pick how long notices stay (30 seconds to 10 minutes, or until you close them; 2 minutes unless changed) and what Kodiak Cleaner tells you about by itself: good news, updates and progress, and warnings. Answers to something you asked for, like Check for Updates, always show.

### Improved
- Check for Updates in the menu bar menu answers in a pop-up under the menu bar: "You're Up to Date" with the green checkmark, or what it found and how far the update has got. It shows even when notifications are off, and hides by itself after the Notifications time (as the Windows edition 0.9.64).
- Good news, like "You have the latest version", now shows a green circle with a white checkmark instead of looking like an error. Only real problems, like a drive that's almost full, show the warning sign.
- Notices now show at the top of the page under the update banner, as on Windows, and hide by themselves after the time you pick. The time counts only while you can see them and stops while the pointer is over one. The update banner (when nothing is downloading) and the support banner hide the same way.

## [0.8.34 Dev] - 2026-12-10

### Added
- **Tools open instantly** (as the Windows edition 0.9.63): a few seconds after Kodiak Cleaner starts, the tools you're likely to open next (the page it opens to, the tools you use most and your Favorites) have their lists read in the background, one at a time, so they open with everything already there. Resting the pointer on a tool in the sidebar gets it ready before you click. Turn it off in Settings > Tools > Ready Tools.
- **Optimized Mode** (Settings > Tools > Ready Tools, off): gets every tool ready and keeps it ready, and can read the lists again on a schedule (never while a tool is working or the Mac is on battery). Uses more memory.
- **Unused Tools Give Back Memory** (Settings > Tools > Ready Tools): a tool you haven't opened for 30 minutes (10 minutes, 1 hour or Never) lets go of its list and reads it again when you open it. Nothing ticked or still running is ever let go.

## [0.8.33 Dev] - 2026-12-10

### Added
- **Check for Updates in the menu bar icon's menu** (as the Windows edition 0.9.62): one click checks for a new version, downloads it, checks it and opens it, ready to drag to Applications. While it works, the menu item says how far it has got, and the update banner shows the same when the window is open.

### Improved
- The update banner no longer shows on Settings > Updates or About, where the Check for Updates button does the work and shows it (as the Windows edition 0.9.62).
- Settings: a setting that belongs to the one above it, like When a Cleaning Is Big under Big Cleaning Safeguard, now has a small arrow leading into it, so it's clear the two go together.

### Fixed
- Size > Large is now clearly bigger than Medium at any window size: it starts at 115% and grows with the window up to 150% (a maximized 1920 by 1080 window is about 125%). Before, a normal or maximized window looked the same as Medium.

## [0.8.32 Dev] - 2026-12-10

### Added
- **Size** (Settings > Appearance, as the Windows edition 0.9.61): Compact, Medium or Large. Compact draws everything a little smaller with tighter page edges, keeping the spacing between things, so every page fits a small screen. Medium is the size you have now and stays the default. Large grows everything with the window, so a big or full-screen window is filled.
- The Time Guide line at the bottom of each tool page has an X to hide it. Turn it back on in Settings > Tools > Time Guide.

### Improved
- **Update banner** (as the Windows edition 0.9.61): a banner along the top of the page says what the update is doing in full words, with a thin progress bar along its top: checking the website, downloading (how much of how much), then checking the download. When it's ready, Open the Update sits next to Dismiss. Dismiss only hides the banner; the download carries on and the banner comes back when it's ready. A new version found by the automatic check shows there with Download Update.
- Check for Updates (About and Settings > Updates) says "Downloading 42%" while an update downloads, with its fill growing and a light sweeping across it, however it was started, then Open the Update.

## [0.8.31 Dev] - 2026-12-10

### Added
- **Minimize to the Menu Bar** (as the Windows edition's Minimize to System Tray, off at first, Settings > General > Menu Bar): the yellow minimize button hides Kodiak Cleaner in the menu bar instead of the Dock. Turning it on also turns on Start Kodiak Cleaner When You Log In, as on Windows.
- **Check for Updates** (as the Windows edition): a button on About and a new Settings > Updates page. When a new version is out, Download and Open saves it to your Downloads folder, checks it and opens it, so you can drag Kodiak Cleaner to Applications. Check for Updates Automatically (off until you turn it on) looks once a day at start-up. Downloads are checked against their SHA-256 and Ted's signature before they're used.
- **Report a Problem** (as the Windows edition 0.9.60, was Report a Bug): one click copies a short problem report (your version, macOS and recent errors, with your home folder, user name and computer name taken out) and opens the contact form, so you only paste it in and press Send.
- A small activity log that notes update checks and errors, so Report a Problem has something to go on. It stays on this Mac.

### Improved
- Contact & Feedback looks like the Windows edition: only Send Feedback is filled; the other buttons and Star on GitHub are plain.

## [0.8.30 Dev] - 2026-12-10

### Improved
- **Time Guide** (as the Windows edition 0.9.59): the line that says how long a page's jobs usually take now sits along the bottom of the page instead of the top, with the jobs spaced evenly across it.

## [0.8.29 Dev] - 2026-12-09

### Added
- **Time Guide** (as the Windows edition 0.9.58): every tool page has a line at the top with how long each of its jobs usually takes and, once you've run it, your own average on this Mac. While a job runs, the line says what it's doing now, what that means and how long it usually takes. After a run it says how long that run took and whether it was faster or slower than usual; the first run just says how long it took. Turn it off with Settings > Tools > Time Guide > Show How Long Tools Take.
- **Running Tasks** shows what each job is doing and how long it usually takes. Integrity Check lists each check on its own.
- **Step times**: every finished job is timed and kept on this Mac in `Logs/Step Times.csv` (the newest 5000), to compare over time in a spreadsheet. Settings > Tools > Time Guide > Open Step Times opens it.

## [0.8.28 Dev] - 2026-12-09

### Improved
- **Settings are tidier** (as the Windows edition 0.9.57). Every setting has its title and help on the left and its switch, dropdown or button on the right, and a setting that only works when the one above it is on sits right under it, set in a little, and fades when it can't be used.
- **Settings > General** has cards by what you want to do: Full Disk Access, Menu Bar, Opening Kodiak Cleaner (Open To, Show Running Tasks First, Start Kodiak Cleaner When You Log In), Pop-Ups and Alerts (the startup messages and Warn Me When a Drive Is Almost Full, now a dropdown), Settings Search and Sidebar. Start in the Menu Bar When You Log In is now called Start Kodiak Cleaner When You Log In; it still starts in the menu bar.
- **Settings > Application** is new, as on Windows: Backups, Logs and Reports, Your Settings (Back Up Settings, Restore Settings, Settings File) and Reset to Default, which moved there from General.
- **Settings > Tools** now has Reminders for Tools That Are Due and Simple and Advanced Views (Open Tools In) above the list of tools in the sidebar.
- **Settings > Cleaning** has cards by job: Automatic Cleaning, Cookies to Keep, Keep Recent Files, Safety (Ask Before Cleaning, Big Cleaning Safeguard with When a Cleaning Is Big under it, Skip Programs That Are Open) and What Kodiak Cleaner Touches.

## [0.8.27 Dev] - 2026-12-09

### Triggers
- **Service Options** (as the Windows edition 0.9.54): for launch agents and launch daemons, choose Service Options from a row's menu or right-click menu, double-click the row, or use the Service Options button for the ticked ones. One pop-up shows whether each is running, with Start, Stop and Restart, and its start type as choices with what each means: Automatic (launchd starts it) or Disabled (it won't start at all). Launch daemons ask for your administrator password once per change. Start type changes keep their backup in Triggers History, and Apple's own items are never changed. Not on the Mac: Manual and Automatic (Delayed), because when an enabled agent runs is written in its own file, which Kodiak Cleaner doesn't edit. Stop unloads it until it's started again or until the next login or startup.

## [0.8.26 Dev] - 2026-12-09

### General
- **Running Tasks** (as the Windows edition 0.9.56): open Kodiak Cleaner again from the menu bar while something is still running, like a scan, a clean or a wipe, and a Running Tasks window lists each one with its progress, how long it has been running and an Open button that takes you to its page. The menu bar icon's menu has Show Running Tasks too. Turn it off with Settings > General > Menu Bar > Show Running Tasks First. Not on the Mac yet: time left for most tasks (only Drive Wiper and USB Writer report how far along they are).
- **Open To** (Settings > General > Menu Bar): the page Kodiak Cleaner shows when it starts and each time you open it again from the menu bar. The Cleaner at first; pick any tool, or Last Page Used to pick up where you left off. The very first start still opens Getting Started.

### Tools
- **Resource Watch > Hidden Activity** (as the Windows edition 0.9.56): looks for things that are easy to miss, two minutes after Kodiak Cleaner starts and every 6 hours while Resource Watch records, or when you click Check Now, and saves a report you can open later (Reports/Resource Watch). Simple shows only what's worth a look; Advanced shows every list. It lists launch daemons and agents added in the last 30, 60 or 90 days with the program each runs and who signed it; programs that run on and off over several days with why each runs (a launchd job, a cron job, part of macOS or what started it), including ones nothing explains; processes hiding from the process list; processor time no program accounts for; crypto miners; and AI tools, with a note that they may collect information about the Mac. A miner, a hidden process or unexplained use gets one notification a day. Not on the Mac: programs that run for under 5 seconds (macOS has no start feed without administrator rights), camera, microphone and screen recording use (macOS shows these itself, with the dot in the menu bar), and services in other people's accounts or protected folders without Full Disk Access.
- **Kodiak Cleaner's own use** (Resource Watch > Hidden Activity): how much processor, memory and disk Kodiak Cleaner itself uses, with set limits. Over them it takes snapshots less often, hands unused memory back and stops saving the hour so far for the day, and it notes a slow memory climb.

### Settings
- **Search box above the Settings list** (as the Windows edition): type to find a setting. What it finds is listed in its own titled sections above the pages: Recent (settings you opened from the search), Most Changed (the settings you change most), Exact Matches, then Similar Settings, which uses words with a related meaning, so "notification area" also finds the menu bar settings. With nothing typed, Recent and Most Changed are there for one click. Clicking a result opens its page and marks the setting, and the open page shows only the settings the search lists, with Show All.
- **Settings > General > Settings Search:** turn off Recent, Most Changed or Similar Settings (off = search for the exact words only), and Clear Search History.

## [0.8.25 Dev] - 2026-12-09

### Settings
- **Search Settings shows only what matches** (as the Windows edition): when Find a Tool's Search Settings opens a page, the page shows only the cards and switches that hold every word you typed, each switch with its card, and hides the rest. A note under the page title says so, with Show All to see the whole page again; opening another page shows it whole. A card whose title or help matches keeps everything in it. Not on the Mac yet: the Windows edition's search box above the Settings list (on the Mac, search from Find a Tool).

## [0.8.24 Dev] - 2026-12-07

### Tools
- **Is This Normal?** (as the Windows edition 0.9.53): Resource Watch learns what each program usually uses and, half a minute after Kodiak Cleaner starts and every hour after, asks about any that changed, like a helper that usually writes 200 MB an hour now writing 30 GB. It compares the last day with the two weeks before it, and also lists a new program that's already busy, or one that's heavy almost every hour it runs over several days. Each program shows what changed and its usual level, with That's Normal (remembers this level, so it's only asked about again if it climbs well past it) and Look Into It (opens Resource Watch on it); right-click for Show in Task Manager and Trust This Program. Ask Me Tomorrow waits a day. While Kodiak Cleaner waits in the menu bar it's a notification instead. Resource Watch > Unusual Use has Warn Me About Unusual Use (on), Check Now and Forget What's Normal. Only reads the history Resource Watch keeps on this Mac, and only while Resource Watch is on. Resource Watch now also records how much each program writes to the drives.
- **Task Manager tiles** (as the Windows edition 0.9.53): Processor, Memory, Disk, Graphics and Network tiles at the top. Click one to list only the programs using it now, busiest first (Memory lists every program, most first); click it again to show them all. A Disk column shows what each of your programs reads and writes each second. Not on the Mac: Graphics (macOS doesn't say how much of the graphics processor each program uses without an administrator), and Network lists the programs with network connections open, most first, since macOS doesn't count network use per program without one. Not on the Mac: the Windows edition's Unsigned tag.

## [0.8.23 Dev] - 2026-12-07

### General
- **Smooth motion, no bounce** (as the Windows edition 0.9.52): every animation eases out smoothly and never overshoots. Pages fade in while they drift up 6 points, their first cards follow, pop-ups open from 98%, switches slide in 220 ms and a picked choice card's dot grows in. Settings > Appearance > Motion > Animations, or macOS Reduce Motion, turns it all off.
- **Sidebar:** the highlight cross-fades to the tool you open, and a thin accent bar glides from the old tool to the new one.
- **One warning for everything that deletes:** every question before deleting, removing, erasing or uninstalling now looks the same, with a red X and a red-bordered box that ends with the same line: it may delete information you can't get back and can limit what some programs or macOS can do afterwards. The warnings on Cleaner (Advanced Cleaning), Drive Wiper and USB Writer use the same banner.
- **Strong Danger Warnings is on by default** (Settings > Appearance): risky steps stand out with red buttons and black-and-yellow stripes. It's turned on once for everyone with this version; turn it off there if you'd rather.
- **Find a Tool:** when no tool matches, Search Settings for "…" looks for the words in Settings instead, opens the page and scrolls to what it found. Type "animations" to reach the Animations switch.

## [0.8.22 Dev] - 2026-12-07

### General
- **Start in the Menu Bar When You Log In** (as the Windows edition 0.9.51's Start in the System Tray When Windows Starts, Settings > General > Menu Bar): Kodiak Cleaner starts by itself when you log in and waits in the menu bar with no window and no Dock icon; Open Kodiak Cleaner in its menu brings the window. It's a login item, listed in System Settings > General > Login Items, and the switch follows that list.
- **Close to the Menu Bar** (as the Windows edition's Close to System Tray, off at first): closing the window keeps Kodiak Cleaner running in the menu bar; Quit Kodiak Cleaner in its menu closes it for good. Turning it on also turns on Start in the Menu Bar When You Log In, as on Windows. Not on Mac: Minimize to System Tray (a Mac minimizes to the Dock).

## [0.8.21 Dev] - 2026-12-06

### General
- **Menu bar icon** (the Windows edition's system tray icon, on at first): while Kodiak Cleaner is open, the bear sits in the menu bar with Open Kodiak Cleaner, Run Cleaner Now and Quit Kodiak Cleaner, in the Windows tray menu's order. Settings > General > Menu Bar > Always Show the Menu Bar Icon turns it off. Not on Mac: Fix Registry Issues Now (no registry).
- **Menus follow Light or Dark** (as the Windows edition 0.9.48 themes every menu): right-click, text box and menu bar menus are drawn by macOS, which takes the app's Light or Dark choice but not a color scheme's own colors.
- **Motion, as on Windows 0.9.50:** a page rises in as it opens and its first cards follow one after another; pop-ups grow in; buttons press in; switch knobs spring across. All of it is off with Settings > Appearance > Animations off or with macOS Reduce Motion on.
- **Nothing jumps:** the Duplicate Finder's progress line keeps its space while idle.
- **Choice cards:** Mass Rename Simple (Number Them, Name by Date Taken, Tidy the Names) and Duplicate Finder Simple (My Files, Every Drive, A Folder) are cards of one size with the Windows wording. The name box and Change Folder… stay in their card, grayed out until it's picked.
- **Step buttons one size:** Scan for Drive Health, Deep Scan and USB Writer's start button.

## [0.8.20 Dev] - 2026-12-06

### Archives
- **An editor, as on Windows** (Ted, 2026-12-06): the same toolbar groups, one open at a time (File: New ISO, TAR, TAR.GZ or ZIP, Open…, Save, Save As; Edit: Add Files…, Add Folder…, New Folder, Rename, Edit File, Delete; Extract: Extract…, Extract All…; Tools: Compress, Logs, Mount, Write to USB), an address bar with Up, the format and a Bootable Image chip, a folders tree beside the files (Name, Size, Packed, Type, Modified, Status; Command/Shift-click to pick several, double-click opens a folder or file), right-click Delete, Edit, Extract…, Open and Rename, and a status bar with the total, how much of a CD, DVD or Blu-ray it fills and what's picked. Nothing changes until Save: the new file is made beside the old one with macOS's own bsdtar (ZIP, TAR, TAR.GZ) or hdiutil (ISO), checked, and only then put in its place. 7Z, RAR and the others open and extract; Save As makes an editable copy. Every save is written to Logs/Archives. Not on Mac: Burn to Disc (Kodiak Cleaner for Mac has no Disc Burner tool).

### Integrity Check
- **Laid out like Windows:** a Check and Repair card with Check Everything (runs every check and saves a report in Reports/Integrity Check) and Open Reports, then one card per check with its result, what it found and when it last ran: Apps (each app's signature, Problems Only), Drive Error History (drive errors in the system log over 30 days), Drive File System (the startup disk, read-only, Check as Administrator when needed), Drive Health (each drive's self-monitoring; Open Drive Health) and System Protection. Tables select several rows and have right-click menus. Not on Mac: Memory Test (Apple Diagnostics runs at start-up) and Package Database (macOS has none).

## [0.8.19 Dev] - 2026-12-06

### Added
- **Same look and interaction as Windows** (Ted, 2026-12-06): Virtual Drives now has Mount an Image (Refresh, Mount Image…) and Mounted Images (Open Drive, Unmount, Unmount All) over a table you select rows in (click, Command-click, Shift-click, Command-A), with Windows' columns and right-click Browse Image (opens it in Archives), Open Drive, Show Image in Finder and Unmount. Right-click menus where Windows has them: Large Files and Duplicate Finder and Empty Folders rows (Show in Finder, Copy Path, Tick, Move to Trash for Large Files), Disk Analyzer (Look Inside, Show in Finder, Copy Path, Move to Trash), Programs (Uninstall, Show in Finder, Copy Name, Copy Bundle ID), Drive Wiper drives (Tick, Drive Details, Copy Identifier) and Archives (Extract All…, Copy Name, Show Archive in Finder).
- **Drive Health right-click menu** (as the Windows edition 0.9.43): right-click a drive in Advanced for Save Report, Open Drive Log, Short Test, Extended Test and Deep Scan (Surface Test).
- **Archives** (Tools, Discs and Images, as the Windows edition's Archives and Discs and Linux): open (or drop) a ZIP, TAR, 7Z, RAR, ISO, XAR or CAB to see what's inside, Extract All beside it or Extract To a folder, and Create Archive from files and folders (ZIP, TAR, TAR.GZ), all through macOS's own bsdtar. Nothing is written outside the chosen folder, and files already there are kept unless Replace Files Already There is ticked. `KodiakCleaner --archives [list|extract|create]`.
- **USB Writer** (Tools, Discs and Images), laid out and working like the Windows and Linux editions (Ted: same look and interaction): Simple is three steps, Select Image, Select Target and Flash, with the way to write picked from the image (a hybrid Linux ISO or a drive image is flashed byte for byte and read back; Windows Setup and other ISOs become a Bootable USB). Drive Name with names used before, Windows Setup Choices (autounattend.xml, same as Windows). Advanced has Bootable USB, Clone Drive, Flash an Image and Save Drive as Image with Drive Properties, Format Options, Before Writing (Factory Defaults…) and Status. History (Export…, Remove Selected, Clear All; click, Command-click and Shift-click select rows, right-click Copy and Remove), Download Windows and Download Linux (opens each project's download page: Kodiak Cleaner for Mac never goes online itself). Bootable USB is FAT32, a Windows image over 4 GB split with wimlib (brew install wimlib), because macOS can't write NTFS. Not on Mac: From a Link (no network code), Multi-Boot USB, Windows To Go, Persistent Storage. One administrator prompt per job.
- **Integrity Check** (Tools, Drives, as the Windows and Linux editions): Check My Mac looks at System Integrity Protection, the sealed system volume, the startup disk (diskutil verifyVolume, read-only, with a Check the Startup Disk as Administrator button when macOS wants the password) and every app's signature (codesign), and says how to fix each problem (First Aid in macOS Recovery, installing the app again). Problems Only switch; right-click Show in Finder or Copy Details. Nothing is changed. `KodiakCleaner --integrity [--all] [--admin]`.
- **Virtual Drives** (Tools, Discs and Images, as the Windows and Linux editions): open a DMG, ISO, IMG, CDR or sparse image as a drive, read-only, with macOS's own hdiutil (no password), and Eject or Eject All to close it. Drop an image on the page or use Open Image; right-click to open the drive or show the image in Finder. `KodiakCleaner --virtualdrives [list|open|eject]`.

### Fixed
- Tick boxes beside other controls now show their names: Mass Rename (Include Subfolders, Match Case, Regular Expression, Tidy Spaces) and Tools That Are Due (Run Them Automatically) showed a bare box.

## [0.8.18 Dev] - 2026-12-06

### Fixed
- **Keep List:** the Ask About Turned-Off Items choices (After 3 Days to Never) have their own row, so their names are no longer cut off.

## [0.8.17 Dev] - 2026-12-06

### Added
- **Program Updates** (Tools, Repair and History, as Windows 0.9.42 and Linux): the programs with a newer version from Homebrew, the App Store (through mas, when installed) and Software Update, with Update All, Update Selected and a right-click menu. macOS updates open Software Update in System Settings. Off until you turn it on, because those tools look versions up online (the privacy policy says so). `KodiakCleaner --programupdates [list|update|update-all]`.
- **Right-Click Menu Cleanup** (Tools, Speed and Startup, as Windows 0.9.42 and Linux): what apps and you add to Finder's right-click menu. Finder extensions are switched off and on with macOS's own pluginkit; your Quick Actions and Services move into Backups/Right-Click Menus (nothing is deleted) and back. Apple's own and everyone's are listed with Show Entries for Everyone and never changed. `KodiakCleaner --rightclick [list|on|off]`.
- **Keep List** (Triggers > Keep List, as Windows 0.9.42 and Linux): tick the launch agents that should start with this Mac; Keep Everything That's On adds what's on now, and Turn Off What's Not Kept turns the rest off in one click (never deleted: backed up and in Triggers History). Each turn-off is recorded with when and why. After 7 days (or 3, 14, 30, or never) a pop-up asks whether any should be turned back on, sooner when one turned itself back on; Ask Me Later waits a day. Launch daemons and Apple's own are always kept.
- **Full Tune-Up** (Check My Mac): one click, one question: turn off what isn't on your Keep List (only once it's set up), empty the Trash when Check My Mac suggests it, and run the Cleaner with your ticks. Fix What It Can stays as the quick option.
- **Open Tools In** is now Last Used or Recommended (Simple); an older Advanced choice reads as Last Used. Each Simple/Advanced switch says "Recommended: Simple" and the view used last time.
- **Privacy Switches:** seven macOS privacy choices that are spread over several Settings panels, in one list, as in the Windows and Linux editions: Don't Remember Recent Documents, Don't Show Recent Apps in the Dock, Don't Show Recent Tags in Finder, Never Share Siri Recordings, Save New Documents on This Mac, Turn Off Look Up Suggestions and Turn Off Personalized Ads. Tick for the private choice (at once), untick to put macOS's default back, Make Everything Private, or Put the Defaults Back. Only your account's settings change, so no password; the Dock or Finder restarts when a switch needs it. `KodiakCleaner --privacyswitches [list|on|off|all-on|all-off]`.
- **Big Cleaning Safeguard:** Settings > Cleaning can stop a cleaning that's much bigger than it should be, as in the Windows and Linux editions. A cleaning is big when it would remove more than the size you pick (Off, or over 1 to 50 GB; 5 GB at first) or 3 times your usual cleaning and at least 500 MB more. Then it asks (with the five biggest items), backs every file up first in one ZIP in Backups/Big Cleanings (kept 7 days, also in the Undo Center), or doesn't clean and says why. Cleanings without a window can't ask, so Ask Me First stops them with a notification.
- **Restore Settings:** Settings > General > Settings Backup saves a copy of your settings in Backups/Settings and puts the newest one back (your current settings are backed up first), as in the Windows and Linux editions.
- **Tools That Are Due:** Check My Mac (every 14 days) and Drive Health (every 30) keep their reports and history up to date when they run now and then, as in the Windows and Linux editions. When one hasn't run within its period, a pop-up says "Hey, these tools haven't run. To generate a report or complete successfully, they need to be run now." with Run Now, Remind Me Tomorrow, Change Reminders and Open (right-click a row for more). Settings > General > Tools That Are Due picks each tool's period (or Don't Watch), turns the reminder off, or lets them Run Them Automatically (off at first). Every run only reads.
- **One click for the usual job:** Drive Health, Drive Wiper, Duplicate Finder and Mass Rename have a Simple view with one main button and safe picks, and an Advanced view with every setting, starting from Simple's picks, as in the Windows and Linux editions. Settings > General > Open Tools In chooses Simple, Advanced or the way you left each tool.
- **Duplicate Finder Simple:** My Files, Every Drive (your home folder and the drives you've plugged in) or A Folder, then Find Duplicates; every copy but the likely original comes ticked (Keep Original: no "Copy" or (1) in its name, outside Downloads, the oldest), and Remove Extra Copies sends them to the Trash. Advanced has Keep Original too.
- **Drive Wiper Simple:** Wipe Free Space (one pass), or Erase a Drive to Give Away, with the erase and format picked for the drive's type and a line saying what will happen. Every warning and confirmation stays.
- **Mass Rename Simple:** Number Them, Name by Date Taken or Tidy the Names, with the preview before anything changes.
- **Check My Mac: Fix What It Can** empties the Trash and runs the Cleaner, only where the checks suggest it, after one question.
- **Empty Folders: Find and Remove** searches, ticks every empty folder found and moves them to the Trash after one question.
- **A command for every tool:** `KodiakCleaner --KEY [action] [targets]`, KEY being the tool (for example `--large ~/Downloads --min=1GB`, `--fonts`, `--hosts`, `--checkup`), as in the Windows and Linux editions. With no action a tool only lists or reports; changes are words such as `trash`, `remove` or `end`, and follow the page's own rules (backups first, the Trash for files). `--json` prints a list as JSON and `--help-tools` lists every tool. Exit status 0 done, 1 some problems, 2 a wrong option.
- **Compared With Usual:** after each cleaning the Cleaner says how it compares with your usual cleaning (the median of the last 10).
- **Browser Extensions:** every extension in each browser and profile (Arc, Brave, Chrome, Chromium, Edge, Firefox, Floorp, Helium, LibreWolf, Opera, Vivaldi, Zen) with its version and whether it's on, so you can spot ones you don't recognize. Read-only; right-click for Show in Finder, Copy ID and Copy Manage Address.
- **Check My Mac:** a new page that looks at free space, the last cleaning, startup programs, the Trash, how long since the last restart (and updates waiting for one) and battery health, worst first, with a button to the page that helps. Nothing is changed.
- **Clean Everything:** a new button on the Cleaner. It lists every item on this Mac with the recommended ones ticked and the reason each other one is left out, keeps your ticks for next time, and cleans them after one question.
- **Cookies to Keep:** Settings > Cleaning can list sites you stay signed in to. Clearing a browser's cookies then removes every other site's cookies and keeps theirs (subdomains too). Safari's cookies can't be cleared one site at a time, so Safari's Cookies item is skipped while the list has sites.
- **Drive Health:** how healthy each drive is in plain words (Good, Keep an Eye on It, Replace Soon or Replace Now), with the reasons and what to do, as in the Windows and Linux editions. Scan for Drive Health needs no password: it reads every value through smartctl when it's installed (brew install smartmontools) and macOS's own Verified or Failing verdict when it isn't. Deep Scan reads every sector of one drive to find places that can't be read (administrator password; nothing is written). Each drive keeps a permanent, tamper-evident log, so the page shows Changes Since the Last Check, Bad Blocks, a Failure Forecast from the trend and a History. Simple shows one card per drive; Advanced adds the details, every self-monitoring value and self-tests (Short, Extended, Stop). Quick scans run by themselves every week (Every Day, Week or Month, or Off) with a notification only when a drive needs attention. From Terminal: `KodiakCleaner --drive-health`, `--drive-health-deep diskN` and `--drive-self-test=short|long|stop diskN`, with `--report`, `--json` and exit code 5 when a drive should be replaced.
- **Fit to Screen:** a small button beside the version at the bottom of the sidebar puts the window back at the size every tool was laid out for, centered, or fills the screen when it's too small for that.
- **File tools, as in the Windows and Linux editions:** Disk Analyzer (what takes up the space in a folder, with the largest files; click a folder to look inside), Duplicate Finder (files with exactly the same contents; Keep Newest or Keep Oldest ticks the rest, and one copy of each always stays), Empty Folders (never your own folders, your Library, hidden folders, apps or system folders) and Large Files. Everything they remove goes to the Trash.
- **Programs:** every app in your Applications folders with its version, where it came from (App Store, Downloaded or Apple) and its size. Uninstall moves apps to the Trash, then shows the files they left in your Library (named after the app, never anything another app still uses) to move to the Trash too. History puts an uninstalled app back while it's still in the Trash. Apple's own apps stay.
- **Hash Checker:** works out MD5, SHA-1, SHA-256, SHA-384 and SHA-512 of files in one read and checks them against hashes pasted from a download page or loaded from a checksum file (shasum, macOS and Windows formats). Drop files or a .sha256 list on the page; Save Checksum File writes a list shasum -c can check. Files are only read.
- **Fonts:** every font on this Mac, each shown in its own letters, with who it is for and its size. Fonts you added (in your Library's Fonts folder) can go to the Trash; fonts for every account and the ones that came with macOS are only shown.
- **Hosts File:** the entries in /etc/hosts in a table. Add one (0.0.0.0 blocks a site), turn entries off and on, or remove them; every other line stays as it was. Saving asks for the administrator password, a copy of the old file is kept in Backups/Hosts File first (Restore Last Backup, also in the Undo Center), and macOS is told to read it again. macOS's own localhost lines are shown but never changed.
- **Find a Tool:** a search box at the top of the sidebar (Command-K). Type a few letters or what you want to do, such as "erase" or "slow start", and press Return to open the first match.
- **Mass Rename:** rename many files at once by a pattern ({name}, {num}, {modified}, {created}, {taken}, {folder}, {ext}), with Find and Replace (plain or regular expression), letter case, extension and numbering rules, as in the Windows and Linux editions. Every new name is shown first with any problem, unticked files keep their names, files can swap names, and Undo Last Rename (also in the Undo Center) puts the old names back. Only your home folder and external drives; Library, app and hidden folders are left alone.
- **Low Space Alert:** a notification when a drive is almost full (Settings > General). Pick Off or Under 5, 10, 20 or 50 GB Free; it warns once until the drive has room again. Click it to open the Cleaner.
- **System Information:** this Mac's model, processor, memory, graphics, drives and battery health, with Copy All. It sits above Settings in the sidebar.
- **Scheduled Cleaning:** clean on chosen days at a set time, weekly or monthly (including the last day of the month), with any of the Cleaner's items. Each schedule is a launch agent that runs without opening a window; Run Now cleans right away. Settings > Cleaning has a new Clean When You Sign In switch.
- **Resource Watch:** which programs used the most processor time and memory over the last hour, 24 hours, 7 days or 30 days, so you can find what slows the Mac down. It notes every 5 seconds while Kodiak Cleaner is open and Watch While Kodiak Cleaner Is Open is on (off until you turn it on), keeps one row per program per hour for 7 to 90 days, and Clear History starts it over. Nothing leaves the Mac.
- **Task Manager:** the programs running now with their processor and memory use, updated every two seconds (Pause holds the list still), with the Mac's totals at the top. End Task asks a program to quit, Force End stops it at once, and the right-click menu lowers a program's priority, shows it in Finder or copies its path. Your own programs only; the parts of macOS that keep the Mac running are never ended.
- **Update History:** every macOS update, App Store app and installer package this Mac installed, newest first, from macOS's own record. Search it, show one source or a recent time, and Save as CSV. Read-only.
- **Text Size:** Settings > Appearance can make every word bigger or smaller, from 80% to 200%.
- **Undo Center:** a page in Settings (under Protect, as in the Windows edition) with every way to put back what Kodiak Cleaner changed (Hosts File backups, Mass Rename, Programs History, the Trash and Triggers History), with how many each holds.

### Changed
- **Drive Wiper:** Entire Drive now looks dangerous on purpose. Its card has a red frame, black-and-yellow stripes and a red X warning, and the button says Wipe Entire Drive.
- **Strong Danger Warnings:** a new switch in Settings > Appearance > Danger Warnings (off unless you turn it on). Clean Everything turns red, and while Advanced Cleaning is open the list gets a red frame and a striped warning.
- **Sidebar:** now has Favorites (right-click a page to add or remove it) and Tools under headings by job, such as Cleaning, Drives, Repair and History, and Speed and Startup, as in the Windows edition. Settings > General > Sidebar > Group the Tools turns the headings off.
- **Settings > Tools:** a new page to choose which tools show in the sidebar. Right-click a tool and pick Hide from Sidebar to hide it; Show Every Tool brings them all back.
- **Search boxes:** every search box now has an X to clear it, and Escape clears it too.

## [0.8.16 Dev] - 2026-10-26

### Changed
- **Settings > Appearance:** each Color Scheme tile is now filled with a soft gradient of its three main colors, with the name and description on a frosted panel so they stay easy to read.
- Every color scheme now uses Fredoka, the Kodiak Cleaner font, for all text, in its real Regular and SemiBold weights, so nothing looks bolder in one scheme than another and switching schemes no longer changes text sizes.

## [0.8.15 Dev] - 2026-10-26

### Changed
- **Settings > Appearance:** each Color Scheme now shows a strip of its three main colors, so you can see what it looks like before you pick it. The schemes sit two to a line.
- **Why These Colors:** now a numbered list (1. Honey, 2. Classic, 3. Glacier, 4. Lagoon), and Classic is described as my thank-you to supporters.

## [0.8.14 Dev] - 2026-10-26

### Changed
- **Terms of Use:** supporting on Ko-fi can be one time or monthly, with a link to the new Refund Policy at kodiakcleaner.app/refunds/; the supporter extras now list the Lagoon theme too; a new Governing Law section (Illinois, USA). Effective October 26, 2026.

## [0.8.13 Dev] - 2026-10-24

### Changed
- **Supporting Kodiak Cleaner:** friendlier wording, with no more talk of donations. The startup pop-up is now called Support Kodiak Cleaner, its button and the every-10th-start banner's button say Support on Ko-fi, and the banner reads "Kodiak Cleaner is free. If it helps you, you can support it on Ko-fi."
- **Settings > General:** Ask Me to Donate at Startup is now Remind Me to Support Kodiak Cleaner at Startup. It works just as before.

## [0.8.12 Dev] - 2026-10-24

### Added
- **Tools:** a new Tools section in the sidebar, under Cleaning, for tools beyond cleaning. Drive Wiper is the first.
- **Drive Wiper, Free Space Only:** overwrites a drive's free space so files deleted earlier can't be recovered, with 1 Pass (Zeros), DoD 3 Passes, DoD 7 Passes or 30 Passes. Your files are not touched; filler files are removed after each pass, when you press Stop and when you quit. On the startup drive 1 GB stays free so macOS keeps running. On SSDs and APFS drives it says that overwriting free space mostly adds wear.
- **Drive Wiper, Entire Drive:** erases whole external drives and memory cards. The startup disk, internal disks and any drive that holds macOS, Kodiak Cleaner or your home folder can't be ticked, and each says why. Wipe Type: Quick (removes the partition map), Thorough (zeros over every sector; one pass of random data on SSDs, because macOS has no firmware erase for external SSDs) or Secure (the chosen passes; random data in place of the ones pass, which macOS's disk tool can't write).
- **Drive Wiper, after wiping:** Leave It Uninitialized Like a New Drive, or set the drive up with a Partition Style (GPT or MBR), File System (APFS, Mac OS Extended (Journaled), exFAT or MS-DOS (FAT32)) and Drive Name. A notice above the choices says which format is recommended for each drive type, and once you tick a drive, which drive it was picked for and why; the recommended choices are tagged Recommended, and Use Recommended puts them back if you change them. Flash drives get MBR with FAT32 (32 GB or smaller) or exFAT; other external drives get GPT with exFAT. If macOS refuses GPT, the drive is set up as MBR, and if setting it up still fails, the message says why.
- **Drive Wiper, safety:** three checks before anything is erased: a summary, then each drive's disk identifier typed in (such as disk4), then the word ERASE. Right before erasing, Kodiak Cleaner checks it is still the same drive (identifier, size and name). If macOS needs your administrator password, it asks once for the whole job.
- **Drive Wiper, progress:** pass x of y, percent, elapsed time and time left, and a Stop button. A stopped Entire Drive wipe is still set up so the drive can be used, and says it is only partly erased.
## [0.8.11 Dev] - 2026-10-24

### Added
- **Lists:** drag over tick boxes. Press on a row in the Cleaner or Triggers list and drag up or down: an outline in your accent color follows the mouse, and every row it passes gets the same tick. Items with a caution still ask first, one at a time.
- **Find:** Cmd+F (Edit > Find) jumps to the search box on the Cleaner and Triggers pages.
- **Settings:** Sort By at the top of the Settings list: Default (General first) or A to Z.
- **Appearance:** Why These Colors, Ted's reasons for Honey, Classic, Glacier and Lagoon, under the color schemes.

### Changed
- **Appearance:** the color scheme tiles wrap in a narrow window instead of running off the side.
- **Triggers:** the list says "Looking for triggers…" while it loads.
- **Lists:** ticking never re-reads the whole list, so Select All, Select None and long drags stay instant.

## [0.8.10 Dev] - 2026-10-23

### Changed
- **Supporter:** Remove Code now asks first ("Remove Supporter Code?"), like the Windows edition, and says when the code was removed.

## [0.8.9 Dev] - 2026-10-23

### Changed
- **Supporter:** the Support on Ko-fi buttons now open the Kodiak Cleaner supporter item in Ted's Ko-fi Shop.

## [0.8.8 Dev] - 2026-10-23

### Changed
- **Supporter:** the Support card and the Terms of Use now say that one supporter code covers up to 10 of your computers.

## [0.8.7 Dev] - 2026-10-23

### Changed
- **Supporter:** the Support Kodiak Cleaner card now says that a one-time $10 or more unlocks the Supporter color schemes.

## [0.8.6 Dev] - 2026-10-23

### Changed
- **Supporter codes:** now checked with Ted's own key, so real codes from Ko-fi work.

## [0.8.5 Dev] - 2026-10-22

### Added
- **Lagoon color scheme (Supporters):** deep blue and clear water, in light and dark, next to Honey, Classic and Glacier in Settings > Appearance.

## [0.8.4 Dev] - 2026-10-11

### Changed
- **Donation reminder:** it now also shows after What's New closes, instead of being skipped on the first start after an update. Each start still counts once, starting at 1 on the very first start (a new test checks this).

## [0.8.3 Dev] - 2026-10-10

### Added
- **Triggers:** hover over an entry to see everything about it: its name, kind, label, program and full command, cron line, file, when it runs, who it runs for, whether it's on, what can be changed, when it last changed, and any warnings or notes.

### Changed
- **Settings:** the cards on each page are in A to Z order, and so are the switches inside each card. Reset stays last on General. Every switch still changes the same setting.

## [0.8.2 Dev] - 2026-10-10

### Changed
- **Donation reminder:** Reset All Settings now starts its count again, so the reminder is back on and can be turned off after 10 more starts. Supporters keep their code and still never see it.
- **Donation reminder:** on a start with the Beta Software notice, the pop-up now shows after the notice is closed instead of being skipped.

## [0.8.1 Dev] - 2026-10-10

### Added
- **Donation reminder:** at startup, a short pop-up asks you to consider a donation on Ko-fi (Donate on Ko-fi opens it in your browser; Not Now, the close button or Esc close it). Its Don't Show This Again at Startup switch, and Ask Me to Donate at Startup in Settings > General, can turn it off once Kodiak Cleaner has started 10 times; until then they are greyed out and say how many starts are left. It never shows on a start that already has the Beta Software notice or What's New.
- **Donation banner:** on every 10th start, a slim banner at the top of the page asks for a donation, with Donate on Ko-fi and Dismiss.
- **Supporter:** Supporters see neither; entering a supporter code turns the reminder off for good. Reset All Settings keeps the start count.

### Changed
- **Contact & Feedback:** Send Feedback, Report a Bug, Request a Feature and Security open the contact form on the Kodiak Cleaner website with the topic and version filled in, instead of an email. The app and its documents no longer show an email address.
- **Switches:** a switch that can't be changed yet is greyed out, its name included.

### Fixed
- **Cleaner:** programs opened between Analyze and Clean are skipped, and files that changed or became someone else's since Analyze stay. A pattern's own folder that is a link stays in place.
- **Triggers:** cron lines separated by tabs are read correctly, and a second click on Restore never adds a cron job twice. Changes and restores happen one at a time.
- **Reliability:** commands Kodiak Cleaner runs can no longer hang it by filling their output, and a command that runs too long is stopped.

## [0.8.0 Dev] - 2026-10-06

### Added
- **Kodiak Cleaner for Mac:** a native Mac app (SwiftUI) for macOS 26 Tahoe and macOS 27 Golden Gate, on Apple silicon and Intel Macs that run them.
- **Cleaner:** crash reports, logs, temporary files, Quick Look thumbnails, saved window state, shell history and the Trash; browser cache, cookies, history and sessions for Arc, Brave, Chromium, Firefox, Floorp, Google Chrome, Helium, LibreWolf, Microsoft Edge, Opera, Safari, Thunderbird (cache), Vivaldi and Zen; Mail downloads; CocoaPods, Discord, Go, Homebrew, npm, pip, Slack, Spotify, Visual Studio Code, Xcode and Yarn caches.
- **Advanced Cleaning:** the entire cache folder, Xcode archives and Xcode device support files, hidden behind a warning, never ticked for you, each with a description and a caution where it matters.
- **Sort By:** Default (macOS first, then programs A to Z, Advanced Cleaning last, ticked items first), A to Z, Largest Found, Last Cleaned and Most Space Freed, with a Last Cleaned column.
- **Full Disk Access:** Safari, Mail and the Trash are marked, and Kodiak Cleaner explains how to allow it in Privacy & Security. Everything else works without it.
- **Triggers:** one list of launch agents (yours and everyone's), launch daemons, cron jobs and shell startup files, with Apple's own items available for reference. Notes flag missing programs, programs in temporary, Downloads or hidden folders, code that is downloaded and run, recent changes and items that restart themselves.
- **Triggers changes:** turn launch agents, launch daemons and cron jobs off or on, and remove your own launch agents and cron jobs. Every change is backed up first and can be restored from Triggers History. Launch daemons ask for the administrator password once per batch, through macOS's own prompt.
- **Look and feel:** Honey (default), Classic and Glacier color schemes, light or dark or match device, accent colors (including one that follows the Mac's own accent color) and an Animations switch.
- **Settings, About, Contact & Feedback, Changelog, Privacy Policy and Terms of Use** pages, a Beta Software notice and What's New after updates.
- **Supporter:** offline supporter codes (the same codes as the Windows and Linux editions) unlock Classic, Glacier and the badge.
- **Downloads:** an app in a ZIP and a disk image (DMG), each with the Docs folder.
