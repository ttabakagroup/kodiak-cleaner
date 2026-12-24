import KodiakCore
import SwiftUI

/// Getting Started's feature list: kept A to Z and current.
let features: [(String, String)] = [
    ("Advanced Cleaning", "The whole cache folder, Xcode archives and device support files, each with a caution."),
    ("Apps and Updates", "Programs with a newer version from Homebrew, the App Store and Software Update, with Update All in one click."),
    ("Archives and Discs", "Open a ZIP, TAR, 7Z, RAR or ISO, add, rename or delete files inside, extract them, or save it as another format."),
    ("Boot Timer", "How long this Mac took to reach the login window and the desktop, recent starts, and what started with it."),
    ("Browser Cleaning", "Cache, cookies, history and sessions for Arc, Brave, Chrome, Chromium, Edge, Firefox, Floorp, Helium, "
        + "LibreWolf, Opera, Safari, Vivaldi and Zen."),
    ("Browser Extensions", "Every extension in each browser, with its version and whether it's on."),
    ("Check My Mac", "Free space, the last cleaning, startup programs, the Trash, restarts and battery health at a glance."),
    ("Clean Everything", "Every item on this Mac in one list, with the recommended ones ticked and the reason for each one left out."),
    ("Cleaning Reports", "Every cleaning, from the Cleaner page, schedules or the command line, with what it removed and what changed."),
    ("Crash and Wake History", "Kernel panics, sudden shutdowns and app crashes with what to try, and what woke the Mac or keeps it awake."),
    ("Developer Caches", "Homebrew, npm, pip, Yarn, Go, CocoaPods and Xcode Derived Data."),
    ("Disk Analyzer", "See which folders and files take up the space, and look inside any folder."),
    ("Drive Health", "Whether each drive is healthy, in plain words, with a permanent log, bad blocks and a failure forecast."),
    ("Drive Wiper", "Overwrite a drive's free space, or securely erase whole external drives with three checks first, then "
        + "format them or leave them uninitialized."),
    ("Duplicate Finder", "Files with exactly the same contents, with one copy of each always kept."),
    ("Empty Folders", "Folders with nothing in them, never your own folders, your Library or system folders."),
    ("File Shredder", "Write over files and delete them so they can't be brought back, also from Finder's right-click menu."),
    ("Find a Tool", "Press Command-K and type a few letters or what you want to do. Hide tools you don't use."),
    ("Fonts", "Every font on this Mac shown in its own letters; fonts you added can go to the Trash."),
    ("Hash Checker", "MD5, SHA-1, SHA-256, SHA-384 and SHA-512 of any file, checked against a pasted or downloaded list."),
    ("Hosts File", "Block sites or send names elsewhere in /etc/hosts, with a copy kept before each change."),
    ("Integrity Check", "macOS's protection, the startup disk and every app's signature checked, read-only."),
    ("Large Files", "The biggest files in a folder, largest first."),
    ("Low Space Alert", "A notification when a drive is almost full."),
    ("Mass Rename", "Rename many files at once by a pattern, with every new name shown first and Undo Last Rename."),
    ("Move to a New PC", "Your Wi-Fi network names and the list of your apps in one ZIP, to open on your new computer."),
    ("Network Repair", "One click clears the DNS cache, gets a new address and restarts Wi-Fi when the internet stops working."),
    ("Privacy Switches", "macOS's own privacy choices in one list: personalized ads, Siri recordings, recent documents and more, with Make Everything Private."),
    ("Private by Design", "No telemetry, no ads, no upsells. Nothing leaves this Mac."),
    ("Programs", "Uninstall apps to the Trash, then clear the files they left in your Library. History puts an app back."),
    ("Resource Watch", "Which programs used the most processor time and memory over the last hour, day, week or month."),
    ("Right-Click Menu Cleanup", "Finder's right-click extensions and Quick Actions in one list. Turn off the ones you never use; nothing is deleted."),
    ("Scheduled Cleaning", "Clean on chosen days at a set time, or each time you sign in."),
    ("Startup", "The apps that start when you log in, as on Windows: turn them off or on, remove your own, and bring them back from History."),
    ("System Information", "This Mac's model, processor, memory, drives and battery health."),
    ("System Junk", "Crash reports, logs, temporary files, Quick Look thumbnails, saved window state and the Trash."),
    ("Running Programs", "The programs running now with their processor and memory use. End or slow down your own."),
    ("Triggers", "Every launch agent, launch daemon, cron job and shell startup file in one list, with notes on anything "
        + "worth a look."),
    ("Triggers History", "Every change is backed up first and can be restored."),
    ("Troubleshooter", "Turning off by itself, won't sleep, dropping off the network or crashing? One click reads macOS's logs and says whether it's sleep and power, the network, the graphics or the hardware, and whether the Mac really goes to sleep by itself."),
    ("Undo Center", "Every way to put back what Kodiak Cleaner changed, in one place."),
    ("Update History", "Every macOS update, App Store app and installer package, newest first."),
    ("USB Writer", "Put an ISO or disk image on a USB drive or memory card so a computer can start from it."),
    ("Virtual Drives", "Open a disk image as a drive, read-only, and eject it again."),
]

struct HomeView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        PageScroll {
            HStack(spacing: 18) {
                LogoView(size: 96)
                VStack(alignment: .leading, spacing: 6) {
                    Wordmark(size: 34, withEdition: true)
                    Text(AppInfo.slogan).font(theme.body(15)).foregroundStyle(theme.muted)
                }
            }
            if AppInfo.channel != "stable" {
                WarnBox(text: "\(AppInfo.name) is beta software: use it at your own risk. Analyze before you clean and keep your own backups of anything important.")
            }
            Card(title: "Start Here", subtitle: "Two pages do the work. Both show you everything before they change anything.") {
                HStack(spacing: 12) {
                    Button("Open the Cleaner") { model.page = .cleaner }.kcButton(.primary)
                    Button("Look at Triggers") { model.page = .triggers }.kcButton(.secondary)
                    Button("About") { model.page = .about }.kcButton(.secondary)
                }
            }
            if !model.hasFullDiskAccess {
                Card(title: "Full Disk Access", subtitle: "macOS keeps Safari, Mail and the Trash private until you allow Kodiak Cleaner in. Everything else works without it.") {
                    Button("Open Privacy Settings") { openLink(AppModel.fullDiskAccessURL) }.kcButton(.secondary)
                }
            }
            Card(title: "Features") {
                LazyVGrid(columns: [GridItem(.flexible(), spacing: 18, alignment: .topLeading),
                                    GridItem(.flexible(), spacing: 18, alignment: .topLeading)], alignment: .leading, spacing: 12) {
                    ForEach(features, id: \.0) { name, text in
                        VStack(alignment: .leading, spacing: 2) {
                            Text(name).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                            Caption(text)
                        }
                    }
                }
            }
        }
    }
}

/// About > Report a Problem (Ted, 2026-12-20, as Windows 0.9.78: "a send-error reporter or feedback option in the About section, just
/// below Check for Updates"). Send Error Report opens the same preview as everywhere else; nothing goes until Send there.
struct ReportProblemCard: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var status = ""

    private var countText: String {
        let n = ErrorLog.loadAll().count
        return n == 0 ? "No errors recorded. If something goes wrong inside \(AppInfo.name) or one of its tools, you can send Ted a report from here."
            : n == 1 ? "One error recorded on this Mac, ready to send." : "\(n) errors recorded on this Mac, ready to send."
    }

    var body: some View {
        Card(title: "Report a Problem") {
            Text(countText).font(theme.body(13)).foregroundStyle(theme.text)
            Caption("Send Error Report shows every word first and sends it to Ted only when you press Send. It never includes your files, folder names, user name or Mac name.")
            HStack(spacing: 12) {
                Button("Send Error Report") {
                    let records = ErrorLog.loadAll()
                    if records.isEmpty { status = "No errors recorded, so there's no error report to send. Use Send Feedback to tell Ted what happened."; return }
                    status = ""
                    model.sheet = .errorReport(text: ErrorLog.reportText(records), summary: ErrorReports.summary(records))
                }
                    .kcButton(.secondary)
                    .help("Shows a report of every recorded error, then sends it to Ted when you press Send.")
                Button("Save as ZIP") {
                    let records = ErrorLog.loadAll()
                    status = records.isEmpty ? "No errors recorded, so there's nothing to save." : ErrorReports.saveZip(records)
                }
                    .kcButton(.secondary)
                    .help("Saves a report of every recorded error as a ZIP on your Desktop and shows it.")
                Button("Send Feedback") {
                    openLink(Feedback.link(kind: "feedback"))
                    status = "The Contact Us form opened in your browser."
                }
                    .kcButton(.secondary)
                    .help("Opens the Contact Us form on the website in your browser.")
            }
            if !status.isEmpty { Caption(status) }
        }
    }
}

struct AboutView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    static let credits: [(String, String, String, String)] = [
        // (name, what it does here, license, address)
        ("Fredoka", "The font for all text, Regular and SemiBold, built into Kodiak Cleaner with its license", "SIL Open Font License 1.1",
         "https://github.com/hafontia/Fredoka-One"),
        ("SF Symbols", "Icons, from macOS itself (not bundled)", "Apple's license for macOS", "https://developer.apple.com/sf-symbols/"),
        ("Swift and SwiftUI", "The language and interface, from Apple (not bundled)", "Apache 2.0 (Swift) and Apple's license for macOS",
         "https://www.swift.org"),
    ]

    var body: some View {
        PageScroll {
            HStack(spacing: 18) {
                LogoView(size: 88)
                VStack(alignment: .leading, spacing: 6) {
                    Text(AppInfo.name).font(theme.display(30)).foregroundStyle(theme.text)
                    HStack(spacing: 8) {
                        Chip(text: AppInfo.versionName)
                        Chip(text: AppInfo.copyLabel())
                        if model.plan.isSupporter && model.settings.showBadge { Chip(text: model.plan.badgeText, icon: "heart.fill") }
                    }
                    Text(AppInfo.slogan).font(theme.body(14)).foregroundStyle(theme.muted)
                    Caption("Made by \(AppInfo.developer), an independent developer.")
                    // Check for Updates under the version (as Windows' About).
                    HStack(spacing: 12) {
                        UpdateButtonView()   // follows every download and animates while it runs (Windows 0.9.61)
                        Caption(model.updateStatus.isEmpty ? "Checks kodiakcleaner.app for a newer version. Nothing else is sent." : model.updateStatus)
                    }
                }
            }
            ReportProblemCard()
            Card(title: "Your Plan") {
                HStack(spacing: 10) {
                    Text(model.plan.name).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    if model.plan.howUnlocked != "None" { Caption("Unlocked by: \(model.plan.howUnlocked)") }
                    Spacer()
                    Button("Supporter") { model.showSettings(.supporter) }.kcButton(.secondary)
                }
            }
            Card(title: "What's New") {
                if let release = Changelog.latest() {
                    Text(release.heading).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    MarkdownView(text: release.text)
                }
                Button("See All Changes") { model.sheet = .changelog }.kcButton(.secondary)
            }
            Card(title: "Privacy") {
                Text("Kodiak Cleaner works only on this Mac. It has no telemetry, no ads and no accounts, and it only goes online when you ask (Check for Updates, or once a day if you turn on Check for Updates Automatically). Links you click open in your own browser. Settings and history stay in your Library folder.")
                    .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
                Button("Privacy Policy") { model.showSettings(.privacy) }.kcButton(.secondary)
            }
            Card(title: "Credits and Licenses") {
                ForEach(AboutView.credits, id: \.0) { name, use, license, url in
                    VStack(alignment: .leading, spacing: 1) {
                        HStack(spacing: 6) {
                            Button(name) { openLink(URL(string: url)) }.kcButton(.link)
                            Text("·  \(license)").font(theme.body(13)).foregroundStyle(theme.text)
                        }
                        Caption(use)
                    }
                }
                Caption("\(AppInfo.name) is free and open source under the MIT License. Copyright © 2026 Ted Tabaka.")
            }
            Card(title: "Learn More") {
                HStack(spacing: 12) {
                    Button("Website") { openLink(AppInfo.homepageURL) }.kcButton(.secondary)
                    Button("Source Code") { openLink(AppInfo.projectURL) }.kcButton(.secondary)
                    Button("Downloads") { openLink(AppInfo.releasesURL) }.kcButton(.secondary)
                }
                HStack(spacing: 12) {
                    Button("Contact and Feedback") { model.showSettings(.feedback) }.kcButton(.secondary)
                    Button("Report a Problem") { model.notice = model.reportProblem() }.kcButton(.secondary)
                    Button("Request a Feature") { openLink(Feedback.link(kind: "idea")) }.kcButton(.secondary)
                    Button("Getting Started") { model.page = .home }.kcButton(.secondary)
                }
            }
        }
    }
}
