# Frequently Asked Questions

## Can I Burn a CD, DVD or Blu-ray?

Yes. Open Disc Burner under Tools, pick the disc drive and an ISO file (or click Burn to Disc on the Archives and Discs toolbar with an ISO open) and click Burn. Windows' own disc burning writes it, and Check the Disc Afterwards reads it back to make sure. The tab also erases rewritable discs and copies a data disc to an ISO file. To burn music for a CD player, use the Audio CD tab.

## Can I Copy a Drive to a VHD or VHDX File?

Yes. Open USB Writer under Tools, choose Advanced, pick Save Drive as Image and choose VHD or VHDX (or IMG for a plain byte-for-byte copy). Turn on Show Non-USB Drives to list internal drives, including the Windows drive. The drive is only read, never changed. NTFS drives are copied from a snapshot Windows takes for the copy (and removes afterwards), so even the Windows drive you're running can be saved. Copy Only Used Space leaves out free space, so the file is about as large as the files on the drive. Open the result in Hyper-V, or attach it in Disk Management or Virtual Drives to look inside. It needs administrator rights.

## Can I Get Back a File I Deleted?

Often, if you look soon. It reads NTFS drives (most Windows drives) and FAT32 and exFAT camera cards and USB sticks. Open Deleted File Recovery under Tools, pick the drive and click Find Deleted Files: Kodiak Cleaner reads the drive's file table for files marked deleted and shows each one's chance of coming back. Tick the ones you want and click Recover Ticked Files, then choose a folder on another drive (a USB drive, for example), so the copies can't overwrite what you're recovering. Until then, use that drive as little as you can: every new file can take a deleted file's place. It needs administrator rights.

## Can I Make a Bootable USB Drive?

Yes. Open USB Writer under Tools. Simple takes three steps: Select Image, Select Target, Flash, and Kodiak Cleaner picks the rest. Advanced has every setting: Bootable USB (Windows or Linux, with Windows Setup choices such as skipping the TPM check), Windows To Go, Multi-Boot USB (several ISOs with a menu), Flash an Image, Clone Drive and Factory Defaults. Everything on the drive is replaced, Kodiak Cleaner asks first, the Windows drive is never offered, and writing needs administrator rights. Drive Info shows which drive is which.

## Can I Open ZIP, 7Z, RAR or ISO Files?

Yes. Open Archives and Discs under Tools, click Open (or drop the file on the page) and browse it like a folder. Extract copies everything, or only what you pick. It also opens TAR, GZ, CAB, BIN/CUE, IMG, VHD and more. ZIP, TAR and ISO files can be made and changed (right-click a file inside and pick Edit), and Save As converts between formats. 7Z and RAR files open and extract but can't be changed. To use an ISO or VHD like a drive, click Mount; Windows does the mounting.

## Can I Pause a Scan and Finish It Later?

Yes. Close Kodiak Cleaner while a scan or check is running and it asks first: Pause and Resume Later saves where it is, Cancel Task and Close stops it, and Keep Running leaves it open. The next time Kodiak Cleaner opens it offers to resume. Hash Checker keeps the files already hashed and Drive Health's Deep Scan skips the drives already read; Disk Analyzer, Duplicate Finder, Empty Folders, Large Files and the Cleaner's Analyze start again on the same places. Cleaning, wiping and other tasks that change things can't be paused. Settings > General > Running Tasks sets what happens.

## Can I Rip or Burn an Audio CD?

Yes. Open Disc Burner under Tools and choose Audio CD. Read the CD lists its tracks; Rip Tracks saves the ticked ones as WAV, MP3, AAC or WMA. Convert Audio Files changes files from one of those formats to another, and Burn an Audio CD makes a CD that plays in any CD player. Windows' own codecs and disc burning do the work, so nothing is installed.

## Can I Run Kodiak Cleaner from the Command Line?

Yes, with no window, so it fits in a script. /clean cleans what's ticked on the Cleaner page, /registry fixes the registry (each fix backed up first), /deepcleaning runs Clean Everything, and /uninstall: with a program's name backs up its entries and runs its uninstaller. --page= with a page's key, such as --page=rename, opens that page. Each tool has a command too, such as /startup: alone it only lists, and words like off make changes (/json for JSON). /help lists them all. Turn on Settings, Command Line, Run Kodiak Cleaner from the Command Line to type kodiak from any folder, and run as administrator to clean items shared by all users. Settings, Command Line has every switch with a Copy button, and the website's Command Line page has a step-by-step guide.

## Can I Use Kodiak Cleaner Instead of Windows Task Manager?

Yes. Open Task Manager under Tools to see every running process in a tree under the program that started it, with live processor, memory, disk, GPU and network use. Click a process for its file location, command line, publisher, services and startup impact, and to end it, end it with everything it started, suspend it, or change its priority and processor cores (Remember for This Program puts them back whenever it starts while Kodiak Cleaner is open). Windows' own critical processes are never ended. On an installed copy, Task Manager's Options can make Ctrl+Shift+Esc open Kodiak Cleaner's Task Manager instead of Windows'; it's off until you turn it on, and turning it off, Remove Windows Changes or uninstalling puts Windows' back.

## Can Kodiak Cleaner Remind Me to Run a Tool?

Yes. Check My PC, Drive Health, Integrity Check and Registry each have a time, such as every 30 days for Drive Health. When one hasn't run for that long, a pop-up lists it with Run Now (once a day at most). Turn on Run Them Automatically and they run by themselves in the background instead, while Kodiak Cleaner is open or in the tray. They only read; nothing is fixed or removed. Change the times, or turn either off, in Settings, Tools, Reminders for Tools That Are Due.

## Does Kodiak Cleaner Send Anything Online?

Not unless you ask. Kodiak Cleaner sends nothing on its own, shows no ads and has no tracking. If you'd like to help, Send Usage Report, Send Log Report and Send Error Report under Settings, Contact and Feedback show you every word of a report and send it to Ted only when you press Send. Otherwise it only goes online to check for updates, and only when you click Check for Updates or turn on Check for Updates Automatically under Settings, Updates. Buttons such as Support on Ko-fi, Get Latest Driver and the Contact and Feedback buttons open your browser only when you click them. Task Manager's Search Online opens a web search only when you click it, and network addresses are never looked up. Integrity Check's Windows image repair is Windows' own DISM tool, which may download repair files from Windows Update.

## How Do I Back Up My Drivers?

Open Driver Backup under Tools and click Back Up Every Driver. Every driver that didn't come with Windows is copied with Windows' own tool into Documents\Kodiak Cleaner\Backups\Drivers, with a list and Restore Drivers.cmd. After reinstalling Windows, run that file (or Restore These Drivers on the page) to put them all back. Under Advanced you can back up only some drivers or save to a USB drive. It needs administrator rights.

## How Do I Change How Long Notices Stay?

Go to Settings > General > Pop-Ups and Alerts. The switch beside Notifications turns every notification off (or on) in one touch; answers to something you click, like Check for Updates, still show. Click Choose to pick them one by one: Cleaning Stopped for Safety, Drive Almost Full, Drive Health Problems, Resource Watch Alerts, Startup Items to Review, Still Running in the Tray, Tools That Are Due and Updates (with Updates off, a new version found by the automatic or scheduled check doesn't show the banner; Settings > Updates and About still have it). Under Advanced, pick how long a notice stays before it hides by itself (10 seconds to 1 hour, 2 minutes unless you change it), or choose Until I Restart Kodiak Cleaner or Never Hide Them (kept even after a restart). Every notice follows it, including the line under Check for Updates. Keep Warnings Until I Close Them keeps only warnings, and Clear Notices When the Window Closes or Minimizes (on unless you turn it off) dismisses notices as the window goes to the tray or is minimized. The time keeps running while Kodiak Cleaner is in the tray; it only waits while you're pointing at a notice. Windows decides how long its own notifications by the clock stay, but one still showing after your time is taken down.

## How Do I Check That a Download Isn't Damaged?

Open Hash Checker under Tools and drop the file on the page (or click Add Files). Copy the hash the download page lists into Expected Hashes, or drop the .sha256, .md5 or SHA256SUMS file that came with the download. Each file then shows Verified when it matches, or Doesn't Match when it differs from the one listed, which means it is damaged, changed or a different version. Press Ctrl+F to find a file by its name or any part of a hash. To let someone check a file you send or export, click it and choose Create Hash File: a small .sha256 file is saved beside it, and dropping that file here later shows Verified if the file hasn't changed. Hash Checker only reads your files and never sends them anywhere.

## How Do I Choose the Page Kodiak Cleaner Opens To?

Open Settings, General and, under Opening Kodiak Cleaner, pick a page in Open To. Kodiak Cleaner shows it when it starts and each time you open it again from the tray. It's the Cleaner unless you change it; Last Page Used picks up where you left off. If something is still running when you open it from the tray, a Running Tasks window lists each task with its progress and an Open button; turn that off with Show Running Tasks First. Right-click the tray icon and choose Show Running Tasks to see it any time.

## How Do I Choose What Starts with Windows?

Open Choose What Starts from Startup, Scheduled Tasks or Services. Tick Allowed for everything you want to start with Windows (Allow Everything That's On does it for all of them at once), then Turn Off the Rest turns off everything else in one click. Nothing is deleted, and each item is recorded with when and why it was turned off. After a week (or the days you pick) Kodiak Cleaner asks whether any should be turned back on.

## How Do I Delete a File So It Can't Be Brought Back?

Open File Shredder under Tools, drop the files or folders on it (or add them), and click Shred Files. Each file is written over, renamed to random letters, emptied and deleted, so recovery programs find nothing. Turn on Add Shred to the Right-Click Menu under Advanced to shred straight from File Explorer. SSDs and flash drives may keep a hidden copy in a spare cell no program can reach; for a drive you're giving away, use Drive Wiper.

## How Do I Find a Program That Slows My PC Down?

Open Resource Watch and click Start Watching. While Kodiak Cleaner is open or in the system tray, it notes every 5 seconds what each program uses (processor, memory, disk reads and writes, GPU) and keeps the history on your PC. Pick a period and a program to see when it was busy. Programs that go over the limits on the page are flagged, and Windows shows a notification when a flagged program starts. New and unsigned programs get half the limits. To watch from the moment you sign in, turn on Start Kodiak Cleaner When Windows Starts. Nothing is sent anywhere.

## How Do I Find Which Program Has a File Open?

Open Task Manager, choose Locked Files, and drop the file or folder on the page (or click Pick Files or Pick a Folder). Every program holding it open is listed, with Ask to Close, which asks the program to close the way Windows does before an update, and End Process. Kodiak Cleaner never closes a single open file inside a program, since that can damage the program's work.

## How Do I Fix the Internet When It Stops Working?

Open Network Repair under Tools and click Repair the Network. It first tests the connection step by step (adapter, address, router, DNS, website names and the internet) and says what's wrong, then runs Windows' own fixes in order, and tests again afterwards to show what was fixed (Test the Network runs only the test). The fixes: it clears the DNS cache, gets a new address, and resets Winsock and TCP/IP, after backing up the network settings to a .reg file. Some fixes finish after a restart, and the page says so. Advanced lets you pick each step, including turning off a proxy, restarting the network adapters and Windows' full Network Reset. Most steps need administrator rights.

## How Do I Fix Windows Update When Updates Won't Install?

Open Windows Update Repair under Tools and click Repair Windows Update. It makes a restore point, stops Windows' update services, renames the download cache, the signature store and the update schedule so Windows makes fresh ones, and starts the services again; then open Windows Update and click Check for Updates. If Windows is waiting for a restart, the page says so: restart first. Advanced lets you tick the steps (the button then runs the ticked ones and says Default, All or Custom, and remembers them), adds Windows' DISM image repair for updates that still fail, and Remove Old Copies deletes the renamed folders once updates work again. It needs administrator rights.

## How Do I Hide a Tool I Don't Use?

Right-click it in the sidebar and pick Hide from Sidebar, or turn its switch off under Settings, Tools, which lists every tool A to Z. A hidden tool leaves Favorites and Tools in the sidebar and the jump list, and nothing else changes: turn its switch back on and it returns to the same place, and Show Every Tool brings them all back. A hidden tool still opens from a link, an older jump list or --page=, with a note saying it's hidden, and the command line, scheduled cleanings and Clean When Windows Starts keep working. If every tool is hidden, the sidebar says so and Choose Tools opens Settings, Tools. Reset to Default shows every tool again.

## How Do I Jump to an Item by Typing Its Name?

Click a list or table (or Tab to it) and start typing, just like in File Explorer. Kodiak Cleaner jumps to the first entry whose name starts with what you typed and highlights it: type "goo" quickly to reach Google Chrome. Wait a second and the next letter starts a new name. Press the same letter again to step through every entry starting with it. Nothing is hidden or filtered, so use the search box above a list to narrow it down instead. It works in the sidebar too: with a page focused, type a tool's name to move to it, then press Space or Enter to open it. Typing in a search box or another text box is never taken over, and Space on its own still ticks the highlighted entries.

## How Do I Lock the Risky Tools With a PIN?

Settings > Guards and Lock > Lock Risky Tools asks you to pick a PIN or password, then asks for it (or for Windows Hello, where it's set up) before Drive Wiper, Driver Cleaner, File Shredder, Programs, Registry and Settings open. Under it you choose the tools, Lock Again After (Right Away to 1 hour, or until Kodiak Cleaner closes) and Lock Now. Only a scrambled copy of the PIN is kept, never the PIN itself. Forgot it? Close Kodiak Cleaner, delete the lines under [Kodiak Lock] in KodiakCleaner.ini (beside KodiakCleaner.exe, or Program Files\Kodiak Cleaner for the installed copy) and start it again. That's also why Kodiak Lock keeps people who share the PC out of the risky tools but isn't a replacement for your Windows password.

## How Do I Make Kodiak Cleaner Take Less Room?

Under Settings, Appearance, pick a Size. Compact draws everything a little smaller with tighter page edges, keeping the spacing between things, so every tool fits a small laptop screen or a smaller window. Medium is the normal size. Large does the opposite: everything is at least 15% bigger than Medium, and it grows with the window up to 150%, so a big or maximized window is filled. Size works together with Text Size.

## How Do I Make the Text Bigger?

Under Settings, Appearance, move the Text Size slider. It makes text, icons and buttons bigger or smaller in every Kodiak Cleaner window, from 80% to 200% of the normal size, and the new size is used when you let go (or straight away with the arrow keys). It adds to the display scaling set in Windows, which Kodiak Cleaner already follows. On a small screen, a window grows only as far as it still fits on the screen. Click Default Size to go back to 100%.

## How Do I Make Tools Open Instantly?

They mostly do already. A few seconds after Kodiak Cleaner starts, it gets the tools you're likely to open next ready in the background: the page it opens to, the tools you've opened most lately and your Favorites, up to six. Their pages are built and their lists read, so they open at once. Resting the mouse on a tool in the sidebar gets it ready before you click. For every tool, turn on Optimized Mode under Settings, Tools, Ready Tools: every tool is got ready at start and kept ready, and Read the Lists Again can refresh them on a schedule. It uses more memory. Without Optimized Mode, a tool you haven't opened for 30 minutes lets go of its page and list and the memory goes back to Windows (Unused Tools Give Back Memory sets how long, or Never).

## How Do I Move Kodiak Cleaner to a New PC?

Under Settings, Backups, click Back Up Settings. It saves a dated copy of your settings and your Programs and Startup histories in Backups\Settings. Install Kodiak Cleaner on the new PC, close it, then copy those files over KodiakCleaner.ini, Backups\Programs History\history.json and Backups\Startup History\history.json. A Supporter code is part of the settings, so it moves with them.

## How Do I Move My Wi-Fi Networks and Programs to a New PC?

Open Move to a New PC under Tools on your old PC and click Make a Move Kit. It saves one ZIP with your saved Wi-Fi networks and passwords, your Windows product key, the list of your programs, Kodiak Cleaner's settings and backups, and Everything on This PC: a page listing your folders, programs, startup programs, printers, network drives, extensions, fonts and hardware, so nothing is forgotten. Copy it to the new PC, open Move to a New PC there, choose Open a Kit and click Restore Everything; Open the Full Record shows the old PC's page. To keep a kit ready all the time, choose a folder under Advanced > Save Kits To (a USB drive or network share) and turn on Make a New Kit Automatically. The ZIP holds passwords as plain text, so keep it private and delete it after the move. Saving the passwords needs administrator rights.

## How Do I Pin a Tool to Favorites?

Right-click any page in the sidebar and pick Pin to Favorites, or drag it up into Favorites. Favorites stay at the top of the sidebar while the Tools list below them scrolls. Drag a favorite or a tool to a new place in its list, or right-click it and pick Move Up or Move Down; drag a favorite down into Tools to unpin it. The entry you drag is outlined, and the list it will land in is tinted. Reset Tools Order, under the last tool, puts Favorites back to Cleaner, Registry, Startup and Programs in that order (any other pinned tools go back to Tools) and the tools back in A to Z order. Under Settings, Tools, Favorites Order shows favorites in your own order or A to Z, and Restore Default Order puts Cleaner, Registry, Startup and Programs back at the top.

## How Do I Report an Error to Ted?

When something goes wrong inside Kodiak Cleaner or one of its tools, it saves an error report on your PC and the pop-up offers Send Error Report, Copy Error Report and Save as ZIP. If Kodiak Cleaner ever closes unexpectedly, it offers the same the next time it starts (it also checks Windows' own log for crashes). Every error is listed under Settings, Contact and Feedback, Error Reports, where Save Error Report as ZIP makes one file you can attach to an email or the Contact Us form. A report holds only what's needed to fix the error: when it happened, which tool, the error, where in Kodiak Cleaner's code, and the last few pages you opened. Your files, folder names, user name, PC name, email and network addresses are removed, and nothing is sent unless you press Send.

## How Do I See What a Cleaning Removed?

Click Cleaning Reports on the Cleaner page. It lists every cleaning, wherever it started, with what each item removed, and opens its report or run log. After Analyze, Run Cleaner or Clean Everything you can also click Save Report for a detailed report. For cleanings that run without a window, turn on Settings, Cleaning, Save a Detailed Report of Background Cleanings. Everything is kept for Settings, Backups, Keep Reports and Logs For (90 days unless you choose fewer). Reports list file names, never what's inside, and stay on your PC.

## How Do I Select Many Items at Once?

Click an entry to tick it. Shift-click another to tick everything in between, and Ctrl-click to highlight without ticking, as in File Explorer. Drag on the list to draw an outline over many entries. Space ticks the highlighted entries. Right-click any list for Select All, Select None, Invert Selection and Copy, and Ctrl+A ticks everything. Drive Wiper, Driver Cleaner and Duplicate Finder leave Select All out, so one slip can't pick every drive, driver or copy.

## How Do I Start Kodiak Cleaner in the System Tray?

Open Settings, General and, under Opening Kodiak Cleaner, set Open Kodiak Cleaner As to In the System Tray (nothing shows on screen; click the tray icon to open it, and click it again to hide it; Clicking the Tray Icon and Double-Clicking the Tray Icon, under System Tray, pick what a click and a double-click do) or Minimized on the Taskbar. For one shortcut only, add --tray, --silent or --minimized after KodiakCleaner.exe in the shortcut's Target. To have it start by itself in the tray when you sign in, turn on Start Kodiak Cleaner When Windows Starts just below (it turns on by itself with Close or Minimize to System Tray); Open As When Windows Starts, under it, picks how. To have that start open with administrator rights without Windows asking each time, turn on Start as Administrator Without Asking under it (installed copy only; turning it on needs administrator rights). Getting Started and What's New wait until you open the window.

## How Do I Stay Signed In to Some Sites?

Add them to Settings, Cleaning, Cookies to Keep, such as google.com (which keeps mail.google.com too). When the Cleaner clears a browser's cookies, those sites' cookies stay and every other site's are removed, so you stay signed in where you want. With no sites on the list, the browser's Cookies item removes them all.

## How Do I Stop a Program That Keeps Starting With Windows?

Some programs, like OneDrive, put themselves back in startup when they start or update, sometimes from a second place such as a scheduled task. Turn it off first. If it comes back, open Startup, click Choose What Starts and tick Startup Guard for it (or right-click it on the Startup page and choose Turn On Startup Guard). Every place it starts from is turned off, and Startup Guard checks again each time you sign in and turns it off again if it put itself back. Untick Startup Guard to undo it. If the program has its own "Start with Windows" setting, turning that off too is the gentlest fix.

## How Do I Stop the Window Sliding Onto My Other Screen?

Snap the Window to Screen Edges (Settings > General > Window) is on unless you turned it off. Drag the window, or one of its edges, close to the edge of the screen and it snaps onto it and stays there; push well past the edge to move it to another screen, or hold Shift while dragging to move it freely. To keep it on its screen unless you hold Shift, set Moving to Another Screen to Only While Holding Shift.

## How Do I Stop Windows Undoing My Choices?

Settings > Guards and Lock > Guard My Choices (on by default) watches the choices you make in Kodiak Cleaner while it's open or in the tray. Privacy Guard turns a privacy switch you turned on back on when Windows or an update turns it off. Built-In Apps Guard removes again an app you removed that a Windows update brought back (Get It Again lets it stay). Hosts File Guard tells you when another program changes the hosts file and offers Put It Back. Browser Guard tells you about a new browser extension, home page, start page or search engine. Each guard can be turned off under it, and what they did is in Open Reports.

## How Do I Undo a Change?

Open Settings > Undo Center (under Protect): it lists every way to undo in one place, with a button for each.

- Programs and Startup: History on each page restores what you removed.
- Registry: every fix is saved as a .reg file in Backups\Registry first. Double-click it to put the keys back.
- Files from Duplicate Finder, Large Files and Empty Folders: restore them from the Recycle Bin.
- Renamed files: Mass Rename, Undo Last Rename.
- Scheduled tasks: Scheduled Tasks, Restore.
- Whole PC: System Restore. Driver Cleaner makes a restore point before it removes drivers.

Files the Cleaner deletes, wiped free space and erased drives can't be brought back.

## How Do Supporter Codes Work?

Every cleaning tool in Kodiak Cleaner is free. If you support it on Ko-fi with $10 or more, you receive a Supporter code by email. One supporter code covers up to 10 of your computers. Need more? Use the contact form at kodiakcleaner.app/contact/. Enter it under Settings, Supporter and click Apply Code. The code is checked on this PC only and is never sent anywhere. It unlocks updates that download and install inside the app (by themselves if you like), the Classic, Glacier and Lagoon themes and a Supporter badge you can hide, and the Support link and startup reminders go away.

## How Do Updates Work?

Click Check for Updates on About, or in Settings, Updates. Every copy checks for free and tells you when a newer version is out; without a Supporter code, Get the Update opens the website so you can download and install it yourself (your settings, backups and Supporter code are kept). With a Supporter code, Kodiak Cleaner downloads the update inside the app, checks the file is exactly the one the website lists, and installs it; the portable version swaps in its new files when you close it. While it works, a banner at the top of the window says what it's doing, with a thin progress bar, and Restart to Update installs the update right away (Dismiss only hides the banner). Automatic checks are off until you turn them on, and Scheduled Update Check can check at set times even while Kodiak Cleaner is closed. Download and Install Updates Automatically, Install Right Away When Running as Administrator and Install Updates the Scheduled Check Finds come with a Supporter code. Copies from the Microsoft Store are updated by the Store.

## How Long Does Each Tool Take?

The line at the bottom of each tool page says how long its jobs usually take and, once you've run them, your own average on this PC. While a tool runs, the lines under its progress bar say what it's doing right now in plain words (for example "Step 4 of 4: Checking the change journal on C:"), what that means and how long that step usually takes for your drive's size and type. Afterwards that line says how long the run took and whether that was faster or slower than your average. The times are kept only on this PC, in Logs\Step Times.csv; open it from Settings, Tools, Time Guide, where you can also turn the line off. The X at the end of the line hides it too; turn it back on there.

## Is It Sleep, the Network or a Driver?

Open Troubleshooter under Tools, pick what's happening (or Not Sure) and click Find the Cause. It reads Windows' own logs and says whether the trouble is sleep and power, the network, a driver or the hardware, with the entries behind it and what to try. Does It Really Sleep? tells you whether the PC goes to sleep by itself after its timer, how long it slept, what woke it and, run as administrator, what is keeping it awake. Network drops right as the PC sleeps, wakes or restarts are normal and aren't counted. To test a problem that comes and goes, press Watch from Now under Advanced, wait for it to happen (or leave the PC alone past its sleep time), then click Find the Cause: it reads only what happened since. Nothing is changed or sent.

## Is Kodiak Cleaner Safe to Use?

Kodiak Cleaner only changes what you pick. Registry fixes, startup entries, scheduled tasks and drivers are backed up before they are changed or removed, and found files go to the Recycle Bin where possible. Advanced Cleaning shows a warning every time it opens, and Drive Wiper asks three times before it erases a drive. Kodiak Cleaner is still being tested, so look over each list before you click, and keep your own backups of anything important.

## What Do the Glass Window Styles Do?

Settings > Appearance > Window Style changes how the windows, sidebar and cards are drawn. Solid is the usual look, and Gradient adds soft accent tints. Glass, Gradient Glass and Liquid Glass (with a Supporter code, on Windows 11) let your desktop show softly through frosted panels; Liquid Glass adds rounder corners, bright edges and a soft light that follows the pointer. Glass Backdrop picks Mica, soft and tinted by your wallpaper, or Acrylic, which blurs what's behind the window. Text stays easy to read in every style. The glass styles need Transparency Effects on in Windows Settings > Personalization > Colors, and High Contrast off.

## What Does Clean Everything Do?

Clean Everything, on the Cleaner page, opens a list of every Cleaner item and registry check. Everything that's safe to clean starts ticked; items that cost you something you'd want to keep, such as saved passwords and open tabs, are marked Not Recommended with the reason. Change the ticks, then Save or Start Cleaning. It asks once before it starts, and your Cleaner page ticks come back afterwards. From a script, KodiakCleaner.exe /deepcleaning cleans the same ticks with no window.

## What Does Reset to Default Keep?

Reset to Default, under Settings, Advanced, puts every setting, your sidebar Favorites and your Cleaner selections back to how they were at install, and shows every hidden tool again. It keeps your Supporter code, your cleaning history, when each tool last ran, your scheduled cleanings and every backup, log and report.

## What Does Wiping Free Space Do?

Deleting a file only marks its space as free, so the old contents stay until something writes over them. Wiping free space fills the free space with zeros, then deletes that filler. Your own files are never touched. It's in Drive Wiper (Free Space Only, any drive) and in the Cleaner's Advanced Cleaning (the Windows drive). While it runs the drive is full, so other programs may warn about low space; Stop removes the filler at once. An SSD doesn't need it, since it clears deleted data itself.

## What Is Kodiak Cleaner Beta?

Kodiak Cleaner Beta (versions 0.9) is the last step before the first full release, 1.0. Every tool is there, and more people are testing it, so please report anything that doesn't work under Settings, Contact and Feedback. About, See All Changes lists every change in the Beta.

## When Was a Program Installed or Updated?

Open Update History under Tools. It lists every install, update and removal of your programs, Store apps and Windows updates, newest first, with the old and new version. Right-click a program on the Programs page and pick Show Update History to see only its own. Search or filter, and Save Report saves what's shown as a spreadsheet. The first check reads what Windows already recorded; after that Kodiak Cleaner notes versions while it's open (and once a day if you turn on Check Once a Day). Everything stays on your PC.

## Where Are My Backups, Logs and Reports?

An installed copy keeps them in the Kodiak Cleaner folder in your Documents; a portable copy keeps them beside KodiakCleaner.exe. Resource Watch's history is in the Resource Watch folder there, Update History's in the Update History folder and error reports in Logs\Errors. Settings, Backups, Backups, Logs and Reports has an Open Folder button. Uninstalling Kodiak Cleaner asks whether to delete them.

## Why Did My PC Crash, Restart or Wake Up?

Open Crash and Wake History under Tools and click Check Now. It reads Windows' own event logs for blue screens (with the stop code in plain words and what to try), unexpected restarts and shutdowns, sleep and wake with what woke the PC, and, run as administrator, what is keeping it awake right now. Under Advanced you can look back 7, 30 or 90 days, see program crashes and choose which devices may wake the PC.

## Will Kodiak Cleaner Pop Up While I Play a Game?

No. Game Mode, under Settings, General, is on from the start. While a game or anything else full screen is in front, pop-ups and notifications wait until it ends, and scheduled cleanings, scheduled scans, Tools That Are Due and update installs wait too (a scheduled run that waits more than four hours is skipped until its next time). Games installed by Steam, Epic, GOG, Xbox and other game stores count even in a window. Add a game to Always Count as Games, or a video player to Never Count as Games, with Add Program.
