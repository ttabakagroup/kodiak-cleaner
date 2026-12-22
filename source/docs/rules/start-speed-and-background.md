# Start, Speed and Background Work

Part of the project rules ([CLAUDE.md](../../CLAUDE.md)). Read before changing: administrator rights, MSI install folder, launch count, Open As, Ready Tools, startup speed, early hand-off, loading screen task, single instance, background tasks, Time Guide, close prompt, self-guard.

- Administrator rights (Ted, 2026-10-23): running as a standard user, a page that needs administrator rights or runs faster with them shows
  the bar at the top with its own short lists (Needs Administrator Rights / Faster as Administrator, from `AdminNeeds.cs`, pages A to Z) and
  Restart as Administrator, which reopens on the same page (`--page=`); other pages show no bar. A step that can't run without the rights
  calls `Elevation.OfferRestart(why)` (Not Now | Restart as Administrator), never a plain Dialogs.Error that says to restart. `AdminNoticeTests`
  fails when a page checks `IsAdministrator`, says it needs administrator rights or offers the restart without an AdminNeeds entry.
  Width, lock and collapse are saved in the ini. Settings > Tools > Sidebar: Adjustable Sidebar Width and Show the Paperclip (0.8.12).
- The MSI installs every channel to `Program Files\Kodiak Cleaner` (Ted's choice) with one shared upgrade code, so
  channels replace each other rather than sitting side by side.
- Launch count (0.8.64): Donation.CountLaunch is called once in App startup; LaunchCounter.CountsAsStart skips self-reopened
  copies (--restarted, --updated). The donation pop-up shows after Getting Started/What's New, from start 1 (a test checks).
- Open As (Ted, 2026-12-01): `[General] OpenAs` (Window default, Minimized, Tray) for every start that isn't the sign-in entry
  (that one follows StartAs) or opening a page/file; `--tray`/`--silent`, `--minimized`, `--window` (Core `OpenSwitches`) beat both
  for one start and leave an already open copy alone. A tray start isn't counted as a launch. Start-up pop-ups (`ShowStartPopups`)
  wait until a minimized or tray start's window is opened.
- Ready Tools and Optimized Mode (Ted, 2026-12-10, Core `Util/ReadyTools`, App `ReadyToolsService`, Settings > Tools > Ready Tools): 4 s after the
  window is first shown, the likely tools (`ReadyTools.Predict`: Open To page, `[Layout] PageUses` fading counts, Favorites; 6) are got ready one at a
  time at ApplicationIdle: `PageHost.Prepare` lays the page out Hidden then collapses it, and `EnsureLoaded` runs inside `BackgroundTasks.Quietly`
  (quiet tasks: no corner card, Running Tasks, close warning or Step Times). Sidebar hover (180 ms) readies a tool first. `ReadyTools.LevelOf`:
  Resource Watch only builds its page (its list read starts a forever timer); Check My PC, Drive Health, Driver Cleaner and Update History read ahead
  only in Optimized Mode (full checks). A new tool whose EnsureLoaded starts a timer, writes, or runs a long check needs a LevelOf entry. Once a
  minute, built tool pages not open, not busy, not likely and unused for `[Performance] FreeAfterMinutes` (default 30, 0 = never) are `Drop`ped
  (view model kept; presenter Content nulled so views unsubscribe) and `IUnloadWhenIdle` pages (Startup, Programs, Services, Fonts) forget their
  lists when `CanUnload` (nothing ticked or running), then `IdleMemory.Trim`. Optimized Mode (`[Performance] OptimizedMode`, off) readies every
  shown tool and never lets go; `RefreshMinutes` re-reads IUnloadWhenIdle lists (not on battery). Tray starts read lists but build pages on first show.
- Startup speed (Ted, 0.8.33): only the Cleaner page loads at startup. Other pages read their lists on first visit through
  `ILoadOnFirstVisit.EnsureLoaded` (MainViewModel.OnNavigated); never call Refresh in a page view model's constructor. Grouped tables
  keep `VirtualizingPanel.IsVirtualizingWhenGrouping="True"`. Releases are UNCOMPRESSED single files (speed review, Ted 2026-12-11 chose "Yes, unpack them": under Wine ~17% faster start and ~18% less memory; exe ~140 MB, MSI and Portable ZIP still ~64 MB because the Windows build machine's WiX compresses the cabinet). Wine can't start an uncompressed single file (0x8007046C) and a Wine-built MSI's cabinet isn't compressed, so container screenshots and smoke tests publish with -p:EnableCompressionInSingleFile=true (or a folder publish); review MSIs built here are bigger than the release one. ReadyToRun was measured: +12 MB, no faster start; don't use it. While hidden in the tray for 30 s, `IdleMemory` lets Ready Tools go of every tool but Open To's page and the two most used (`ReadyTools.KeepWhileHidden`, `ReadyToolsService.LetGoWhileHidden`, nothing is got ready again until the window shows) and compacts .NET memory, skipped while a background task runs; it logs before/after, and a "Memory 30 s after start" line is logged at every start. NEVER call EmptyWorkingSet or SetProcessWorkingSetSize (0.9.56-0.9.66 did): forcing the whole working set out made the tray menu take ~10 s and the window up to a minute after idle (Ted, 2026-12-11; SlowTrayTests). A tray menu or window slower than 1 s writes a "Speed" log line (`SlowOpen`).
  First paint comes first (0.8.47, Ted's "not responding after an update" report): pop-ups (Beta notice, What's New, Getting Started)
  and the update check run on the main window's first ContentRendered; `Integration.SyncAll` runs at ApplicationIdle. Starts of 5 s
  or more are logged. The copy reopened after an update gets `--updated` and brings itself to the front (Topmost flip).
- Early hand-off (Ted, 2026-12-13: "several seconds to load up" from the Start menu while in the tray): `Program.Main` calls
  `EarlyHandOff.TryHandOff` before settings, WPF and Skip UAC/Always Admin; a plain start (Core `StartHandOff.IsPlainStart`: no args, open
  switches, --startup, --activate, --page=) goes straight to the open copy with `--launched=<tick>` so SlowOpen times it from the start.
  Skip UAC never runs the task while a copy is open. Anything else still starts App. `StartHandOffTests`.
- No-prompt task (Ted, 2026-12-14: "it asks for admin permissions when it starts up"): one task `<Id>\SkipUAC` (HighestAvailable, runs the
  exe with /elevated) serves Skip the User Account Control Prompt (every start) and Start as Administrator Without Asking (`[General]
  StartAsAdminAtSignIn`, sub-setting under Start Kodiak Cleaner When Windows Starts, with a WarnText warning; only the --startup start).
  `Integration.SyncNoPromptTask` keeps it while either uses it; installed (MSI) copy only; changing either needs administrator rights.
  The Run entry stays the start method. Task Scheduler can't pass arguments, so `TryLaunchViaTask(args)` writes them to
  %TEMP%\<Id>-start.txt and the elevated copy takes them (`TakeTaskStartArgs`); Core `ElevatedStartArgs` allows only window-opening ones
  (open switches, --startup, --activate, --updated, --restarted, --page=<key>), 60 s old at most; anything else asks Windows as before
  (another program must never get Kodiak Cleaner's jobs run as administrator through the task). `ElevatedStartArgsTests`.
- Single instance (0.8.48): the hand-off pipe allows this person's account (`WindowsIdentity.User`), never `PipeOptions.CurrentUserOnly`, which only lets in the token owner (Administrators for an elevated copy) and so dropped every normal launch's hand-off.
- Background tasks (Ted, 2026-10-23, `BackgroundTasks`): every page method that sets IsBusy (or IsScanning/IsMeasuring) starts
  `using var task = BackgroundTasks.Start(this, "Title Case Verb Phrase")` and sets `task.Percent` (or `task.Step(done, total)`) when it can
  tell; null means a moving bar (a test checks every busy page). MainWindow shows the newest task of a page that isn't open as a card in the
  bottom right corner (`MainViewModel.CornerTask`, after 1 s so quick reads never flash it; click opens the page, X hides it until the next
  task). Closing, tray Exit, Restart as Administrator and Install Now ask with `MainWindow.ConfirmExit` (Pause and Resume Later | Cancel Task and Close | Keep Running,
  see Close prompt below); Close to System Tray and Windows signing out never ask.
  Time (Ted, 2026-10-23): `ProgressClock` (Core) gives "1:05 elapsed · about 3 min left"; time left only after 5 s and 2% since the
  percentage last started over (a drop or a first value), counted down between updates. `RunningTask.TimeText` ticks once a second from one
  timer that runs only while a task does; `Rough` marks a guessed percentage (~42%, "rough guess"). Pages show it with `Views/TaskClock`
  under their own bar (follows the page's newest task, hides itself).
- Time Guide (Ted, 2026-12-09, Core `Util/TaskGuide`, `Util/StepTimes`, `Tools/IntegritySteps`; App `StepTimesStore`, `RunningTask.SetStep`,
  `Views/TaskClock`, `MainViewModel.TimeGuide`): every task says what it's doing in plain words, what that means and how long it usually
  takes. `TaskGuide.Rules` gives each task title (by prefix) a key, page, explanation and estimate; `TaskGuideTests` fails for a title
  passed to BackgroundTasks.Start or a page's Run/RunAsync without one, so a new tool needs a rule. Tools with steps call
  `task.SetStep(new TaskStep(key, now, explain, estimate, scope))` (Integrity Check's chkdsk/sfc/DISM readers, Cleaner items, Drive
  Wiper passes, Defrag and TRIM drives); estimates name what they're based on (drive size, type, used space). chkdsk's Total stops at
  99% before the USN journal check, which has no overall percent: that part turns the card's bar indeterminate. Each finished step and
  whole run is timed into Logs\Step Times.csv (`StepTimes`, newest 5000, local only, in both privacy policies); a cancelled run calls
  `task.Stopped()` so it isn't counted. TaskClock (under every page's own bar) shows step, explanation, estimate + this PC's average,
  then the elapsed/left line; the corner card and Running Tasks show the step too. The Time Guide bar above every tool page
  (`[General] ShowTimeGuide`, Settings > Tools > Time Guide) lists the page's jobs with the usual time and "Yours", and after a run
  `StepTimes.Compare` ("Took 2:50, 22 s faster than your average (3:12)"; the first run says there's nothing to compare yet).
  chkdsk checks run `/scan /perf`.
- Close prompt (Ted, 2026-11-27; reworked 2026-12-16): `BackgroundTasks.ConfirmStop` lists running tasks and every page's `AddPendingSource` lines (Archives: an
  archive not saved, a file still open in an editor, found by a window title naming it). A page with unfinished work registers a source.
  Core `ClosePrompt.For` makes the question: Pause and Resume Later (only when a running task's page returns a `PausedTask`), Cancel Task(s)
  and Close/Restart, Keep Running (default, Esc); unsaved work alone keeps Close Anyway | Keep Open. Settings > General > Running Tasks:
  Ask Before Closing During a Task (`[General] AskBeforeClosingTask`, on), Without Asking (`CloseTaskChoice` Pause/Cancel, used while off;
  unsaved work still asks), Keep Paused Tasks For (`PausedTaskKeepDays` 1/7/30/0) and Resume Paused Tasks Right Away (off).
  Cancel: every task with a CancellationTokenSource sets `task.Stopper` (ProjectTests checks); closing cancels them and pumps up to
  `StopWait` (10 s) so they tidy up (free-space wipe filler file) before the process ends.
  Pause: a page implements `IPausableTask` (`SaveForLater(task)` -> `PausedTask` or null, `ResumeAsync`) ONLY for reading tasks
  (`Only_reading_tasks_can_be_paused` lists them): Hash Checker (keeps hashes of unchanged files), Drive Health Deep Scan (skips drives read),
  Disk Analyzer, Duplicate Finder, Empty Folders, Large Files, Cleaner Analyze (start again on the same places). Saved to `Paused Tasks.json` in
  `Settings.Data.Root` (both privacy policies), one per page; `PausedTaskService.Offer` asks Resume | Not Now | Forget Them after What's New,
  before the support reminder, and takes them off the list before resuming. Never make a task that changes or removes things pausable.
- Kodiak Cleaner never uninstalls itself (Ted, 0.8.54, `SelfGuard`): its own entry (upgrade code's product codes, or "Kodiak Cleaner" by Ted Tabaka,
  or this copy's folder) is left out of Uninstall, batches, Delete Entry and `/uninstall`, with a message pointing to Control Panel.
- Hand-off policy (Ted, 2026-12-15, 0.9.76, audit 2026-12-05 item 6): `SingleInstance` answers each hand-off; an elevated copy
  declines work arguments (/clean, /schedule:, --autoclean, tool runs) from an unelevated sender (`HandOffPolicy`), which then
  runs them itself, so an unelevated program can't make the elevated copy clean. Showing the window is always accepted.
- Tray icon left-click (Ted, 2026-12-19: "If I left-click the tray icon, can we make it minimize?"): it toggles like a taskbar button, Core `TrayClick`. Open and in front (an app window active, or the app lost the foreground within 1 s of the press, since pressing the icon activates the taskbar) -> `WindowState = Minimized` (OnStateChanged hides it in the tray when Minimize to System Tray is on); hidden, minimized or behind -> `Reopen`. A second click within Windows' double-click time is ignored, so a double-click is one click; there is no separate DoubleClick handler. Settings > General > System Tray > Clicking the Tray Icon + Double-Clicking the Tray Icon (Ted, 2026-12-19, `[General] TrayClick`/`TrayDoubleClick`, Core `TrayClickDoes`/`TrayClickOption`/`TrayClick.Resolve`): Minimizes the Window (click default), Closes the Window (`TrayIcon.HideInTray`, as Close to System Tray, never quits), Only Opens the Window, Runs the Cleaner, Does Nothing; double-click also Same as One Click (default, no wait). Only when the double-click has its own job does a click wait Windows' double-click time (DispatcherTimer) before acting; both are judged by the window's state at the first click. Linux does the same in `ui/tray.py` (Activate); Mac menu bar icons open their menu on click (macOS convention), so Mac has no left-click toggle.
- Game Mode (Ted, 2026-12-20, from Kodiak Snap; Settings > General > Game Mode, `[Game Mode]`, on by default): Core `GameMode.GameFor` decides
  (Never list wins, then Always, then game-store folders, then full screen / `SHQueryUserNotificationState` busy, Direct3D or presentation;
  the desktop and Kodiak Cleaner itself never count). App `GameModeWatch.Playing` looks at the foreground window when asked (no timer while
  idle). Anything that pops up on its own goes through `GameModeWatch.Hold(key, show)` (App.Notify/NotifyFromTray unless asked, new startup
  programs) or skips its look while playing (Tools That Are Due, Is This Normal?, Choose What Starts review); quiet update installs count a
  game as busy; scheduled runs Windows starts (cleanings, Drive Health scans, move kit, Scheduled Update Check, in the open copy too) wait
  with `WaitWhilePlaying` up to `GameMode.LongestWait` (4 h), then skip and log. Never hold what the person asked for. Linux and Mac follow
  the same rules (Linux: _NET_WM_STATE_FULLSCREEN on X11 plus Feral GameMode; Mac: a full-screen window of the front app).
- Copy label (Ted, 2026-12-20, as Kodiak Snap): the tray tooltip is `InstallKinds.TrayTip` ("Kodiak Cleaner 0.9.78 Beta (Installed)") and
  About shows `CopyLabel` as a chip beside the channel.
- Animation Speed (Ted, 2026-12-20, from Kodiak Snap): Settings > Appearance > Motion > Animation Speed (Fast 0.7x / Medium / Slow 1.5x,
  Core `AnimationSpeed`, `[Appearance] AnimationSpeed`) scales every `MotionFx` time through `MotionFx.Ms`; Follow Windows Animation Effects
  (`[Appearance] FollowWindowsAnimations`, on) lets Animations play while Windows' are off. Snap's Spring style is not offered (no overshoot).
- Safe Mode (Ted, 2026-12-20: "a safe mode option that disables specific settings that may have caused the crash ... a 'Start in Safe
  Mode' toggle"). Core `Util/SafeMode` (+ `SafeModeTests`), App `SafeModeRun`, `SafeModeWindow`, banner `SafeModeBanner` in MainWindow,
  Settings > Advanced > Safe Mode (`[Safe Mode] Always` off, `AfterCrashes` on). Only the window start takes part (`SafeModeRun.Begin` right
  after the single-instance claim): Data\Safe Mode\Last Run.ini is marked open at start, Settled after 60 s, closed in `App.OnExit`; a normal
  close outside Safe Mode copies KodiakCleaner.ini to Settings That Worked.ini. Two starts in a row that closed before settling start in Safe
  Mode by themselves; any unexpected close adds Restart in Safe Mode (first button) to the closed-unexpectedly offer, or asks alone when there's
  no error record but the start never settled. Safe Mode re-reads the settings with `SafeMode.WindowsItems` set to their safe values
  (`Settings.LoadSafe`); `Settings.Write` puts the real values back (`SafeMode.WriteBack`) unless Keep It Off is ticked or the person changed
  it in Safe Mode, so nothing is lost. Never pause a Windows registration, and never run `Integration.SyncAll` in Safe Mode (a test checks
  the list). /safemode (also --safe-mode) is taken off the arguments before anything else sees them; Restart as Administrator keeps it.
  New settings that draw effects or run in the background belong in `WindowsItems` (and Linux `SAFE_ITEMS`, Mac `SafeMode.items`).
- Pages made when used (audit 2026-12-22, Ted "go ahead with all the suggestions"): only the Cleaner and Settings view models are made
  at start; every other page property in MainViewModel is `X => _x ??= Made("key", new X())` (links to other pages set up in its
  `MakeX()`), and NavPage takes a `() => Page` factory. Never compare `p.Content == SomePage` (it makes the page): use `KeyOf`/`EntryOf`,
  `PageIfMade` (Ready Tools) or a type test. The sidebar's Tools list fills at ApplicationIdle after the first frame (`_toolsWait`).
  Pages whose list is slow to show set `ILoadOnFirstVisit.LoadAfterDrawn` (Resource Watch, Fonts, Drive Health): drawn first, read right after.
- Page sweep: `tools/page-sweep.sh` (Wine) opens every page twice with KODIAK_PAGE_SWEEP set (`PageSweep.cs`) and reports timings,
  errors, failed bindings and pop-ups; it fails on any. Run it after changing pages, MainViewModel or start-up.
