# Command Line

Part of the project rules ([CLAUDE.md](../../CLAUDE.md)). Read before changing: /clean and other switches, tool commands, run logs, /status, the terminal bar.

- Command line (Ted, 0.8.53, `Cli` in CommandLine.cs): `/clean [/items:]`, `/list-items`, `/registry [/scan-only] [/categories:]`, `/uninstall:<name|{GUID}> [/quiet]`,
  `/list-programs`, `/help`; `-` and `=` work too. Handled in `App.Start` before single-instance and the Always Admin/Skip UAC relaunch, so it never
  opens a window. Same rules as the GUI: caution items never run, registry fixes always back up, uninstall backs up first, leftovers only from
  Programs. Output attaches to the parent console; exit codes 0 done, 1 some failures, 2 bad switch/not found, 3 uninstall didn't finish.
  `Core/Util/CommandLineHelp` (Ted, 0.9.1 Beta) is the one description: `Cli.Help` (/help), Settings > Help > Command Line (`commandline`,
  Copy puts an example on the clipboard with the exe's full path) and the README's Command Line section. A new switch, exit code, page key or
  Settings page goes in CommandLineHelp and the README; `CommandLineHelpTests` checks them against CommandLine.cs, MainViewModel's
  PageByKey and SettingsViewModel's pages.
- Tool commands (Ted, 2026-12-06, `ToolCommands*.cs`, help in Core `CommandLineHelp.Tools`): every tool page has `KodiakCleaner.exe /KEY [action] [targets] [/options]`, KEY = its page key (`Cli.ToolKey`: only one `/` or `-`, never `--`). No action = read-only list/report; changes are action words and follow the page's own rules (.reg backup, Recycle Bin, refusal lists, AdminNeeds wording via `NeedsAdmin`, ActivityLog line saying "command line"); `/json` prints `CliTable.Json`. `RunTool` clears the SynchronizationContext so waiting on async page code can't deadlock; long jobs call `BeginRun` (run log, bar, moving icon). Entire Drive wipes, USB Writer writes and driver removal stay window-only. A new tool page needs a Tools entry and a Dispatch case (`ToolCommandTests`), or an entry in `ToolCommandTests.NoToolCommand` with why.
- Run logs, /status, terminal bar and the moving icon (Ted, 2026-12-03, 0.9.28): every windowless cleaning (`Cli` jobs /clean
  /deepcleaning /registry /uninstall, `AutoClean.Run`, `ScheduledCleaning.Run`) goes through Core `RunLog`: each item on a timed line in
  Logs\Runs\<date time> <title>.log (kept for [General] KeepReportsDays, see Cleaning Reports; follows Keep an Activity Log; /log: adds a copy), echoed to the terminal, and a status file
  Logs\Status\<pid>-run-xxxx.json (removed at the end; last.json keeps the last result). The open window writes Logs\Status\<pid>.json
  (`WindowStatus`, from BackgroundTasks). `/status [/follow]` reads them (`RunStatus`; exit 4 when nothing is busy). Echo is automatic only
  when started from a terminal (AttachConsole); never open a console unless /console. On a real console `TerminalBar` draws a bar on the last
  line (UTF-8 code page for the run, restored after; braille spinner only in Windows Terminal, plus its OSC 9;4 taskbar progress).
  Each step gets its own bar and clock after `TerminalBar.StepShownAfter` (2 s; `RunStatusEntry.ItemStartedUtc`, 0.9.30); long tools report `TaskProgress` from their own output through `SystemTasks.Tool(..., onPiece)` + Core `ToolProgress` (DISM percent, compact file count, Disk Cleanup PurgeProgress). Progress follows `[General] TerminalBar` (Settings > Command Line > Show Progress on the Command Line, default on; 0.9.29, renamed 0.9.32) unless /progress or /bar, or /noprogress or /nobar, decides for one run (`Cli.ShowBar`, the no- switches win). A real console gets the bar; captured output (Console.IsOutputRedirected: a launcher such as Ted's Fresh Start, a pipe, a file) gets `TerminalBar.ProgressLine` instead (Ted, 0.9.32): `@progress ` + JSON on every change and at least every `ProgressEvery` (5 s), last line state done/stopped with exitCode, terminal only, not the run log; /progress gives them on a console too. Keep the field names stable: other programs parse them. `WorkingIcon` (own STA thread, scheme Primary/OnPrimary) shows unless `[General] WorkingIcon` is off or /silent or /noicon; Stop After
  This Item cancels `RunLog.Token` between items. /silent with a command = no output, no icon; `--silent` alone still means open in tray.
