// Every command-line argument, for the Command Line page (/command-line/) and the Features page's Command Line section
// (Ted, 2026-11-28). The Windows switches, examples, exit codes and page keys come word for word from the app's
// CommandLineHelp.cs (source/src/KodiakCleaner.Core/Util); keep them in step. Linux comes from kodiak_cleaner/core/schedule.py.

/** Switches for anyone to use, A to Z (what KodiakCleaner.exe /help shows). */
export const cliCommands = [
  ["KodiakCleaner.exe /clean [/items:ID,ID]", "Cleans the items ticked on the Cleaner page (or just the listed items) with no window. Items with a caution never run from here, the same as scheduled cleanings."],
  ["KodiakCleaner.exe /deepcleaning [/downloads]", "Deep Cleaning with no window: the Cleaner's Deep Cleaning items, including the ones with a caution (asking for it is the go-ahead), then every registry check, with each fix backed up to a .reg file first. The ticks on the Cleaner page aren't changed. It turns hibernation off, deletes older restore points (the newest is kept), signs you out of websites in Chrome, Edge and Firefox and empties the Recycle Bin. <code>/downloads</code> also deletes the files directly in your Downloads folder (not sent to the Recycle Bin). Run it as administrator to clean everything."],
  ["KodiakCleaner.exe /help", "Shows these switches. Started without a console (from Run or a shortcut), they show in a window instead. <code>/?</code> does the same."],
  ["KodiakCleaner.exe /list-items", "Lists every Cleaner item ID for <code>/items:</code>, marking the ones that are ticked."],
  ["KodiakCleaner.exe /list-programs", "Lists installed programs with their version and product code, for <code>/uninstall:</code>."],
  ["KodiakCleaner.exe /registry [/scan-only] [/categories:\"Fonts,Help Files\"]", "Scans the registry (every check, or the ones listed) and fixes what it finds. Every fix is backed up to a .reg file first. <code>/scan-only</code> lists the issues and changes nothing."],
  ["KodiakCleaner.exe /uninstall:\"Program Name\" [/quiet]<br>KodiakCleaner.exe /uninstall:{PRODUCT-CODE-GUID} [/quiet]", "Backs up the program's registry entries, then runs its uninstaller and waits for it. <code>/quiet</code> asks it not to show anything (<code>msiexec /x {GUID} /qn</code>, or the program's own quiet uninstall). Leftover files aren't removed from here; use Programs &gt; Uninstall for that. Kodiak Cleaner never uninstalls itself; remove it from Control Panel."],
];

/** Switches Kodiak Cleaner sets up in Windows by itself. They work typed by hand too. */
export const cliSetUp = [
  ["KodiakCleaner.exe /autoclean", "Cleans the ticked items with no window and no output. This is what Clean When Windows Starts and the jump list's Run Cleaner run."],
  ["KodiakCleaner.exe /schedule:ID", "Runs one scheduled cleaning, as Windows Task Scheduler does at the time you picked. Make schedules on the Cleaner page with Schedule."],
];

export const exitCodes = [
  ["0", "Done."],
  ["1", "Done with some failures."],
  ["2", "Wrong switch, nothing found, or the program named is Kodiak Cleaner itself."],
  ["3", "The uninstall didn't finish."],
];

export const cliExamples = [
  ["Clean two items and wait for the exit code in Command Prompt", "start /wait KodiakCleaner.exe /clean /items:ID,ID\necho %ERRORLEVEL%"],
  ["Deep Cleaning from an administrator Command Prompt, then the exit code", "start /wait KodiakCleaner.exe /deepcleaning\necho %ERRORLEVEL%"],
  ["List the registry issues without changing anything", "KodiakCleaner.exe /registry /scan-only"],
  ["Fix only the Fonts and Help Files checks", "KodiakCleaner.exe /registry /categories:\"Fonts,Help Files\""],
  ["Uninstall a program silently by its product code", "KodiakCleaner.exe /uninstall:{PRODUCT-CODE-GUID} /quiet"],
  ["Clean in PowerShell, then read ExitCode", "Start-Process KodiakCleaner.exe -ArgumentList '/clean' -Wait -PassThru"],
];

/** What --page= opens, A to Z by name (CommandLineHelp.Pages). */
export const cliPages = [
  ["about", "About"], ["archives", "Archives and Discs"], ["boottimer", "Boot Timer"], ["extensions", "Browser Extensions"],
  ["cleaner", "Cleaner"], ["optimize", "Defrag and TRIM"], ["disk", "Disk Analyzer"], ["wiper", "Drive Wiper"],
  ["drivers", "Driver Cleaner"], ["duplicates", "Duplicate Finder"], ["emptyfolders", "Empty Folders"], ["hash", "Hash Checker"],
  ["integrity", "Integrity Check"], ["largefiles", "Large Files"], ["rename", "Mass Rename"], ["programs", "Programs"],
  ["registry", "Registry"], ["resources", "Resource Watch"], ["tasks", "Scheduled Tasks"], ["settings", "Settings"],
  ["startup", "Startup"], ["sysinfo", "System Information"], ["restore", "System Restore"], ["taskmanager", "Task Manager"],
];

/** Settings pages --page= opens, A to Z by name (CommandLineHelp.SettingsPages). */
export const cliSettingsPages = [
  ["advanced", "Advanced"], ["appearance", "Appearance"], ["application", "Application"], ["cleaning", "Cleaning"],
  ["commandline", "Command Line"], ["feedback", "Contact &amp; Feedback"], ["faq", "FAQ"], ["general", "General"],
  ["privacy", "Privacy Policy"], ["backups", "Registry"], ["supporter", "Supporter"], ["terms", "Terms of Use"],
  ["tools", "Tools"], ["updates", "Updates"], ["story", "Why It Was Made"],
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
  ["kodiak-cleaner --clean-now --sign-in", "What Clean When You Sign In runs. It's the same as <code>--clean-now</code>, and the activity log names it Clean When You Sign In."],
];

/** A command as code, line by line. */
export const cmd = (c) => c.split("<br>").map((x) => `<code>${x.replace(/"/g, "&quot;")}</code>`).join("<br>");
/** A command for a <pre> block. */
export const pre = (c) => c.replace(/"/g, "&quot;");
