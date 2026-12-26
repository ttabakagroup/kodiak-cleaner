# Changelog

Every change to Kodiak Cleaner, newest first. After an update, Kodiak Cleaner's What's New window shows
the changes since your previous version, and About > See All Changes shows the full list.

## [0.9.85 Beta] - 2026-12-26

### Changed
- Every tool now has one job, and where two tools did the same thing, one hands off to the other instead of doing it twice.
- Drive Wiper's Check Drive now saves its result in Drive Health's history and reports, so a wiped drive's health shows in one place.
- Tools That Are Due no longer watches Drive Health while Drive Health has its own Quick or Deep Scan schedule on. Its row says so, with a link to change it in Drive Health.
- The new startup program pop-up no longer asks about programs Startup Guard already keeps off. Its switch, Tell Me About New Startup Programs, is now also in Startup > Choose What Starts.
- Resource Watch's End Program opens Running Programs on that program, where you can end it.
- Programs now lists the Store apps you added yourself, beside desktop programs. Uninstalling one hands it to Built-In Apps.
- The Troubleshooter and Crash and Wake History share one Look Back choice (1, 7, 30 or 90 days) and one Reports folder. Crash and Wake has a Find the Cause in the Troubleshooter link.
- Settings > Advanced > Background Work lists Everything on a Timer: what runs by itself, whether it's on, and where to change it.
- Windows Image's Make One WIM File asks Smallest File or Fast Compression, the same as USB Writer.
- Kodiak Cleaner's own Safe Mode is now called Safe Start, so it isn't confused with Windows Safe Mode (Driver Cleaner still uses that one). Programs History is now called Changes Made Here.

## [0.9.84 Beta] - 2026-12-26

### Fixed
- One antivirus program (VBA32) could wrongly flag Kodiak Cleaner as ransomware. Advanced Cleaning's Windows Shadow Copies and Windows Event Logs tasks now use Windows' own shadow copy and event log services instead of running Windows' command-line tools, and the update installer no longer passes a hidden-window switch it didn't need. They work just as before: the newest shadow copy is always kept, and each log is still copied to Backups\Event Logs before it's cleared.

## [0.9.83 Beta] - 2026-12-25

### Fixed
- Some antivirus programs could wrongly flag Kodiak Cleaner as a crypto miner, because the names and pool addresses Hidden Activity uses to recognize crypto miners were stored as plain text in the program. They're now stored so scanners don't mistake them for a miner; Hidden Activity finds miners just as before.

## [0.9.82 Beta] - 2026-12-25

### Changed
- Updates that download and install inside Kodiak Cleaner are now a Supporter perk. Every copy still checks for free and tells you when a new version is out; without a Supporter code, Get the Update opens the website's download page so you can install it yourself. Download and Install Updates Automatically, Install Right Away When Running as Administrator and Install Updates the Scheduled Check Finds show a Supporter Perk chip and stay greyed out without a code. If one of them was on, Kodiak Cleaner says so once, and your choice comes back as soon as you enter a Supporter code. Microsoft Store copies are still updated by the Store.
- Supporting Kodiak Cleaner on Ko-fi is now $20, the same as the Steam edition. Codes you already have keep working.

## [0.9.81 Beta] - 2026-12-25

### New
- A shorter sidebar: the tools most people use now and then (Fonts, Boot Timer, Hash Checker, Archives and Discs and others) sit under More Tools at the bottom, folded until you open it, and it opens by itself while one of its tools is showing. Find a Tool still searches every tool. Settings > Sidebar > Keep Less-Used Tools Under More Tools turns it off.
- Check My PC shows Your Results So Far, measured on this PC: the space every cleaning has freed, how many programs start with Windows now against your first check, and Boot Timer's last timed start against the first one.
- Everything That Starts: Startup, Services and Scheduled Tasks share a switcher at the top, so one click moves between the three ways a program starts on its own.
- Troubleshooter's Look Closer line under Scan Now opens Crash and Wake History, Integrity Check and Network Repair.
- Settings > Advanced > Background Work: Pause All Background Work stops every schedule, watch and startup task of Kodiak Cleaner's at once, and turning it off puts them all back.
- Settings > Sidebar > Show Power Tools: turn it off to hide the tools for experts (Sector Viewer, Windows Image) and the Product Code column in Programs.
- Uninstall leftovers say how sure each match is (Sure, Likely or Check First); Check First ones start unticked.
- Registry: Settings > Advanced > Let Me Skip the Registry Backup. With it on, Fix asks whether to back up first; it never skips the backup without asking.
- Right-click a divider between two panes, the sidebar's edge or a column heading for set widths, Fit Column to Contents and Put Column Widths Back, for anyone who can't drag.

### Changed
- Task Manager is now Running Programs and System Restore is now Restore Points, so they aren't mistaken for Windows' own tools. Their command line keys and settings are unchanged.
- Clearer words: Untick All (was Select None or Uncheck All), Open File Location, Remove from List, 3 Passes and 7 Passes in Drive Wiper, shorter page subtitles, and Fonts, Extensions and Right-Click Menu each have one filled main button.
- Tick boxes and switches have a larger click area (24 px), and the corner task card moves out of the way when the keyboard focus would be under it.
- Settings are kept safe from a crash or power cut while saving: a last good copy is kept, and a cut-off settings file is put back from it.
- Restoring a scheduled task that runs with high rights (as SYSTEM or highest privileges) checks its backup wasn't changed, and the confirmation says what each task runs.
- As administrator, Also Clean folders can't point into ProgramData or another person's profile.
- New Startup Watch tells Kodiak Cleaner's own entries apart by their full path.

### Fixed
- Shredder refuses the root of a linked folder, Drive Wiper's Stop checks it's still the same disk, and drives without a Recycle Bin get a caution before files are removed.
- Scheduled task changes read both of Windows' output streams and give up after a minute instead of hanging; Startup's Refresh no longer freezes the window.

## [0.9.80 Beta] - 2026-12-23

### New
- Snaps back where you left it: Kodiak Cleaner remembers where you snapped its window. Restore it after maximizing and it goes right back to the half, quarter or screen edge you snapped it to, not the size it had before you snapped it. Maximize it on another screen and it snaps the same way there, and if you close it maximized it remembers that place for next time.
- Check My PC, Crash and Wake History, Drive Health, Registry, Large Files, Empty Folders and Duplicate Finder are laid out like the Troubleshooter: the question, a short answer and the big glass Scan Now (Check Now) in the middle, and the results below only after a scan. Registry has Scan and Fix under it, Empty Folders has Find and Remove.
- Progress bars fill up as the work goes instead of only sliding, on every tool that can count how far it has got (Check My PC, Crash and Wake History, Registry, Large Files, Empty Folders, Move to a New PC, Disk Analyzer and the rest), and the time line under them starts with the percentage ("42% · 1:05 elapsed"). The ring around Scan Now fills the same way.
- Advanced sections: Registry (Look For and the backups), Large Files (At Least and Show Up To), Empty Folders (Search In), Check My PC (Open Reports and Fix What It Can), Integrity Check (each check's own buttons, Look for Bad Sectors, Windows' messages and Open Reports) and Program Updates (Open Reports).
- Troubleshooter, under Tools: pick what's happening (All, Power and Sleep, Network Drops or Crashes or Restarts) and click Scan Now. It reads Windows' own logs and tells you whether the trouble is sleep and power, the network, a driver or the hardware, with the log entries behind it, what to try and a button to the tool that helps. Network drops while the PC sleeps, wakes or restarts are normal and aren't counted.
- Troubleshooter's Does It Really Sleep? answers whether the PC goes to sleep by itself, how long it slept, what woke it, what's keeping it awake right now (as administrator), and its sleep and screen timers. Watch from Now in Advanced reads only what happens after you press it, to test sleep or a drop that comes and goes. Copy Results gives the whole answer as text, and every run saves a report.
- Troubleshooter's What's Happening? starts at All, which scans for every kind of problem at once; pick Power and Sleep, Network Drops or Crashes or Restarts to look at one first.
- Troubleshooter's Scan Now shows how far it has got: a ring around the button fills as it reads each log, with the percentage on the button, and the magnifier circles gently while it looks (only while scanning, and not with Animations turned off). The magnifier is drawn so it sits right in the middle, a little thicker.
- Troubleshooter's events and likely causes each have Dismiss: Hide for Now hides one you've fixed or already know about until it happens again, and Never Show Again hides a long-standing issue for good. Advanced lists what you dismissed, with Show Again and Show All Again.
- Troubleshooter is simpler: one centered column (what's happening, a short answer, then a big Scan Now with a larger magnifier), nothing below it until it has run, and Simple shows one list of what happened. The tabs, Open Reports and the settings are in Advanced.
- Opening a tool no longer starts its scan: Troubleshooter, Check My PC, Drive Health and Crash and Wake History wait for their button. Lists such as Task Manager, Startup and the drive pickers still show on opening.
- Troubleshooter's Scan Now button is glass: a lighter top, a soft sheen and a gradient outline, worked out from each theme's own red.
- Troubleshooter's Power and Sleep covers every power problem, not only sleep: the PC losing power or turning off without shutting down, being turned off with the power button (usually after freezing), the battery running out or running low, going off while asleep, and not going to sleep by itself.
- Troubleshooter's Scan Now is a large red round button in the middle of the page, under the short answer, with the results below it.
- Troubleshooter's What Happened lists each event with a red mark (serious: blue screens with their stop code, hard shutdowns, hardware errors) or a yellow one (warnings: graphics driver resets, drive problems, network drops while in use, adapter resets, address and name lookup problems, Wi-Fi that couldn't connect, crashed services and programs, waking right after sleeping), when it happened, what it means in plain words and its likely causes. Simple shows just that; Advanced adds what to try, the log entries behind each event with Windows' own words, the Timeline and the settings.
- KodiakCleaner.exe /troubleshoot does the same from the command line (/days:, /sleep, /network, /crashes, /all).

### Fixed
- Crash and Wake History: the reason the PC went to sleep is now read correctly (left idle, power button or lid, a program or the Start menu, low battery). Before, an idle sleep could show as the sleep button.

### Changed
- The filled main button sits last on the right on every page now, as 0.9.79 started: Check My PC (Full Tune-Up), Disk Analyzer, Integrity Check (Check and Repair), Defrag and TRIM (Refresh just left of Optimize Drives), Privacy Switches, Scheduled Tasks (Disable Selected), Program Updates (Update All), Services (Service Options), Duplicate Finder (Remove Extra Copies), Archives and Discs (Open…) and Choose What Starts (Turn Off the Rest).
- Times under a second read "under a second" instead of 0:00 in the time guide and the Last Run line ("Took under a second, about your usual").
- Faster start: each tool is set up the first time you open it, not all at once when Kodiak Cleaner starts, and the window shows before the Tools list in the sidebar fills in.
- Resource Watch, Fonts and Drive Health show their page at once and fill in their lists and charts a moment later.
- Accessibility: text stays readable on selected and hovered rows and the green Healthy chips in every color scheme, accent and Night Light, and button labels on filled buttons too; screen readers now read result lines and notices when they appear. The website no longer cuts off text on narrow phones.

## [0.9.79 Beta] - 2026-12-22

### Changed
- Settings: Guards & Lock and Contact & Feedback are now Guards and Lock and Contact and Feedback, like every tool name.
- Built-In Apps: tick the apps to remove, as on Programs and Startup, then click Remove Selected. Right-click still removes the highlighted ones.
- Every page's filled main button sits last on the right: Scan and Fix on Registry, Choose What Starts on Startup, Restart and Time on Boot Timer. Disk Analyzer has one filled button (Scan the Windows Drive).
- Refresh always shows its name, on Programs, Deleted File Recovery and Sector Viewer too.
- Opening backups is always Open Backups, with a folder icon. Browser Extensions' Show Folder is now Open Folder.

### Fixed
- Fonts, Services and Right-Click Menu Cleanup: the Show Windows' Own switch now has its name beside it (it showed as a bare switch).
- USB Writer: From a Link and Use Image Open in Archives no longer run off both edges of the Select Image step; they sit on two lines.
- Mass Rename: the folder box and buttons at the top no longer stretch tall beside Simple and Advanced.
- Services: Service Options lines up with the other buttons, and Start, Stop, Restart and Service Options are grayed out until a service is highlighted. Remove on Built-In Apps, Fonts and the Hosts File tab works the same way.
- Defrag and TRIM: a drive's status ("Ready") lines up with the rest of its row.
- Deleted File Recovery and Sector Viewer: the Refresh button is a small icon button, as on Programs and Startup, and the summary no longer touches Find Deleted Files.
- Disc Burner and Audio CD: the Advanced button says Advanced, as on every other tool.
- Empty Folders: Select All and Clear sit 12 apart like every other pair of buttons.
- Task Manager, Hash Checker and Choose What Starts: every right-click entry has its icon, and Hash Checker's list is A to Z.
- About: the version line reads "Version 0.9.79 Beta · Released Dec 22, 2026".
- Empty lists: buttons that open a file picker end in "…", like the same button at the top of the page.
- The time guide at the bottom of Registry, Boot Timer, Large Files, Empty Folders, Mass Rename and Drive Wiper names the buttons you see (Scan for Issues, Fix Selected, Back Up Now, Restart and Time, Remove Selected, Load Files, Undo Last Rename, Wipe).
- Undo Center no longer repeats its heading under it; the FAQ names USB Writer's Show Non-USB Drives switch correctly.
- Wording: small words in names stay lowercase (Starts with Windows, Remove from Startup, Run as Administrator, Unlock with Windows Hello and others), American spelling throughout (license, recognize, gray), and counts read "1 file" or "2 files" instead of "file(s)".

## [0.9.78 Beta] - 2026-12-20

### New
- Settings > About > Report a Problem, right under the update check: Send Error Report (shows every word first and sends it to Ted only when you press Send), Save as ZIP and Send Feedback.
- Safe Mode (Settings > Advanced > Safe Mode): Restart in Safe Mode opens Kodiak Cleaner with the settings that draw effects or run in the background paused for that run (Window Style, Animations, Night Light, Rainbow Progress, Text Size, Snap the Window to Screen Edges, Ready the Tools You Use Most, Game Mode, Guard My Choices, new startup program alerts, the moving cleaning icon, Resource Watch, Hidden Activity checks and the CPU readout by the clock). Your settings are kept: Restart Normally turns them all back on, and Paused Settings lets you keep any of them off. The ones you changed since Kodiak Cleaner last closed normally are listed first as the likely cause. Start in Safe Mode keeps every start in Safe Mode until you turn it off. After Kodiak Cleaner closes unexpectedly, its pop-up offers Restart in Safe Mode, and two closes in a row while starting turn Safe Mode on by themselves (Turn On Safe Mode After Crashes). Safe Mode never changes anything in Windows. /safemode starts it from the command line or a shortcut.
- Guard My Choices (Settings > Guards & Lock, on): like Startup Guard, for your other choices. Privacy Guard turns a privacy switch you turned on back on when Windows or an update turns it off. Built-In Apps Guard removes again an app you removed that a Windows update brought back (Get It Again lets it stay). Hosts File Guard tells you when another program changes the hosts file and offers Put It Back. Browser Guard tells you about a new browser extension, home page, start page or search engine. They look while Kodiak Cleaner is open or in the tray; each can be turned off on its own, and Open Reports shows what they did.
- Kodiak Lock (Settings > Guards & Lock > Lock Risky Tools): pick a PIN or password, and Drive Wiper, Driver Cleaner, File Shredder, Programs, Registry and Settings ask for it before they open, or for Windows Hello where it's set up. Choose the tools, Lock Again After (Right Away to 1 hour, or until Kodiak Cleaner closes), Change PIN and Lock Now. Turning it off or unlocking a tool asks for the PIN first, and from the command line a locked tool can only list. It keeps people who share the PC out of the risky tools; it isn't a replacement for your Windows password.
- Startup: Choose What Starts replaces the Keep List. Tick Allowed for every startup program, startup task and service that should start with Windows; Turn Off the Rest turns off everything else that's on, and Allow Everything That's On ticks Allowed for all of it in one click. Open it from Startup, Scheduled Tasks or Services.
- Startup: allow a publisher. When a new startup program shows up, choose Allow This Publisher and everything signed by the same publisher may start without asking again; Choose What Starts has a Publisher column, Allow This Publisher on the right-click menu, and Advanced > Allowed Publishers to take one off. Only signed programs have a publisher, read from the signature (never from what the program says about itself).
- Startup: Kodiak apps are always allowed. Kodiak Cleaner, Kodiak Snap and the other Kodiak apps never pop up as new startup programs and are never turned off by Turn Off the Rest.
- Startup Guard keeps off a program that keeps coming back. Once a program turns itself back on after being turned off or removed (Came Back shows how often), its Startup Guard tick asks whether to keep it from starting again. Every place it starts from is turned off now with Windows' own switch, and Startup Guard, a small task that runs when you sign in and again three minutes later, turns it off again wherever it put itself back and tells you. OneDrive, for example, is turned off in its startup entry and its scheduled task together. Tick it in Choose What Starts or right-click an entry on the Startup page; untick it to undo. Hover a row to see every place it starts from.
- Startup now lists Run Once entries, policy entries and Microsoft Store apps' own startup tasks too. Store apps are turned off as if from Windows Settings, so the app can't turn itself back on; Run Once and policy entries have no off switch, so they can only be removed (backed up first).
- Settings > Appearance > Light or Dark is now Light, Medium or Dark, with Medium in between: softer mid-tone colors with light text (warm brown in Honey, slate blue in Lagoon), for when Light feels too bright and Dark too dark. It works with every color scheme and accent color.
- Night Light (Settings > Appearance): a blue-light filter that warms every color in Kodiak Cleaner, over Light, Medium or Dark, keeping your color scheme and accent color, with text as readable as before. Choose Gentle, Warm or Warmest, and turn on Only at Night to have it come on by itself from 9 PM to 7 AM, or the hours you pick.
- Window Style (Settings > Appearance): Solid (as before), Gradient with soft accent tints, and with a Supporter code on Windows 11, Glass, Gradient Glass and Liquid Glass. The glass styles let your desktop show softly through frosted panels, title bar included; Liquid Glass adds rounder corners, bright edges and a soft light on the card under the pointer. Glass Backdrop picks Mica (soft, tinted by your wallpaper) or Acrylic (blurs what's behind). Text stays easy to read in every style, color scheme and mode.
- The title bar now stands apart from the page in every mode and color scheme: on Windows 11 it's a shade darker than the page (a shade lighter on a very dark page) with the theme's text color, and a thin line runs under it.
- Settings > Cleaning > Your Own Folders: Also Clean adds a folder of your own to the Cleaner (every file, or only files matching a pattern such as *.log), each as its own ticked item under Your Own Folders. Never Clean keeps everything in a folder safe from every Cleaner item. Windows, program folders, Documents and the other main folders themselves can't be added to Also Clean.
- Use Defaults, always in view under the Settings list, puts every setting back to its default after you confirm. Nothing is deleted: backups, reports, logs, your Supporter code, scheduled cleanings, Cleaner history and Your Own Folders stay.
- Settings > Backups > Keep Backups For: Forever (as before), 30 Days, 90 Days or 1 Year. Older backups are deleted when Kodiak Cleaner starts, and the newest backup in each folder always stays.
- Settings > Backups > Where They're Kept > Change moves backups, logs and reports to a Kodiak Cleaner folder wherever you pick, such as another drive, then restarts. Use Default moves them back.
- Task Manager > Options: Update Speed (Every 5 Seconds, Every 15 Seconds or Paused) and Columns, to hide the process list's columns you don't need.
- Settings > Tools > Lists and Tables > Remember How Lists Are Sorted (on): click a column heading to sort a table, and it's sorted the same way next time.
- Large Files: Show Up To 500, 1,000 or 5,000 files (it always stopped at 500).
- Game Mode (Settings > General, on): while a game or another full-screen program is in front, Kodiak Cleaner steps aside. Pop-ups and notifications wait until the game ends, and so do scheduled cleanings, Drive Health's scheduled scans, the automatic move kit, Scheduled Update Check, Tools That Are Due and update installs. Games from Steam, Epic, GOG, Xbox, Ubisoft, EA, Riot, Battle.net, Amazon and itch count even in a window; Always Count as Games and Never Count as Games take programs of your own.
- Settings > Appearance > Motion: Animation Speed (Fast, Medium or Slow) and Follow Windows Animation Effects (on), to keep Kodiak Cleaner's animations even when Windows' are off.
- Accent Color: any color you like. The + after the swatches opens Add a Color: move Hue, Strength and Brightness (or type a color code such as #3A7BD5), see how buttons, switches and links will look, and Add Color makes it a swatch of its own and your accent. Like the built-in swatches, it's adjusted where needed so text stays readable in every color scheme and mode. Up to 8 of your own colors are kept; right-click one to remove it.
- Liquid Glass Accent (Settings > Appearance > Accent Color): one switch turns buttons, switches, chips and card edges into clear, pearly glass tinted with your accent color, any color at all. The glass is see-through with a lighter top and an edge that catches the light, and it works with every Window Style, color scheme and mode. Labels stay easy to read on it.
- Every color scheme now has the same rounded corners (Honey's): switching between Honey, Classic, Glacier and Lagoon changes only colors, so buttons, cards and fields keep their shape.
- The tray icon's tooltip and About now say which copy is running: Kodiak Cleaner 0.9.78 Beta (Installed), (Portable) or (Microsoft Store).
- Error reports: when something goes wrong inside Kodiak Cleaner or one of its tools, it's saved on your PC with a report you can send in one click. The pop-up offers Send Error Report (you see every word first), Copy Error Report and Save as ZIP, ready to attach to an email or the Contact Us form. If Kodiak Cleaner ever closes unexpectedly, or Windows reports that it crashed or stopped responding, the next start offers the same. Settings > Contact & Feedback > Error Reports lists every error, with Save Error Report as ZIP. A report holds only what's needed to fix the error (when, which tool, the error, where in the code and the last few pages opened); your files, folder names, user name, PC name, email and network addresses are removed. Nothing is ever sent on its own.

### Improved
- Even spacing everywhere: a status line with nothing to say yet no longer leaves a blank gap between the items around it (about 80 status lines across the tools and Settings).
- Left-clicking the tray icon now shows or hides Kodiak Cleaner, like its taskbar button: when the window is open and in front, a click minimizes it (into the tray when Minimize to System Tray is on), and when it's hidden, minimized or behind another window, a click brings it forward. A double-click counts as one click.
- Settings > General > System Tray > Clicking the Tray Icon and Double-Clicking the Tray Icon choose what each does: Minimizes the Window (a click's default), Closes the Window (into the tray, Kodiak Cleaner keeps running), Only Opens the Window, Runs the Cleaner or Does Nothing. A double-click is Same as One Click unless you give it its own job; then a single click waits a moment to see whether a second click follows.
- Choose What Starts opens smoothly: it reads startup programs, scheduled tasks and services at the same time in the background, instead of pausing the window while every scheduled task was read. Scheduled Tasks and the Startup page read tasks in the background too, so they no longer stutter when they open or when Choose What Starts closes.
- Settings > Cleaning > Keep Recent Files For: 1 Day, 1 Week or 1 Month, for Keep Recent Recycle Bin Files and Keep Recent Temp Files (they were fixed at 24 hours).
- Settings > Cleaning > Safety > Skip Programs That Are Open (on, as before): turn it off to clean a program's files while it's running; files it's using are skipped. A browser's history and download lists always wait for it to close.
- Tools remember their choices between runs: Duplicate Finder's where to look, minimum size, name and likeness options; Large Files' folder and size; Crash and Wake History's time span and program crashes; Services' Show Windows Services; and Hash Checker's type shown.
- The "still running here" reminder by the clock now shows only once ever, the very first time you close the window to the tray, instead of once every time Kodiak Cleaner starts. To never see it at all, turn off Still Running in the Tray under Settings > General > Pop-Ups and Alerts > Notifications > Choose.

### Look
- More room between buttons everywhere: buttons sit further apart, and a row of buttons that wraps in a narrow window leaves space between the rows instead of stacking them on top of each other. Pop-up buttons wrap the same way, and the Close and Save as ZIP buttons in Error Reports no longer stretch.

## [0.9.77 Beta] - 2026-12-17

### Improved
- Windows Update Repair: Repair Windows Update now runs the steps ticked under Advanced, and the ticks are remembered. The button says which set it runs, (Default), (All) or (Custom), and hovering over it lists the steps. Select All ticks every step and Use Recommended puts the default steps back.
- Windows Update Repair: a new default step, Reset the Update Schedule, sets aside Windows' update schedule (UpdateStore) so Windows makes a fresh one. The Update Orchestrator service is stopped and started with the others, and Windows is asked to refresh its update settings afterwards.
- Network Repair: Repair the Network now runs the steps ticked under Advanced and remembers them; the button says (Default), (All) or (Custom) and hovering lists the steps. Full Network Reset is never remembered, so it has to be ticked each time. Select All replaces Run Ticked Steps.
- Defrag and TRIM: one Optimize Drives button runs the ticked drives, every drive that can be optimized to start with, and says All or Custom. It replaces Optimize All Drives, which ticked every drive again, and Optimize Selected.

### New
- Move to a New PC keeps a record of everything: every kit now holds Everything on This PC, a page (and a plain text copy) listing your folders and how big they are, programs, startup programs, scheduled tasks, services and drivers you added, printers, network drives, Wi-Fi networks, browser extensions, fonts you added and the hardware, with a short checklist at the top. It never shows a password or the product key. Kits also carry Kodiak Cleaner's settings and the hosts file, programs, registry, scheduled tasks and startup backups (Advanced > Include Kodiak Cleaner's Settings and Backups).
- Move to a New PC on the new PC: Restore Everything adds the Wi-Fi networks, puts the backups back (keeping any already there) and restores the settings after backing up yours, in one go. Open the Full Record opens the old PC's record in your browser. Add the Wi-Fi Networks Only does just the networks.
- Move to a New PC > Advanced > Save Kits To: choose a folder (a USB drive, another drive or a network share) and Make a Move Kit saves straight there with no questions, keeping the newest 3 (Kits to Keep) and never touching other files. Make a New Kit Automatically saves a fresh kit there every week, 2 weeks or month at noon, even while Kodiak Cleaner is closed (automatic kits leave Wi-Fi passwords out). `/movepc make` takes a folder too, with `/keep:N` and `/nokodiak`.

### Fixed
- Deleted File Recovery: large NTFS drives, such as a busy C: drive, no longer stop with "the file table couldn't be read". Drives with large clusters (FAT32 and exFAT) are read in small pieces.
- Network Repair: drivers that Windows layers on an adapter (like QoS Packet Scheduler) are no longer listed as adapters.
- Windows Update Repair: Reset the Signature Store no longer stops with "access denied" when Windows starts Cryptographic Services again by itself during the repair. It stops the service again and tries up to 5 times, and clearing the download cache does the same for the Windows Update service.

## [0.9.76 Beta] - 2026-12-16

### New
- Reports for more tools: Network Repair, Crash and Wake History, Check My PC, Defrag and TRIM, Driver Backup, Driver Cleaner, Deleted File Recovery, Program Updates and Move to a New PC now save a short report of each check, repair or change you start in the Reports folder, and each page has an Open Reports button. Reports are kept as long as Keep Reports and Logs For says.
- Network Repair: when the internet stops working, one button runs Windows' own fixes in order (clear the DNS cache, get a new address, reset Winsock and TCP/IP), after backing up the network settings. Advanced lets you pick each step, including turning off a proxy, restarting the network adapters and Windows' full Network Reset, and says which ones finish after a restart. Repair the Network tests the connection first (adapter, address, router, DNS, website names, the internet and proxy), says what it found, and tests again afterwards to show what was fixed; Test the Network runs the test alone. The page scrolls, so Advanced is never cut off.
- Crash and Wake History: one button shows why the PC crashed, restarted on its own, went to sleep or woke up, from Windows' own logs. Blue screens get their stop code in plain words and what to try. Keeping It Awake shows what stops the PC sleeping right now. Advanced: look back 7, 30 or 90 days, program crashes, which devices may wake the PC (each a switch) and wake timers.
- File Shredder: drop files or folders on it and click Shred Files to delete them so they can't be brought back. Each file is written over, renamed to random letters, emptied and deleted. Advanced: 3 or 7 passes, and a switch that adds Shred with Kodiak Cleaner to File Explorer's right-click menu (off until you turn it on; removed on uninstall). Windows, program and profile folders are refused.
- Driver Backup: one button saves every driver that didn't come with Windows, with a list and a Restore Drivers file that puts them all back after a fresh install of Windows. Advanced: back up only some drivers, save to a USB drive, and restore from a backup.
- Move to a New PC: Make a Move Kit saves one ZIP with your saved Wi-Fi networks and passwords, your Windows product key and the list of your programs. On the new PC, Open a Kit adds the Wi-Fi networks and shows the programs and key. Advanced can leave the passwords or the key out. Nothing is uploaded.
- Deleted File Recovery: pick an NTFS drive and click Find Deleted Files to see files that were deleted, even after the Recycle Bin was emptied, each with its chance of coming back. Tick them and Recover Ticked Files copies them to a folder on another drive, so nothing on the searched drive is overwritten.
- Closing during a task asks first: Pause and Resume Later, Cancel Task and Close, or Keep Running (the default). Pause and Resume Later saves where a scan or check is and offers to carry on the next time Kodiak Cleaner opens: Hash Checker keeps the files already hashed, Drive Health's Deep Scan skips the drives already read, and Disk Analyzer, Duplicate Finder, Empty Folders, Large Files and the Cleaner's Analyze start again on the same places. Tasks that change things, like cleaning or wiping, can't be paused; Cancel Task and Close stops them cleanly. Settings > General > Running Tasks has the switch, what to do without asking, how long paused tasks are kept and whether they resume right away.
- Each new tool has its own command too: /network, /crashwake, /shredder, /driverbackup, /movepc and /recovery (see Settings > Help > Command Line).
- First Run Check: the first time a new version starts, Kodiak Cleaner quietly tries the reading parts of its newer tools (Windows Update Repair, Remove Old Driver Versions, Drive Speed Test, Network Repair and, as administrator, restore points and Deleted File Recovery's drive read) and saves what it found in Reports\First Run Check. It changes nothing, uses no internet and runs only while Keep an Activity Log is on.
- Windows Update Repair: when updates fail or get stuck, Repair Windows Update makes a restore point, stops the update services, sets the download cache and the update catalog aside and starts the services again. Advanced lets you pick the steps, including a deeper repair of Windows' own files (takes longer), and Remove Old Copies deletes the set-aside folders once updates work again. Command: /windowsupdate.
- Driver Backup: Remove Old Driver Versions (Advanced) lists older copies of drivers that no device uses any more and removes them, after saving them in a backup with a Restore Drivers file. The newest version of each driver and every driver in use are always kept, and a copy counts as old only when newer versions cover every device it was made for (some makers ship one file name for several chips).
- Drive Health: Speed Test measures how fast a drive writes and reads, past Windows' cache, and how quickly it finds small files, then says whether that is normal for the kind of drive. The test file is deleted afterwards. Also on the right-click menu and as /drivehealth speed D:.
- Deleted File Recovery now also reads FAT32 and exFAT drives, like memory cards and USB sticks.

### Improved
- Related settings are together: Settings > Advanced > Administrator Rights now holds Start as Administrator Without Asking with Always Start as Administrator and Skip UAC; Registry Backups moved onto the Backups page (was Application) with your settings, backups, logs and reports; Run Kodiak Cleaner From the Command Line and Show Progress on the Command Line open Settings > Command Line; and the Sidebar card on Settings > Tools holds the sidebar width, Favorites Order, Group the Tools and which tools show. Defrag and TRIM's Refresh button sits at the right end.
- Report buttons are together: Open Reports now sits right beside Save Report on Drive Health and Update History, the Cleaner's Cleaning Reports button moved up beside Save Report, and Open Reports sits beside Export Report on System Information, with Copy to Clipboard in the same card. Cleaning Reports' folder button is called Open Reports too, and Deleted File Recovery's has its folder icon like the rest.
- The activity log now notes a Drive Speed Test that fails, a Deleted File Recovery search that fails or is stopped, Windows Update Repair steps that were skipped, and Keep Running in the question before closing, so a problem can be traced afterwards.
- File Shredder, Privacy Switches and Mass Rename save a report too, each with an Open Reports button. File Shredder's report gives the counts and names only files that couldn't be shredded, never the ones it shredded. Mass Rename's lists each old name beside its new one, including Undo Last Rename. Privacy Switches' lists what changed and every switch as it is now.
- Keep Reports and Logs For now also covers each tool's reports, which are cleared when Kodiak Cleaner starts as well as when the next one is saved.
- Privacy Switches: the count above the list is right straight after turning one switch on or off (it was one behind).
- Right-Click Menu Cleanup shows each entry's real name, the one the menu shows, with its entry name beside it. Names Windows keeps as "@file.dll,-123" are now read the way File Explorer reads them, and add-ons show the name their program registered instead of a short key name. Search finds either name, and /rightclick lists both.
- Install Update now does it all in one click: after the new version downloads and passes its check, Kodiak Cleaner closes by itself, installs it silently with no installer window and opens again. It no longer asks "Close Kodiak Cleaner and install it now?" first. It only asks if a scan or clean is still running. If Kodiak Cleaner isn't running as administrator, Windows' permission prompt is the only thing you see.
- The sidebar headings are regrouped so related tools sit together: Programs and Apps, Privacy and Security, and Backup and Moving.
- File Shredder and Integrity Check have their own icons instead of sharing one with Cleaner and Check My PC.
- Move to a New PC opens on a USB drive when one is plugged in, and warns before saving Wi-Fi passwords or the product key to a OneDrive, Dropbox, Google Drive or iCloud folder, which would upload them.
- File Shredder also writes over the hidden extra parts some files carry, leaves files that are only online (not on this PC) alone instead of downloading them, and notes when a compressed file may leave old copies behind.
- Cleaner: new item Unfinished Kodiak Cleaner Copies removes part files left behind when a recovery or CD rip was stopped.
- Crash and Wake History says what it shows while its lists are empty, and short columns in tables keep their width when the window is narrow.

### Fixed
- A copy of Kodiak Cleaner running as administrator no longer runs a cleaning, schedule or update check handed to it by a start that wasn't. That start now does the work itself with its own rights.
- Opening Kodiak Cleaner again from the system tray puts the window back exactly where it was, at the same size. A window snapped to the screen's edges stays on them, even if the taskbar moved in the meantime. It used to come back a few pixels in from the edge, or at its size from before you arranged it with Windows Snap.
- The window also opens exactly at the edge next time you start Kodiak Cleaner, instead of a few pixels in.
- Apps and Updates > Built-In Apps no longer lists pieces of Windows that other apps run on (Windows App Runtime, Visual C++ and XAML libraries), which showed up with names like "0-x6" and "8". Removing one would break the apps that use it. Any app whose package name ends in a version number now shows its name with the version, never the number alone.
- Deleted File Recovery checks that you aren't recovering to the same drive by the drive's own ID, so a drive with two letters is still caught, and no longer leaves a part file when you stop it. Ripping a CD doesn't either.
- Restore Drivers works from a folder whose name has an apostrophe in it.

## [0.9.75 Beta] - 2026-12-14

### New
- Notifications can be turned off in one touch: the switch beside Notifications in Settings > General > Pop-Ups and Alerts stops every notification Kodiak Cleaner shows by itself. Answers to something you click, like Check for Updates, still show.
- Choose which notifications you get: Choose (was Change) lists each kind with its own switch: Cleaning Stopped for Safety, Drive Almost Full, Drive Health Problems, Resource Watch Alerts, Startup Items to Review, Still Running in the Tray, Tools That Are Due and Updates. With Updates off, a new version found by the automatic or scheduled check no longer shows the banner at the top; Settings > Updates and About still have it. These replace the Good News, Updates and Progress, and Warnings switches; anything you had turned off stays off.
- Settings > Updates has a new switch under Download and Install Updates Automatically: Install Right Away When Running as Administrator (off by default). When Kodiak Cleaner runs as administrator, Windows doesn't need to ask for permission, so a downloaded update installs on its own instead of waiting for you to close Kodiak Cleaner. It waits until nothing is running and the window is in the tray, minimized or hasn't been used for 10 minutes, installs with no installer window, then opens Kodiak Cleaner again the way it was and says "Kodiak Cleaner updated itself to" the new version. When Kodiak Cleaner isn't running as administrator, nothing changes: the update installs when you close it.

### Improved
- Kodiak Cleaner no longer flashes a white window while it opens. As soon as you start it, its place on the screen fills with your accent color and says "Loading", with the Kodiak Cleaner icon, until the window has drawn itself, and then the window appears in one step. The same happens the first time you open it from the icon by the clock if that takes more than a moment.
- Settings search: Recent now shows only the 2 settings you opened last, instead of up to 5, so the top of Settings stays short.
- Settings > Application: Open Folder now sits beside the Backups, Logs and Reports title, so the folder in use is one touch away. Where They're Kept and its location stay underneath.
- How long notices stay is now under Advanced in the Notifications pop-up, which remembers whether you left it open, and the pop-up scrolls on small screens.
- You can now highlight and copy text in Settings > FAQ: drag over a question or answer, then press Ctrl+C or right-click and choose Copy. Right-click > Select All picks the whole paragraph. The same works in the Terms of Use, the Privacy Policy and Why It Was Made.

### Fixed
- Settings > Undo Center scrolls again. The mouse wheel did nothing while the pointer was over its cards, so the ones further down could only be reached by dragging the scroll bar. Now the wheel scrolls the page from anywhere on it, like every other Settings page.

### Improved
- Updates now install silently: no installer window at any point. When you close Kodiak Cleaner with an update waiting, it installs in the background and Kodiak Cleaner starts again by itself in the system tray, with a small notice by the clock saying it was updated. Restart to Update and Install Now still bring the window back, and an update from the tray menu leaves it the way it was. If Kodiak Cleaner isn't running as administrator, Windows' permission prompt is the only thing you see; if you say no, Kodiak Cleaner starts again on the version you had.

## [0.9.74 Beta] - 2026-12-14

### New
- Settings > General has a new switch under Start Kodiak Cleaner When Windows Starts: Start as Administrator Without Asking. When you sign in, Kodiak Cleaner opens with administrator rights and Windows doesn't ask for permission. It starts the same way as before, then hands over to a task that only Kodiak Cleaner's installed copy can use. A short warning under the switch says that Kodiak Cleaner will start as administrator automatically. Turning it on or off needs administrator rights, and it's only in the installed (MSI) copy.

### Improved
- Settings tidy-up: settings that belong to another now sit right under it with the small arrow. Show Running Tasks First is under Open To, Restore Favorites is under Favorites Order, and Skip the User Account Control Prompt is under Always Start as Administrator (it only matters when every start asks for the rights; if you had it on by itself, Always Start as Administrator is turned on for you, so nothing changes).
- Every Settings card now starts with a short line saying what it's for (Color Scheme, Danger Warnings, Motion, Toolbars and Before You Uninstall had none), all in the same style, and a few descriptions were reworded to match the rest.

### Fixed
- With Skip the User Account Control Prompt on, Windows still asked for permission when Kodiak Cleaner started at sign-in, and when it was opened on a page from the jump list. Those starts now go through the no-prompt task too.

## [0.9.73 Beta] - 2026-12-14

### Faster
- The menu of the icon by the clock now opens in a window of Kodiak Cleaner's own that is made once and kept ready, instead of a see-through pop-up that Windows had to make and draw from nothing on every right-click. That pop-up could still take about 3 seconds to appear on some PCs. The menu looks and works the same, with rounded corners on Windows 11.

## [0.9.72 Beta] - 2026-12-14

### Faster
- The menu of the icon by the clock is now built a few seconds after Kodiak Cleaner starts, while nothing else is going on, so the first right-click only has to show it. After an update it took over 3 seconds to appear.

### Improved
- When Kodiak Cleaner's window is busy for 2 seconds or more, the activity log now names the job that kept it busy, so whatever still slows it down can be found and fixed.

## [0.9.71 Beta] - 2026-12-13

### Faster
- Opening Kodiak Cleaner from the Start menu, the desktop or the taskbar while it's already running in the system tray now brings the window straight back. Before, the new start loaded its settings first and, with Skip UAC on, started yet another copy through Task Scheduler before handing over, which took several seconds.
- When the window is slow to come back that way, the activity log now times it from the moment you started it, not from when the running copy heard about it.

## [0.9.70 Beta] - 2026-12-11

### Faster
- Started in the system tray, Kodiak Cleaner now gets its window ready a few seconds after starting, without showing it, so the first click on the tray icon only has to draw it.

### Improved
- Every notice now hides by itself after the time you choose (2 minutes unless you change it), counted from when it appears, even while Kodiak Cleaner is in the system tray (it only waits while you're pointing at it), and not just some of them: the line under Check for Updates on About and Settings > Updates, the update banner, the notice bar, the pop-up by the clock and Windows' own notifications, including "Kodiak Cleaner is still running here".
- Settings > General > Notifications > Change: Hide Notices After is now a drop-down from 10 seconds to 1 hour (10 and 30 seconds, 1, 2, 5, 10, 15 and 30 minutes, 1 hour), plus Until I Restart Kodiak Cleaner and Never Hide Them, which keeps a notice until you close it, even after Kodiak Cleaner restarts.
- When the tray menu or the window is slow to appear, the activity log now says where the time went (waiting, showing, laying out, drawing), and it notes any time Kodiak Cleaner's window was busy for 2 seconds or more. This helps find what still slows a PC down.

### New
- Keep Warnings Until I Close Them (Settings > General > Notifications, off by default): warnings, like a drive that's almost full, stay until you close them while good news and updates still hide by themselves.
- Clear Notices When the Window Closes or Minimizes (same place, on by default): notices still showing are dismissed when you close Kodiak Cleaner to the system tray or minimize it, so it comes back clean.

## [0.9.69 Beta] - 2026-12-11

### New
- Snap the Window to Screen Edges (Settings > General > Window, on by default): when you drag Kodiak Cleaner's window, or one of its edges, within a few pixels of the edge of the screen, it snaps right onto it and stays there, so it doesn't slide over the taskbar or onto another screen by accident. Push well past the edge to move it to another screen, or hold Shift while dragging to move it freely. Under it, Snap Distance (Small, Medium or Large) sets how close is close enough, and Moving to Another Screen sets how far you push past the edge before it lets go, or keeps it on its screen unless you hold Shift.

## [0.9.68 Beta] - 2026-12-11

### Fixed
- After Kodiak Cleaner had been in the system tray a while, the tray menu could take about 10 seconds to open, and the window could take up to a minute to come back or seem frozen. To keep its memory low in the tray, Kodiak Cleaner pushed everything it had in memory out to Windows, including what it needs to draw the menu and the window, and Windows then had to read it all back from the drive. Now it only gives back memory it really isn't using, so the menu and the window come back at once.

### Improved
- Lower memory in the system tray without the wait: once the window has been in the tray for 30 seconds, every tool except the page it opens to (Settings > General > Open To) and your two most used tools is let go and its memory freed. After you open the window, the others get ready again quietly, the ones you use most first. Tools that are busy (a scan, a wipe, a burn) are never let go. Optimized Mode, or Unused Tools Give Back Memory set to Never, keeps every tool ready as before.
- If the tray menu or the window ever takes more than a second to appear, the activity log notes how long it took.

## [0.9.67 Beta] - 2026-12-11

### New
- Send a Report Directly (Settings > Contact & Feedback): if you'd like to help, Send Usage Report sends Ted which pages and tools you use and how often, how many days you've used Kodiak Cleaner, your version, Windows and a few settings. Send Log Report sends the errors Kodiak Cleaner logged in the last 14 days, and under Advanced you can add this month's whole activity log or the newest run log. Each button first shows the whole report, word for word, with your user folder, user name and PC name replaced; you can add a note and an email address if you'd like a reply. Nothing is sent until you press Send, and nothing is ever sent on its own. Clear Usage Counts (under Advanced) starts the counts again from zero.
- When something goes wrong inside Kodiak Cleaner, the pop-up now offers Send Log Report beside Report a Problem.

### Privacy
- The Privacy Policy explains what a Usage Report and a Log Report hold, where they go (the Kodiak Cleaner website emails them to Ted and keeps nothing) and how to have one deleted.

## [0.9.66 Beta] - 2026-12-11

### Faster
- Analyze in the Cleaner reads up to four items at once instead of one after another, and takes each file's size and date from the folder listing instead of asking the drive about every file a second time. Analyzing many items, and items with big caches, finishes sooner. The same goes for scheduled cleanings, cleaning when Windows starts and the command line. Items that run Windows' own tools still run one at a time.
- Large Files reads a whole drive from its file table when Kodiak Cleaner runs as administrator, as the Disk Analyzer and Duplicate Finder already do, and otherwise reads several folders at once.
- Empty Folders searches about three times faster: it looks through several folders at once and only asks each folder what it holds, not about every file in it. It now shows how many folders it has looked in while it searches, and thousands of results appear at once and scroll smoothly (only the rows you can see are drawn).
- Duplicate Finder finds the same copies two to three times faster: it lists several folders at once and compares up to four files at once on SSDs and flash drives. On a hard drive it still reads one file at a time, in folder order, because reading several at once makes a hard drive slower. In-Depth searches compare pictures and likely pairs several at once too.
- Hash Checker reads the next part of a file while it works out the hashes of the last part.
- Kodiak Cleaner starts sooner and uses less memory: its parts are stored unpacked, so Windows reads them straight from KodiakCleaner.exe instead of unpacking them into memory at every start. The download stays the same size; the installed program takes about 140 MB instead of 69 MB.

## [0.9.65 Beta] - 2026-12-11

### Improved
- A check for updates that finds nothing new no longer flashes the update banner and takes it away. The banner keeps the answer, "You have the latest version" with the green checkmark (or why the check couldn't finish), until you click Dismiss or the Notifications time passes (2 minutes unless you change it in Settings > General > Notifications).

## [0.9.64 Beta] - 2026-12-10

### New
- Notifications (Settings > General > Pop-Ups and Alerts > Change): one pop-up to pick how long notices stay (30 seconds, 1, 2, 5 or 10 minutes, or until you close them; 2 minutes unless you change it) and what Kodiak Cleaner tells you about by itself: good news, updates and progress, and warnings. An answer to something you just clicked, like Check for Updates in the tray menu, always shows.

### Improved
- Check for Updates in the tray menu answers in a pop-up by the clock: "You're Up to Date" with the green checkmark, or what it found and how far the update has got. The pop-up shows even when Windows' notifications are off, and hides by itself after the Notifications time.
- Good news now looks like good news. "You have the latest version" and other notices that something went well show a green circle with a white checkmark, by the clock and at the top of the window, instead of the yellow warning sign that made them look like an error. Updates and other notes show Kodiak Cleaner's own icon or the info sign; only real problems, like a drive almost full, keep the warning sign.
- Notices at the top of the window, the update banner and the Ko-fi banner hide by themselves after the Notifications time, as if you'd clicked Dismiss. The time only counts while you can see the notice: it waits while Kodiak Cleaner is hidden or minimized, while your mouse is over the notice, and while an update is checking or downloading.

## [0.9.63 Beta] - 2026-12-10

### New
- Tools open instantly. A few seconds after Kodiak Cleaner starts, it gets the tools you're likely to open next ready in the background, one at a time and only while nothing else is going on: the page it opens to, the tools you've opened most lately and your Favorites. Their pages are built and their lists read (Startup, Programs, Services and the rest), so clicking one shows everything at once. Resting the mouse on a tool in the sidebar gets it ready before you click.
- Optimized Mode (Settings > Tools > Ready Tools, off by default): every tool is got ready when Kodiak Cleaner starts and kept ready, including Check My PC's and Drive Health's full checks. Read the Lists Again refreshes the lists of tools you aren't looking at every 15 minutes up to every 4 hours (never on battery or while a tool is working).
- Unused Tools Give Back Memory (Settings > Tools > Ready Tools): a tool you haven't opened for 30 minutes lets go of its page and list, and the memory goes back to Windows. The tools you're likely to use stay ready, and nothing a tool is doing or holding for you is lost. Choose 10 minutes, 1 hour or Never.

## [0.9.62 Beta] - 2026-12-10

### New
- Check for Updates in the system tray icon's menu (right-click the icon by the clock): one click checks for a new version, downloads it, checks the download, then closes Kodiak Cleaner, installs it and opens it again, with your settings kept. While it works, the menu item says how far it has got (Downloading Update (42%)), and the update banner shows the same when the window is open. If something is still running, like a scan or a wipe, you're asked first; Keep Open installs it the next time you close Kodiak Cleaner.

### Improved
- The update banner at the top of the window no longer shows on Settings > Updates or About. There, the Check for Updates button does the work and shows it (checking, downloading with its progress, then Restart to Update). On every other page the banner shows as before.
- Settings: a setting that belongs to the one above it, like Open As When Windows Starts under Start Kodiak Cleaner When Windows Starts, now has a small arrow leading into it from that setting, so it's clear the two go together.

### Fixed
- Size > Large is now clearly bigger than Medium at any window size: it starts at 115% and grows with the window up to 150% (a maximized 1920 by 1080 window is about 125%). Before, a normal or maximized window looked the same as Medium.

## [0.9.61 Beta] - 2026-12-10

### New
- Size (Settings > Appearance): Compact, Medium or Large. Compact draws everything a little smaller with tighter page edges, keeping the spacing between things, so every tool fits a small screen or window. Medium is the size you have now and stays the default. Large grows the pages with the window, so a big or maximized window is filled.
- The Time Guide line at the bottom of each tool page has an X to hide it. Turn it back on in Settings > Tools > Time Guide.

### Improved
- The update banner at the top of the window now shows what the update is doing in full words, with a thin progress bar along its top: checking the website, downloading (how much of how much), then checking the download. When it's ready, Restart to Update next to Dismiss closes Kodiak Cleaner, installs the update and opens it again. Dismiss only hides the banner; the download carries on, and the banner comes back when the update is ready. When a new version is found and isn't downloaded yet, Download Update gets it from the banner.
- Check for Updates (About and Settings) animates while an update downloads, however it was started: its arrow keeps dropping, a light sweeps across it and a line runs round its edge as far as the download has got. When the download is done it says Restart to Update.

## [0.9.60 Beta] - 2026-12-10

### New
- Report a Problem (Settings > Help > Contact & Feedback, was Report a Bug): one click copies a short problem report and opens the Contact Us form, so you only paste it in and press Send Message. The report has your Kodiak Cleaner and Windows versions and the recent errors from the activity log, with your user folder, user name and PC name taken out. When something goes wrong inside Kodiak Cleaner, the error message offers Report a Problem too. Nothing is ever sent by Kodiak Cleaner itself.

### Improved
- New versions now reach Winget, Chocolatey and the Microsoft Store by themselves, on the same day they reach the website.

## [0.9.59 Beta] - 2026-12-10

### Improved
- Time Guide: the line that says how long a page's jobs usually take (like Analyze, Clean and Fix the Registry on the Cleaner) now sits along the bottom of the page instead of the top, with the jobs spaced evenly across it. The corner card for work running on another page moves up so it never covers it.

## [0.9.58 Beta] - 2026-12-10

### New
- Every tool now says what it's doing while it runs. Under the progress bar (and in the corner card and Running Tasks) you see the step it's on in plain words, what that step means and how long it usually takes. Integrity Check names each of Windows' own steps, like "Step 4 of 4: Checking the change journal on C:", with estimates for your drive's size and type.
- Time Guide: a line at the top of each tool page says how long its jobs usually take. Kodiak Cleaner times every step on this PC, shows your own average next to it, and after a run says how long it took and whether that was faster or slower than usual (the first run just says how long it took). The times stay on this PC; open them from Settings > Tools > Time Guide, where you can also turn the line off.

### Fixed
- Integrity Check's Drive File System check no longer looks stuck at 99%. Windows' check reaches 99% before its last part (checking the drive's change journal), which gives no percentage and can take minutes on a busy drive. That part now has its own step, explanation and moving bar.

### Improved
- Drive File System checks finish sooner: Windows' online check now runs in its faster mode.
- Smaller download: Kodiak Cleaner no longer carries .NET's built-in messages in 13 other languages or the parts only a developer's debugger uses. The program is about 6 MB smaller and works the same.
- Kodiak Cleaner tidies up after itself in your Temp folder. Each version unpacked about 10 MB of its built-in Windows parts to Temp\.net the first time it ran, and those copies were never removed, so every update left one behind. Now only the copy in use is kept.
- Checking for updates and reading what an update brings use less data: the website's answers come compressed.
- Smaller download again: the icons by the clock (the tray icon, the CPU and Memory readout and the moving icon) and their menus are now drawn by Kodiak Cleaner itself instead of a whole extra Windows library. The program is about 8 MB smaller. The menus look and work the same.

## [0.9.57 Beta] - 2026-12-09

### Improved
- Settings are tidier. Every setting has its title and help on the left and its switch, dropdown or button on the right, and the dropdowns line up down each card.
- A setting that only works when the one above it is on now sits right under it, set in a little, and dims when it can't be used: Show the Paperclip under Adjustable Sidebar Width, Download and Install Updates Automatically and How Often to Check under Check for Updates Automatically, the schedule under Check for Updates on a Schedule, and When a Cleaning Is Big under Big Cleaning Safeguard.
- Settings > General has new cards by what you want to do: Opening Kodiak Cleaner (Open Kodiak Cleaner As, Open To, Show Running Tasks First, Start Kodiak Cleaner When Windows Starts), Pop-Ups and Alerts (the startup messages, new startup programs and low space), Settings Search, Sidebar, System Tray and Windows Integration.
- Start in the System Tray When Windows Starts and Start Kodiak Cleaner When Windows Starts were two switches for the same thing. Now there's one, Start Kodiak Cleaner When Windows Starts, with Open As When Windows Starts right under it (In the System Tray unless you change it). Close or Minimize to System Tray still turns it on for you.
- Cleaning settings are together: Save a Detailed Report of Background Cleanings, Show a Moving Icon While Cleaning Without a Window and Show Progress on the Command Line moved from General to Settings > Cleaning > Automatic Cleaning, next to Clean When Windows Starts.
- Tool settings are together: Settings > Tools now has Reminders for Tools That Are Due and Simple and Advanced Views (Open Tools In) above the list of tools in the sidebar.
- Settings > Application has titled cards (Backups, Logs and Reports, then Your Settings), and Keep Reports and Logs For moved there from General. Settings > Registry's card has a title too.
- The Archives and Discs Toolbar choice is on the right like every other dropdown, and Motion has a line between its two switches.

### Fixed
- Settings > Application didn't show Keep an Activity Log or Settings File unless Kodiak Cleaner came from the Microsoft Store.

## [0.9.56 Beta] - 2026-12-09

### New
- Running Tasks: when you open Kodiak Cleaner from the tray while something is still running, like a scan, a clean or a wipe, a Running Tasks window pops up with each task, its progress and time left, and an Open button that takes you to its page. Work that isn't finished yet, like an archive with changes not saved, is listed too. Right-click the tray icon and choose Show Running Tasks to see it any time.
- Open To (Settings > General > Window and System Tray): pick the page Kodiak Cleaner shows when it starts and each time you open it again from the tray. It's the Cleaner unless you change it; Last Page Used picks up where you left off. Show Running Tasks First turns the Running Tasks window on or off.
- Resource Watch: Hidden Activity, a new section that looks for things that are easy to miss. It checks two minutes after Kodiak Cleaner starts and every 6 hours while Resource Watch records, or when you click Check Now, and saves a report you can open later in Reports\Resource Watch. Simple shows only what's worth a look; Advanced shows every list.
- Hidden Activity: Services Added in the Last 30, 60 or 90 Days, each with the program it runs, its signature and its process now.
- Hidden Activity: Programs That Run On and Off, programs that start and end again within minutes, over several days, with why each one runs (a scheduled task, a service, a startup entry, part of Windows or the program that started it). Programs that don't appear in Task Scheduler or Startup are caught too. As administrator it also catches programs that run for under 5 seconds.
- Hidden Activity: Hidden Processes, a running process missing from Windows' process list, which programs rarely do and malware often does.
- Hidden Activity: Use No Program Accounts For, a warning when the processor is busy but no program in the list accounts for it, which can mean something is hiding.
- Hidden Activity: Crypto Miners, known mining programs and programs with mining settings or connections, with what to do about them.
- Hidden Activity: AI Tools and Programs That Watch, AI tools that are running and programs that used screen capture, the microphone or the camera in the last 7 days, with a note that they may collect information about your PC.
- Resource Watch: Kodiak Cleaner's Own Use, how much processor, memory and disk Kodiak Cleaner itself uses, with set limits. Over them it takes snapshots less often, hands unused memory back, and stops writing history for the day, and it notes a slow memory climb.
- A tray notification, at most once a day, when a miner, a hidden process or unexplained use is found (with Alert When a Flagged Program Starts on).

### Improved
- Settings search lists what it finds in its own titled sections above the pages: Recent (settings you opened from the search), Most Changed (the settings you change most), Exact Matches, then Similar Settings, which uses words with a related meaning, so "notification area" also finds the tray icon setting. With nothing typed, Recent and Most Changed are there for one click. Clicking a result opens its page and briefly marks the setting.
- Settings > General > Settings Search: turn off Recent, Most Changed or Similar Settings (off = search for the exact words only), and Clear Search History.
- Resource Watch writes to the disk far less: minute history is saved every 5 minutes instead of every minute, and the program list is saved every 30 minutes instead of every minute (right away when a new program is seen). Programs not seen for months are forgotten.

### Fixed
- Starting in the system tray (Start in the System Tray When Windows Starts, Open Kodiak Cleaner As In the System Tray, or `--tray`) still put the window on screen. Now nothing shows until you click the tray icon, and the reminders and update check still run in the background.

## [0.9.55 Beta] - 2026-12-09

### Improved
- Settings search now hides every setting that doesn't match what you type, not just the pages. The page shows only the matching settings with their card's title, and a note above it says so, with Show All to see the whole page again. When the page you're on has nothing that matches, the first page that does opens by itself. A match can be a setting's name, its help text or one of its drop-down choices.

### Fixed
- Updates: with Close to System Tray on, a downloaded update never installed, because the X only hid Kodiak Cleaner in the tray and it never really closed. Now, when an update is waiting, the X closes Kodiak Cleaner, installs the update and opens the new version. After that the X goes back to hiding it in the tray.

## [0.9.54 Beta] - 2026-12-07

### New
- Services: Service Options, one pop-up for a service. Right-click a service and pick Set Start Type, double-click it, or use the Service Options button. Pick Automatic, Automatic (Delayed), Manual or Disabled (each says what it means), and Start, Stop or Restart it from the same pop-up. Highlight several services to change them all at once.
- Services: Restart, as a button, in the right-click menu and on the command line (`/services restart NAME`). It stops the service, waits for it to stop, then starts it again.

### Improved
- Services: the Start Type drop-down and Set Start Type button above the list are now the one Service Options button, so the row of buttons fits on one line.

### Fixed
- Services: picking a start type from the right-click menu did nothing. It now opens Service Options.

## [0.9.53 Beta] - 2026-12-07

### New
- Is This Normal? Resource Watch now learns what each program usually uses. When Kodiak Cleaner starts, and every hour after, it tells you about any program using well over its usual processor, memory, disk writing or graphics (its last day against the two weeks before), a new program that's already busy, or one over its Resource Watch limit almost every hour it runs. For each one you can answer That's Normal (you're only asked again if it climbs well past that) or Look Into It. Each program is asked about once a day at most. Turn it off, check now or forget what you marked as normal in Resource Watch, Limits and Settings.

### Improved
- Task Manager: click the Processor, Memory, Disk, Graphics or Network tile to see only the processes using it right now, busiest first (Memory lists every process, most first). Click the tile again to see them all.

## [0.9.52 Beta] - 2026-12-07

### Improved
- Smoother motion everywhere: nothing bounces or springs past its place any more. When you open a page, the sidebar's accent bar glides from the page you were on to the new one while the highlights fade across, and the page fades in as it drifts gently into place. Switches, pop-ups, choice cards and the Check for Updates tick move the same calm way.
- One warning for everything that deletes: every question before deleting, removing, erasing or uninstalling now looks the same, with a red X, and ends with the same line saying it may delete information you can't get back and can limit what some programs or Windows can do. The warnings on Cleaner (Advanced Cleaning), Drive Wiper and USB Writer use the same banner.
- Strong Danger Warnings (Settings, Appearance) is now on by default, so risky steps stand out with red buttons and black-and-yellow stripes. You can still turn it off there.
- Find a Tool: when no tool matches, a Search Settings link looks for the words in Settings instead. Type "animations" to reach the Animations switch (Settings, Appearance, Motion), which turns every animation off.

## [0.9.51 Beta] - 2026-12-07

### New
- Start in the System Tray When Windows Starts (Settings, General, Window and System Tray): one switch that starts Kodiak Cleaner by itself when you sign in and keeps it in the tray by the clock, with nothing on screen. It turns on by itself when you turn on Close to System Tray or Minimize to System Tray, and you can turn it off again.

## [0.9.50 Beta] - 2026-12-07

### New
- Motion: pages now glide up softly as you open them, with their cards following one after another. Pop-ups open with a gentle zoom, switches slide their knob across, and buttons give a small press when you click them. Turn it off with Settings, Appearance, Animations, or Windows' Animation effects setting.
- Check for Updates (About and Settings) is now one button that shows what's happening: its arrows spin and a light sweeps across it while it checks, a line runs around its edge as the update downloads, and a tick pops in when you're up to date. When the download is done the same button says Install and Restart.

### Improved
- Nothing jumps any more when a tool starts working: the busy bar on every tool keeps its space, and the update status line always has its room.
- Mass Rename (Simple) and Duplicate Finder (Simple): the choices are now cards with a short line on what each does, like the rest of the app. Mass Rename's name box and Duplicate Finder's Change Folder link always stay in place and are only grayed out until their choice is picked.
- The big buttons on Disc Burner, Audio CD, USB Writer and Drive Health are now the same size, and a few odd text sizes were evened out.

## [0.9.49 Beta] - 2026-12-06

### New
- Always Show the Tray Icon (Settings, General, Window and System Tray; on by default): Kodiak Cleaner's icon stays by the clock the whole time it's running, not only while it's hidden there. Click it to bring the window forward; right-click it for Run Cleaner Now, Fix Registry Issues Now and Exit.

### Improved
- Tray menu: each item's text and icon are now centered on their row, with even spacing around the dividers and the same gap on both sides of the highlight.

## [0.9.48 Beta] - 2026-12-06

### Improved
- Menus: every menu now follows your color scheme and accent. The right-click menus of the icons by the clock (the System Tray icon, the CPU and Memory readout and the moving icon while cleaning), the Cut, Copy and Paste menu of every text box, and the title bar's menu (right-click the title bar or press Alt+Space) used Windows' plain gray style. They now look like the app's other right-click menus, with the same font, colors, icons and rounded highlight.

## [0.9.47 Beta] - 2026-12-06

### Fixed
- Recycle Bin menu: the installer now checks the Open Kodiak Cleaner entry as it finishes an install or upgrade, and again three minutes later, and puts it back if it went missing (when the Recycle Bin setting is on).

## [0.9.46 Beta] - 2026-12-06

### Fixed
- Recycle Bin menu: when another program removes Open Kodiak Cleaner while the app is closed, it now comes back by itself a minute after you sign in and three minutes after an update, without opening the app. The activity log notes each time it had to put it back.

## [0.9.45 Beta] - 2026-12-06

### Fixed
- What's New: the Show What's New After Updates switch has its own line above the buttons, so it's no longer cut off or run into Copy All.

## [0.9.44 Beta] - 2026-12-06

### Fixed
- Drive Health's protected drive logs: the account that wrote a log could change its permissions and then delete it. Now only an administrator can unlock a log, and logs made by 0.9.42 and 0.9.43 are locked down again the next time a drive is checked.

## [0.9.43 Beta] - 2026-12-06

### Improved
- Right-click menus on the last tables that had only the shared Select and Copy entries: Drive Health's drive list (Save Report, Open Drive Log, Short and Extended Self-Test, Surface Test, Repair Bad Blocks), Cleaning Reports (Open Report, Open Run Log, Compare the Two Highlighted, Open Reports Folder) and Defrag and TRIM (Optimize or Analyze the ticked drives, Refresh).

### Fixed
- Updates: anyone who tried a 0.9.42 test build is offered this version by the update check (it counted those test builds as newer than 0.9.42), so the Fit to Screen button above the sidebar paperclip and the rest of 0.9.42 arrive the usual way.
- Drive Health: the protected drive logs are tested on Windows itself: adding to a log works, overwriting it is refused, deleting it takes an administrator, and the chain of checks still holds.

## [0.9.42 Beta] - 2026-12-06

### New
- Keep List: say what should start with Windows, and one click turns off everything else, from startup programs, startup tasks and services. Keep Everything That's On fills it in one click. Nothing is deleted: each item is turned off and recorded with the date and why, and after a week (or the days you pick) Kodiak Cleaner asks whether any should be turned back on, sooner if a program turned itself back on. Open it from Startup, Scheduled Tasks or Services.
- Check My PC: Full Tune-Up does every recommended fix in one click, after one question: a restore point, the Recycle Bin, the Cleaner, registry fixes (backed up), startup items not on your Keep List and drive optimizing.
- One click for the usual job: Drive Health, Duplicate Finder, Drive Wiper, Driver Cleaner, Mass Rename and USB Writer have a Simple view with one main button and safe picks, and an Advanced view with every setting, starting from Simple's picks. Each shows which view is recommended and which you used last. Settings > General > Open Tools In opens them the way you left them, or always in the recommended view.
- Duplicate Finder Simple: My Files, Every Drive or A Folder, then Find Duplicates; every copy but the likely original comes ticked, and Remove Extra Copies sends them to the Recycle Bin.
- Drive Wiper Simple: Wipe Free Space, or Erase a Drive to Give Away in two steps, with the erase and format picked for the drive's type. Every warning and confirmation stays.
- Driver Cleaner Simple: one Remove the [maker] Driver button for each driver on this PC, backed up with a restore point first.
- Mass Rename Simple: Number Them, Name by Date Taken or Tidy the Names, with the preview before anything changes.
- Check My PC: Fix What It Can makes a restore point, empties the Recycle Bin and runs the Cleaner, only where the checks suggest it, after one question.
- Integrity Check: Check and Repair runs every check, then asks Windows to repair its own files only if a check found damage.
- Registry: Scan and Fix. Defrag and TRIM: Optimize All Drives. Disk Analyzer: Scan the Windows Drive. Empty Folders: Find and Remove, starting from your whole user folder.
- Privacy Switches: Make Everything Private and Put Windows' Defaults Back (were Turn All On and Turn All Off).
- Apps and Updates, a new tool under Repair and History, with two tabs. Built-In Apps removes the apps that came with Windows and you never use, such as Clipchamp, News or Solitaire; apps Windows needs are marked Keep, and every removed app has a Get It Again button that opens it in the Microsoft Store. Updates shows which of your programs have a newer version and updates one, or all at once, with Windows Package Manager; it goes online only after you turn it on there.
- Drive Health, a new tool under Drives: every drive's details (model, make, serial number, firmware, powered-on time, temperature, wear and more) with a plain recommendation, Good, Keep an Eye on It, Replace Soon or Replace Now, and the reasons. See every self-monitoring value with what it means, ask a drive to test itself (Short or Extended), or read every sector with the Surface Test. Each check is kept in the drive's history so growing problems show up, SSDs get an estimate of when their rated life runs out, and a report is saved by itself whenever a drive should be replaced. Nothing is ever written to your drives.
- Drive Health keeps a permanent log for every drive, in a protected folder that Kodiak Cleaner can only add to: nobody can change or delete a line without taking ownership of the folder first, and every line is chained to the one before, so the page says if anything was changed or removed.
- Drive Health is easier: a big Scan for Drive Health button (a quick scan of every drive in seconds) and Deep Scan (also reads every sector). Simple shows just the scans, each drive's recommendation, the forecast and the schedule; Advanced adds the self-tests, every value, the details, changes, bad blocks and the log.
- Scheduled Scans on the Drive Health page: a quick scan and a deep scan, each as often and at the hour you choose, run by Windows without a window. The system tray speaks up only when a drive needs attention. Off until you turn them on.
- /drivehealth on the command line: scan, deep, report, selftest and schedule, with /json. Exit code 5 means a drive should be replaced.
- Uninstalling asks whether to keep Drive Health's drive logs (Keep Them is the default); a silent uninstall keeps them unless DELETEDRIVELOGS=1.
- Drive Health compares each check with the last one (or any earlier one under Compare With) and says plainly when there are new errors, such as "4 more drive errors since 1 Dec", with Check Again and Run Surface Test.
- Drive Health shows Bad Blocks: the places the drive's own error and self-test logs say couldn't be read, and those the Surface Test finds. Repair Bad Blocks opens Integrity Check with the drive ticked and Look for Bad Sectors on, so Windows moves files off them.
- Drive Health's Failure Forecast: a risk level from the drive's history, how fast errors are growing, and the month a value reaches the maker's failure point if its trend holds (after two checks a week apart). Reports include the changes, the forecast and the bad blocks.
- Integrity Check's Drive Health card is now a quick look with Open Drive Health; Scan Every Sector moved to Drive Health as the Surface Test.
- Every tool now works from the command line too, named after its page: KodiakCleaner.exe /startup lists what starts with Windows, /startup off "Spotify" turns one off, and the same goes for Services, Scheduled Tasks, Privacy Switches, Right-Click Menu Cleanup, Fonts, the Hosts file, System Restore, Apps and Updates, Large Files, Empty Folders, Duplicate Finder, Disk Analyzer, Hash Checker, Mass Rename, Archives, Defrag and TRIM, Integrity Check, Drive Wiper's free-space wipe, Virtual Drives, Disc Burner, Check My PC, System Information, Task Manager and the rest. On its own a command only lists or reports; changes are words you add, with the same backups and safety rules as the window, and /json gives the list as JSON for scripts. Settings > Help > Command Line and /help list them all. Erasing an entire drive, writing a USB drive and removing drivers stay in the window.
- Tools That Are Due (Settings > General): Check My PC, Drive Health, Integrity Check and Registry each have a time, such as every 30 days for Drive Health. When one hasn't run for that long, a pop-up says so and lists them, with Run Now. Run Them Automatically (off unless you turn it on) runs them in the background by themselves instead. They only read; nothing is fixed, cleaned or removed.
- Fonts, a new tool under Files and Space: every font on this PC shown in its own letters, with your own preview text. Remove the fonts programs added that you don't use; Windows' own fonts always stay, and removed fonts go to the Recycle Bin.
- Windows update leftovers in the Cleaner's Advanced Cleaning: Previous Windows Installations (the old Windows kept after a big upgrade, often 10 GB or more), Windows ESD Installation Files and Device Driver Packages (older driver versions). Each runs Windows' own Disk Cleanup handler, warns first, and stays out of Clean Everything.
- Services, a new tool under Speed and Startup: see what each background service does, and start, stop or set the ones you rarely need to Manual. Windows' own services stay hidden unless you ask, the ones Windows needs are never changed, and the old setting is backed up first.
- Right-Click Menu Cleanup, a new tool under Speed and Startup: see every entry programs added to the right-click menu for files, folders, the desktop and drives, and switch off the ones you never use. Nothing is deleted, every change is backed up first, and switching it back on brings the entry back.
- Privacy Switches, a new tool under Cleaning: Windows' privacy choices from many Settings pages in one list, such as ads based on your activity, suggestions in Start, web results in search, activity history and Recall snapshots. Each is a switch, every change is backed up first, and off puts Windows' default back. Its Hosts File tab blocks a website everywhere on this PC, or points a name at a computer on your network, with a copy of the old file saved before every change.
- Cookies to Keep (Settings > Cleaning): add the sites you want to stay signed in to, and clearing a browser's cookies removes every other site's cookies but leaves theirs. Works for Chrome, Edge, Brave, Firefox and the other supported browsers.
- Restore Settings, next to Back Up Settings (Settings > Application): puts a settings backup back, with its Programs and Startup histories, and restarts. Your current settings are backed up first. Copy a backup to a new PC to bring your setup with you.
- Undo Center, a new page in Settings under Protect: every way to put back what Kodiak Cleaner changed, in one place, with how many backups each holds and a button to restore.
- Check My PC, a new tool at the top of the Cleaning heading: a quick look at free space, the last cleaning, startup programs, restore points, the Recycle Bin, restarts and a laptop's battery, worst first, each with a button to the tool that fixes it. It only reads; nothing is changed.
- Battery Health: on a laptop, System Information shows how much charge the battery holds compared with when it was new (Good, Worn or Replace Soon). Advanced adds its capacity when new and now, and how many charge cycles it has been through.
- Low Space Alert: when a drive in your PC is almost full, Kodiak Cleaner tells you once, and clicking the notification opens the Cleaner. Choose the amount, or turn it off, in Settings > General > Warn Me When a Drive Is Almost Full (under 10 GB free unless you change it).
- Big Cleaning Safeguard (Settings > Cleaning > Safety): a cleaning that would remove more than the size you pick (5 GB unless you change it), or 3 times or more what your cleanings usually remove, is caught before anything is deleted. Choose what happens: Ask Me First (back up, clean or stop), Back Up the Files First (a ZIP in Backups\Big Cleanings, kept 7 days) or Don't Clean, Just Tell Me. Schedules, the tray icon, Windows startup and the command line can't ask, so they stop and tell you instead.
- Cleaning Reports compares cleanings: a Compared With Usual column (such as 6.1x Usual, in red when it's much more), and a Compare tab that shows how a cleaning differs from the usual amount and from the one before it, item by item. Ctrl-click any two cleanings to compare them with each other.
- Fit to Screen: a small button next to the sidebar's paperclip puts the window back at the size every tool was laid out for, centered on the screen it's on, or maximized on a screen too small for it.
- Strong Danger Warnings (Settings > Appearance > Danger Warnings, off unless you turn it on): Clean Everything turns red, and while Advanced Cleaning is open the list gets a red frame and a striped warning.

### Sidebar
- The tools now sit under headings by job: Cleaning, Discs and Images, Drives, Files and Space, Repair and History, and Speed and Startup. Settings > General > Group the Tools switches back to one list.
- Find a Tool, at the top of the sidebar (Ctrl+K): type a tool's name or what you want to do, such as "slow", "space" or "sell", and only the matching tools show. Enter opens the first one.

### Easier to Understand
- Deep Cleaning is now called Clean Everything. The /deepcleaning switch still works.
- The Cleaner shows one Advanced Cleaning button at a time: the toolbar button hides while the note above the list offers it.
- Drive Wiper: a Secure wipe of an entire drive no longer offers one pass of zeros, which was the same as Thorough. 7 and 30 passes are under More Options.
- Settings > General: Open Kodiak Cleaner As now has both choices in one place, From the Start Menu or a Shortcut and When Windows Starts (it was split between two settings). The report and background cleaning settings have their own card, Reports and Background Cleanings.
- Shorter answers in the FAQ.
- Every search box has a small X that clears it in one click, and Esc clears it too.
- Drive Wiper: Entire Drive now looks dangerous on purpose. Its four steps sit inside a red frame with black-and-yellow stripes and a red X warning, and the button says Wipe Entire Drive in red.
- The tables in Apps and Updates, Fonts, Privacy Switches, Right-Click Menu Cleanup and Services scroll, highlight several rows with Ctrl-click and Shift-click, and have a right-click menu (Remove, Update, Turn On, Turn Off, Start, Stop, Set Start Type) that acts on every highlighted row.

### Speed and Memory
- When Kodiak Cleaner has been hidden in the system tray for 30 seconds, it hands the memory it doesn't need back to Windows. The activity log shows how much.

### Security
- Kodiak Cleaner now runs on .NET 10, the long-term support version that gets security fixes until November 2028. .NET 8, which it used before, stopped getting them on November 10, 2026.
- The SQLite library Kodiak Cleaner uses to read browser data is updated, closing a known high-severity security hole in the old version.

## [0.9.39 Beta] - 2026-12-05

### Settings
- Open Kodiak Cleaner on the Recycle Bin menu is sturdier. When the installed copy runs as administrator, it also adds the entry for the whole PC. Another program can delete the per-user entry while Kodiak Cleaner is closed, which on one PC happened after updates, and now the menu stays anyway. Turning the setting off and uninstalling remove both.

## [0.9.38 Beta] - 2026-12-05

### Security
- Turning off Open with Ctrl+Shift+Esc (Task Manager) puts back another program's earlier setting from a place only administrators can change. It used to be kept in the settings file, which every account on the PC can edit. Uninstalling now puts that program's setting back too.
- Remembered priorities and processor cores (Task Manager) only apply to programs in your own sign-in session, never to Windows services or Windows' own programs.
- Virtual Drives: a disk image whose name holds a curly quote (‘ or ’) can no longer change the command Kodiak Cleaner gives Windows to mount it.
- Getting ready for signed updates: Kodiak Cleaner can now check that an update file was signed by Kodiak Cleaner's own key before downloading anything. It switches on once the key is in place.

### Updates
- Install Updates the Scheduled Check Finds: when nobody has used the PC for a few minutes, the update waits in the system tray instead of showing Windows' permission prompt with no one there to answer it.
- After an update that asks for a restart, Kodiak Cleaner now opens again as usual.

### Exports
- Duplicate Finder's Duplicate Report, Update History's CSV and the USB and disc job history CSV now keep a name that starts with = + - or @ as plain text, so a spreadsheet never runs it as a formula (System Information's report already did).

### Errors
- Every unexpected error is now written to the activity log with where it happened, and the message shown is plain words instead of .NET's own text.
## [0.9.37 Beta] - 2026-12-05

### Tools
- Each tool now does its own job, and a tool that needs another one opens it instead of copying it.
- Disc Burner, USB Writer, Virtual Drives, Windows Image and Sector Viewer are now tools of their own in the sidebar instead of tabs inside Archives and Discs. Disc Burner holds both Disc Image and Audio CD. In Archives and Discs, Burn to Disc, Write to USB and Mount open the right tool with the open image already picked, and Use Image Open in Archives does the same from the other side. Each new tool can be pinned to Favorites, hidden in Settings > Tools, and opened with --page= (burner, sectors, usbwriter, virtualdrives, windowsimage).
- Boot Timer: Turn Off at Startup is now Open in Startup, which opens Startup filtered to that program, where you can turn it off. Timing restarts works exactly as before.
- Disk Analyzer: the Largest Files list is gone. Find Large Files Here opens Large Files on the folder you're looking at.
- Drive Wiper: Check Drive (a health check without wiping) moved to Integrity Check > Drive Health > Scan Every Sector. Check the Drive Afterwards stays in Drive Wiper.
- Startup: the Scheduled Tasks That Run at Startup card is gone. Scheduled Tasks has a new Only Tasks That Run at Startup switch, and Startup's new Startup Tasks button opens Scheduled Tasks that way. Startup History still records those tasks.

## [0.9.36 Beta] - 2026-12-05

### Cleaner
- New Cleaning Reports button on the Cleaner page: every cleaning, newest first, whether it ran from the Cleaner page, Deep Cleaning, a schedule, the tray icon, Windows startup, the jump list or the command line. It shows when it ran, where it started, what it freed and any problems, and each item it cleaned, biggest first. Open Report opens the detailed report when one was saved, and Open Run Log the cleaning's log. Search and filter by where it started or when.
- New Save Report button after Analyze, Run Cleaner or Deep Cleaning. It saves a report of what was found or removed, item by item with each item's files biggest first (and the registry issues Deep Cleaning fixed), in the Reports folder's Cleaning Reports folder, and opens it. It uses the format chosen in Settings > General, or an HTML page when that's Off.

### Command Line
- /updatecheck is now /kcupdate (Kodiak Cleaner update), so Kodiak Cleaner's own update check can't be mistaken for Update History's checks of your other programs and Windows. Settings > Updates > Scheduled Update Check makes its task with /kcupdate; /updatecheck is no longer recognized.

### Scheduled Cleaning
- Scheduled cleanings now end their run logs with the same short report as the command line: what was freed, the five biggest items and any problems.
- With Settings > General > Save a Detailed Report of Background Cleanings on, each scheduled cleaning also saves a detailed report, and the new Open Report button under Cleaner > Schedule opens the last one for the selected schedule.

### Settings
- New Keep Reports and Logs For in Settings > General: 7, 14, 30, 60 or 90 days (90 by default). Cleaning records, detailed reports and run logs older than that are deleted when Kodiak Cleaner starts and after each cleaning; nothing is kept longer than 90 days. This replaces keeping the newest 100. The monthly activity log isn't affected.
- Open Kodiak Cleaner on the Recycle Bin menu now stays put. While Kodiak Cleaner is open or in the system tray it puts the entry back the moment another program removes it, and the activity log notes when that happened and which programs had just started, so the cause can be found. Every time Kodiak Cleaner adds or removes the entry itself, the log says why.
- The tray icon's right-click menu now has the everyday jobs: Open Kodiak Cleaner, Run Cleaner Now, Fix Registry Issues Now (every registry check, fixes backed up first, the result in the run log) and Exit.
- Save a Detailed Report of Command-Line Runs is now Save a Detailed Report of Background Cleanings: besides the command line it covers scheduled cleanings, Clean When Windows Starts and Run Cleaner from the taskbar or the tray icon, which also end their run logs with the short report. Your choice is kept.

### Updates
- The Scheduled Update Check now only checks for a new version of Kodiak Cleaner. It no longer also notes program changes for Update History, which has its own Check Once a Day (/updatehistory).

## [0.9.35 Beta] - 2026-12-05

### Settings
- Fixed: after an update, Open Kodiak Cleaner could vanish from the Recycle Bin's right-click menu until Kodiak Cleaner was started again. When copies of Kodiak Cleaner started at almost the same moment, one could read the settings file while another was saving it, take every setting as its default and turn that menu off.
- The settings file is now locked while it's saved, and a copy starting at that moment waits for it. If the file still can't be read, Kodiak Cleaner leaves your Windows settings (Recycle Bin menu, start-up entries, scheduled cleanings) and the settings file as they are, and notes it in the activity log.

### Updates
- Installers left behind by earlier updates are deleted. Every update kept two copies of its installer (about 80 MB each) in your Temp folder; Kodiak Cleaner now removes them when it starts, leaving any from the last 10 minutes alone.

## [0.9.34 Beta] - 2026-12-05

### Command Line
- New /scan: see what a cleaning would do without changing anything. Every item is measured the way the Cleaner's Analyze button does, and nothing is removed, fixed or counted as cleaned. On its own it scans the items ticked on the Cleaner page (or /items:); add it to /deepcleaning or /registry to scan those instead.
- Every /clean, /deepcleaning, /registry and /scan run now ends with a short report in the terminal and at the end of its run log: what was freed (or would be), the five biggest items, the registry issues it found and any problems.
- Detailed reports are optional. Settings > General > Save a Detailed Report of Command-Line Runs (Off by default) saves one after every run as an HTML page, a .log file or a .txt file in the Reports folder's Cleaning Reports folder: every item with what it found or removed, its files biggest first, and each registry issue. /report saves one for a single run even when the setting is Off (/report:html, /report:log, /report:text, or a full file path), /noreport leaves it out, and /open opens it when the run ends. The HTML page needs nothing from the internet, follows your color scheme and folds each item's file list away until you click it. The newest 100 reports are kept.
- The run log is optional too: /nolog skips it for one run (Settings > Application > Keep an Activity Log still turns run logs off for good).
- The last @progress line now carries "report", the detailed report's full path (or null), so a program running Kodiak Cleaner can offer to open it.

## [0.9.33 Beta] - 2026-12-04

### Command Line
- Deep Cleaning's registry step now shows real progress: each of the registry checks counts as a step, so the bar and the @progress lines keep counting through it instead of sitting at 0 of 0.
- When a run ends with problems, the end of the output now lists each one (for example "Windows: Temporary Files (User): Removed 120 files, 3 in use") instead of "see above". The last @progress line carries the same list as "problems".

## [0.9.32 Beta] - 2026-12-04

### Command Line
- Progress now shows even when another program runs Kodiak Cleaner and captures what it prints (a launcher, a script or a log file), where the live bar can't redraw itself. Kodiak Cleaner then prints progress lines a program can read: each starts with "@progress " followed by JSON with state (running, then done or stopped), done, total, percent for the whole run, step, stepPercent for the current step (empty when Windows' tool can't tell, so show a moving bar), stepSeconds, detail, elapsedSeconds, and exitCode on the last line. A line comes whenever something changes, and at least every 5 seconds.
- It's on by default. Settings > General > Show a Progress Bar in the Terminal is now Show Progress on the Command Line and turns off both the bar and these lines. /noprogress (or /nobar) leaves progress out for one run, and /progress (or /bar) shows it for one run even when the setting is off; /progress also gives the @progress lines in a terminal.

## [0.9.31 Beta] - 2026-12-03

### Portable
- The Portable ZIP no longer includes kodiak.cmd, so the folder holds just Kodiak Cleaner and its Docs. Turning on Settings > General > Run Kodiak Cleaner From the Command Line writes kodiak.cmd beside Kodiak Cleaner (so `kodiak` works and Command Prompt waits for it), and turning it off removes it again. A portable copy that doesn't use the command line removes the kodiak.cmd an older Portable ZIP left in its folder the next time it starts. The installed version is unchanged.

## [0.9.30 Beta] - 2026-12-03

### Command Line
- Each step now gets its own small progress bar and clock on the terminal's bottom line once it has run for two seconds, next to the bar for the whole run: "| step [███░░░░░░░] 40%  3:30". A step that can't say how far along it is shows a block moving back and forth, so you can see it's still working.
- Long Advanced Cleaning steps report real progress: Windows Component Store shows DISM's own percentage, Compress System Installation counts the files compressed so far and names the folder it's in, and the Disk Cleanup items (such as Windows Update Cleanup) show how much they've freed of how much.
- In a narrow window the bar shortens the step's name first, so the live numbers stay readable.
- /status also says how long the current step has taken.

### Cleaner
- The same progress shows in the Cleaner's row for these items while they run.

## [0.9.29 Beta] - 2026-12-03

### Command Line
- New Settings > General > Show a Progress Bar in the Terminal (on by default): the live bar on the last line of Command Prompt, PowerShell or Windows Terminal while a cleaning runs from the command line, showing the task it's on, how many are done, the percent and the time so far, with each finished task printed above it. Turn it off to get only the plain list of steps.
- /nobar leaves the bar out for one run, and /bar shows it for one run even when the setting is off.

### Updates
- When a check finds a new version, What's New opens and lists the changes in every version since yours, not just the newest. Going from 0.9.25 to 0.9.28, you see what 0.9.27 and 0.9.28 changed too, newest first, with Install Update and Not Now. See What's New beside Install Update opens it again.
- What's New after an update says how many versions it covers, such as "3 versions (0.9.25 Beta to 0.9.28 Beta)".
- What's New has a wider scroll bar that always shows, so a long list of changes is easy to scroll through.
- The text in What's New (and About's list of changes) can be highlighted and copied: drag across it, or right-click for Copy and Select All. Copy All copies every change listed.

## [0.9.28 Beta] - 2026-12-03

### Command Line
- Started from Command Prompt, Windows Terminal or PowerShell, /clean, /deepcleaning, /registry and /uninstall print each step as they go, with a small moving progress bar at the bottom: the item it's on, how many are done, the percent and how long it's been going. In Windows Terminal the tab and taskbar button show the progress too. Started any other way (a shortcut, Task Scheduler) nothing opens and it stays silent.
- Every cleaning without a window (command line, scheduled cleanings, Clean When Windows Starts and the jump list's Run Cleaner) writes each item and its result, with the time, to its own run log in Logs\Runs. The newest 100 are kept. /log:"C:\path\file.log" writes a copy where you choose.
- New /status: from any terminal, ask a running Kodiak Cleaner what it's doing, such as "12 of 48: Microsoft Edge: Cache (22% done)", when it started and where its log is. It sees the open window and its tools too. With nothing running it shows how the last run went. /status /follow prints the run's log live until it ends.
- New /silent for a fully silent run (no output and no icon; the log is still written), /noicon to leave out just the icon, and /console to open a window with the output when there's no terminal.
- Long items such as Wipe Free Space show how far along they are on the terminal bar, in /status ("40% of this item") and in the run log every 10%.

### General
- A dancing Kodiak Cleaner icon shows by the clock while a scheduled cleaning, Clean When Windows Starts, the jump list or a command-line run is cleaning: the bear sways and hops with a spinning ring for the whole run, and the icon goes as soon as it ends. Hover over it to see the item it's on; right-click it to open the run's log or stop after the current item. Turn it off under Settings > General > Show a Moving Icon While Cleaning Without a Window for fully silent runs.

## [0.9.27 Beta] - 2026-12-03

### Cleaner
- Wipe Free Space (under Advanced Cleaning, and in /deepcleaning /all) now shows what it's doing: "Writing zeros: 12.4 GB of 80.0 GB (pass 1 of 1) · 95 MB/s · about 14 min left", in the item's row, the line above the list and the progress bar. Before, it ran for hours with nothing to show.
- It now writes one pass of zeros, which is enough for any modern drive, instead of three passes, so it takes about a third of the time. Stop deletes its temporary files at once and gives the space back.

### Drive Wiper
- Free Space Only explains what it does: it fills the free space with temporary files of zeros (or the chosen pattern) until the drive is full, makes sure they reach the drive, then deletes them.
- Its progress card says what is being written (zeros, ones or random data), how much of how much, which pass and the writing speed, then "Removing the filler files" at the end of each pass.

### Help
- New FAQ answer: What Does Wiping Free Space Do?

## [0.9.25 Beta] - 2026-12-01

### Lists and Tables
- Click anywhere on a row to tick or untick it, in every table with tick boxes (Cleaner, Registry, Startup, Programs, Large Files, Duplicate Finder, Hash Checker, Mass Rename, Scheduled Tasks and more). Buttons, links and switches in a row still do their own thing, and a double-click doesn't untick the row again.
- Shift-click a second row to give every row in between the first row's tick. This works in lists of tick boxes too, such as Registry's Look For.
- Ctrl-click highlights rows without changing their ticks, as in File Explorer, so you can pick rows for the right-click menu.
- Right-click any list for Select All, Select None and Invert Selection, plus Tick Highlighted and Untick Highlighted when several rows are highlighted. Copy puts the highlighted rows on the clipboard as text, ready to paste into a spreadsheet, and rows that are files or folders also get Copy Path and Open File Location.
- Ctrl+A ticks every row and Ctrl+C copies the highlighted rows. Menus show these shortcuts.
- Drive Wiper, Driver Cleaner and Duplicate Finder leave Select All and Invert Selection out of the menu (and Ctrl+A), so one slip can't pick every drive, driver or copy.
- Ticking many rows at once updates the totals once, so even very long lists stay quick. In the Cleaner, items with a caution are never ticked in bulk; tick them on their own after their warning.
- "Show in Folder" is now "Open File Location" everywhere.
## [0.9.24 Beta] - 2026-12-01

### General
- New Settings > General > Open Kodiak Cleaner As: open it from the Start menu or a shortcut as a normal window, minimized on the taskbar, or straight to the system tray with nothing on screen. Getting Started, What's New and the Ko-fi reminder wait until you open the window.
- For one shortcut or script, add --tray (or --silent), --minimized or --window after KodiakCleaner.exe. They leave an already open Kodiak Cleaner as it is.

### Update History
- New tool, Update History: when each program, Store app and Windows update was installed, updated or removed, newest first, with the old and new version (for example 132.0 to 133.0) and the KB number of Windows updates. Failed installs show in red.
- Pick a program in the Programs list (or Ctrl-click several) to see only its history, or right-click a program on the Programs page and choose Show Update History. Opening or refreshing the Programs page looks for changes too. Search, and filter by type (programs, Store apps, Windows updates), change and period.
- The first check reads what Windows already recorded: Windows Update's history, Windows Installer's log and each program's install date. Kodiak Cleaner keeps everything it finds, so the history grows longer than Windows' own logs, which roll over after weeks or months.
- Many programs update themselves without telling Windows. Kodiak Cleaner notes every program's version and spots those by their new version, showing the two times the update happened between.
- Settings on the page: Check While Kodiak Cleaner Is Open (when it starts and every hour, on by default) and Check Once a Day (a Windows task at noon that checks even when Kodiak Cleaner is closed, off by default). Use either, both or neither.
- Save Report saves the records shown as a spreadsheet file (CSV) in Reports. Microsoft Defender's virus definition updates are kept but hidden unless you turn on Show Microsoft Defender Definition Updates.
- Kodiak Cleaner keeps its own history too: when it was first used on this PC and every version it was updated to, from its own starts (its activity log goes back up to a year). About shows when it was first used and last updated, with a link to its Update History.

### Updates
- New Settings > Updates > Scheduled Update Check (off by default): a Windows task starts Kodiak Cleaner with no window every day, every 3 days, every week, every 2 weeks or every 30 days at the hour you pick, even when it's closed. It checks for a new version, notes program changes for Update History and closes again. A new version found is announced from the system tray, or downloaded and installed right then if you turn on Install Updates the Scheduled Check Finds. Uninstalling removes the task.

## [0.9.23 Beta] - 2026-12-01

### Cleaner
- Deep Cleaning now has its own list: click Deep Cleaning to see every Cleaner item and every registry check with a tick box. Everything that's safe to clean is ticked to start with, which is many more items than before (every Windows item, more browser and program caches and logs, Graphics Driver Shader Caches, more Store apps and Windows' own cleanups). Items that would cost you something you'd want to keep, such as saved passwords, cookies, open tabs or event logs, are marked Not Recommended with the reason. Use Recommended, Select All and Clear help you choose; Save keeps your ticks without cleaning.
- Deep Cleaning no longer clears Prefetch Data (Windows and programs start more slowly until it's rebuilt); it clears Old Prefetch Data instead.
- New Advanced Cleaning item Storage Sense runs Windows' own Storage Sense, the same cleanup as Run Storage Sense Now in Settings, and Deep Cleaning includes it.
- Disk Cleanup items no longer start Disk Cleanup: Kodiak Cleaner runs each item's own Windows cleanup directly, so nothing opens on screen. Windows' other tools that Kodiak Cleaner runs start hidden too.
- New items, each with its own ID: Download History, Last Download Location and Compact Databases for every Chrome-based and Firefox-based browser; Internet History for Firefox-based browsers (bookmarks are kept); Setup Log Files, Windows Upgrade Log Files and Windows Update Cleanup from Disk Cleanup; Tray Notifications Cache; WhatsApp Storage Files (signs WhatsApp out, so Not Recommended).
- The DISM cleanup item is now called Windows Component Store, beside Disk Cleanup's own Windows Update Cleanup.

### Command Line
- /deepcleaning cleans what's ticked in the Deep Cleaning window. New /all cleans every Cleaner item and fixes the registry, and /add: and /remove: add or take out items by ID. Each registry check has its own ID (such as registry.fonts), and registry means all of them. It prints each step as it goes and never asks a question or opens a window.
- /help (and /?) now ends with every Cleaner item ID on this PC, and /list-items shows which are ticked for Deep Cleaning.
- New Settings > General > Run Kodiak Cleaner From the Command Line adds a kodiak command you can type from any folder in Command Prompt, Windows Terminal or PowerShell. Turning it off takes it out again.

## [0.9.22 Beta] - 2026-11-30

### Archives and Discs
- Opens Windows images: install.wim, install.esd (including the compact ones Microsoft's media tool makes) and split install.swm sets. Open any piece of a split set and the other pieces beside it are read with it; if one is missing, Kodiak Cleaner says which.
- A Windows image with several editions shows one folder per edition ("1 - Windows 11 Home"). Each edition's files are read the first time you open its folder, so even a large install.esd opens straight away. Browse, open and extract files as with any archive, or Save As a ZIP.
- Windows Image opens install.swm too (any piece), lists its editions and exports them. New Make One WIM File turns an install.esd or a split install.swm set into one install.wim with every edition, leaving the original as it is.
- Windows To Go installs from a Windows ISO whose image is split into install.swm pieces.
- Opening a folder in an archive with a very large number of files is much quicker.

## [0.9.21 Beta] - 2026-11-29

### Archives and Discs
- Right-clicking any tab, a tab under More… or More… itself now opens one list, Show in the Tab Bar, with every tab and a tick for each one in the bar. Tick or untick as many as you like: the list stays open and the tab bar changes as you go.
- Menu items that can be ticked (such as the tabs under More…) now show a check mark when ticked.

## [0.9.20 Beta] - 2026-11-29

### Archives and Discs
- Pin any tab to the tab bar: right-click a tab in More… (or More… itself) and choose Pin to Tab Bar, and it stays in the bar instead of behind More…. Right-click a tab in the bar to unpin it. More… disappears when every tab is pinned. Archives and Images always stays.

## [0.9.19 Beta] - 2026-11-29

### Archives and Discs
- Windows Setup from a USB drive made here no longer stops after applying the image with "The boot configuration data store could not be opened" (multiple indistinguishable devices). The drive's hidden start-up partition is no longer marked as an EFI system partition, so Setup can't mistake it for the PC's own. It stays hidden and PCs start from it the same. Drives made with 0.9.18 need to be made again.

## [0.9.18 Beta] - 2026-11-28

### Archives and Discs
- Make Bootable USB and the other USB Writer jobs no longer stop with "This disk is already online" when the drive was already ready. The same fix covers Drive Wiper. If diskpart does stop, its full reply now goes in the report.
- Make Bootable USB no longer stops with "Could not find a part of the path" right after formatting. On some USB drives Windows makes the new partition's volume a moment late, so formatting did nothing. Each partition is now formatted on its own, waiting for its volume, and the drive's new letter is used (or a free one is given), never the letter it had before. Drive Wiper's formatting works the same way.
- The cluster size list shows the format's default with its size once a drive is picked (for example 4096 Bytes (Default) for NTFS), and that size is used.
- Windows images that keep Windows in install.esd or split install.swm pieces get one install.wim on the drive by default (every edition, with Windows' DISM, checked), so the image can be opened, serviced and customized later. An image DISM can't read (old encrypted downloads) is copied as it is. Make One Install.wim turns it off.
- Before a Windows image's install.esd is converted, USB Writer says how long it will take and asks: Convert (Recommended, fast compression), Smallest File (maximum compression, slower) or Keep As It Is. Convert Faster is also a switch under Advanced, on by default. The time left during the conversion is no longer hours too long: the first edition does most of the work. Editions to Include (under Advanced) picks which Windows editions go in the new install.wim, each with a short description. Home, Home Single Language, Pro and Enterprise start ticked; N editions (without media apps) and editions that need a special key start unticked. Include All ticks every one. The conversion is now done on this PC's own drive and copied over in one go, which is quicker than writing to the USB drive as it goes. With Check the Drive Afterwards on, the new install.wim (or its install.swm pieces) is read back from the drive and compared before this PC's copy is deleted.
- Archives and Discs keeps only Archives and Images and USB Writer in the tab bar. More… opens the rest A to Z (Audio CD, Disc Burner, Sector Viewer, Virtual Drives, Windows Image) and shows the open one's name.
- USB Writer History: every drive made here, with how long each step took and how fast it went, kept only on this PC. Remove any job, Clear All, Export as CSV, or open a job's log. Past conversions make the time estimate before converting better.
- When a USB Writer job finishes, its message glows and pulses in rainbow colors until you click it or open the log (off with Rainbow Progress).
- The time left on USB Writer jobs learns from History: each step is weighed by how long it really took on this PC before, so the percentage moves with time. Steps that can't report a percentage (formatting, splitting) move the bar by their expected time instead of standing still.
- USB Writer shows one progress for the whole job: one bar and percentage from the wipe to the last check, the time elapsed and left for all of it, and which step it's on ("Step 3 of 6 · Copying files…"). It no longer starts over at every step.
- Rainbow Progress: the progress card in Archives and Discs gets a glowing rainbow border that traces around it as the job goes along, and a rainbow tint that fills it from the left. While a step has no percentage yet, a glowing piece of the border runs round the card and a soft band of color sweeps across it. With animations off the colors stand still; Settings > Appearance > Rainbow Progress turns it off.
- The hidden start-up partition of a Windows USB drive stays the last partition, gets the EFI system partition type and never a drive letter, so File Explorer shows one drive, also when it's plugged in again. No AutoPlay or Explorer windows pop up while a drive is being written.
- New Start-Up Partition choice under Advanced: Microsoft Files (Best Compatibility), the default, or Small (1 MB), a small signed boot loader and NTFS driver that save space but that some Secure Boot PCs won't start. The i button explains both.
- Arm64 follows the image: the image's processor (64-bit x64 or Arm64) is shown when it's picked, Arm64 images are laid out for UEFI only, Download Linux offers Ubuntu (LTS) for Arm, and Download Windows opens Microsoft's Arm64 page on an Arm PC.
- More Windows Setup Choices for bootable USB drives: Leave Out Extras (Copilot, suggested apps, the new Outlook and other added apps, OneDrive for new accounts and Fast Startup), Turn Off Automatic BitLocker Encryption, Use 2023-Signed Start-Up Files (from this PC, for PCs that only trust Microsoft's 2023 certificate) and Block Older Windows Start-Up Files (Microsoft's boot manager block list, with a clear warning). Skip the Privacy Questions is now on by default.
- Windows Setup USB drives pick their layout from the image: one FAT32 drive when every file is under 4 GB, as Microsoft's own media tool makes it, and NTFS when install.wim or install.esd is bigger, so it stays one file and is never split. An NTFS drive gets a small FAT32 start-up partition so UEFI PCs start it, Secure Boot included; it's hidden afterwards, so File Explorer shows one drive. FAT32 with a split image is still under Advanced.
- Bootable USB drives use GPT whenever they can. A drive that refuses GPT is set up as MBR instead, which UEFI PCs start just the same, and the report says so.
- New Extended Label and Icon Files switch (on by default) for bootable USB drives: File Explorer shows the drive with the name you chose (up to 32 characters on NTFS) and an icon that matches the image. Windows Setup drives use the setup icon from the Windows image itself; Ubuntu, Kubuntu, Xubuntu, Zorin OS, Linux Mint, Fedora, Debian, openSUSE and Arch get a lettered tile in a color for each.
- A bootable USB drive now keeps the image's own name (for example CCCOMA_X64FRE_EN-US_DV9 for Windows or ARCH_202411), shortened only where the file system needs it (11 characters on FAT32). Some Linux images find their files by that name. You can still type your own.
- The drive name box remembers the names drives were made with: they sit to the right of the box, a click puts one in, and you can still type any name. On a narrow window the names that don't fit are hidden. Clear Names forgets them.
- "Use the Open Image" is now "Use Image from Archives Tab", with a small i beside it that explains it: it picks the image open on the Archives and Images tab, so you don't have to find it again.
- One last check before USB Writer erases a drive: a window shows the drive's letter, name, disk number, type, size and serial number, and the Format the Drive button only works once you type FORMAT. It's on by default; Type FORMAT Before Erasing a Drive under Advanced, Before Writing turns it off.
- Download Linux offers Zorin OS (the free Core edition), checked against the SHA-256 Zorin publishes like the others.
- USB Writer's Select Target has a Show Non-USB Drives tick box, so internal drives and external drives Windows doesn't call removable can be picked in Simple too. The Windows drive is never listed, and erasing a non-USB drive asks again with a plain warning first.

### Interface
- Kodiak Cleaner opens at a roomier 1600 x 960 so every tool fits without squeezing, or maximized on smaller screens, and remembers the size and place you leave it at. It never grows bigger than the screen it is on, can be made as small as a quarter of a small screen, and its title bar can't be dragged off the screen.
- Pop-up windows grow wide enough for all their buttons, so none is cut off.

### Lists and Tables
- Type to find, like File Explorer: click any list or table and start typing a name to jump straight to it. Letters typed quickly make a word ("goo" finds Google Chrome), and pressing the same letter again steps through every entry starting with it. Nothing is filtered or hidden, and typing in a search box works as before.
- It works everywhere there's a list: the Cleaner, Registry, Startup, Programs, Duplicate Finder, Disk Analyzer, Archives and Discs, Task Manager and every other tool, the pop-up windows, and both sidebars (type a tool's name, then press Space or Enter to open it).
- Screen readers read out the entry it jumps to. Space on its own still ticks the highlighted entries; in the middle of a name it's part of the name.

## [0.9.17 Beta] - 2026-11-28

### Help
- The FAQ's "What Is Kodiak Cleaner Beta?" answer and the read me are shorter and only talk about the Beta.

## [0.9.16 Beta] - 2026-11-28

### Settings
- Start Kodiak Cleaner When Windows Starts has a new Start As choice: In the System Tray (hidden next to the clock), Minimized on the Taskbar, or Normal Window. It replaces the Start in the System Tray switch, and your earlier choice is kept. It's in Settings > General and on the Resource Watch page.

## [0.9.15 Beta] - 2026-11-28

### Updates
- The portable version can now update itself. With Check for Updates Automatically on under Settings, Updates, it checks on your schedule and tells you when a new version is out. With Download and Install Updates Automatically also on (or when you click Install Update), it downloads the new portable ZIP in the background, checks it against the website's checksum, and when you close Kodiak Cleaner puts the new files in place of its own and opens again. KodiakCleaner.ini and the Backups, Logs and Reports folders are kept, and if anything goes wrong the old files are put back.
- A portable copy in a folder that can't be changed, such as a read-only drive, still points you to the website download.

## [0.9.14 Beta] - 2026-11-28

### Cleaner
- Deep Cleaning: one button on the Cleaner page that cleans a long list of Windows, browser, program and Advanced Cleaning items, then runs every registry check and fixes what it finds (each fix backed up to a .reg file first). It asks once first and names every item with a caution, such as turning hibernation off, deleting older restore points and signing you out of websites. Your own ticks come back when it's done.
- KodiakCleaner.exe /deepcleaning does the same with no window, for scripts and scheduled tasks. Add /downloads to also empty the Downloads folder. See Settings > Help > Command Line.
- New Advanced Cleaning items: Index.dat Files, Windows Web Cache, Old Prefetch Data, Windows Installer Patch Cache, WebDAV Cache, Microsoft Management Console, Windows Media Player Cache, Office Picture Manager Cache, Windows Search Cache, Windows Font Cache, Windows MUI Cache, Remote Desktop Recent Connections, Network Passwords, Network Data Usage, and Internet Explorer's Form History, Saved Passwords and Last Download Location.
- New Advanced Cleaning items for programs, shown when they're installed: Apple Install Files, Box Drive, Foxit PDF, Nextcloud, Notepad++, VMware and WhatsApp logs, and the temporary files of the Microsoft News, Clipchamp, Netflix, Photos, Snipping Tool, Sticky Notes, Microsoft To Do and WhatsApp Store apps.

## [0.9.13 Beta] - 2026-11-27

### Portable
- The portable download is now called KodiakCleanerPortable.zip. The old link still works and leads to it.
- The version file in the Portable ZIP is named after the exact version, for example 0.9.13.txt, and lists the Beta changes.

## [0.9.12 Beta] - 2026-11-27

### Portable
- The Portable ZIP now has a Kodiak Cleaner Homepage shortcut, a Download Kodiak Cleaner shortcut that downloads the newest Portable ZIP directly, and a version file with the exact version and every change.

## [0.9.11 Beta] - 2026-11-27

### Archives and Discs
- Saving an ISO shows its progress correctly; it could read over 100%.

## [0.9.10 Beta] - 2026-11-27

### Archives and Discs (new tool)
- Clearer tab names: Burn is now Disc Burner and USB Drives is now USB Writer, and every tab has a short line under the tabs saying what it does.
- With nothing open, the page shows one centered card with Open and New and what the tool opens, saves and keeps safe.
- The buttons of steps 1, 2 and 3 line up at the same height on Disc Burner, USB Writer and Audio CD.
- The mouse wheel scrolls a list or box inside the page first, and the page once it reaches the end.
- Drive lists show the drive letter first, then its name, then the disk number, type, size and serial number.
- Drive Info, next to Refresh, opens a small card with the drive's letters, what it is, its disk number (and whether it's disk 0), make, model, serial number and connection, with More Details and Copy.
- USB Writer Simple shows Windows Setup choices (no Microsoft account, which is now on by default, and no TPM, Secure Boot and memory checks) for a Windows ISO, and Keep My Changes Between Starts for a Linux ISO.
- Multi-Boot USB (USB Writer > Advanced) puts several ISOs on one drive with a menu to pick from when the PC starts. ISOs can be added later by copying them into the drive's ISOs folder. It starts on UEFI PCs; with Secure Boot on, Ubuntu and the systems built on it start. Windows installers still need Bootable USB.
- Open ZIP, 7Z, RAR, TAR, TAR.GZ, TAR.BZ2, TAR.XZ, GZ, BZ2, XZ and CAB archives, ISO disc images (including DVD and Blu-ray images that use UDF), BIN/CUE, MDF and IMG images, and VHD and VHDX virtual disks. Browse them like File Explorer, with a folder tree, sizes, types and dates.
- Extract everything, or only what you pick, to any folder. Double-click a file to open it without extracting first. Files already in the folder are kept unless you choose to replace them.
- Make new ZIP, TAR, TAR.GZ and ISO files, and add files and folders, make folders or delete items in them. Nothing changes until you click Save, and the original stays safe until the new file is finished.
- Save As converts from any format it opens to ZIP, TAR, TAR.GZ or ISO, for example a BIN/CUE or ZIP to an ISO. A bootable ISO stays bootable (BIOS and UEFI). 7Z and RAR files open and extract, but can't be changed.
- The Total bar shows how much of a CD, DVD or Blu-ray the files would fill, and a Bootable Image tag shows when a disc image can start a PC.
- Virtual Drives mounts ISO, VHD and VHDX files as drives with Windows' own mounting, lists every mounted image when you click Refresh, and unmounts them. Nothing is installed. VHD and VHDX need administrator rights.
- The row of tabs stays on one line; in a narrow window it gets a little smaller instead of wrapping.
- With nothing open, the bar at the bottom says what it will show instead of staying empty.
- Password-protected archives ask for the password, which is never saved.
- Big, touch-friendly toolbar: four group buttons (File, Edit, Extract, Tools), one group open at a time, and Close as its own button next to Tools. A wider Name column, and Rename (F2 or right-click).
- Edit a file inside an archive: right-click it and pick Edit (or Edit File in the Edit group). Text files open in Notepad, other files in their usual editor. Save it there and the archive shows it as Changed; click Save to put it in. Works for ZIP, TAR, TAR.GZ and ISO.
- The toolbar never wraps or runs off the edge in a narrow window. Pick how it fits by right-clicking it, or under Settings, Appearance, Toolbars: Pop-Out Panels (a group's commands open in a panel under its button), More Button, Shrink to Icons, Scrolling Row or Side Rail. Pop-Out Panels and Icons (the default) also shrinks the group buttons to icons when even they don't fit.
- Saving an edited Windows ISO keeps it bootable and as close to the original as possible: the same file systems, both boot entries, and files copied straight from the original. A file over 4 GB (like Windows' install.wim) is saved with UDF, so it no longer fails. The new image is checked before it replaces the old one.
- Every save, burn, extraction and USB drive writes a step-by-step log (Tools > Logs, or Open Log when something goes wrong), and errors are explained in plain words.
- The Total bar turns red for the part that won't fit and says how much it's over.

### Burn
- Simple 1-2-3: Select Image, Select Burner, Burn, as three big steps that light up one after another. Eject, erase-first, read-back check, Erase Disc and Copy Disc to ISO are under Advanced Settings.
- The burner list shows the drive letter, name and what it writes ("E:  ATAPI iHBS212  (Blu-ray)").
- Burn ISO images to CDs, DVDs and Blu-ray discs with Windows' own disc burning, and check the disc afterwards by reading it back.
- Erase rewritable discs (quick or full), copy a data disc to an ISO file, and eject.

### USB Drives
- Simple and Advanced views. Simple is three big steps (Select Image, Select Target, Flash) that light up one after another; Kodiak Cleaner looks at the image and picks everything else: a Windows ISO becomes a Windows Setup drive for UEFI PCs, a Linux ISO made to be written as it is and drive images are flashed byte for byte, and other ISOs are set up for BIOS and UEFI. Advanced has every setting in Drive Properties, Format Options and Status, starting from the same choices.
- Wipe the Drive First (on by default) removes every partition and both partition tables before writing, so drives left with dozens of partitions (like after ChromeOS) start clean. Thorough also overwrites the whole drive. Flashing also clears an old backup partition table at the end of the drive.
- Factory Defaults sets a drive back to how it came: one partition (MBR, FAT32 up to 32 GB, else exFAT) for USB drives and memory cards, blank for internal drives.
- Clone Drive copies one drive onto another, sector by sector, and reads it back. The target gets the same safety checks as the Drive Wiper; the source can be the Windows drive (read from a snapshot).
- Flash from a Link downloads an image from its web address (https only, only when you click Download), then flashes it.
- Download Linux: pick Arch Linux, Debian, Fedora Workstation, Kubuntu, Linux Mint, openSUSE Tumbleweed, Ubuntu or Xubuntu and Kodiak Cleaner finds its newest release on the project's own website, downloads it and checks it against the SHA-256 published there before using it.
- Every USB write formats the drive and says so plainly: every partition is always removed first, and the drive is checked afterwards by reading it back (every file, for a bootable USB).
- Bootable USB can use NTFS or exFAT for UEFI PCs with a Windows image: a small FAT32 start-up partition is added, so nothing is split. Linux keeps FAT32 for UEFI, and the page says why.
- Bootable USB: make a Windows or Linux setup drive from an ISO, with the partition scheme (GPT or MBR), target system (UEFI, BIOS or both), file system, cluster size, volume label, quick format and an optional bad-block check. A Windows install.wim over 4 GB is split so FAT32 drives start UEFI PCs.
- Windows Setup Choices: remove the TPM, Secure Boot and memory checks, don't require a Microsoft account, skip the privacy questions, create a local account, and use this PC's region and keyboard.
- Windows To Go: install Windows itself on a USB drive (pick the edition) so it runs from the drive.
- Linux live drives can keep files and settings between starts (persistent storage, up to 4 GB).
- Flash an Image: write any .img or .iso, even compressed (.gz, .xz, .bz2, .zip), byte for byte, then read the drive back to check it. Calculate Hash shows the image's SHA-256.
- Save Drive as Image copies a whole drive into an .img file, or a VHD or VHDX virtual disk for Hyper-V and Disk Management. The drive is only read, and NTFS drives are copied from a snapshot Windows takes, so even the running Windows drive can be saved. Copy Only Used Space leaves out free space. Download Windows opens Microsoft's own download page.
- Only USB drives and memory cards are listed unless you ask for more, and the Windows drive is never offered for writing.

### Audio CD
- Simple 1-2-3 for both jobs: Rip a CD (Select CD Drive, Read the CD, Rip) and Burn an Audio CD (Add Tracks, Select Burner, Burn). Audio format and converting are under Advanced Settings.
- Rip audio CDs to WAV, MP3, AAC or WMA, convert audio files between those formats, and burn audio CDs that play in any CD player. Windows' own codecs do the work.

### Windows Image
- List the editions in an install.wim, install.esd or Windows ISO, export an edition (an ESD becomes a WIM you can change), remove one, add drivers to one, or split a WIM for FAT32 drives, using Windows' own DISM.

### Sector Viewer
- Look at the raw sectors of an image file or a whole disk in hex, read-only, with boot records, partition tables (MBR and GPT), FAT, NTFS, exFAT and ISO volume descriptors explained.


### Small Windows
- Nothing overlaps in a small window any more. The window can't be made smaller than 960 by 640, and a page that needs more height than the window has scrolls instead of squeezing its lists together.
- Near the smallest width the sidebar folds to icons on its own and opens again when the window is wider. Opening it by hand keeps it open.
- The mouse wheel scrolls the page from anywhere on it, including over an empty list.
- The page's scroll bar sits in the middle of the space on the right, away from the cards.
- Closing Kodiak Cleaner while something isn't finished (a scan or other task running, an archive with changes not saved, a file from an archive still open in an editor) asks first and lists it all; Keep Open is the default.
- Archives and Discs: the Folders and file lists never get shorter than their empty message and Open button; in a narrow page Folders goes above the file list, and the name of what's open moves under the folder path so it's never cut off.

### Resource Watch (new tool)
- See which programs use the processor, memory, disk and GPU, how much and when: Last Hour, Today, 7 Days or 30 Days, with a chart for any program and a Busiest Hour of Writes column, so a program writing tens of gigabytes an hour stands out.
- The drives' own write counts are shown too, so writes Windows can't put on a program (such as a driver's) still show up.
- Flags programs that go over limits you can change (10 GB of disk writes in an hour, 50% of the processor for 10 minutes, 4 GB of memory, the GPU 60% busy for 10 minutes). New programs (installed and first seen in the last 7 days) and unsigned ones are held to half the limits and flagged the first time.
- A Windows notification when a flagged program starts, at most once an hour per program. Trust a program to stop flagging it; Open File Location and End Program are a right-click away.
- Records only while Kodiak Cleaner is open or in the system tray, off until you turn it on. The history stays on your PC, in Documents\Kodiak Cleaner\Resource Watch (minute details for 3 days, hourly totals for 30 days by default).
- New: Start Kodiak Cleaner When Windows Starts, hidden in the system tray or minimized on the taskbar (Settings > General, and on the Resource Watch page). Off by default.

### Task Manager (new tool)
- See every running process in a tree under the program that started it, or as a flat list, with processor, memory, disk, GPU and network use, description, publisher and status. Sort by any column and search by name, number, publisher or command line (Ctrl+F).
- Live graphs for the whole PC (processor, memory, disk, graphics, network), and for the picked process, plus its last 6 hours from Resource Watch when Resource Watch is recording.
- Details for each process: file location, command line, publisher and signature, start time, user, administrator or not, the Windows services running inside it, and whether it starts with Windows (with its startup impact from Boot Timer).
- End Process, End Process Tree (children first), Suspend and Resume, Open File Location and Search Online. Windows' own critical processes, the display and Kodiak Cleaner itself are never ended or paused.
- Set a process's priority and processor cores, and optionally remember them for that program so they're put back each time it starts while Kodiak Cleaner is open. Realtime is never set.
- Network shows every open connection per process, with addresses described as This PC, Local network or Internet (never looked up online). As administrator it also shows how much each process sends and receives.
- Locked Files: drop or pick a file or folder to see which programs have it open, then ask them to close it, show them, or end them.
- Options: open Kodiak Cleaner's Task Manager with Ctrl+Shift+Esc instead of Windows' (installed copy only, off by default, undone by turning it off, uninstalling or Remove Windows Changes), and a small processor readout in the system tray (off by default).
- Nothing samples in the background: the numbers come from Resource Watch's sampler, every 5 seconds, only while the page is open (or a remembered rule or the tray readout needs them).

## [0.9.9 Beta] - 2026-11-19

### Look and Feel
- Numbers now line up: every digit takes the same width in tables, counters, sizes, percentages and times, so columns stay straight and a counting number no longer jumps sideways.
- Rounded corners nest evenly. The highlight inside segmented buttons and the keyboard focus ring around buttons follow the corner they sit in, so the gap between them is the same all the way round, in every color scheme.
- An empty list now says what's missing in a short title, what goes there, and, where one step fills it, offers that step as a button (for example No Duplicates Yet with a Search button).
- Each page keeps one main (filled) button: Getting Started on About, Back Up Now in Settings > Advanced, and Report a Bug, Request a Feature, Security and Star on GitHub in Contact & Feedback are now plain buttons, so Check for Updates, Send Feedback and each page's own main action stand out.

## [0.9.8 Beta] - 2026-10-26

### Duplicate Finder
- Every In-Depth search now hash checks its similar sets. Files with the same SHA-256 as another file in their set are marked Identical (in the Notes column, the set's heading and its badge) and can be ticked or picked by Keep Original right away, without clicking Verify Hashes. Files the same size as another in their set but with a different SHA-256 say so.
- A similar file that also has exact copies elsewhere says how many are listed under Identical.

## [0.9.7 Beta] - 2026-10-26

### Settings and Appearance
- Each Color Scheme tile in Settings > Appearance is now filled with a soft gradient of its three main colors, in place of the strip. The name, description and Supporter Theme tag sit on a frosted panel so they stay easy to read.
- Every color scheme now uses Fredoka, the Kodiak Cleaner font, for all text, in its real Regular and SemiBold weights, so nothing looks bolder in one scheme than another and switching schemes no longer changes the size of the window's text.

## [0.9.6 Beta] - 2026-10-26

### Settings and Appearance
- Each Color Scheme in Settings > Appearance now shows a strip of its three main colors (primary, secondary and background), so you can see what it looks like before you pick it. The strips follow Light or Dark mode. The schemes now sit two to a line.
- Why These Colors is now a numbered list (1. Honey, 2. Classic, 3. Glacier, 4. Lagoon), and Classic is described as my thank-you to supporters.

## [0.9.5 Beta] - 2026-10-26

### Microsoft Store
- The 0.9.3 Beta try at putting Open Kodiak Cleaner in Windows 11's short Recycle Bin menu is removed from the Store package, since Windows never loads it there. The Recycle Bin setting now says to use Shift + right-click (or Show More Options) to find it.

## [0.9.4 Beta] - 2026-10-26

### Microsoft Store
- Open Kodiak Cleaner is back under Show More Options on the Recycle Bin in the Store version. Windows 11 doesn't allow it in the short right-click menu there, and the 0.9.3 Beta try hid it from both menus.

## [0.9.3 Beta] - 2026-10-26

### Microsoft Store
- Kodiak Cleaner can now be built as a Microsoft Store (MSIX) package. Nothing changes for the MSI and portable versions.
- The Store version keeps its settings in its own app folder (Windows removes it on uninstall), and its backups, logs and reports in Documents\Kodiak Cleaner like the MSI.
- The Store installs its updates, so the Store version never checks the website; Check for Updates opens the Store's Downloads page.
- Skip UAC, administrator scheduled cleanings and the Driver Cleaner's Safe Mode restart are left out of the Store version (Windows doesn't start Store apps in Safe Mode).
- Settings > Application > Before You Uninstall has a Remove Windows Changes button in the Store version, since a Store uninstall can't turn off Clean When Windows Starts, the Recycle Bin menu or scheduled cleanings by itself.
- System Information and bug reports show "Microsoft Store" as the install type.
- In the Store version, "Open Kodiak Cleaner" is offered in Windows 11's short right-click menu for the Recycle Bin (an early try: if Windows doesn't show it there, it stays under Show More Options as before).

## [0.9.2 Beta] - 2026-10-26

### Terms of Use
- Supporting on Ko-fi can be one time or monthly, with a link to the new Refund Policy at kodiakcleaner.app/refunds/.
- The supporter extras now list the Lagoon theme too, and the update-check sentence matches the Privacy Policy (Check for Updates, Check Now, or the schedule you pick).
- A new Governing Law section (Illinois, USA). Effective October 26, 2026.

## [0.9.1 Beta] - 2026-10-25

### Settings and Appearance
- New Settings > Tools page lists every tool A to Z with a switch. Turn off the tools you don't use to hide them from Favorites and Tools in the sidebar and from the jump list; turn one back on and it returns to the same place. Show Every Tool brings them all back, and so does Reset to Default.
- Right-click any tool in the sidebar and pick Hide from Sidebar to hide it straight away.
- A hidden tool still opens from a link or the command line (--page=), with a note saying where to turn it back on. Hiding a tool never stops the command line, scheduled cleanings or Clean When Windows Starts.
- If every tool is hidden, the sidebar says so and Choose Tools opens Settings > Tools.

### Command Line
- New Settings > Help > Command Line page explains every switch, the exit codes, using it in scripts and as administrator, and the page names for --page=, with a Copy button for each example.
- KodiakCleaner.exe /help now also lists /autoclean, /schedule:, --page= and every page name, and shows in a window that scrolls when there's no console.
- The README's Command Line section covers every switch with examples, the exit codes, administrator rights and every page name, and the FAQ has new answers on the command line and on hiding tools.

### Fixes
- Mass Rename: the outline around an example or a part at the left edge of the rules is no longer cut off. The same spacing is fixed in Duplicate Finder's options and the other scrolling areas laid out the same way.

## [0.9.0 Beta] - 2026-10-25

The first Beta of Kodiak Cleaner: a small, honest cleaner for Windows 10 and 11 with no telemetry, no ads, no bundled offers and no background services. Everything below is in this release.

### Cleaner
- Analyze shows how much space each item would free before anything is deleted, then Run Cleaner cleans what you ticked.
- Cleans Windows temporary files, the Recycle Bin, thumbnail and shader caches, error reports, crash dumps, Windows Update and Delivery Optimization caches, recent document lists and broken shortcuts.
- Cleans the cache, history, cookies and more for Brave, Google Chrome, Microsoft Edge, Mozilla Firefox, Opera, Vivaldi and other popular browsers, each with its own icon. Browsers that are open are skipped.
- Cleans caches, logs and installer leftovers of common programs, but only when they're installed.
- Advanced Cleaning holds deeper items behind a warning, including Windows' own cleanup tasks. Riskier items carry a caution and ask before they're ticked.
- Search, Sort By (Default, A to Z, Last Cleaned, Most Space Freed, Largest Found) and Reset to Default.
- Scheduled Cleaning cleans chosen items on chosen days through Windows Task Scheduler, with nothing running in between.
- Clean When Windows Starts, and a command line for scripts.

### Registry
- Finds entries that point at files or programs that no longer exist, across 15 checks, and only reports what is definitely gone.
- Every fix is saved to a .reg backup first, so any fix can be undone.
- Back Up Now saves the registry areas Kodiak Cleaner can change in one file.

### Startup
- Lists the programs that start when you sign in, for you and for all users, each with its icon.
- Turn programs off or on, add a program, or remove an entry (backed up first). History restores removed entries.
- Tells you when a program adds itself to startup, so you can keep, turn off or remove it.

### Programs
- Lists installed programs with their icons, and uninstalls one or several, one at a time.
- After an uninstall, offers to remove the folders, shortcuts and registry keys the program left behind.
- Repair, Rename and Delete Entry, plus Copy Product Code and Copy Uninstall Command.
- History records every removal and change, and restores what it can.

### Tools
- Boot Timer: restarts and times your PC's startup, then shows what slowed it down.
- Browser Extensions: lists every browser's extensions and turns them off or removes them.
- Defrag and TRIM: defragments hard drives and trims SSDs with Windows' own optimizer, matched to each drive.
- Disk Analyzer: a map of what fills a drive or folder, colored by kind of file.
- Drive Wiper: wipes free space or whole drives with the right method for each drive type, after three checks, and checks a drive's health.
- Driver Cleaner: removes old graphics or audio drivers completely before a fresh install, with backups and a Safe Mode option.
- Duplicate Finder: finds identical files, and files that are alike, on drives or in folders, and keeps the likely original.
- Empty Folders: finds empty folders and moves the ones you pick to the Recycle Bin.
- Hash Checker: works out MD5, SHA-1, SHA-256, SHA-384 and SHA-512 and checks files against a list of hashes.
- Integrity Check: checks and repairs Windows files, drives and memory with Windows' own tools.
- Large Files: finds the files taking the most space.
- Mass Rename: renames many files at once by a pattern, shows every new name first, and can undo it.
- Scheduled Tasks: shows what Windows runs on a schedule, turns tasks off or on, and backs up, deletes and restores them.
- System Information: your PC at a glance, with a detailed view and reports you can save.
- System Restore: creates and removes restore points, and sets up Point-in-Time Restore on Windows 11.

### Settings and Appearance
- Four color schemes: Honey for everyone, plus Classic, Glacier and Lagoon for supporters. Accent colors, light or dark mode, and a Text Size slider from 80% to 200%.
- Favorites at the top of the sidebar: pin any tool, drag to reorder, and widen, lock or collapse the sidebar.
- A small card shows what a tool is doing while you use another page.
- Search the settings, back up and restore them, and Reset to Default.
- Runs as a normal user and asks for administrator rights only when a page needs them.
- Check for Updates downloads the installer from Kodiak Cleaner's website and checks it before installing. Automatic checks are off until you turn them on.
- Installed with the MSI, or portable from any folder.

### Privacy
- Everything stays on your PC: no telemetry, analytics, crash reports, accounts or ads.
- The only time Kodiak Cleaner goes online is to check for updates, and only when you ask or turn on automatic checks.
- Settings, backups, the activity log and reports are plain files on your PC. The activity log can be turned off.
- Contact & Feedback opens the website's contact form in your browser, so nothing is sent unless you send it.
