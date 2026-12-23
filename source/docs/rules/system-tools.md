# System Information, Resource Watch and Task Manager

Part of the project rules ([CLAUDE.md](../../CLAUDE.md)). Read before changing: System Information, Resource Watch, Task Manager.

- Resource Watch (Ted, 2026-11-27, Core `Tools/ResourceWatch`, `ResourceWatchViewModel`, key `resources`): per-program processor, memory,
  disk read/write and GPU history, flags and start alerts. Records ONLY while Kodiak Cleaner is open or in the tray (Ted's choice: no separate
  watcher process or service), off until turned on (`[Resource Watch] Enabled`). `ResourceWatcher` is the app's one sampler (5 s timer, only while
  recording or a page has `Subscribe`d; Task Manager-style pages must subscribe, never add a second NtQuerySystemInformation/PDH reader):
  `ProcessSampler` (one NtQuerySystemInformation call, no handles, no admin), `GpuSampler` (PDH GPU Engine/GPU Process Memory), `DriveCounters`
  (IOCTL_DISK_PERFORMANCE with zero access). Processes group by program path (`AppIds.For`). `UsageAccumulator` makes minute rows (kept 3 days) and
  hour rows (Keep History 7/14/30/90 days), `LimitTracker` writes limits gone over to flags yyyy-MM.csv, all in `Settings.Data.ResourceWatch`
  (only the watcher writes; the page reads). `ResourceFlags.Judge`: flagged after going over a limit in 2 different hours in 7 days; new (file created
  and first seen within 7 days, never Windows' own) or unsigned programs get half the limits and are flagged the first time; Trusted never flagged.
  Signatures: `FileSignature` (WinVerifyTrust with no revocation and cache-only retrieval, then Windows catalogs), never online. Alerts are tray
  balloons (`TrayIcon.Notify`), at most once an hour per program. End Program asks first. Start Kodiak Cleaner When Windows Starts (HKCU Run value
  named after the channel, `--startup`, Start in the System Tray or minimized; not counted as a launch) is off by default and removed on uninstall
  and Remove Windows Changes. Never name third-party monitoring tools.
  Is This Normal? (Ted, 2026-12-07, Core `ResourceTrends`, `UnusualUseWatch`, `UnusualUseWindow`): 30 s after start and hourly, the last day of
  hour rows (scaled to minutes run) is compared with the median of the 14 days before; listed at 3x usual (memory 2x) and over a floor (10% CPU,
  1 GB/hour writes, 10% GPU, 1 GB memory), a new program already over a floor, or one over its Resource Watch limit (half if new or unsigned) in 75% of hours over 3+ days. That's Normal
  stores the level (`[Resource Watch] Normal`), each program is asked once a day at most (`Asked`), Trusted never listed, `Unusual` turns it off.
  Hidden Activity (Ted, 2026-12-09, Core `HiddenActivity`, `HiddenActivityReader`, `HiddenActivityReport`, `ShortRuns`, `OwnUse`; App
  `HiddenActivityService`, `ResourceWatchViewModel.Hidden`): a third segment of Resource Watch. Checks 2 min after start and every 6 h (and Check Now),
  never a second sampler (`watcher.Last` or 2 subscribed samples). Each part is wrapped so one failure lands in Couldn't Read, never a crash.
  New services (event 7045, else program file created + service key written in the 30/60/90 days), on-and-off programs (`runs yyyy-MM.csv`,
  one row per program per hour, kept 90+ days; blinks from WMI process start trace only as admin), hidden PIDs (OpenProcess over every PID vs
  two process lists, rechecked), unseen CPU (`_unseen` = busy - DPC/interrupt - all processes), miners (names, command line signs, pool ports),
  AI tools (known names + ConsentStore screen capture/mic/camera in 7 days + Recall snapshots). Report `Reports\Resource Watch\yyyy-MM-dd
  Hidden Activity.html`, one a day, written .part then moved, HTML-encoded, no scripts. Findings use `WarningBanner` (not `DangerBanner`: nothing
  is deleted). Never name third-party security tools; send people to Windows Security. Own use (`OwnUseGuard`): CPU 2% over 10 min (after a 3 min
  start grace) -> 15 s snapshots; 500 MB -> trim hourly; 900 MB after a trim -> 30 s snapshots, GPU off; writes 64 MB/day -> minute rows paused.
  Minute rows batch every 5 min; programs.json saves LastSeen-only changes every 30 min. Tables pass the wheel to the page (`Inner_PreviewMouseWheel`).
- Task Manager (Ted, 2026-11-27, Core `Tools/TaskManager`, `TaskManagerViewModel`, `TaskManagerTools`, key `taskmanager`, glyph E7C4): its own
  tool. The five summary tiles are toggles (Ted, 2026-12-07, `UsageFocus`): one list sorted by that column, busiest first; Processor, Disk,
  Graphics and Network hide rows at zero, Memory keeps every row; clicking again shows all. It's its own
  tool fed by Resource Watch's sampler (`ResourceWatchService.Watcher.Subscribe`, only while the page is shown: `SetVisible`; never a second
  NtQuerySystemInformation/PDH reader, a test checks). Tree by `ProcessTree.Build` (a parent only if it started before the child, so reused
  numbers never adopt; siblings A to Z), rows updated with `ListSync` (no reset). Every action re-opens the process and checks its start time
  first (`ProcessControl.With`). Never end `ProcessControl.WindowsCritical` or a critical process, never end Kodiak Cleaner, never suspend
  `NeverSuspend` (dwm, LogonUI...), never set or remember Realtime. Remembered priority/cores are `[Task Manager] RuleN=path|priority|hexmask`,
  applied once per new process while Kodiak Cleaner is open (no service). Network: GetExtendedTcpTable/UdpTable, addresses only described
  (`ProcessNetwork.Describe`), never looked up; bytes per connection only as administrator (EStats). Locked Files uses Restart Manager
  (Ask to Close = RmShutdown without force); never close single handles inside another process (it corrupts their work). Ctrl+Shift+Esc
  (off by default, installed copy only, `CanReplaceTaskManager => Integration.IsInstalled`): the IFEO `Debugger` value on taskmgr.exe
  (`TaskManagerKey`), backed up to .reg first; another program's value is kept beside it in the same HKLM key (`TaskManagerKey.PreviousValueName`, never the ini: audit 2026-12-05) and put back, also on uninstall; removed by
  `--uninstall-system` and Remove Windows Changes; `IsTaskManagerArg` drops Windows' extra arguments before the archive-open check. The tray
  readout is a second NotifyIcon (`TaskManagerTray`), off by default. Never name the third-party process tools it resembles.
- System Information (Ted, 0.8.46) is in the bottom sidebar group (Settings, System Information, About), not Tools. Summary | Advanced segments;
  Advanced (`SystemDetails`, read in the background on first open) adds drive/memory/PC serials, per-adapter MAC, IP, gateway, DNS and DHCP,
  memory type/speed/slots, CPU cores/threads/cache, BIOS/UEFI/Secure Boot/TPM, GPU memory/driver, audio, a few Windows settings and temperatures
  where Windows shares them; groups A to Z. Local only (no public IP lookup). Left out on purpose: the product key, nearby Wi-Fi networks,
  per-core and SMART tables; CAS/cache latency needs a driver, so it isn't shown. Export Report saves Summary + Advanced to `Settings.Data.Reports`
  as Text, HTML (self-contained, current theme colors passed in as `ReportStyle`, no scripts) or CSV (formula cells made text), chosen in a
  dropdown remembered as `[System Information] ReportFormat` (default HTML).
  Loading (Ted, 0.8.51): nothing is read on the main thread. Summary reads the basics in the background and every drive at once,
  each given 5 s (`DriveWait`) before it's listed as not answering (a sleeping disk or lost network drive used to freeze the page);
  Advanced reports progress per part (`SystemDetails.Collect(progress, ct)`) and logs parts taking 5 s or more. The list area shows a
  progress panel with Cancel while reading and a plain "Reading Stopped" panel after Cancel; the page can be left and returned to.
- Network Repair and Crash and Wake History (Ted, 2026-12-15, 0.9.76): Core `Tools/NetworkRepair` (steps flush DNS, renew,
  reset Winsock/TCP-IP, clear proxy; Repair the Network runs the recommended ones) backs up the network keys as a .reg in
  Backups first or runs nothing. Core `Tools/CrashHistory` reads wevtutil XML (bugchecks with plain stop-code names, Kernel-Power
  41, app crashes, sleep/wake) and powercfg /requests, /devicequery wake_armed and /waketimers; right-click a device to stop it
  waking the PC. Linux 0.8.50 and Mac 0.8.43 have both pages (Mac can't stop one device waking it). `[Crash and Wake]` Days, Programs.
- Network Test (Ted, 2026-12-15: "do a full network test before running the network repair"): Core `Tools/NetworkTest` (checks adapter,
  address, router, dnsserver, names, internet, proxy; fake probes in tests). Repair the Network tests first, puts the verdict in the confirm
  pop-up ("Repair anyway?" when all passed; stops when no adapter is connected), and tests again after (`AfterRepair`). It pings the router,
  DNS server, 1.1.1.1 and 8.8.8.8 and looks up www.msftconnecttest.com (PRIVACY.md); same checks and words on Linux and Mac. `/network test`.
  The page has its own ScrollViewer (Ted: Advanced wasn't scrollable): PageHost sizes a page to the window, so any page whose content can grow
  past it (a StackPanel root) needs one, with tables passing the wheel to the page.
- Troubleshooter (Ted, 2026-12-23: "click a button and the tool runs diagnostics ... network-related, power-related, or even caused by a
  driver", "whether a computer is actually going to sleep"): Core `Tools/Troubleshooter` reads 7 wevtutil queries (RenderedXml, at most 10
  event numbers each, `Queries_stay_short_enough_for_windows`): System power/crash, display/WHEA/driver-install/service, network (Tcpip,
  NDIS, DHCP, DNS, Intel link), drive, Application crashes, NetworkProfile/Operational and WLAN-AutoConfig/Operational; plus powercfg /q
  (sleep and screen timers, last two hex values), /a (Modern Standby vs S3) and /requests (admin). Each entry becomes a `TroubleSign` in an
  area; `Analyze` scores Sleep (`SleepCheck`: crashed asleep > wakes within 5 min > sleeps by itself > timer Never > only when asked > never),
  Network (drops clustered within 60 s, not counted within 2 min before a sleep/shutdown or 3 min after a wake/start, or WLAN reason
  "going to sleep"/"Wi-Fi turned off"), Drivers (graphics resets, driver stop codes, graphics-module crashes, service crashes, the driver
  installed in the 3 days before the first one), Hardware (WHEA, drive errors, sudden stops), Windows Files and Programs (3+ crashes of one).
  Score 10+ is a likely cause; the chosen symptom sorts first and says so when its logs are clean. Each finding opens its tool
  (network, crashwake, drivers, drivehealth, integrity, programs) through `OpenTool` = MainViewModel.Navigate. `[Tool Choices]`
  troubleshoot.symptom/days/routine/watch (Watch from Now survives a restart). Read-only; Find the Cause saves a report, the read on
  opening doesn't. `/troubleshoot` exits 1 when a likely cause is found. Kernel-Power 42 Reason: 0 button/lid, 2 battery, 4 program/Start,
  6 hibernate after sleep, 7 idle (CrashHistory.SleepReason; it was wrong before 0.9.80).
  Power and Sleep (Ted 2026-12-23 21:50Z, the symptom shown for `TroubleSymptom.WontSleep`; the name stays for saved choices; /power
  or /sleep): sudden stops are Sleep and Power's, not Hardware's. `StopHow` sorts each: Kernel-Power 41 PowerButtonTimestamp != 0 =
  power button held, SleepInProgress != 0 or a sleep before it = while asleep, the last Kernel-Power 105 (AcOnline false) = on
  battery, else lost power. Events: Turned Off With the Power Button, Battery Ran Out, Hard Shutdown, Battery Ran Low (42 reason
  2), Doesn't Sleep by Itself (from the SleepAnswer). What Happened (red/yellow marks), Simple/Advanced and the big red centered
  Find the Cause are in TroubleshooterEvents.cs / TroubleshooterView.xaml.
