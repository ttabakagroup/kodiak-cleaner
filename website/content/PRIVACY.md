# Kodiak Cleaner Privacy Policy

**Effective date:** December 20, 2026

Kodiak Cleaner is a free Windows cleaner made by Ted Tabaka, an independent developer. This policy explains exactly what Kodiak Cleaner does with information. In short: everything stays on your computer unless you choose to send a report.

## At a Glance

- No accounts, analytics, telemetry, ads or automatic crash reports.
- Settings, backups, logs and reports stay on your PC, in the places listed below.
- Kodiak Cleaner goes online only when you ask it to or turn on a feature that does, such as checking for updates.
- The only thing it ever sends about your PC is a Usage Report, Log Report or Error Report that you read in full and send yourself.

## What Kodiak Cleaner Collects

Nothing, unless you choose to send a report. Kodiak Cleaner has no accounts, no analytics, no telemetry, no automatic crash reporting and no ads. It never sends information about you, your computer or what you clean on its own. The only exception is a Usage Report, Log Report or Error Report that you open, read in full and send yourself (see Feedback below).

## What Stays on Your Computer

- **Settings** are saved in KodiakCleaner.ini, next to KodiakCleaner.exe.
- **Backups** are saved in the Kodiak Cleaner folder in your Documents (the portable version keeps them beside KodiakCleaner.exe), in Backups, with a folder for each kind: Big Cleanings (a ZIP of the files a big cleaning removes, saved first when Big Cleaning Safeguard is set to back up, and deleted after 7 days), Drivers (copies of the driver packages Driver Cleaner removes, so they can be installed again), Event Logs (copies of Windows logs saved before they are cleared), Guards (what Guard My Choices remembers so it can notice changes: the privacy switches you turned on, a copy of the hosts file, and each browser's extension list, home page, start pages and search engine), Hosts File (a copy of Windows' hosts file saved before the Hosts File tab changes it), Mass Rename (the old and new names of your last rename, so Undo Last Rename can put them back), Programs History (what the Programs page removed), Registry (a .reg file before every registry change), Scheduled Tasks (a copy of each scheduled task, as Task Scheduler would export it, saved before Kodiak Cleaner deletes or replaces it), Settings (backups you make under Settings) and Startup History (the startup entries Kodiak Cleaner has seen, with copies of startup shortcuts so removed ones can be put back). They are only read on your PC.
- **The activity log**, in the Logs folder beside Backups, notes what Kodiak Cleaner did (cleanings, registry fixes, backups, startup and program changes, errors) with counts, sizes and item names, never the contents of your files. One file is kept per month, for a year. You can turn it off under Settings, Backups, Keep an Activity Log. It is never sent anywhere, unless you tick it into a Log Report and press Send.
- **Error reports**, in Logs\Errors, keep each error inside Kodiak Cleaner or one of its tools (and any crash Windows logged for Kodiak Cleaner itself): when, which tool, the error and where in Kodiak Cleaner's code, and the last few pages and tools you opened. Your user folder, user name, PC name, other file and folder names, email addresses and network addresses are removed before it's saved. The newest 100 are kept, for 90 days. They are never sent anywhere unless you send an Error Report yourself; Copy Error Report and Save as ZIP only put it on your clipboard or Desktop.
- **Usage counts**, in KodiakCleaner.ini under [Usage], count how many times you open each page, run each tool, clean and start Kodiak Cleaner, and since when. They're only ever sent inside a Usage Report you choose to send, and Clear Usage Counts in that window resets them.
- **Step times**, in Logs\Step Times.csv, keep how long each step of each tool took on this PC (the step's name, the drive it worked on such as "C: SSD 500 GB", the date and the seconds), so tools can show your own average and compare each run with it. The newest 5000 are kept. It is never sent anywhere. You can open it under Settings, Tools, Time Guide.
- **Paused tasks**, in Paused Tasks.json in the Kodiak Cleaner folder, are written only when you close Kodiak Cleaner with Pause and Resume Later: which tool, the task, how far it got, and what it needs to carry on (the folders or drive it was scanning, and for Hash Checker the files and the hashes already worked out). It is removed once the tasks are resumed or forgotten, and forgotten after 7 days unless you change that under Settings, General, Running Tasks. It is never sent anywhere.
- **Your supporter code**, if you enter one, is saved in KodiakCleaner.ini and checked on your computer only.
- **Tools** such as Disk Analyzer, Large Files, Empty Folders, Browser Extensions, Scheduled Tasks and System Information read your computer to show you what they find. Results are shown on screen only; they aren't saved or sent anywhere, except for the few tools listed under What Tools Keep below.

Kodiak Cleaner stores nothing in AppData, unless Windows Security blocks the Documents folder, in which case backups, logs and reports go to AppData\Local\Kodiak Cleaner instead. A few optional features you turn on add small entries to Windows, and turning them off again removes them:

- **Clean When Windows Starts** adds a startup entry for your Windows account.
- **Jump List Tasks** are kept by Windows itself.
- **Open Kodiak Cleaner from the Recycle Bin Menu** adds a menu item to the Recycle Bin.
- **Scheduled cleanings** you set up under Cleaner, Schedule are added to Windows Task Scheduler.
- **Skip the User Account Control Prompt** adds a scheduled task that starts Kodiak Cleaner with administrator rights.
- **Update History's Check Once a Day** adds a scheduled task for your Windows account that checks for program changes, with no window.
- **Scheduled Update Check**, only if you turn it on under Settings, Updates, adds a scheduled task for your Windows account that starts Kodiak Cleaner with no window to check for a new version.
- **Start Kodiak Cleaner When Windows Starts** adds a startup entry for your Windows account.

Uninstalling Kodiak Cleaner removes the program, its settings file and everything the optional features above added to Windows, and asks whether to delete your backups, logs and reports too (keep them if you might still want to undo a registry fix). The portable version leaves no trace outside its own folder apart from the optional features above; turn those off, then delete the folder.

## What Tools Keep

- **System Information**: Copy to Clipboard copies its list, which includes your computer's name, only when you click it, and only to your own clipboard. Export Report saves a report (which includes serial numbers and network addresses) only when you click it, as a file in the Reports folder on your PC. It is never sent anywhere.
- **Integrity Check** saves Windows' own messages from each check and repair as a text file in the Reports folder, and nowhere else.
- **Tool reports**: Network Repair, Crash and Wake History, Troubleshooter, Check My PC, Defrag and TRIM, Driver Backup, Driver Cleaner, Deleted File Recovery, Program Updates and Move to a New PC save a short text report of each check, repair or change you start (what the page showed: names, counts, results and Windows' answers) in the Reports folder, one folder per tool. Deleted File Recovery lists only the files you chose to recover, and Move to a New PC never writes a password or the product key into its report. Reports are deleted after the days chosen in Keep Reports and Logs For and are never sent anywhere.
- **Boot Timer** saves the times from your last timed restart, and how much processor and disk time each startup program used, in the Reports folder, and nowhere else.
- **Cleaning Reports**: every cleaning leaves a short record (when it ran, where it started, each item's name, size and file count, never file names) in the Reports folder's Cleaning Reports folder. Records, detailed reports and run logs are deleted after the days chosen in Keep Reports and Logs For (90 at most) and are never sent anywhere.
- **Resource Watch**, only when you turn it on, notes every 5 seconds which programs are running and how much processor, memory, disk and GPU each uses, while Kodiak Cleaner is open or in the system tray. It keeps that history (program names and paths, numbers and times, never what the programs do or contain) in the Resource Watch folder beside Backups, for 30 days unless you choose otherwise, and Clear History deletes it. It checks programs' signatures with Windows' own offline check. It is never sent anywhere.
- **Update History** notes the name, publisher and version of each installed program and Store app, reads Windows' own records of installs, updates and removals (Windows Installer's entries in the Application log and Windows Update's history), and keeps what it finds, with dates and times, in the Update History folder beside Backups until you clear it. It checks when Kodiak Cleaner starts and every hour while it's open (you can turn this off), and once a day only if you turn on Check Once a Day. It is never sent anywhere.
- **First Run Check**: the first time a new version starts, Kodiak Cleaner tries the reading parts of its newer tools once and saves the results (each check's name, Passed or Failed, counts such as how many drivers or adapters it found, and drive speeds; never your files) in Reports\First Run Check. It changes nothing (one 8 MB test file in your Temp folder is written and deleted), uses no internet, runs only while Keep an Activity Log is on and is never sent anywhere.
- **Drive Health** keeps each check of each drive (model, serial number, firmware, health values, error counts and the sector numbers of any bad blocks, never your files) in a protected log in Kodiak Cleaner's folder in ProgramData (the portable version keeps it beside KodiakCleaner.exe), so a drive's history survives reinstalls; uninstalling asks whether to keep or delete it. Its scheduled scans, only if you turn them on, run at the times you choose and do the same, without a window. Its reports go in the Reports folder. It is never sent anywhere.
- **Task Manager** shows running processes, their network connections and which programs have a file open, on screen only. It saves only the priority and processor cores you choose to remember for a program (its path, in KodiakCleaner.ini). Network addresses are never looked up online, and Search Online opens a web search for a process's name in your browser only when you click it.

## When Kodiak Cleaner Goes Online

Only when you ask it to, or when you turn on a feature that does, for the things below. Checking for updates happens only:

- When you click Check for Updates on the About page or Check Now under Settings, Updates, or
- On the schedule you pick under Settings, Updates (each time Kodiak Cleaner starts, or every hour up to once a month), if you turn on Keep Kodiak Cleaner Updated Automatically (off by default). With it on, a new version is downloaded in the background and installed when you close Kodiak Cleaner, which then opens again.
- At the times you pick (every day up to every 30 days), if you turn on Scheduled Update Check under Settings, Updates (off by default). A Windows task starts Kodiak Cleaner with no window, it checks, and it closes again. With Install Updates the Scheduled Check Finds also on, a new version is downloaded and installed then; Windows asks for your permission first.

The check reads one small update file from Kodiak Cleaner's own website (www.kodiakcleaner.app/updates), which names the newest version and the SHA-256 checksums of its installer and portable ZIP. When it finds a new version, it also reads the website's changelog file from the same place (www.kodiakcleaner.app/updates/changelog.json), so it can show you what changed in every version since yours before you update. When an update is downloaded, it comes from the same website; Kodiak Cleaner saves the installer in your Windows temporary folder and checks it against that checksum, and an installer that doesn't match is deleted, not run. Nothing about you or your PC is sent with either request. Like any website, the site's host, Cloudflare, can see your IP address and that the request came from Kodiak Cleaner; Cloudflare's own privacy policy covers what it does with that. The portable version, with the same switch on, downloads the new portable ZIP from the same website instead, saves it in your Windows temporary folder, checks it against its own SHA-256 checksum (deleting one that doesn't match), and when you close Kodiak Cleaner puts the new files in place of its own in its folder; your settings, backups, logs and reports there are kept. The Microsoft Store version never checks the website: the Store updates it, and Microsoft's own privacy statement covers the Store.

Buttons such as Support on Ko-fi, Star on GitHub, Website and Project Page open the website in your browser. Those websites have their own privacy policies.

Archives and Discs' Flash from a Link (USB Writer) downloads a disc or drive image only when you paste its web address and click Download, from that address and nowhere else, into a file you pick. Only https links are accepted. Kodiak Cleaner sends no cookies and nothing about you or your PC; the site you download from sees your IP address, as with any download, and its own privacy policy covers that.

Download Linux (USB Writer) contacts a Linux project's own download server only when you pick that system from the list: it reads the server's folder listing and checksum list to find the newest release, then downloads the ISO into a file you pick and checks it against the SHA-256 the project publishes (a file that doesn't match is deleted). Only https is used. Kodiak Cleaner sends no cookies and nothing about you or your PC; the project's server sees your IP address, as with any download.

Integrity Check's Repair for the Windows Component Store asks Windows to repair itself, and Windows may download clean copies of its own files from Windows Update to do it, as it does for its own updates. Kodiak Cleaner sends nothing.

Network Repair's Test the Network, and Repair the Network before and after it repairs, checks the connection only when you click one of them: it pings your router, your DNS server and two public addresses (Cloudflare's 1.1.1.1 and Google's 8.8.8.8), and looks up the name www.msftconnecttest.com, which Windows itself uses to check for the internet. A ping carries no data about you or your PC; those servers see your IP address, as with any connection. The results stay on screen, and only which checks passed goes in the activity log.

Program Updates asks Windows Package Manager (winget, part of Windows) which of your programs have newer versions, only after you click Turn On and Check on that page (off until then), and again only when you click Check Again. winget compares your installed programs with Microsoft's online package list; when you click Update or Update All, it downloads each new version from its publisher and installs it. Kodiak Cleaner sends nothing itself; Microsoft's privacy statement covers winget and its package list.

## Feedback

Send Feedback, Report a Problem, Request a Feature and Security open the Contact Us form on www.kodiakcleaner.app in your browser, with the topic picked and your Kodiak Cleaner version in the link. Nothing is sent until you fill in the form and press Send Message there; the website's own privacy policy covers what happens to a message. Copy Details copies a few facts (Kodiak Cleaner version, Windows version, plan, install type and theme) you can paste into a bug report. Report a Problem copies the same facts plus up to 15 error lines from the last 14 days of the activity log, with your user folder, user name and PC name replaced, so you can paste them into the form. None of these ever include file contents or anything you cleaned.

## Usage Reports and Log Reports

These are the only things Kodiak Cleaner itself ever sends, and only when you ask. Send Usage Report and Send Log Report (Settings, Contact and Feedback, and the pop-up shown after an error) open a window that shows every word of the report. Nothing leaves your PC until you press Send there, and nothing is ever sent automatically or on a schedule.

- **A Usage Report** holds your Kodiak Cleaner version, Windows version, plan, install type and theme, a few settings (such as text size, which page it opens to and how updates are checked), how many times you've started Kodiak Cleaner, opened each page, run each tool and cleaned, and since when it has counted. It never holds file or folder names, your user name, your PC's name or anything you cleaned.
- **A Log Report** holds the same facts plus the error lines from the last 14 days of the activity log. Under Advanced you can also tick this month's whole activity log or the newest run log. Before they're shown, your user folder, user name and PC name are replaced; the lines can still name other folders and items that were cleaned, which is why you see them all before sending.
- **An Error Report** holds only the errors you chose from Error Reports (or the one the pop-up names), as described above, with the same facts about your copy.
- You can add a note and, if you'd like a reply, an email address.

A report goes over HTTPS to www.kodiakcleaner.app, which emails it to Ted Tabaka (through Resend, the email service the Contact Us form uses) and keeps nothing itself. Ted keeps reports only as long as he needs them to improve Kodiak Cleaner and never shares or sells them. To have a report deleted, ask through the Contact Us form.

## Your Rights

Your information is never sold or shared. The only things kept are the reports and messages you choose to send, in Ted's email, for as long as they're needed. To get a copy of a report or message you sent, or to have it deleted, use the Contact Us form and say what you'd like. Ted answers within 30 days, or within 90 days if a request takes longer to handle, and lets you know if it will. Reports and messages pass through services in the USA (Cloudflare, which hosts the website, and Resend, which delivers the email).

## Children

Kodiak Cleaner and its website aren't meant for children under 13 and don't knowingly collect their information. If a child sent a report or message, ask through the Contact Us form and it will be deleted.

## Changes

If Kodiak Cleaner ever changes what it does with information, this policy will be updated before that version is released, and the effective date above will change.

## Contact

Use the Contact Us form at https://www.kodiakcleaner.app/contact/
