import { readFileSync } from "node:fs";
// Every command-line argument, for the Command Line page (/command-line/) and the Features page's Command Line section
// (Ted, 2026-11-28). The Windows switches, examples, exit codes and page keys come word for word from the app's
// CommandLineHelp.cs (source/src/KodiakCleaner.Core/Util); keep them in step. Linux comes from kodiak_cleaner/core/schedule.py.

/** Switches for anyone to use, A to Z (what KodiakCleaner.exe /help shows). */
export const cliCommands = [
  ["KodiakCleaner.exe /clean [/items:ID,ID]", "Cleans the items ticked on the Cleaner page (or just the listed items) with no window. Items with a caution never run from here, the same as scheduled cleanings."],
  ["KodiakCleaner.exe /deepcleaning [/all] [/add:ID,ID] [/remove:ID,ID] [/downloads]", "Clean Everything with no window and no questions, printing each step as it goes. On its own it cleans what's ticked in the Cleaner's Clean Everything window (every item that's safe to clean, including Windows' own Storage Sense and Disk Cleanup, and every registry check, until you change the ticks). <code>/all</code> cleans every Cleaner item, including the ones Clean Everything leaves out (saved passwords, cookies, sessions, event logs, Wipe Free Space...), and runs every registry check. <code>/add:</code> and <code>/remove:</code> add or take out items by ID after that. Each registry check has its own ID (such as <code>registry.fonts</code>), and <code>registry</code> stands for all of them, so <code>/remove:registry</code> skips the registry. Items with a caution run too: asking for them is the go-ahead. Every registry fix is backed up to a .reg file first, and the ticks on the Cleaner page aren't changed. <code>/downloads</code> also deletes the files directly in your Downloads folder (not sent to the Recycle Bin), even with <code>/all</code>. Run it as administrator to clean everything."],
  ["KodiakCleaner.exe /drivehealth [scan] [/disk:N,N] [/json]<br>KodiakCleaner.exe /drivehealth deep [/drives:watch] [/disk:N,N] [/json]<br>KodiakCleaner.exe /drivehealth report [/disk:N] [/open]<br>KodiakCleaner.exe /drivehealth selftest TEST /disk:N<br>KodiakCleaner.exe /drivehealth schedule [quick or deep] [on or off] [/every:HOW-OFTEN] [/hour:0-23] [/drives:all or watch]", "Drive Health with no window. On its own (or with <code>scan</code>) it reads every drive's health, adds it to each drive's permanent log and prints each drive's recommendation, reasons and how many more drive errors there are since the last scan. <code>deep</code> also reads every sector (only drives that aren't Good with <code>/drivehealth deep /drives:watch</code>); nothing is ever written; run it as administrator. <code>report</code> saves each drive's report, <code>selftest</code> asks an ATA drive to test itself (TEST is short, extended, stop or status), and <code>schedule</code> lists or changes the scheduled scans (HOW-OFTEN is day, 3days, week, 2weeks or 30days). <code>/json</code> prints JSON. Exit code 5 means a drive should be replaced."],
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
  ["/bar", "Shows progress for this run, even when Settings > General > Show Progress on the Command Line is off."],
  ["/nobar", "Prints each step as a plain list, without the live progress bar or progress lines. Same as <code>/noprogress</code>."],
  ["/noprogress", "Leaves progress out for this run: no live bar and no <code>@progress</code> lines."],
  ["/progress", "Shows progress for this run even when the setting is off, as <code>@progress</code> lines a program can read, in a terminal too. A program that captures Kodiak Cleaner's output gets these lines without asking: <code>@progress</code> and then JSON with state, done, total, percent, step, stepPercent (null when the step can't tell), stepSeconds, detail, elapsedSeconds and, on the last line, exitCode and problems (what went wrong, one line each)."],
  ["/noicon", "Keeps the output but leaves out the moving icon by the clock."],
  ["/nolog", "Leaves out the run log for this run (Settings > Application > Keep an Activity Log turns run logs off for good). A <code>/log:</code> copy is still written."],
  ["/noreport", "Leaves out the detailed report for this run, even when Settings > General > Save a Detailed Report of Command-Line Runs is on."],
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
  ["checkup", "Check My PC"], ["cleaner", "Cleaner"], ["optimize", "Defrag and TRIM"], ["burner", "Disc Burner"], ["disk", "Disk Analyzer"],
  ["drivehealth", "Drive Health"], ["wiper", "Drive Wiper"], ["drivers", "Driver Cleaner"], ["duplicates", "Duplicate Finder"], ["emptyfolders", "Empty Folders"],
  ["fonts", "Fonts"], ["hash", "Hash Checker"], ["hosts", "Hosts File Editor"], ["integrity", "Integrity Check"], ["largefiles", "Large Files"], ["rename", "Mass Rename"],
  ["privacyswitches", "Privacy Switches"], ["programupdates", "Program Updates"], ["programs", "Programs"], ["registry", "Registry"], ["resources", "Resource Watch"], ["rightclick", "Right-Click Menu Cleanup"], ["tasks", "Scheduled Tasks"],
  ["sectors", "Sector Viewer"], ["services", "Services"], ["settings", "Settings"], ["startup", "Startup"], ["sysinfo", "System Information"],
  ["restore", "System Restore"], ["taskmanager", "Task Manager"], ["updatehistory", "Update History"], ["usbwriter", "USB Writer"],
  ["virtualdrives", "Virtual Drives"], ["windowsimage", "Windows Image"],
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
