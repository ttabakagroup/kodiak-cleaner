# Frequently Asked Questions

## Can I Burn a CD, DVD or Blu-ray?

Yes. Open Disc Burner under Tools, pick the disc drive and an ISO file (or click Burn to Disc on the Archives and Discs toolbar with an ISO open) and click Burn. Windows' own disc burning writes it, and Check the Disc Afterwards reads it back to make sure. The tab also erases rewritable discs and copies a data disc to an ISO file. To burn music for a CD player, use the Audio CD tab.

## Can I Copy a Drive to a VHD or VHDX File?

Yes. Open USB Writer under Tools, choose Advanced, pick Save Drive as Image and choose VHD or VHDX (or IMG for a plain byte-for-byte copy). Turn on Show Other Drives to list internal drives, including the Windows drive. The drive is only read, never changed. NTFS drives are copied from a snapshot Windows takes for the copy (and removes afterwards), so even the Windows drive you're running can be saved. Copy Only Used Space leaves out free space, so the file is about as large as the files on the drive. Open the result in Hyper-V, or attach it in Disk Management or Virtual Drives to look inside. It needs administrator rights.

## Can I Make a Bootable USB Drive?

Yes. Open USB Writer under Tools. Simple takes three steps: Select Image, Select Target, Flash. Kodiak Cleaner looks at the image and picks the rest, and removes every old partition first. Factory Defaults sets a drive back to how it came. Advanced has every setting: Bootable USB sets a drive up from a Windows or Linux ISO, with the partition scheme, file system and Windows Setup choices (such as removing the TPM check or not requiring a Microsoft account) picked there; Windows To Go installs Windows itself on the drive. Multi-Boot USB puts several Linux or rescue ISOs on one drive with a menu to pick from when the PC starts; copy more into its ISOs folder later. Drive Info, next to Refresh, shows the picked drive's letter, disk number, make, model and serial number, so you know which drive it is. Flash an Image writes any .img or .iso as it is (or one downloaded from a link) and reads it back to check it, and Clone Drive copies one drive onto another. Everything on the drive is replaced, Kodiak Cleaner asks first, and the Windows drive is never offered. Writing a drive needs administrator rights. Download Windows opens Microsoft's own download page.

## Can I Open ZIP, 7Z, RAR or ISO Files?

Yes. Open Archives and Discs under Tools, click Open (or drop the file on the page) and browse it like a folder. Extract copies everything, or only what you pick, to a folder you choose, and double-clicking a file opens it without extracting first. Kodiak Cleaner also opens TAR, GZ, BZ2, XZ, CAB, BIN/CUE, MDF, IMG, VHD and VHDX files. It can make and change ZIP, TAR, TAR.GZ and ISO files, and Save As converts one format to another, for example a ZIP or BIN/CUE file to an ISO. To change a file inside a ZIP, TAR, TAR.GZ or ISO, right-click it and pick Edit: text files open in Notepad, and once you save there, click Save in Kodiak Cleaner to put the change into the archive. 7Z and RAR files open and extract but can't be changed. To make a Linux USB drive, USB Writer > Download Linux fetches the newest release of a popular Linux from its own website and checks it against the SHA-256 published there. To use an ISO, VHD or VHDX file like a disc or drive, click Mount, or use the Virtual Drives tab; Windows does the mounting and nothing is installed.

## Can I Rip or Burn an Audio CD?

Yes. Open Disc Burner under Tools and choose Audio CD. Read the CD lists its tracks; Rip Tracks saves the ticked ones as WAV, MP3, AAC or WMA. Convert Audio Files changes files from one of those formats to another, and Burn an Audio CD makes a CD that plays in any CD player. Windows' own codecs and disc burning do the work, so nothing is installed.

## Can I Run Kodiak Cleaner From the Command Line?

Yes, with no window, so it fits in a batch file or a script. KodiakCleaner.exe /clean cleans what's ticked on the Cleaner page (add /items: with item IDs from /list-items to clean only those), /registry scans the registry and fixes what it finds (each fix backed up first; /scan-only changes nothing), and /uninstall: with a program's name or product code backs up its entries and runs its uninstaller. /deepcleaning runs Deep Cleaning (/all for everything, /add: and /remove: to pick items by ID), /list-programs lists names and product codes, and /help (or /?) shows everything. Turn on Settings > General > Run Kodiak Cleaner From the Command Line to type kodiak from any folder. Items with a caution never run from /clean; /deepcleaning includes them. Run Command Prompt or PowerShell as administrator for items shared by all users, and use start /wait (or Start-Process -Wait in PowerShell) to read the exit code: 0 done, 1 some failures, 2 a wrong switch or nothing found, 3 the uninstall didn't finish. From a terminal each step prints as it goes, with a moving progress bar, and every run (scheduled cleanings too) writes each item to its own log in Logs\Runs. KodiakCleaner.exe /status, typed in any terminal, says what a running Kodiak Cleaner is doing right now (/status /follow prints it live), and /silent makes a run fully silent: no output and no moving icon by the clock. KodiakCleaner.exe --page= with a page's key, such as --page=rename, opens Kodiak Cleaner on that page. Settings, Command Line lists every switch, exit code and page key, with a Copy button for each example, and the website's Command Line page has a step-by-step guide and every item ID.

## Can I Use Kodiak Cleaner Instead of Windows Task Manager?

Yes. Open Task Manager under Tools to see every running process in a tree under the program that started it, with live processor, memory, disk, GPU and network use. Click a process for its file location, command line, publisher, services and startup impact, and to end it, end it with everything it started, suspend it, or change its priority and processor cores (Remember for This Program puts them back whenever it starts while Kodiak Cleaner is open). Windows' own critical processes are never ended. On an installed copy, Task Manager's Options can make Ctrl+Shift+Esc open Kodiak Cleaner's Task Manager instead of Windows'; it's off until you turn it on, and turning it off, Remove Windows Changes or uninstalling puts Windows' back.

## Does Kodiak Cleaner Send Anything Online?

No. Kodiak Cleaner sends no usage data, shows no ads and has no tracking. It only goes online to check for updates, and only when you click Check for Updates or turn on Check for Updates Automatically under Settings, Updates. Buttons such as Support on Ko-fi, Get Latest Driver and the Contact & Feedback buttons open your browser only when you click them. Task Manager's Search Online opens a web search only when you click it, and network addresses are never looked up. Integrity Check's Windows image repair is Windows' own DISM tool, which may download repair files from Windows Update.

## How Do I Check That a Download Isn't Damaged?

Open Hash Checker under Tools and drop the file on the page (or click Add Files). Copy the hash the download page lists into Expected Hashes, or drop the .sha256, .md5 or SHA256SUMS file that came with the download. Each file then shows Verified when it matches, or Doesn't Match when it differs from the one listed, which means it is damaged, changed or a different version. Press Ctrl+F to find a file by its name or any part of a hash. To let someone check a file you send or export, click it and choose Create Hash File: a small .sha256 file is saved beside it, and dropping that file here later shows Verified if the file hasn't changed. Hash Checker only reads your files and never sends them anywhere.

## How Do I Find a Program That Slows My PC Down?

Open Resource Watch and click Start Watching. While Kodiak Cleaner is open or in the system tray, it notes every 5 seconds what each program uses (processor, memory, disk reads and writes, GPU) and keeps the history on your PC. Pick a period and a program to see when it was busy. Programs that go over the limits on the page are flagged, and Windows shows a notification when a flagged program starts. New and unsigned programs get half the limits. To watch from the moment you sign in, turn on Start Kodiak Cleaner When Windows Starts. Nothing is sent anywhere.

## How Do I Find Which Program Has a File Open?

Open Task Manager, choose Locked Files, and drop the file or folder on the page (or click Pick Files or Pick a Folder). Every program holding it open is listed, with Ask to Close, which asks the program to close the way Windows does before an update, and End Process. Kodiak Cleaner never closes a single open file inside a program, since that can damage the program's work.

## How Do I Hide a Tool I Don't Use?

Right-click it in the sidebar and pick Hide from Sidebar, or turn its switch off under Settings, Tools, which lists every tool A to Z. A hidden tool leaves Favorites and Tools in the sidebar and the jump list, and nothing else changes: turn its switch back on and it returns to the same place, and Show Every Tool brings them all back. A hidden tool still opens from a link, an older jump list or --page=, with a note saying it's hidden, and the command line, scheduled cleanings and Clean When Windows Starts keep working. If every tool is hidden, the sidebar says so and Choose Tools opens Settings, Tools. Reset to Default shows every tool again.

## How Do I Jump to an Item by Typing Its Name?

Click a list or table (or Tab to it) and start typing, just like in File Explorer. Kodiak Cleaner jumps to the first entry whose name starts with what you typed and highlights it: type "goo" quickly to reach Google Chrome. Wait a second and the next letter starts a new name. Press the same letter again to step through every entry starting with it. Nothing is hidden or filtered, so use the search box above a list to narrow it down instead. It works in the sidebar too: with a page focused, type a tool's name to move to it, then press Space or Enter to open it. Typing in a search box or another text box is never taken over, and Space on its own still ticks the highlighted entries.

## How Do I Make the Text Bigger?

Under Settings, Appearance, move the Text Size slider. It makes text, icons and buttons bigger or smaller in every Kodiak Cleaner window, from 80% to 200% of the normal size, and the new size is used when you let go (or straight away with the arrow keys). It adds to the display scaling set in Windows, which Kodiak Cleaner already follows. On a small screen, a window grows only as far as it still fits on the screen. Click Default Size to go back to 100%.

## How Do I Move Kodiak Cleaner to a New PC?

Under Settings, Application, click Back Up Settings. It saves a dated copy of your settings and your Programs and Startup histories in Backups\Settings. Install Kodiak Cleaner on the new PC, close it, then copy those files over KodiakCleaner.ini, Backups\Programs History\history.json and Backups\Startup History\history.json. A Supporter code is part of the settings, so it moves with them.

## How Do I Pin a Tool to Favorites?

Right-click any page in the sidebar and pick Pin to Favorites, or drag it up into Favorites. Favorites stay at the top of the sidebar while the Tools list below them scrolls. Drag a favorite or a tool to a new place in its list, or right-click it and pick Move Up or Move Down; drag a favorite down into Tools to unpin it. The entry you drag is outlined, and the list it will land in is tinted. Reset Tools Order, under the last tool, puts Favorites back to Cleaner, Registry, Startup and Programs in that order (any other pinned tools go back to Tools) and the tools back in A to Z order. Under Settings, General, Favorites Order shows favorites in your own order or A to Z, and Restore Default Order puts Cleaner, Registry, Startup and Programs back at the top.

## How Do I See What a Cleaning Removed?

After Analyze, Run Cleaner or Deep Cleaning, click Save Report on the Cleaner page. It saves a report of every item with what it found or removed, its files biggest first, and any registry issues, in the Reports folder's Cleaning Reports folder, and opens it. For cleanings that run without a window (scheduled cleanings, Clean When Windows Starts, Run Cleaner from the taskbar or the tray icon, and the command line), turn on Settings, General, Save a Detailed Report of Background Cleanings; Cleaner, Schedule then has Open Report for each schedule's last run. Every run log ends with a short summary either way. The Cleaner page's Cleaning Reports button lists every cleaning, wherever it started, with when it ran and what each item removed, and opens its report or run log. Reports, records and run logs are kept for Settings, General, Keep Reports and Logs For (7, 14, 30, 60 or 90 days; 90 unless you choose fewer). Reports list file names, never what's inside the files, and stay on your PC.

## How Do I Select Many Items at Once?

Click anywhere on an entry to tick or untick it. Shift-click another entry to give every entry in between the same tick, and Ctrl-click to highlight entries without changing their ticks (as in File Explorer). Hold the mouse button anywhere on the list's card and drag: an outline follows the mouse, and every entry it covers is highlighted (dragging past the top or bottom keeps scrolling); in lists of tick boxes, such as Empty Folders, the outline ticks every entry it covers instead, and starting on a ticked box unticks them. Space ticks or unticks every highlighted entry. Right-click any list for Select All, Select None and Invert Selection, Tick Highlighted and Untick Highlighted when several entries are highlighted, Copy (the highlighted entries as text, ready to paste into a spreadsheet) and, for files and folders, Copy Path and Open File Location. Ctrl+A ticks everything and Ctrl+C copies. Drive Wiper, Driver Cleaner and Duplicate Finder leave Select All and Invert Selection out of the menu, so one slip can't pick every drive, driver or copy.

## How Do I Start Kodiak Cleaner in the System Tray?

Open Settings, General and set Open Kodiak Cleaner As to In the System Tray (nothing shows on screen; click the tray icon to open it) or Minimized on the Taskbar. For one shortcut only, add --tray, --silent or --minimized after KodiakCleaner.exe in the shortcut's Target. To have it start by itself when you sign in, turn on Start Kodiak Cleaner When Windows Starts and pick how in Start As. Getting Started and What's New wait until you open the window.

## How Do I Undo a Change?

- Programs: Programs, History restores deleted entries, renames and removed leftovers. Uninstalls are only recorded; install the program again to get it back.
- Recycle Bin: files removed by Duplicate Finder, Large Files, Empty Folders and uninstall leftovers go to the Recycle Bin, so restore them from there.
- Registry: every fix is saved as a .reg file in Backups\Registry first. Double-click the file to put the keys back.
- Renamed files: Mass Rename, Undo Last Rename puts the old names back.
- Scheduled tasks: a task you delete is backed up first; Scheduled Tasks, Restore puts it back. A task that signs in with a saved password may not back up or restore, because Windows never gives out the password; Task Scheduler's Import Task can put it back if you type the password again.
- Startup: Startup, History restores entries you removed.
- Whole PC: System Restore creates restore points, and Driver Cleaner makes one before it removes drivers (except in Safe Mode, where Windows can't).

Files the Cleaner deletes, wiped free space and erased drives can't be brought back.

## How Do Supporter Codes Work?

Kodiak Cleaner is free, with every tool included. If you support it on Ko-fi with $10 or more, you receive a Supporter code by email. One supporter code covers up to 10 of your computers. Need more? Use the contact form at kodiakcleaner.app/contact/. Enter it under Settings, Supporter and click Apply Code. The code is checked on this PC only and is never sent anywhere. It unlocks the Classic, Glacier and Lagoon themes and a Supporter badge you can hide, and the Support link and startup reminders go away.

## How Do Updates Work?

Click Check for Updates on About, or under Settings, Updates. Kodiak Cleaner asks its website whether a newer version is out, and if there is one it downloads the installer, checks that the file is exactly the one the website lists, and installs it. The portable version downloads the new portable ZIP instead and, when you close Kodiak Cleaner, puts the new files in place of its own in its folder. Your settings, backups and Supporter code are kept. Check for Updates Automatically is off until you turn it on, and Download and Install Updates Automatically (for both versions) only works with it on. Scheduled Update Check, also off until you turn it on, has Windows start Kodiak Cleaner with no window at the times you pick (every day up to every 30 days), even when it's closed; it checks, says from the system tray when a new version is ready (or installs it, if you turn that on and someone is using the PC, since Windows asks for permission) and closes again.

## Is Kodiak Cleaner Safe to Use?

Kodiak Cleaner only changes what you pick. Registry fixes, startup entries, scheduled tasks and drivers are backed up before they are changed or removed, and found files go to the Recycle Bin where possible. Advanced Cleaning shows a warning every time it opens, and Drive Wiper asks three times before it erases a drive. Kodiak Cleaner is still being tested, so look over each list before you click, and keep your own backups of anything important.

## What Does Deep Cleaning Do?

Deep Cleaning, on the Cleaner page, opens its own list of every Cleaner item and every registry check, with tick boxes. To start with, everything that's safe to clean is ticked, including Windows' own Storage Sense and Disk Cleanup; items that cost you something you'd want to keep (saved passwords, cookies outside Chrome, Edge and Firefox, open tabs, event logs and a few more) are marked Not Recommended and left unticked, with the reason. Change the ticks, then Save or Start Deep Cleaning. It asks once before it starts, naming every item with a caution, and your Cleaner page ticks come back when it's done. From a script, KodiakCleaner.exe /deepcleaning cleans the same ticks with no window; /all cleans every item and the registry, /add: and /remove: change the list by item ID (each registry check has its own ID, such as registry.fonts, and registry means all of them), and /downloads also empties the Downloads folder.

## What Does Reset to Default Keep?

Reset to Default, under Settings, Advanced, puts every setting, your sidebar Favorites and your Cleaner selections back to how they were at install, and shows every hidden tool again. It keeps your Supporter code, your cleaning history, your scheduled cleanings and every backup, log and report.

## What Does Wiping Free Space Do?

Deleting a file only marks its space as free, so the old contents stay on the drive until something is written over them. Wiping free space writes over that space: Kodiak Cleaner fills the drive's free space with temporary files of zeros until the drive is full, makes sure they reach the drive, then deletes them. Your own files are never touched. It's in two places: Drive Wiper's Free Space Only (any drive, with a choice of one pass of zeros or more passes) and the Cleaner's Wipe Free Space under Advanced Cleaning (the Windows drive, one pass of zeros). Both show what's being written, how much of how much, the speed and the time left, for example "Writing zeros: 12.4 GB of 80.0 GB (pass 1 of 1) · 95 MB/s". While it runs the drive is full, so other programs may warn about low space; Stop deletes the temporary files at once. On an SSD it isn't needed, because the drive already clears deleted data itself, and it adds wear.

## What Is Kodiak Cleaner Beta?

Kodiak Cleaner Beta (versions 0.9) is the last step before the first full release, 1.0. Every tool is there, and more people are testing it, so please report anything that doesn't work under Settings, Contact & Feedback. About, See All Changes lists every change in the Beta.

## When Was a Program Installed or Updated?

Open Update History under Tools. It lists every install, update and removal of your programs, Store apps and Windows updates, newest first, with the old and new version. Click a program in the Programs list (or Ctrl-click several) to see only theirs, or right-click a program on the Programs page and pick Show Update History. Search, or filter by type, change and period, and Save Report saves what's shown as a spreadsheet file. The first check reads what Windows already recorded: Windows Update's history, Windows Installer's log (often a few weeks or months) and each program's install date. After that, Kodiak Cleaner notes every program's version when it starts and every hour while it's open, which catches programs that update themselves; an update it spots that way shows the two times it happened between. Under Settings on that page you can turn that off, or turn on Check Once a Day, which checks even when Kodiak Cleaner is closed. Kodiak Cleaner's own installs and updates are there too, and About shows when it was first used and last updated. Everything stays on your PC.

## Where Are My Backups, Logs and Reports?

An installed copy keeps them in the Kodiak Cleaner folder in your Documents; a portable copy keeps them beside KodiakCleaner.exe. Resource Watch's history is in the Resource Watch folder there, and Update History's in the Update History folder. Settings, Application, Backups, Logs and Reports has an Open Folder button. Uninstalling Kodiak Cleaner asks whether to delete them.
