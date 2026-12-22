# Kodiak Cleaner for Linux Privacy Policy

**Effective date:** December 20, 2026

Kodiak Cleaner for Linux is made by Ted Tabaka, an independent developer. This policy explains exactly what it does with your information. The short version: nothing leaves your computer unless you choose to send a report, after reading every word of it.

## What Stays on Your Computer

- Your settings are saved in `~/.config/kodiak-cleaner/settings.ini`.
- Triggers History, Programs History, settings backups and their backup copies are saved in `~/.local/share/kodiak-cleaner/Backups`.
- The activity log is saved in `~/.local/share/kodiak-cleaner/Logs`, one plain-text file per month, keeping the last 12 months. It notes what Kodiak Cleaner did (such as "Cleaned 3 items, 40 MB freed"), never the names of your files. You can turn it off under Settings > Application. Cleanings without a window (Clean Now, scheduled cleanings, Clean When You Sign In) also write a run log of each item cleaned to `Logs/Runs` (the newest 100 are kept; turned off with the activity log) and a short status file to `Logs/Status` while they run, which `--status` reads and which is removed when they end.
- Error reports, in `~/.local/share/kodiak-cleaner/Logs/Errors`, keep each error inside Kodiak Cleaner or one of its tools (and a crash of Kodiak Cleaner itself): when, which tool, the error and where in Kodiak Cleaner's code, and the last few pages and tools you opened. Your home folder, user name, computer name, other file and folder names, email addresses and network addresses are removed before it's saved. The newest 100 are kept, for 90 days. They are never sent anywhere unless you send an Error Report yourself; Copy Error Report and Save as ZIP only put it on your clipboard or Desktop.
- Each cleaning's total and the amount each item freed are saved in `~/.local/share/kodiak-cleaner/Cleaning Records` (the newest 200) to compare cleanings with the usual amount. When Big Cleaning Safeguard backs up a big cleaning first, its files go in one ZIP in `Backups/Big Cleanings`, readable only by you, and are deleted after 7 days.
- Step times: how long each tool's jobs took (the job's name, the date and the seconds, never your files) are kept in `~/.local/share/kodiak-cleaner/Logs/Step Times.csv` so the Time Guide can show your averages. The newest 5000 stay. Delete the file to clear them.
- Paused tasks: written only when you close Kodiak Cleaner with Pause and Resume Later, in `~/.local/share/kodiak-cleaner/Paused Tasks.json`: which tool, the task, how far it got and what it needs to carry on (the folder or drive it was scanning, and for Hash Checker the files and hashes already worked out). Removed once resumed or forgotten, and forgotten after 7 days unless you change that in Settings > General > Running Tasks.
- Drive Health keeps a permanent log of each drive's checks (model, serial number, health values and results, never your files) in `~/.local/share/kodiak-cleaner/Drive Health Logs`, one folder per drive, and reports you save in `Reports/Drive Health`. Each entry is chained to the one before so changes can be noticed. Delete the folder to remove them.
- Tool reports: Network Repair, Crash and Wake History, Check My PC, Defrag and TRIM, Program Updates and Move to a New PC save a short text report of each check, repair or change you start (what the page showed: names, counts and results) in `~/.local/share/kodiak-cleaner/Reports`, one folder per tool, deleted after 90 days. Move to a New PC never writes a password into its report. They are never sent anywhere.
- Guard My Choices remembers, in `Backups/Guards/guards.json`, which privacy switches you turned on, the last hosts file Kodiak Cleaner saw or saved, and the names of your browser extensions and the home page, start pages and search engine each browser uses, so it can notice a change. Kodiak Lock keeps only a salted hash of your PIN or password in the settings file, never the PIN itself.
- Hosts File keeps a copy of /etc/hosts in `Backups/Hosts File` before each change (the newest 20) so it can be put back.
- Mass Rename keeps the list of its last rename (old and new names) in `Backups/Mass Rename` so Undo Last Rename can put the names back.
- Resource Watch, when you turn it on, saves how much processor time and memory each program used, one row per program per hour, in `~/.local/share/kodiak-cleaner/Resource Watch`, kept for the days you choose (7 to 90). Clear History deletes it.
- First Run Check: the first time a new version starts, Kodiak Cleaner tries the reading parts of its newer tools once and saves the results (each check's name, Passed or Failed, counts and drive speeds; never your files) in `Reports/First Run Check`. It changes nothing (one 8 MB test file in the temporary folder is written and deleted), uses no internet, runs only while Keep an Activity Log is on and is never sent anywhere.
- Scheduled cleanings are saved in `~/.config/kodiak-cleaner/schedules.json` and run through your own systemd user timers in `~/.config/systemd/user`.
- The Cleaner's history (when each item was last cleaned and how much it freed) is saved with your settings.
- What the Cleaner and Triggers pages find is shown to you and never saved anywhere else.

## What Is Never Collected

Kodiak Cleaner for Linux has no telemetry, analytics, automatic crash reporting, ads or accounts. It never sends anything about you, your computer or what it finds on its own.

## Going Online

Kodiak Cleaner for Linux only goes online when you ask. Check for Updates (About, and Settings > Updates) reads one small file, https://www.kodiakcleaner.app/updates/linux.json, with the newest version and its download links; with Check for Updates Automatically turned on (off at first) it reads that file once a day when Kodiak Cleaner starts. Install Update downloads the new version from kodiakcleaner.app and checks it against its SHA-256 and Ted's signature. Nothing about you or your computer is sent, beyond what any web request carries (your IP address and "Kodiak Cleaner for Linux" as the program name). When you click a link (such as Website, Source Code, Ko-fi or Star on GitHub), it opens in your own browser. Contact and Feedback opens the contact form on the Kodiak Cleaner website in your own browser, with the topic and version filled in; nothing is sent until you press Send there. Report a Problem also copies a short report to your clipboard for you to paste: your version, system and up to 15 error lines from the last 14 days of the activity log, with your home folder, user name and computer name replaced.

Send Usage Report, Send Log Report and Send Error Report (Contact and Feedback, About > Report a Problem and the pop-up shown after an error) are the only things Kodiak Cleaner itself ever sends about your computer, and only when you ask. Each opens a window that shows every word of the report; nothing leaves your computer until you press Send there, and nothing is ever sent automatically or on a schedule. A Usage Report holds your version, system, plan and look, a few settings (such as Favorites, hidden tools and which page it opens to), how many times you've started Kodiak Cleaner, opened each page and run each tool, and since when. These counts are kept in settings.ini under [Usage]; Clear Usage Counts in that window resets them. A Log Report holds the same facts plus the error lines from the last 14 days of the activity log; under Advanced you can also tick this month's whole activity log or the newest run log. Your home folder, user name and computer name are replaced first, but log lines can still name items that were cleaned, which is why you see them all before sending. An Error Report holds only the errors you chose from Error Reports (or the one the pop-up names), as described above, with the same facts about your copy. You can add a note and, if you'd like a reply, an email address. A report goes over https to www.kodiakcleaner.app, which emails it to Ted Tabaka (through Resend, the email service the contact form uses) and keeps nothing itself. Ted keeps reports only as long as he needs them to improve Kodiak Cleaner and never shares or sells them. To have one deleted, ask through the contact form.

Network Repair's Test the Network, and Repair the Network before and after it repairs, checks the connection only when you click one of them: it pings your router, your DNS server and two public addresses (Cloudflare's 1.1.1.1 and Google's 8.8.8.8), and looks up the name nmcheck.gnome.org, which NetworkManager itself uses to check for the internet. A ping carries no data about you or your computer; those servers see your IP address, as with any connection. The results stay on screen, and only which checks passed goes in the activity log.

Program Updates is off until you turn it on. When it's on and you check, your package manager, Flatpak and Snap look up the newest versions in their own online repositories, exactly as when you update them yourself; Kodiak Cleaner itself sends nothing.

## Administrator Rights

Some cleaning items and system triggers need administrator rights, and Drive Wiper does to erase a drive. Kodiak Cleaner asks through your desktop's own password prompt (polkit) each time and never sees or keeps your password.

## Supporter Codes

Supporter codes are checked on your computer against a key built into Kodiak Cleaner. The code is saved in your settings file and never sent anywhere.

## Your Rights

Your information is never sold or shared. The only things kept are the reports and messages you choose to send, in Ted's email, for as long as they're needed. To get a copy of a report or message you sent, or to have it deleted, use the contact form and say what you'd like. Ted answers within 30 days, or within 90 days if a request takes longer to handle, and lets you know if it will. Reports and messages pass through services in the USA (Cloudflare, which hosts the website, and Resend, which delivers the email).

## Children

Kodiak Cleaner and its website aren't meant for children under 13 and don't knowingly collect their information. If a child sent a report or message, ask through the contact form and it will be deleted.

## Changes to This Policy

A new version of Kodiak Cleaner for Linux may update this policy. The effective date at the top shows when it last changed.

## Contact

Questions about privacy: use the contact form at https://www.kodiakcleaner.app/contact/
