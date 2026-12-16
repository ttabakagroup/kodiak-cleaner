import { readFileSync } from "node:fs";
// Every command-line argument, for the Command Line page (/command-line/) and the Features page's Command Line section
// (Ted, 2026-11-28). The Windows switches, examples, exit codes and page keys come word for word from the app's
// CommandLineHelp.cs (source/src/KodiakCleaner.Core/Util); keep them in step. Linux comes from kodiak_cleaner/core/schedule.py.

/** Switches for anyone to use, A to Z (what KodiakCleaner.exe /help shows). */
export const cliCommands = [
  ["KodiakCleaner.exe /clean [/items:ID,ID]", "Cleans the items ticked on the Cleaner page (or just the listed items) with no window. Items with a caution never run from here, the same as scheduled cleanings."],
  ["KodiakCleaner.exe /deepcleaning [/all] [/add:ID,ID] [/remove:ID,ID] [/downloads]", "Clean Everything with no window and no questions, printing each step as it goes. On its own it cleans what's ticked in the Cleaner's Clean Everything window (every item that's safe to clean, including Windows' own Storage Sense and Disk Cleanup, and every registry check, until you change the ticks). <code>/all</code> cleans every Cleaner item, including the ones Clean Everything leaves out (saved passwords, cookies, sessions, event logs, Wipe Free Space...), and runs every registry check. <code>/add:</code> and <code>/remove:</code> add or take out items by ID after that. Each registry check has its own ID (such as <code>registry.fonts</code>), and <code>registry</code> stands for all of them, so <code>/remove:registry</code> skips the registry. Items with a caution run too: asking for them is the go-ahead. Every registry fix is backed up to a .reg file first, and the ticks on the Cleaner page aren't changed. <code>/downloads</code> also deletes the files directly in your Downloads folder (not sent to the Recycle Bin), even with <code>/all</code>. Run it as administrator to clean everything."],
  ["KodiakCleaner.exe /drivehealth [scan] [/disk:N,N] [/json]<br>KodiakCleaner.exe /drivehealth deep [/drives:watch] [/disk:N,N] [/json]<br>KodiakCleaner.exe /drivehealth report [/disk:N] [/open]<br>KodiakCleaner.exe /drivehealth selftest TEST /disk:N<br>KodiakCleaner.exe /drivehealth speed DRIVE:<br>KodiakCleaner.exe /drivehealth schedule [quick or deep] [on or off] [/every:HOW-OFTEN] [/hour:0-23] [/drives:all or watch]", "Drive Health with no window. On its own (or with <code>scan</code>) it reads every drive's health, adds it to each drive's permanent log and prints each drive's recommendation, reasons and how many more drive errors there are since the last scan. <code>deep</code> also reads every sector (only drives that aren't Good with <code>/drivehealth deep /drives:watch</code>); nothing is ever written; run it as administrator. <code>report</code> saves each drive's report, <code>selftest</code> asks an ATA drive to test itself (TEST is short, extended, stop or status), and <code>schedule</code> lists or changes the scheduled scans (HOW-OFTEN is day, 3days, week, 2weeks or 30days). <code>/json</code> prints JSON. Exit code 5 means a drive should be replaced."],
  ["KodiakCleaner.exe /help", "Shows these switches, then every Cleaner item ID and registry check ID on your PC with its ticks. Started without a console (from Run or a shortcut), they show in a window instead. <code>/?</code> does the same."],
  ["KodiakCleaner.exe /list-items", "Lists every Cleaner item ID and registry check ID for <code>/items:</code>, <code>/add:</code> and <code>/remove:</code>, marking the ones ticked on the Cleaner page and for Clean Everything."],
  ["KodiakCleaner.exe /list-programs", "Lists installed programs with their version and product code, for <code>/uninstall:</code>."],
  ["KodiakCleaner.exe /registry [/scan-only] [/categories:\"Fonts,Help Files\"]", "Scans the registry (every check, or the ones listed) and fixes what it finds. Every fix is backed up to a .reg file first. <code>/scan-only</code> lists the issues and changes nothing."],
  ["KodiakCleaner.exe /scan [/items:ID,ID] [/report[:FORMAT]] [/open]<br>KodiakCleaner.exe /scan /deepcleaning [/all] [/report]", "Looks without changing anything: every item is measured the way the Cleaner's Analyze does, and the end of the run says what a cleaning would free, the biggest items, and the registry issues it found. Nothing is removed, fixed or counted as cleaned. On its own it scans the items ticked on the Cleaner page (or <code>/items:</code>). Add it to <code>/deepcleaning</code> (with <code>/all</code>, <code>/add:</code> and <code>/remove:</code> as usual) or <code>/registry</code> to scan those instead. <code>/report</code> also saves a detailed report: every item, its files biggest first and each registry issue, in the Reports folder's Cleaning Reports folder. FORMAT is <code>html</code> (the default), <code>log</code> or <code>text</code>, or a full file path such as <code>/report:\"C:\\Reports\\scan.html\"</code>. <code>/open</code> opens it when the run ends. <code>/report</code> works on real cleanings too. <code>/scan-only</code> is the same as <code>/scan</code>."],
  ["KodiakCleaner.exe /status [/follow]", "Asks every running Kodiak Cleaner what it's doing (a command-line run, a scheduled cleaning, Clean When Windows Starts, or the open window and its tools) and exits at once: the item it's on (such as <code>12 of 48: Microsoft Edge: Cache</code>), how far along it is, when it started and where its log is. With nothing running it shows how the last run went. <code>/follow</code> keeps printing each new line of the running job's log until it ends (Ctrl+C stops following, not the job)."],
  ["KodiakCleaner.exe /uninstall:\"Program Name\" [/quiet]<br>KodiakCleaner.exe /uninstall:{PRODUCT-CODE-GUID} [/quiet]", "Backs up the program's registry entries, then runs its uninstaller and waits for it. <code>/quiet</code> asks it not to show anything (<code>msiexec /x {GUID} /qn</code>, or the program's own quiet uninstall). Leftover files aren't removed from here; use Programs &gt; Uninstall for that. Kodiak Cleaner never uninstalls itself; remove it from Control Panel."],
];

/** Switches Kodiak Cleaner sets up in Windows by itself. They work typed by hand too. */
export const cliSetUp = [
  ["KodiakCleaner.exe /autoclean", "Cleans the ticked items with no window. This is what Clean When Windows Starts and the jump list's Run Cleaner run. Each item goes in a run log, and a moving icon by the clock shows while it works."],
  ["KodiakCleaner.exe /drivehealthscan:quick<br>KodiakCleaner.exe /drivehealthscan:deep", "Drive Health's scheduled scan with no window. This is what Drive Health &gt; Scheduled Scans runs. It speaks up from the system tray only when a drive needs attention."],
  ["KodiakCleaner.exe /kcupdate", "Kodiak Cleaner update: checks the website for a new version of Kodiak Cleaner itself with no window, then closes, or says from the system tray that one is ready (and installs it when Install Updates Found by the Scheduled Check is on). This is what Settings &gt; Updates' Scheduled Update Check task runs. Other programs' and Windows updates are <code>/updatehistory</code>."],
  ["KodiakCleaner.exe /schedule:ID", "Runs one scheduled cleaning, as Windows Task Scheduler does at the time you picked, with a run log and the moving icon like <code>/autoclean</code>. Make schedules on the Cleaner page with Schedule."],
  ["KodiakCleaner.exe /updatehistory", "Looks for program and Windows updates for Update History with no window. This is what its Check Once a Day task runs. It never updates Kodiak Cleaner itself."],
];

/** One command per tool (CommandLineHelp.Tools, Ted 2026-12-06), A to Z by page key. On its own a command only looks; changes are words typed after the key. */
export const cliTools = [
  ["KodiakCleaner.exe /apps [list]<br>KodiakCleaner.exe /apps remove \"App Name\"<br>KodiakCleaner.exe /apps updates<br>KodiakCleaner.exe /apps update ID|all", "Apps and Updates. On its own (or list) it lists the Microsoft Store apps that came with Windows, with the ones worth keeping marked. remove takes a Store app off for this account (by its name or package name); the Microsoft Store can put it back. updates lists the programs that have a newer version, from Windows Package Manager (winget); update installs one (by its winget ID) or all of them. These two only work once Apps and Updates' Program Updates is turned on, because winget looks the versions up online. Example: <code>KodiakCleaner.exe /apps updates</code>"],
  ["KodiakCleaner.exe /archives list FILE<br>KodiakCleaner.exe /archives extract FILE [/to:FOLDER] [/overwrite] [/password:TEXT]<br>KodiakCleaner.exe /archives create NEW-FILE FILE-OR-FOLDER [...]", "Archives and Discs. list shows what's inside a ZIP, 7Z, RAR, TAR, CAB, ISO, VHD(X) or Windows image; extract copies everything out (into a folder named after the file, beside it, unless /to: says where; files already there are kept unless /overwrite). create makes a ZIP, TAR, TAR.GZ or ISO (from the new file's extension) from the files and folders listed. Example: <code>KodiakCleaner.exe /archives extract &quot;C:\\Downloads\\photos.zip&quot; /to:&quot;C:\\Photos&quot;</code>"],
  ["KodiakCleaner.exe /boottimer", "Boot Timer: how long the last timed start took and what slowed it down, slowest first. Time a start from the Boot Timer page (it needs a restart). Example: <code>KodiakCleaner.exe /boottimer</code>"],
  ["KodiakCleaner.exe /builtinapps [list]<br>KodiakCleaner.exe /builtinapps remove \"App Name\"", "Built-In Apps: the same as /apps list and /apps remove. Example: <code>KodiakCleaner.exe /builtinapps</code>"],
  ["KodiakCleaner.exe /burner [list]<br>KodiakCleaner.exe /burner burn IMAGE.iso [/drive:E:] [/erase]<br>KodiakCleaner.exe /burner erase [/drive:E:] [/full]<br>KodiakCleaner.exe /burner eject [/drive:E:]", "Disc Burner. On its own it lists the disc drives and the disc in each. burn writes a disc image to the disc (/erase clears a rewritable disc first); erase clears a rewritable disc (/full for every sector). /drive: picks the drive when there's more than one. Example: <code>KodiakCleaner.exe /burner burn &quot;C:\\Images\\backup.iso&quot; /drive:E:</code>"],
  ["KodiakCleaner.exe /checkup", "Check My PC: free space, the last cleaning, startup programs, restore points, the Recycle Bin, restarts and the battery, each Good, Notice or Warning. Nothing is changed. Exit code 1 when something needs a look. Example: <code>KodiakCleaner.exe /checkup</code>"],
  ["KodiakCleaner.exe /crashwake [/days:N] [/all]", "Crash and Wake History: crashes, unexpected restarts, sleep and wake from Windows' event logs in the last 30 days (or /days:), each with what to try. /all adds the routine entries. Example: <code>KodiakCleaner.exe /crashwake /days:7</code>"],
  ["KodiakCleaner.exe /disk [FOLDER-OR-DRIVE] [/top:N]", "Disk Analyzer: the biggest folders and files under a folder or drive (the Windows drive when none is named), and how much each kind of file takes. /top: sets how many of each to list (20 unless you say). Example: <code>KodiakCleaner.exe /disk D:\\ /top:30</code>"],
  ["KodiakCleaner.exe /driverbackup [list]<br>KodiakCleaner.exe /driverbackup backup [/to:FOLDER]<br>KodiakCleaner.exe /driverbackup oldversions", "Driver Backup: every driver that didn't come with Windows. backup copies them all with Windows' own pnputil into Backups\\Drivers (or /to:), with a list and Restore Drivers.cmd; needs administrator rights. oldversions lists the older copies of drivers no device uses (Remove Old Versions in the window backs them up and removes them). Example: <code>KodiakCleaner.exe /driverbackup backup /to:E:\\Drivers</code>"],
  ["KodiakCleaner.exe /drivers [/vendor:nvidia|amd|intel|realtek]", "Driver Cleaner: the graphics and Realtek audio driver packages Windows keeps, marking the ones in use. Removing drivers stays in the window, because it's best done in Safe Mode with a restart. Example: <code>KodiakCleaner.exe /drivers /vendor:nvidia</code>"],
  ["KodiakCleaner.exe /duplicates FOLDER [FOLDER...] [/min:SIZE] [/samename] [/hidden] [/recycle]", "Duplicate Finder: files with exactly the same contents, in sets, biggest first, with the copy it would keep (the oldest, or the one with the plainest name). /min: skips small files (1KB, 10MB...); /samename counts only files with the same name too. /recycle sends every other copy to the Recycle Bin and keeps one of each set. Windows, program folders and AppData are never searched. Example: <code>KodiakCleaner.exe /duplicates &quot;C:\\Users\\Alex\\Pictures&quot; /min:100KB</code>"],
  ["KodiakCleaner.exe /emptyfolders FOLDER [FOLDER...] [/recycle]", "Empty Folders: folders with nothing in them. /recycle sends them to the Recycle Bin. Windows, program folders and AppData are never searched, and Desktop, Documents and the other Windows folders are never removed. Example: <code>KodiakCleaner.exe /emptyfolders D:\\Projects /recycle</code>"],
  ["KodiakCleaner.exe /extensions [/browser:name]", "Browser Extensions: every extension in the Chromium and Firefox browsers on this PC, with its browser, profile, version and whether it's on or blocked. /browser: shows one browser. Remove extensions from the browser's own Extensions page. Example: <code>KodiakCleaner.exe /extensions /browser:edge</code>"],
  ["KodiakCleaner.exe /fonts [list] [/windows]<br>KodiakCleaner.exe /fonts remove \"Font Name\"", "Fonts: the fonts you added (/windows lists Windows' own too). remove takes an added font off (its registry entry is backed up, the file goes to the Recycle Bin); Windows' own fonts are never removed. Example: <code>KodiakCleaner.exe /fonts</code>"],
  ["KodiakCleaner.exe /hash FILE [FILE...] [/algorithm:md5|sha1|sha256|sha384|sha512|all] [/verify:HASH-OR-LIST-FILE] [/save]", "Hash Checker: the SHA-256 of each file (or the one /algorithm: names, or all five). /verify: checks the files against a hash you paste or a checksum file (SHA256SUMS, .sha256...); exit code 1 when one doesn't match. /save writes a .sha256 (or matching) file beside each. Example: <code>KodiakCleaner.exe /hash ubuntu.iso /verify:SHA256SUMS</code>"],
  ["KodiakCleaner.exe /hosts [list]<br>KodiakCleaner.exe /hosts block SITE<br>KodiakCleaner.exe /hosts add ADDRESS SITE<br>KodiakCleaner.exe /hosts on|off|remove SITE", "Hosts File Editor (in Privacy Switches). On its own it lists the entries. block points a site at 0.0.0.0 so nothing on this PC reaches it; add points it at an address you choose; on, off and remove change the entries for that site. The old file is saved to Backups\\Hosts File first and Windows' name cache is flushed. Changing it needs administrator rights. Example: <code>KodiakCleaner.exe /hosts block ads.example.com</code>"],
  ["KodiakCleaner.exe /integrity sfc [/repair]<br>KodiakCleaner.exe /integrity dism [/repair]<br>KodiakCleaner.exe /integrity chkdsk [DRIVE:] [/repair] [/badsectors]", "Integrity Check with Windows' own tools: sfc checks Windows' files, dism checks the store they're repaired from, chkdsk checks a drive's file system (the Windows drive unless you name one). Each only checks unless /repair is added; a repair of a drive in use waits for the next restart. The output is saved to Reports\\Integrity Check. Needs administrator rights. Exit code 1 when problems are found. Example: <code>KodiakCleaner.exe /integrity sfc /repair</code>"],
  ["KodiakCleaner.exe /largefiles [FOLDER-OR-DRIVE] [/min:SIZE] [/top:N]", "Large Files: the biggest files under a folder or drive (your user folder when none is named), 100 MB and up unless /min: says otherwise, biggest first (/top:, 100 unless you say). Windows, program folders and hidden files are skipped. Example: <code>KodiakCleaner.exe /largefiles D:\\ /min:1GB</code>"],
  ["KodiakCleaner.exe /movepc make ZIP [/nopasswords] [/nokey]", "Move to a New PC: saves one ZIP with your Wi-Fi networks (passwords need administrator rights; /nopasswords leaves them out), the Windows product key (/nokey leaves it out) and the list of programs. Open it on the new PC with --page=movepc. Example: <code>KodiakCleaner.exe /movepc make \"D:\\Move Kit.zip\"</code>"],
  ["KodiakCleaner.exe /network [list]<br>KodiakCleaner.exe /network test<br>KodiakCleaner.exe /network repair [/steps:dns,renew,winsock,tcpip,proxy,adapters,full]", "Network Repair: each adapter's status, address, router and DNS. test checks the connection step by step (adapter, address, router, DNS, website names, the internet, proxy). repair runs Windows' own fixes (clear the DNS cache, new address, Winsock and TCP/IP reset; /steps: picks), backing up the settings first. Example: <code>KodiakCleaner.exe /network repair</code>"],
  ["KodiakCleaner.exe /optimize [list]<br>KodiakCleaner.exe /optimize analyze DRIVE:<br>KodiakCleaner.exe /optimize run DRIVE:|all", "Defrag and TRIM with Windows' own optimizer: list shows each drive and what it gets (defragment for hard drives, TRIM for SSDs); analyze says how fragmented a hard drive is; run optimizes a drive or every one. Needs administrator rights. Example: <code>KodiakCleaner.exe /optimize run all</code>"],
  ["KodiakCleaner.exe /privacyswitches [list]<br>KodiakCleaner.exe /privacyswitches on|off ID|all", "Privacy Switches: each switch with its ID and whether it's on. on picks the private choice, off puts Windows' default back; each change is backed up to a .reg file first. Switches marked Everyone need administrator rights. Example: <code>KodiakCleaner.exe /privacyswitches on stop-tailored-experiences</code>"],
  ["KodiakCleaner.exe /programupdates [list]<br>KodiakCleaner.exe /programupdates update ID|all", "Program Updates: the same as /apps updates and /apps update. Example: <code>KodiakCleaner.exe /programupdates update all</code>"],
  ["KodiakCleaner.exe /recovery DRIVE [/all]", "Deleted File Recovery: deleted files still in an NTFS drive's file table, with their chance of coming back (/all adds overwritten ones); needs administrator rights. Recovering is done in the window, onto another drive. Example: <code>KodiakCleaner.exe /recovery D:</code>"],
  ["KodiakCleaner.exe /rename FOLDER [/pattern:TEXT] [/find:TEXT] [/replace:TEXT] [/regex] [/matchcase] [/case:lower|upper|title|sentence] [/start:N] [/digits:N] [/order:name|modified|created|size] [/filter:jpg,png] [/subfolders] [/apply]<br>KodiakCleaner.exe /rename undo", "Mass Rename: shows what the files in a folder would be called; nothing changes until /apply. The pattern takes the same tokens as the window ({name}, {num}, {modified}, {taken}, {ext}...); /find: and /replace: change text in the names (/regex for a regular expression); /filter: takes only some kinds of file; /subfolders takes the files in folders inside it too. undo puts the last renaming back. Example: <code>KodiakCleaner.exe /rename &quot;C:\\Photos\\Trip&quot; /pattern:&quot;Trip {num}&quot; /digits:3 /apply</code>"],
  ["KodiakCleaner.exe /resources [/seconds:N] [/top:N] [/sort:cpu|memory|disk]", "Resource Watch: watches for a few seconds (5 unless /seconds: says) and lists the programs using the most processor (or memory or disk, with /sort:), top 15 unless /top: says. Its history and limits are on the page. Example: <code>KodiakCleaner.exe /resources /seconds:30</code>"],
  ["KodiakCleaner.exe /restore [list]<br>KodiakCleaner.exe /restore create [\"Description\"]", "System Restore: list shows the restore points; create makes a new one now (Windows makes at most one a day unless Kodiak Cleaner asks). Needs administrator rights. Example: <code>KodiakCleaner.exe /restore create &quot;Before the driver update&quot;</code>"],
  ["KodiakCleaner.exe /rightclick [list] [/windows]<br>KodiakCleaner.exe /rightclick on|off \"Entry Name\"", "Right-Click Menu Cleanup: the commands and add-ons programs put on the right-click menus (/windows adds Windows' own). off hides one, on brings it back; each change is backed up to a .reg file first. Explorer shows the change once it restarts. Example: <code>KodiakCleaner.exe /rightclick off &quot;Add to VLC playlist&quot;</code>"],
  ["KodiakCleaner.exe /sectors DISK-NUMBER|FILE [/sector:N] [/count:N]", "Sector Viewer: the bytes of one sector (or /count: sectors) of a disk or image file, in hex, with what it is (MBR, GPT, boot sector...). It only reads. A disk needs administrator rights. Example: <code>KodiakCleaner.exe /sectors 1 /sector:0</code>"],
  ["KodiakCleaner.exe /services [list] [/windows]<br>KodiakCleaner.exe /services start|stop|restart NAME<br>KodiakCleaner.exe /services set NAME automatic|delayed|manual|disabled", "Services: the services programs added (/windows adds Windows' own), with their start type and whether they run. start, stop, restart and set change one (by its name or display name); set backs up the old start type to a .reg file first. The services Windows can't do without are never changed. Needs administrator rights. Example: <code>KodiakCleaner.exe /services set &quot;Google Update Service&quot; manual</code>"],
  ["KodiakCleaner.exe /shredder PATH [PATH...]", "File Shredder: how many files and how much each path would shred, or why it can't be. Shredding can't be undone, so it's done in the window (--shred=PATH adds a path). Example: <code>KodiakCleaner.exe /shredder \"C:\\Users\\Alex\\Old Taxes\"</code>"],
  ["KodiakCleaner.exe /startup [list]<br>KodiakCleaner.exe /startup on|off|remove \"Entry Name\"", "Startup: what starts with Windows, on or off. off stops one from starting (it stays listed), on starts it again, remove deletes it after backing it up (Startup's History can put it back). Entries for every account need administrator rights. Example: <code>KodiakCleaner.exe /startup off &quot;Spotify&quot;</code>"],
  ["KodiakCleaner.exe /sysinfo [summary|all] [/save[:html|text|csv]] [/open]", "System Information: the Summary of your PC's hardware and Windows; all adds the Advanced details (serial numbers, network, memory slots...). /save writes the full report to the Reports folder (HTML unless you say), and /open opens it. Example: <code>KodiakCleaner.exe /sysinfo /save /open</code>"],
  ["KodiakCleaner.exe /taskmanager [list] [/top:N]<br>KodiakCleaner.exe /taskmanager end NAME|PID", "Task Manager: the running programs with their memory, biggest first (all of them unless /top: says). end closes a program by its process ID or name (every copy of it); Windows' own critical processes are never ended. Example: <code>KodiakCleaner.exe /taskmanager end notepad.exe</code>"],
  ["KodiakCleaner.exe /tasks [list] [/windows]<br>KodiakCleaner.exe /tasks on|off|backup|delete \"\\Folder\\Task\"<br>KodiakCleaner.exe /tasks restore \"\\Folder\\Task\"", "Scheduled Tasks: the tasks programs added (/windows adds Windows' own) with what they run and when. on and off turn one on or off, backup saves it to Backups\\Scheduled Tasks, delete backs it up and then deletes it, restore puts the newest backup of it back. Tasks are named by their full path or, when only one has it, their name. Example: <code>KodiakCleaner.exe /tasks off &quot;\\GoogleUpdateTaskMachineUA&quot;</code>"],
  ["KodiakCleaner.exe /usbwriter [/all]", "USB Writer: the USB drives it can write to, with their size (/all adds the other drives it may write to, as Show Non-USB Drives does). Writing an image wipes the whole drive, so it stays in the window with its checks. Example: <code>KodiakCleaner.exe /usbwriter</code>"],
  ["KodiakCleaner.exe /virtualdrives [list]<br>KodiakCleaner.exe /virtualdrives mount IMAGE [/readonly]<br>KodiakCleaner.exe /virtualdrives unmount IMAGE|DRIVE:", "Virtual Drives: the ISO, VHD and VHDX files open as drives. mount opens one as a drive (ISO files are always read-only) and prints its letter; unmount closes it again. VHD and VHDX files need administrator rights. Example: <code>KodiakCleaner.exe /virtualdrives mount &quot;C:\\Images\\tools.iso&quot;</code>"],
  ["KodiakCleaner.exe /windowsimage IMAGE", "Windows Image: the editions in an install.wim, install.esd or Windows ISO, with their index and size. Example: <code>KodiakCleaner.exe /windowsimage &quot;D:\\sources\\install.esd&quot;</code>"],
  ["KodiakCleaner.exe /windowsupdate [status]<br>KodiakCleaner.exe /windowsupdate repair [/steps:stop,cache,catroot,start,dism]<br>KodiakCleaner.exe /windowsupdate removeold", "Windows Update Repair: status shows the four update services, the download cache size and whether Windows waits for a restart. repair stops the services, renames the download cache and signature store to *.kodiak-old and starts the services again (/steps: picks; dism adds Windows' image repair). removeold deletes the copies earlier repairs left. repair and removeold need administrator rights. Example: <code>KodiakCleaner.exe /windowsupdate repair</code>"],
  ["KodiakCleaner.exe /wiper [list]<br>KodiakCleaner.exe /wiper freespace DRIVE: [/passes:1|3|7]", "Drive Wiper. On its own it lists the drives and whether each can be wiped. freespace overwrites the drive's free space so deleted files can't be brought back (1 pass of zeros unless /passes: asks for the DoD 3 or 7 pass patterns); your files stay. Wiping an entire drive erases everything on it, so it stays in the window with its three checks. Example: <code>KodiakCleaner.exe /wiper freespace D: /passes:3</code>"],
];

/** How one start opens the window (CommandLineHelp.OpenNote, Core OpenSwitches.cs). Either / or - works. */
export const cliOpen = [
  ["--tray", "Opens straight to the system tray with nothing on screen, whatever Settings &gt; General &gt; Open Kodiak Cleaner As says."],
  ["--silent", "The same as <code>--tray</code> when it's used on its own. (Added to a command such as <code>/clean</code>, <code>/silent</code> means a run with no output and no icon instead.)"],
  ["--minimized", "Opens minimized on the taskbar."],
  ["--window", "Opens a normal window, even when Open Kodiak Cleaner As is set to the tray or minimized."],
];

export const exitCodes = [
  ["0", "Done."],
  ["1", "Done with some failures."],
  ["2", "Wrong switch, nothing found, or the program named is Kodiak Cleaner itself."],
  ["3", "The uninstall didn't finish."],
  ["4", "<code>/status</code>: nothing is running (an open window with no tool at work doesn't count)."],
  ["5", "<code>/drivehealth</code>: done, and a drive should be replaced soon or now."],
];

export const cliExamples = [
  ["Clean two items and wait for the exit code in Command Prompt", "start /wait KodiakCleaner.exe /clean /items:ID,ID\necho %ERRORLEVEL%"],
  ["Clean Everything from an administrator Command Prompt, then the exit code", "start /wait KodiakCleaner.exe /deepcleaning\necho %ERRORLEVEL%"],
  ["Everything except the Windows Event Viewer logs, with the full path", "\"C:\\Program Files\\Kodiak Cleaner\\KodiakCleaner.exe\" /deepcleaning /all /remove:task.eventlogs"],
  ["Clean Everything without the registry and without signing out of Chrome", "KodiakCleaner.exe /deepcleaning /remove:registry,chrome.cookies"],
  ["Clean Everything with only two registry checks", "KodiakCleaner.exe /deepcleaning /remove:registry /add:registry.fonts,registry.helpfiles"],
  ["With Run Kodiak Cleaner From the Command Line on, from any folder (it waits by itself)", "kodiak /deepcleaning /all\necho %ERRORLEVEL%"],
  ["List the registry issues without changing anything", "KodiakCleaner.exe /registry /scan-only"],
  ["See what Clean Everything would do, change nothing, and open a detailed HTML report", "KodiakCleaner.exe /scan /deepcleaning /report /open"],
  ["The same scan as a plain .log file in a folder of your choice", "KodiakCleaner.exe /scan /deepcleaning /report:\"C:\\Reports\\deep-scan.log\""],
  ["Fix only the Fonts and Help Files checks", "KodiakCleaner.exe /registry /categories:\"Fonts,Help Files\""],
  ["Uninstall a program silently by its product code", "KodiakCleaner.exe /uninstall:{PRODUCT-CODE-GUID} /quiet"],
  ["Clean with no output and no icon at all (the run log is still written)", "KodiakCleaner.exe /clean /silent"],
  ["From another window: what is Kodiak Cleaner doing right now? Then watch it live", "kodiak /status\nkodiak /status /follow"],
  ["Clean in PowerShell, then read ExitCode", "Start-Process KodiakCleaner.exe -ArgumentList '/clean' -Wait -PassThru"],
];

/** Output, logs, the moving icon and /status (Ted, 2026-12-03, app 0.9.28 Beta). Added to /clean, /deepcleaning, /registry and /uninstall. */
export const cliRunOptions = [
  ["(started from a terminal)", "Each step prints as it goes, with a small moving progress bar at the bottom: the item it's on, how many are done, the percent and the time so far. In Windows Terminal the tab and taskbar button show the progress too. Started any other way (a shortcut, Task Scheduler, a remote tool), nothing opens and the run stays silent."],
  ["/silent", "Fully silent: no output and no moving icon. The run log is still written and <code>/status</code> still sees it. (On its own, without a command, <code>--silent</code> opens Kodiak Cleaner in the system tray.)"],
  ["/bar", "Shows progress for this run, even when Settings > Cleaning > Show Progress on the Command Line is off."],
  ["/nobar", "Prints each step as a plain list, without the live progress bar or progress lines. Same as <code>/noprogress</code>."],
  ["/noprogress", "Leaves progress out for this run: no live bar and no <code>@progress</code> lines."],
  ["/progress", "Shows progress for this run even when the setting is off, as <code>@progress</code> lines a program can read, in a terminal too. A program that captures Kodiak Cleaner's output gets these lines without asking: <code>@progress</code> and then JSON with state, done, total, percent, step, stepPercent (null when the step can't tell), stepSeconds, detail, elapsedSeconds and, on the last line, exitCode and problems (what went wrong, one line each)."],
  ["/noicon", "Keeps the output but leaves out the moving icon by the clock."],
  ["/nolog", "Leaves out the run log for this run (Settings > Application > Keep an Activity Log turns run logs off for good). A <code>/log:</code> copy is still written."],
  ["/noreport", "Leaves out the detailed report for this run, even when Settings > Cleaning > Save a Detailed Report of Command-Line Runs is on."],
  ["/open", "Opens the detailed report when the run ends (with <code>/report</code>, or when the setting saves one)."],
  ["/report[:FORMAT]", "Saves a detailed report for this run even when the setting is Off: HTML (the default), <code>/report:log</code>, <code>/report:text</code>, or a full file path. Every run also ends with a short report in the terminal and the run log, and the last <code>@progress</code> line gives the report's path as <code>report</code>."],
  ["/console", "Opens a window with the output when there's no terminal, for example from a shortcut. It closes 30 seconds after the run, or when you press Enter."],
  ["/log:\"C:\\path\\file.log\"", "Also writes the run log to a file you choose, even when Keep an Activity Log is off."],
];

/** What the terminal shows during a run (for the Command Line page). */
export const cliRunSample = `C:\\> kodiak /deepcleaning
Kodiak Cleaner 0.9.28 Beta: Clean Everything. Log: C:\\Users\\you\\Documents\\Kodiak Cleaner\\Logs\\Runs\\2026-12-03 16-50-12 Clean Everything.log
Clean Everything (your Clean Everything ticks): 48 items, then 15 registry checks.
[1/48] Windows: Temporary Files...
        Removed 1,204 files, 412 MB freed
[2/48] Windows: Thumbnail Cache...
        Removed 36 files, 88.1 MB freed
  ⠹ [██░░░░░░░░░░░░░░░░░░]  3/48    4%  0:07  Microsoft Edge: Cache`;

/** What --page= opens, A to Z by name (CommandLineHelp.Pages). */
export const cliPages = [
  ["about", "About"], ["apps", "Apps and Updates"], ["archives", "Archives and Discs"], ["boottimer", "Boot Timer"], ["extensions", "Browser Extensions"], ["builtinapps", "Built-In Apps"],
  ["checkup", "Check My PC"], ["cleaner", "Cleaner"], ["crashwake", "Crash and Wake History"], ["optimize", "Defrag and TRIM"], ["recovery", "Deleted File Recovery"], ["burner", "Disc Burner"],
  ["disk", "Disk Analyzer"], ["drivehealth", "Drive Health"], ["wiper", "Drive Wiper"], ["driverbackup", "Driver Backup"], ["drivers", "Driver Cleaner"], ["duplicates", "Duplicate Finder"],
  ["emptyfolders", "Empty Folders"], ["shredder", "File Shredder"], ["fonts", "Fonts"], ["hash", "Hash Checker"], ["hosts", "Hosts File Editor"], ["integrity", "Integrity Check"],
  ["largefiles", "Large Files"], ["rename", "Mass Rename"], ["movepc", "Move to a New PC"], ["network", "Network Repair"], ["privacyswitches", "Privacy Switches"], ["programupdates", "Program Updates"],
  ["programs", "Programs"], ["registry", "Registry"], ["resources", "Resource Watch"], ["rightclick", "Right-Click Menu Cleanup"], ["tasks", "Scheduled Tasks"], ["sectors", "Sector Viewer"],
  ["services", "Services"], ["settings", "Settings"], ["startup", "Startup"], ["sysinfo", "System Information"], ["restore", "System Restore"], ["taskmanager", "Task Manager"],
  ["updatehistory", "Update History"], ["usbwriter", "USB Writer"], ["virtualdrives", "Virtual Drives"], ["windowsimage", "Windows Image"],
  ["windowsupdate", "Windows Update Repair"],
];

/** Settings pages --page= opens, A to Z by name (CommandLineHelp.SettingsPages). */
export const cliSettingsPages = [
  ["advanced", "Advanced"], ["appearance", "Appearance"], ["application", "Application"], ["cleaning", "Cleaning"],
  ["commandline", "Command Line"], ["feedback", "Contact &amp; Feedback"], ["faq", "FAQ"], ["general", "General"],
  ["privacy", "Privacy Policy"], ["backups", "Registry"], ["supporter", "Supporter"], ["terms", "Terms of Use"],
  ["tools", "Tools"], ["undo", "Undo Center"], ["updates", "Updates"], ["story", "Why It Was Made"],
];

/** Kodiak Cleaner passes these to itself. Listed so nothing is hidden, but not meant to be typed. */
export const cliInternal = [
  ["--startup", "Given by Start Kodiak Cleaner When Windows Starts: opens in the system tray or minimized, and isn't counted as a start."],
  ["--elevated, --restarted", "Given to the copy that Restart as Administrator or Always Start as Administrator opens."],
  ["/elevated", "Given by the scheduled task behind Skip the User Account Control Prompt."],
  ["--updated", "Given to the copy that opens again after an update installs, so What's New shows."],
  ["--activate", "Brings the open window to the front when Kodiak Cleaner is started a second time."],
  ["--uninstall-user, --uninstall-system", "Run by the installer while Kodiak Cleaner is being removed, to turn off what it set up in Windows."],
  ["Task Manager's own switches", "When Open with Ctrl+Shift+Esc is on, Windows adds Task Manager's path and switches such as <code>/4</code> or <code>/0 /startup</code>. Kodiak Cleaner opens on Task Manager."],
];

/** Standard Windows Installer options that work with the Kodiak Cleaner installer. */
export const msiOptions = [
  ["msiexec /i KodiakCleaner-Installer.msi /quiet", "Installs with nothing shown at all. <code>/qn</code> does the same."],
  ["msiexec /i KodiakCleaner-Installer.msi /passive", "Installs with only a progress bar and no questions. Kodiak Cleaner's own updater installs updates this way."],
  ["msiexec /i KodiakCleaner-Installer.msi /quiet INSTALLFOLDER=\"D:\\Apps\\Kodiak Cleaner\"", "Installs into a folder you pick instead of <code>C:\\Program Files\\Kodiak Cleaner</code>."],
  ["msiexec /i KodiakCleaner-Installer.msi /quiet /norestart", "Never restarts the PC afterwards (Kodiak Cleaner doesn't need a restart anyway)."],
  ["msiexec /i KodiakCleaner-Installer.msi /quiet /l*v install.log", "Writes a detailed log of the install, handy if something goes wrong."],
  ["msiexec /x KodiakCleaner-Installer.msi /quiet", "Uninstalls with nothing shown. The question about your backups, logs and reports is skipped, so they're kept."],
  ["msiexec /x KodiakCleaner-Installer.msi /quiet DELETEUSERDATA=1", "Uninstalls with nothing shown and also deletes your backups, logs and reports. <code>DELETEUSERDATA=0</code> keeps them without asking, even in a normal uninstall."],
];

/** Kodiak Cleaner for Linux. Both run with no window. */
export const linuxCommands = [
  ["kodiak-cleaner --clean-now [--notify]", "Cleans the items ticked on the Cleaner page with no window and prints how much was freed. <code>--notify</code> also shows a desktop notification when it's done. This is what the app menu's Clean Now runs."],
  ["kodiak-cleaner --run-schedule=ID [--notify]", "Runs one scheduled cleaning with no window, as the systemd timer does at the time you picked. <code>--run-schedule ID</code> works too."],
  ["kodiak-cleaner --status [--follow]", "Says what a running cleaning is doing right now (the item it's on, how far along it is, when it started and where its log is), or how the last one went. <code>--follow</code> prints its log live until it ends. Exit code 4 means nothing is running."],
  ["--silent, --log=FILE", "Added to <code>--clean-now</code> or <code>--run-schedule</code>: <code>--silent</code> prints nothing (the log is still written), <code>--log=FILE</code> writes a copy of the log where you choose. Without <code>--silent</code>, each item prints as it's cleaned, with a moving progress bar in a terminal. Every cleaning without a window writes each item with its time to <code>~/.local/share/kodiak-cleaner/Logs/Runs</code>."],
  ["kodiak-cleaner --clean-now --sign-in", "What Clean When You Sign In runs. It's the same as <code>--clean-now</code>, and the activity log names it Clean When You Sign In."],
];

/** Every Cleaner item and registry check ID (made by source/tools/CleanItemList/make.sh from the app's own list). */
export const cleanItems = JSON.parse(readFileSync(new URL("./clean-items.json", import.meta.url), "utf8"));

/** A command as code, line by line. */
export const cmd = (c) => c.split("<br>").map((x) => `<code>${x.replace(/"/g, "&quot;")}</code>`).join("<br>");
/** A command for a <pre> block. */
export const pre = (c) => c.replace(/"/g, "&quot;");
