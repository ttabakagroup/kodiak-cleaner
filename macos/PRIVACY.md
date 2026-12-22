# Kodiak Cleaner for Mac Privacy Policy

**Effective date:** December 20, 2026

Kodiak Cleaner for Mac is made by Ted Tabaka, an independent developer. This policy explains exactly what it does with your information. The short version: nothing leaves your Mac unless you choose to send a report, after reading every word of it.

## What Stays on Your Mac

- Your settings are saved in `~/Library/Application Support/Kodiak Cleaner/Settings.json`.
- Triggers History and its backup copies are saved in `~/Library/Application Support/Kodiak Cleaner/Backups`.
- Error reports, in `Logs/Errors`, keep each error inside Kodiak Cleaner or one of its tools (and a crash of Kodiak Cleaner itself): when, which tool, the error and where in Kodiak Cleaner's code, and the last few pages and tools you opened. Your home folder, user name, computer name, other file and folder names, email addresses and network addresses are removed before it's saved. The newest 100 are kept, for 90 days. They are never sent anywhere unless you send an Error Report yourself; Copy Error Report and Save as ZIP only put it on your clipboard or Desktop.
- Each cleaning's total and the amount each item freed are saved in `Cleaning Records` (the newest 200) to compare cleanings with the usual amount. When Big Cleaning Safeguard backs up a big cleaning first, its files go in one ZIP in `Backups/Big Cleanings`, readable only by you, and are deleted after 7 days.
- Step times: how long each tool's jobs took (the job's name, the date and the seconds, never your files) are kept in `Logs/Step Times.csv` so the Time Guide can show your averages. The newest 5000 stay. Delete the file to clear them.
- Paused tasks: written only when you quit Kodiak Cleaner with Pause and Resume Later, in `~/Library/Application Support/Kodiak Cleaner/Paused Tasks.json`: which tool, the task, how far it got and what it needs to carry on (the folder it was scanning, and for Hash Checker the files and hashes already worked out). Removed once resumed or forgotten, and forgotten after 7 days unless you change that in Settings > General > Running Tasks.
- Drive Health keeps a permanent log of each drive's checks (model, serial number, health values and results, never your files) in `Drive Health Logs`, one folder per drive, and reports you save in `Reports/Drive Health`. Each entry is chained to the one before so changes can be noticed. Delete the folder to remove them. Quick scans run from your own launch agent (`app.kodiakcleaner.drive-health`).
- Tool reports: Network Repair, Crash and Wake History, Check My Mac, Program Updates and Move to a New PC save a short text report of each check, repair or change you start (what the page showed: names, counts, results and macOS's answers) in `Reports`, one folder per tool. Move to a New PC never writes a Wi-Fi password into its report. Reports are deleted after 90 days and are never sent anywhere.
- Programs History, copies of /etc/hosts kept by Hosts File (the newest 20), Mass Rename's last rename (old and new names, for Undo Last Rename) and scheduled cleanings (`Schedules.json`, run by your own launch agents in `~/Library/LaunchAgents`) are saved there too.
- Guard My Choices remembers, in `Backups/Guards/guards.json`, which privacy switches you turned on, the last hosts file Kodiak Cleaner saw or saved, and the names of your browser extensions and the home page, start pages and search engine each browser uses, so it can notice a change. Kodiak Lock keeps only a salted hash of your PIN or password in Settings.json, never the PIN itself.
- First Run Check: the first time a new version starts, Kodiak Cleaner tries the reading parts of its newer tools once and saves the results (each check's name, Passed or Failed, counts and drive speeds; never your files) in `Reports/First Run Check`. It changes nothing (one 8 MB test file in the temporary folder is written and deleted), uses no internet and is never sent anywhere.
- Resource Watch, when you turn it on, saves how much processor time and memory each program used, one row per program per hour, in `~/Library/Application Support/Kodiak Cleaner/Resource Watch`, kept for the days you choose (7 to 90). Clear History deletes it.
- The Cleaner's history (when each item was last cleaned and how much it freed) is saved with your settings.
- How many times Kodiak Cleaner has started is saved with your settings, for the support reminder. It is never sent anywhere.
- Usage counts: how many times you've opened each page and run each tool, and on how many days you've used Kodiak Cleaner, in `Usage.json`. They never leave your Mac on their own; they're only sent in a usage report you read and send yourself.
- What the Cleaner and Triggers pages find is shown to you and never saved anywhere else.

## What Is Never Collected

Kodiak Cleaner for Mac has no telemetry, analytics, automatic crash reporting, ads or accounts. It never sends anything about you, your Mac or what it finds on its own.

## Usage Reports, Log Reports and Error Reports

Settings > Contact and Feedback > Send a Report Directly lets you send Ted a usage report or a log report, and Send Error Report (there, in About > Report a Problem and in the pop-up shown after an error) an error report, only if you want to. Each button first shows the whole report, every word that would be sent. A usage report holds your Kodiak Cleaner version, macOS version, a few settings (on or off, never paths or names) and the usage counts above. A log report holds your version, macOS and the errors from the activity log in the last 14 days, and under Advanced this month's whole activity log. Your home folder, user name and computer name are replaced first; your files, folders and anything that was found are never included. An error report holds only the errors you chose from Error Reports (or the one the pop-up names), as described above, with your version and macOS. You can add a note and, if you'd like a reply, your email address. Nothing is sent until you press Send. The report then goes over HTTPS to the Kodiak Cleaner website, which emails it to Ted and keeps nothing itself. To have a report you sent deleted, ask through the contact form.

## Going Online

Kodiak Cleaner for Mac only goes online when you ask. Check for Updates (About, and Settings > Updates) reads one small file, https://www.kodiakcleaner.app/updates/mac.json, with the newest version and its download links; with Check for Updates Automatically turned on (off at first) it reads that file once a day when Kodiak Cleaner starts. Download and Open downloads the new version from kodiakcleaner.app and checks it against its SHA-256. Nothing about you or your Mac is sent, beyond what any web request carries (your IP address and "Kodiak Cleaner for Mac" as the program name). A small activity log in ~/Library/Application Support/Kodiak Cleaner/Logs notes update checks and errors; it stays on this Mac unless you add it to a log report and press Send. Report a Problem copies your version, macOS and up to 15 error lines from the last 14 days of it (your home folder, user name and computer name replaced) for you to paste into the contact form. When you click a link (such as Website, Source Code, Ko-fi or Star on GitHub), it opens in your own browser. Contact and Feedback opens the contact form on the Kodiak Cleaner website in your own browser, with the topic and the Kodiak Cleaner version filled in; nothing is sent until you send it there.

Network Repair's Test the Network, and Repair the Network before and after it repairs, checks the connection only when you click one of them: it pings your router, your DNS server and two public addresses (Cloudflare's 1.1.1.1 and Google's 8.8.8.8), and looks up the name captive.apple.com, which macOS itself uses to check for the internet. A ping carries no data about you or your Mac; those servers see your IP address, as with any connection. The results stay on screen, and only which checks passed goes in the activity log.

Program Updates is off until you turn it on. When it's on and you check, Homebrew, the App Store (through mas) and Software Update look up the newest versions online, exactly as when you update them yourself; Kodiak Cleaner itself sends nothing.

## Administrator Rights

Cleaning never needs administrator rights. Turning a launch daemon off or on does, and Drive Wiper may when macOS needs it to erase a drive: Kodiak Cleaner asks through macOS's own password prompt each time and never sees or keeps your password.

## Full Disk Access

macOS keeps Safari, Mail and the Trash private. If you want Kodiak Cleaner to clean them, you can allow it under Full Disk Access in System Settings, Privacy & Security. Kodiak Cleaner only uses that access to clean the items you tick, and you can take it away there at any time.

## Supporter Codes

Supporter codes are checked on your Mac against a key built into Kodiak Cleaner. The code is saved in your settings file and never sent anywhere.

## Your Rights

Your information is never sold or shared. The only things kept are the reports and messages you choose to send, in Ted's email, for as long as they're needed. To get a copy of a report or message you sent, or to have it deleted, use the contact form and say what you'd like. Ted answers within 30 days, or within 90 days if a request takes longer to handle, and lets you know if it will. Reports and messages pass through services in the USA (Cloudflare, which hosts the website, and Resend, which delivers the email).

## Children

Kodiak Cleaner and its website aren't meant for children under 13 and don't knowingly collect their information. If a child sent a report or message, ask through the contact form and it will be deleted.

## Changes to This Policy

A new version of Kodiak Cleaner for Mac may update this policy. The effective date at the top shows when it last changed.

## Contact

Questions about privacy: use the contact form at https://www.kodiakcleaner.app/contact/
