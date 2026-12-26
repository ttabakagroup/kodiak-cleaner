namespace KodiakCleaner.Core.Util;

/// <summary>One command-line switch: how to write it, what it does, and a ready-to-run example.</summary>
public sealed record CliSwitch(string Name, IReadOnlyList<string> Usages, IReadOnlyList<string> Lines, string Example)
{
    /// <summary>The usage lines as one block, for the Settings page.</summary>
    public string UsageText => string.Join("\n", Usages);
    public string LinesText => string.Join(" ", Lines);
    /// <summary>Each usage line in words, so the Settings page wraps a long one only between words, never after a slash.</summary>
    public IReadOnlyList<IReadOnlyList<string>> UsageWords => Usages.Select(CommandLineHelp.Words).ToList();
    public IReadOnlyList<string> ExampleWords => CommandLineHelp.Words(Example);
}

/// <summary>One exit code and what it means.</summary>
public sealed record CliExitCode(int Code, string Meaning);

/// <summary>A page that --page= opens, by its key.</summary>
public sealed record CliPage(string Key, string Title)
{
    public string Argument => "--page=" + Key;
    /// <summary>The name without "Settings > ", for the Settings Pages list (its heading says it).</summary>
    public string ShortTitle => Title.StartsWith("Settings > ", StringComparison.Ordinal) ? Title["Settings > ".Length..] : Title;
}

/// <summary>
/// The one description of Kodiak Cleaner's command line (Ted, 0.9.1 Beta): <c>KodiakCleaner.exe /help</c>, Settings › Help ›
/// Command Line and the README's Command Line section all come from here, and a test checks that the README names every
/// switch, example, exit code and page key, and that the page keys match the app's own.
/// </summary>
public static partial class CommandLineHelp
{
    /// <summary>The switches that run without a window, A to Z.</summary>
    public static readonly IReadOnlyList<CliSwitch> Switches = new CliSwitch[]
    {
        new("clean", new[] { "KodiakCleaner.exe /clean [/items:ID,ID]" },
            new[]
            {
                "Cleans the items ticked on the Cleaner page (or just the listed items) with no window.",
                "Items with a caution never run from here, the same as scheduled cleanings.",
            },
            "KodiakCleaner.exe /clean /items:win.usertemp,win.recyclebin"),
        new("deepcleaning", new[]
            {
                "KodiakCleaner.exe /deepcleaning [/all] [/add:ID,ID] [/remove:ID,ID] [/downloads]",
            },
            new[]
            {
                "Clean Everything with no window and no questions, printing each step as it goes.",
                "On its own it cleans what's ticked in the Cleaner's Clean Everything window (every item that's safe to clean, and the registry, until you change them).",
                "/all cleans every Cleaner item, including the ones Clean Everything leaves out (saved passwords, cookies, sessions, event logs, Wipe Free Space...), and fixes the registry.",
                "/add: and /remove: add or take out items by ID, after the ticks or /all. Each registry check has its own ID (registry.fonts, registry.helpfiles...), and registry stands for all of them (/remove:registry skips the registry).",
                "Item IDs are listed at the end of /help and by /list-items. Items with a caution run too: asking for them is the go-ahead.",
                "Every registry fix is backed up to a .reg file first. The ticks on the Cleaner page aren't changed.",
                "/downloads also deletes the files directly in your Downloads folder (not sent to the Recycle Bin), even with /all. Run it as administrator to clean everything.",
            },
            "KodiakCleaner.exe /deepcleaning /remove:registry,chrome.cookies"),
        // Drive Health (Ted, 2026-12-06). When the per-tool commands (CommandLineHelp.Tools) land, this entry moves there.
        new("drivehealth", new[]
            {
                "KodiakCleaner.exe /drivehealth [scan] [/disk:N,N] [/json]",
                "KodiakCleaner.exe /drivehealth deep [/drives:watch] [/disk:N,N] [/json]",
                "KodiakCleaner.exe /drivehealth report [/disk:N] [/open]",
                "KodiakCleaner.exe /drivehealth selftest TEST /disk:N",
                "KodiakCleaner.exe /drivehealth speed DRIVE:",
                "KodiakCleaner.exe /drivehealth schedule [quick or deep] [on or off] [/every:HOW-OFTEN] [/hour:0-23] [/drives:all or watch]",
            },
            new[]
            {
                "Drive Health with no window. On its own (or with scan) it reads every drive's health, adds it to each drive's permanent log and prints each drive's recommendation and reasons, and how many more drive errors there are since the last scan.",
                "deep also reads every sector of each drive (or only drives that aren't Good with /drives:watch, or the disks in /disk:), smallest first. Nothing is ever written. Run it from a terminal opened as administrator.",
                "report saves each drive's report (web page and text file) in the Reports folder's Drive Health folder; /open opens them. selftest asks an ATA drive to test itself: TEST is short or extended, or stop or status. speed writes a test file of up to 1 GB into the drive's free space, reads it back, times small random reads and deletes it.",
                "schedule lists the scheduled scans, or turns the quick or deep scan on or off and sets how often (HOW-OFTEN is day, 3days, week, 2weeks or 30days), the hour and which drives. A deep scan can only be scheduled as administrator.",
                "/json prints the drives (or the schedule) as JSON. Exit code 5 means a drive should be replaced soon or now; a report is saved for it by itself.",
            },
            "KodiakCleaner.exe /drivehealth deep /drives:watch"),
        new("help", new[] { "KodiakCleaner.exe /help" },
            new[] { "Shows these switches and every Cleaner item ID on this PC (/? does the same). Started without a console (from Run or a shortcut), they show in a window instead." },
            "KodiakCleaner.exe /help"),
        new("list-items", new[] { "KodiakCleaner.exe /list-items" },
            new[] { "Lists every Cleaner item ID and registry check ID for /items:, /add: and /remove:, marking the ones ticked on the Cleaner page and for Clean Everything." },
            "KodiakCleaner.exe /list-items"),
        new("list-programs", new[] { "KodiakCleaner.exe /list-programs" },
            new[] { "Lists installed programs with their version and product code, for /uninstall:." },
            "KodiakCleaner.exe /list-programs"),
        new("registry", new[] { "KodiakCleaner.exe /registry [/scan-only] [/categories:\"Fonts,Help Files\"]" },
            new[]
            {
                "Scans the registry (every check, or the ones listed) and fixes what it finds.",
                "Every fix is backed up to a .reg file first. /scan-only lists the issues and changes nothing.",
            },
            "KodiakCleaner.exe /registry /scan-only"),
        new("scan", new[]
            {
                "KodiakCleaner.exe /scan [/items:ID,ID] [/report[:FORMAT]] [/open]",
                "KodiakCleaner.exe /scan /deepcleaning [/all] [/report]",
            },
            new[]
            {
                "Looks without changing anything: every item is measured the way the Cleaner's Analyze does, and the end of the run says what a cleaning would free, the biggest items, and the registry issues it found. Nothing is removed, fixed or counted as cleaned.",
                "On its own it scans the items ticked on the Cleaner page (or /items:). Add it to /deepcleaning (with /all, /add: and /remove: as usual) or /registry to scan those instead.",
                "/report also saves a detailed report: every item, its files biggest first and each registry issue, in the Reports folder's Cleaning Reports folder. FORMAT is html (the default), log or text, or a full file path such as /report:\"C:\\Reports\\scan.html\". /open opens it when the run ends. /report works on real cleanings too.",
            },
            "KodiakCleaner.exe /scan /deepcleaning /report /open"),
        new("status", new[] { "KodiakCleaner.exe /status [/follow]" },
            new[]
            {
                "Asks every running Kodiak Cleaner what it's doing: a command-line run, a scheduled cleaning, Clean When Windows Starts, or the open window and its tools.",
                "It prints the item it's on (\"12 of 48: Microsoft Edge: Cache\"), how far along it is, when it started and where its log is, then exits at once. Nothing running prints the last run's result.",
                "/follow keeps printing each new line of the running job's log as it happens, until the job ends (Ctrl+C stops following, not the job).",
            },
            "KodiakCleaner.exe /status /follow"),
        new("uninstall", new[] { "KodiakCleaner.exe /uninstall:\"Program Name\" [/quiet]", "KodiakCleaner.exe /uninstall:{PRODUCT-CODE-GUID} [/quiet]" },
            new[]
            {
                "Backs up the program's registry entries, then runs its uninstaller and waits for it.",
                "/quiet asks it not to show anything (msiexec /x {GUID} /qn, or the program's own quiet uninstall).",
                "Leftover files aren't removed from here; use Programs > Uninstall for that.",
                "Kodiak Cleaner never uninstalls itself; remove it from Control Panel.",
            },
            "KodiakCleaner.exe /uninstall:\"Program Name\" /quiet"),
    };

    /// <summary>Switches Kodiak Cleaner sets up in Windows by itself; they work typed by hand too.</summary>
    public static readonly IReadOnlyList<CliSwitch> SetUpByKodiakCleaner = new CliSwitch[]
    {
        new("autoclean", new[] { "KodiakCleaner.exe /autoclean" },
            new[] { "Cleans the ticked items with no window: what Clean When Windows Starts and the jump list's Run Cleaner run. Each item goes in a run log, and a moving icon by the clock shows while it works (Settings > Cleaning > Show a Moving Icon While Cleaning Without a Window)." },
            "KodiakCleaner.exe /autoclean"),
        new("drivehealthscan", new[] { "KodiakCleaner.exe /drivehealthscan:quick", "KodiakCleaner.exe /drivehealthscan:deep" },
            new[] { "Drive Health's scheduled scan with no window: what Drive Health > Scheduled Scans runs. It adds each drive to its log and speaks up from the system tray only when a drive needs attention. To scan from a script, use /drivehealth." },
            "KodiakCleaner.exe /drivehealthscan:quick"),
        new("kcupdate", new[] { "KodiakCleaner.exe /kcupdate" },
            new[] { "Kodiak Cleaner update: checks the website for a new version of Kodiak Cleaner itself with no window, then closes, or says from the system tray that one is ready (and installs it when Install Updates Found by the Scheduled Check is on). What Settings > Updates' Scheduled Update Check task runs. Other programs' and Windows updates are /updatehistory." },
            "KodiakCleaner.exe /kcupdate"),
        new("schedule", new[] { "KodiakCleaner.exe /schedule:ID" },
            new[] { "Runs one scheduled cleaning, as Windows Task Scheduler does at the time you picked, with a run log and the moving icon like /autoclean. Make schedules on the Cleaner page with Schedule." },
            "KodiakCleaner.exe /schedule:ID"),
        new("updatehistory", new[] { "KodiakCleaner.exe /updatehistory" },
            new[] { "Looks for program and Windows updates for Update History with no window: what its Check Once a Day task runs. It never updates Kodiak Cleaner itself (that's /kcupdate)." },
            "KodiakCleaner.exe /updatehistory"),
    };

    public static readonly IReadOnlyList<CliExitCode> ExitCodes = new CliExitCode[]
    {
        new(0, "Done."),
        new(1, "Done, with some failures (an item that couldn't be fully cleaned, a fix that didn't work)."),
        new(2, "A wrong switch, nothing found by that name, or Kodiak Cleaner itself."),
        new(3, "The uninstall didn't finish: the program is still installed."),
        new(4, "/status: nothing is running (an open window with no tool at work doesn't count)."),
        new(5, "/drivehealth: done, and a drive should be replaced soon or now."),
    };

    /// <summary>
    /// What --page= opens, A to Z by name: every tool and the bottom of the sidebar, then the Settings pages. A hidden tool
    /// opens too (Settings › Tools only takes it off the sidebar).
    /// </summary>
    public static readonly IReadOnlyList<CliPage> Pages = new CliPage[]
    {
        new("about", "About"),
        new("apps", "Apps and Updates"),
        new("archives", "Archives and Discs"),
        new("boottimer", "Boot Timer"),
        new("extensions", "Browser Extensions"),
        new("builtinapps", "Built-In Apps"),
        new("checkup", "Check My PC"),
        new("cleaner", "Cleaner"),
        new("crashwake", "Crash and Wake History"),
        new("optimize", "Defrag and TRIM"),
        new("recovery", "Deleted File Recovery"),
        new("burner", "Disc Burner"),
        new("disk", "Disk Analyzer"),
        new("drivehealth", "Drive Health"),
        new("wiper", "Drive Wiper"),
        new("driverbackup", "Driver Backup"),
        new("drivers", "Driver Cleaner"),
        new("duplicates", "Duplicate Finder"),
        new("emptyfolders", "Empty Folders"),
        new("shredder", "File Shredder"),
        new("fonts", "Fonts"),
        new("hash", "Hash Checker"),
        new("hosts", "Hosts File Editor"),
        new("integrity", "Integrity Check"),
        new("largefiles", "Large Files"),
        new("rename", "Mass Rename"),
        new("movepc", "Move to a New PC"),
        new("network", "Network Repair"),
        new("privacyswitches", "Privacy Switches"),
        new("programupdates", "Program Updates"),
        new("programs", "Programs"),
        new("registry", "Registry"),
        new("resources", "Resource Watch"),
        new("restore", "Restore Points"),
        new("rightclick", "Right-Click Menu Cleanup"),
        new("taskmanager", "Running Programs"),
        new("tasks", "Scheduled Tasks"),
        new("sectors", "Sector Viewer"),
        new("services", "Services"),
        new("settings", "Settings"),
        new("startup", "Startup"),
        new("sysinfo", "System Information"),
        new("troubleshoot", "Troubleshooter"),
        new("updatehistory", "Update History"),
        new("usbwriter", "USB Writer"),
        new("virtualdrives", "Virtual Drives"),
        new("windowsimage", "Windows Image"),
        new("windowsupdate", "Windows Update Repair"),
    };

    /// <summary>Settings pages --page= opens, A to Z by name.</summary>
    public static readonly IReadOnlyList<CliPage> SettingsPages = new CliPage[]
    {
        new("advanced", "Settings > Advanced"),
        new("appearance", "Settings > Appearance"),
        new("application", "Settings > Backups"),
        new("cleaning", "Settings > Cleaning"),
        new("commandline", "Settings > Command Line"),
        new("feedback", "Settings > Contact and Feedback"),
        new("faq", "Settings > FAQ"),
        new("general", "Settings > General"),
        new("guards", "Settings > Guards and Lock"),
        new("privacy", "Settings > Privacy Policy"),
        new("supporter", "Settings > Supporter"),
        new("terms", "Settings > Terms of Use"),
        new("tools", "Settings > Tools"),
        new("undo", "Settings > Undo Center"),
        new("updates", "Settings > Updates"),
        new("story", "Settings > Why It Was Made"),
    };

    public const string PageUsage = "KodiakCleaner.exe --page=KEY";
    public const string PageExample = "KodiakCleaner.exe --page=rename";
    public const string PageSummary =
        "Opens Kodiak Cleaner on a page, or brings the open window there. A tool hidden in Settings > Tools still opens.";

    /// <summary>Notes for scripts: administrator rights, waiting for the exit code, the activity log.</summary>
    public static readonly IReadOnlyList<string> Notes = new[]
    {
        "Run it as administrator to clean, fix or uninstall anything shared by all users. Nothing asks for the rights from here; without them, those items are left as they are.",
        "Kodiak Cleaner is a window program, so Command Prompt doesn't wait for it: start it with start /wait and then read %ERRORLEVEL%, or in PowerShell use Start-Process with -Wait -PassThru and read ExitCode.",
        "Turn on Settings > Command Line > Run Kodiak Cleaner from the Command Line to type kodiak instead, from any folder, in Command Prompt, Windows Terminal or PowerShell. kodiak waits by itself, so %ERRORLEVEL% works straight away.",
        "Switches start with / or -, and take their value after : or = (/items:ID or -items=ID).",
        "Hiding a tool in Settings > Tools only takes it off the sidebar: the command line, scheduled cleanings and Clean When Windows Starts keep working.",
        OpenNote,
        RunNote,
        ReportNote,
    };

    /// <summary>The basic and detailed reports, /report, /noreport and /nolog (Ted, 2026-12-05).</summary>
    public const string ReportNote =
        "Every /clean, /deepcleaning, /registry and /scan run ends with a short report in the terminal and at the end of its run log (scheduled cleanings and /autoclean end their run logs with it too): what was freed (or would be, for /scan), the five biggest items, the registry issues and any problems. " +
        "A detailed report is optional: Settings > Cleaning > Save a Detailed Report of Background Cleanings saves one after every run (HTML, Log or Text), and after scheduled cleanings and /autoclean too, /report saves one for this run even when that's Off, and /noreport leaves it out. " +
        "Reports list file and registry names from this PC, never what's inside the files; they're kept for Settings > Backups > Keep Reports and Logs For (90 days unless you choose fewer). The run log is optional too: /nolog skips it for one run, and Settings > Backups > Keep an Activity Log turns it off. A program reading the @progress lines gets the report's path as report on the last line.";

    /// <summary>Echo, logs, the moving tray icon and the silent switches (Ted, 2026-12-03).</summary>
    public const string RunNote =
        "Started from a terminal, /clean, /deepcleaning, /registry and /uninstall print each step there as they go, with a live progress bar on the last line (the task it's on, how many are done, the percent and the time; Settings > Command Line > Show Progress on the Command Line, or /noprogress and /progress for one run; /nobar and /bar do the same; when another program captures the output, it gets @progress lines instead of the bar, see below); started any other way (a shortcut, Task Scheduler), nothing opens. " +
        "Every step is also written, with the time, to its own run log in the Logs folder's Runs folder (kept for Settings > Backups > Keep Reports and Logs For; Settings > Backups > Keep an Activity Log turns them off), and /log:\"C:\\path\\file.log\" writes a copy where you like. " +
        "While a run works, a moving Kodiak Cleaner icon by the clock says what it's on; right-click it to open the log or stop after the current item. " +
        "Add /silent for a fully silent run (no output, no icon; the log is still written), /noicon to keep the output but leave out the icon, or /console to open a window with the output when there's no terminal. A program that runs Kodiak Cleaner and reads its output gets progress lines it can show as its own bar, whenever something changes and at least every 5 seconds: @progress followed by JSON with state (running, then done or stopped), done, total, percent, step, stepPercent (empty when the step can't tell), stepSeconds, detail, elapsedSeconds, and exitCode and problems (what went wrong, one line each) on the last line. /progress gives these lines in a terminal too.";

    /// <summary>The --tray, --silent, --minimized and --window switches (Ted, 2026-12-01).</summary>
    public const string OpenNote =
        "Add --tray (or --silent) to open Kodiak Cleaner straight to the system tray with nothing on screen, --minimized to open it minimized on the taskbar, or --window for a normal window, whatever Settings > General > Open Kodiak Cleaner As says. When Kodiak Cleaner is already open, these leave it as it is. Add /safemode to open it with Safe Start for that start, with the settings that draw effects or run in the background paused (Settings > Advanced > Safe Start).";

    /// <summary>A command split at its spaces (a quoted name stays one piece's worth of words, which is fine to wrap between).</summary>
    public static IReadOnlyList<string> Words(string command) => command.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The text of <c>KodiakCleaner.exe /help</c>.</summary>
    public static string Text(string appName, string versionName, string logsFolder)
    {
        var lines = new List<string> { $"{appName} {versionName} command line", "" };
        foreach (var s in Switches)
        {
            lines.AddRange(s.Usages.Select(u => "  " + u));
            lines.AddRange(s.Lines.Select(l => "      " + l));
        }
        lines.Add("");
        lines.Add("Set up by Kodiak Cleaner itself:");
        foreach (var s in SetUpByKodiakCleaner)
        {
            lines.AddRange(s.Usages.Select(u => "  " + u));
            lines.AddRange(s.Lines.Select(l => "      " + l));
        }
        lines.Add("");
        lines.Add("Tools:");
        lines.Add("  " + ToolNote);
        foreach (var s in Tools)
        {
            lines.AddRange(s.Usages.Select(u => "  " + u));
            lines.AddRange(s.Lines.Select(l => "      " + l));
        }
        lines.Add("");
        lines.Add("  " + PageUsage);
        lines.Add("      " + PageSummary);
        lines.Add("      Pages: " + string.Join(", ", Pages.Select(p => p.Key)) + ".");
        lines.Add("      Settings pages: " + string.Join(", ", SettingsPages.Select(p => p.Key)) + ".");
        lines.Add("");
        lines.Add("Exit codes: " + string.Join("; ", ExitCodes.Select(c => $"{c.Code} {char.ToLowerInvariant(c.Meaning[0])}{c.Meaning.TrimEnd('.')[1..]}")) + ".");
        lines.AddRange(Notes);
        lines.Add($"Everything is also written to the activity log and the run logs ({logsFolder}).");
        return string.Join(Environment.NewLine, lines);
    }
}
