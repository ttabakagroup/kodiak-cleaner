using System.Text.RegularExpressions;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Run logs, /status and the moving icon (Ted, 2026-12-03): every cleaning action without a window is written with its time, echoed
/// to the terminal, and the running copy says what it's doing through its status file.
/// </summary>
public sealed class RunLogTests : IDisposable
{
    private readonly string _logs = Path.Combine(Path.GetTempPath(), "kodiak-runlog-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_logs, true); } catch (IOException) { }
    }

    private static readonly DateTime Now = new(2026, 12, 3, 16, 50, 12, DateTimeKind.Local);

    private string StatusFolder => Path.Combine(_logs, RunLog.StatusName);

    [Fact]
    public void Each_line_goes_to_the_log_with_its_time_and_to_the_terminal()
    {
        var echoed = new List<string>();
        using var run = RunLog.StartFor(_logs, keepLog: true, "Command Line", "Clean Everything", Now, 4242, DateTime.UtcNow);
        run.Echo = echoed.Add;
        run.Write("[1/2] Windows: Temporary Files: Removed 12 files, 3.4 MB freed", Now.AddSeconds(5));
        run.Write("two\nlines", Now.AddSeconds(6));
        run.Finish("Exit code 0: Done.");

        Assert.Equal(Path.Combine(_logs, RunLog.RunsName, "2026-12-03 16-50-12 Clean Everything.log"), run.File);
        var text = File.ReadAllText(run.File!);
        Assert.StartsWith("Kodiak Cleaner run log: Clean Everything (Command Line), started 2026-12-03 16:50:12", text);
        Assert.Contains("16:50:17  [1/2] Windows: Temporary Files: Removed 12 files, 3.4 MB freed\r\n", text);
        Assert.Contains("16:50:18  two\r\n16:50:18  lines\r\n", text);
        Assert.Contains("  Exit code 0: Done.\r\n", text);
        Assert.Equal(new[] { "[1/2] Windows: Temporary Files: Removed 12 files, 3.4 MB freed", "two", "lines", "Exit code 0: Done.", "Finished." }, echoed);
    }

    [Fact]
    public void Status_file_says_the_current_item_and_goes_when_the_run_ends()
    {
        var run = RunLog.StartFor(_logs, keepLog: true, "Scheduled Cleaning", "Weekly", Now, 4242, DateTime.UtcNow);
        RunStatusEntry? seen = null;
        run.Changed += s => seen = s;
        run.Step(11, 48, "Microsoft Edge: Cache");
        Assert.Equal("Microsoft Edge: Cache", seen?.Now);

        var running = RunStatus.Running(_logs, (_, _) => true);
        var s = Assert.Single(running);
        Assert.Equal(("Scheduled Cleaning", "Weekly", 11, 48), (s.Kind, s.Title, s.Done, s.Total));
        Assert.True(s.Busy);
        var text = RunStatus.Describe(running, null, DateTime.UtcNow);
        Assert.Contains("Weekly (Scheduled Cleaning), process 4242", text);
        Assert.Contains("Now: 12 of 48: Microsoft Edge: Cache (22% done)", text);
        Assert.Contains("Log: " + run.File, text);

        run.Finish("Ran 'Weekly': 1.2 GB freed from 14 items.");
        run.Dispose();
        Assert.Empty(RunStatus.Running(_logs, (_, _) => true));
        var last = RunStatus.Last(_logs);
        Assert.Equal("Ran 'Weekly': 1.2 GB freed from 14 items.", last?.Result);
        var idle = RunStatus.Describe(Array.Empty<RunStatusEntry>(), last, DateTime.UtcNow);
        Assert.StartsWith("Nothing is running right now.", idle);
        Assert.Contains("Last run: Weekly (Scheduled Cleaning)", idle);
        Assert.Contains("Ran 'Weekly': 1.2 GB freed from 14 items.", idle);
    }

    [Fact]
    public void A_copy_that_has_gone_is_forgotten()
    {
        using var run = RunLog.StartFor(_logs, keepLog: false, "Command Line", "Clean", Now, 4242, DateTime.UtcNow);
        Assert.Single(RunStatus.Running(_logs, (_, _) => true));
        Assert.Empty(RunStatus.Running(_logs, (_, _) => false));
        Assert.Empty(Directory.EnumerateFiles(StatusFolder, "4242*")); // the stale file was deleted
    }

    [Fact]
    public void This_process_is_alive_and_a_made_up_one_is_not()
    {
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        Assert.True(RunStatus.IsAlive(me.Id, me.StartTime.ToUniversalTime()));
        Assert.False(RunStatus.IsAlive(me.Id, me.StartTime.ToUniversalTime().AddHours(-1))); // an ID used again by another process
        Assert.False(RunStatus.IsAlive(int.MaxValue - 7, DateTime.UtcNow));
    }

    [Fact]
    public void With_the_activity_log_off_there_is_no_run_log_but_status_still_works()
    {
        using var run = RunLog.StartFor(_logs, keepLog: false, "Command Line", "Clean", Now, 4242, DateTime.UtcNow);
        run.Write("something");
        Assert.Null(run.File);
        Assert.False(Directory.Exists(Path.Combine(_logs, RunLog.RunsName)));
        Assert.Null(Assert.Single(RunStatus.Running(_logs, (_, _) => true)).LogFile);
    }

    [Fact]
    public void Log_switch_writes_a_copy_even_with_the_activity_log_off()
    {
        var extra = Path.Combine(_logs, "mine", "clean.log");
        using (var run = RunLog.StartFor(_logs, keepLog: false, "Command Line", "Clean", Now, 4242, DateTime.UtcNow, extra))
        {
            run.Write("hello", Now);
            Assert.Equal(extra, run.Status.LogFile);
        }
        Assert.Contains("16:50:12  hello", File.ReadAllText(extra));
    }

    [Fact]
    public void Window_and_a_run_in_the_same_process_have_their_own_files()
    {
        RunStatus.Save(_logs, new RunStatusEntry(4242, DateTime.UtcNow, RunStatusEntry.WindowKind, "Window", DateTime.UtcNow, DateTime.UtcNow,
            RunStatusEntry.Idle, 0, 0, null, false));
        var idle = RunStatus.Running(_logs, (_, _) => true);
        Assert.False(Assert.Single(idle).Busy);
        var text = RunStatus.Describe(idle, null, DateTime.UtcNow);
        Assert.Contains("The Kodiak Cleaner window, process 4242", text);
        Assert.Contains("Now: Open, nothing running", text);
        Assert.Contains("Nothing is running right now.", text);

        using var run = RunLog.StartFor(_logs, keepLog: true, "Scheduled Cleaning", "Weekly", Now, 4242, DateTime.UtcNow);
        var both = RunStatus.Running(_logs, (_, _) => true);
        Assert.Equal(2, both.Count);
        Assert.DoesNotContain("Nothing is running", RunStatus.Describe(both, null, DateTime.UtcNow));
        RunStatus.Remove(_logs, 4242);
        Assert.Equal("Scheduled Cleaning", Assert.Single(RunStatus.Running(_logs, (_, _) => true)).Kind);
    }

    [Fact]
    public void Follow_reads_only_finished_new_lines()
    {
        var file = Path.Combine(_logs, "follow.log");
        Directory.CreateDirectory(_logs);
        File.WriteAllText(file, "﻿one\r\ntwo\r\nhal");
        long position = 0;
        Assert.Equal(new[] { "one", "two" }, RunStatus.ReadNew(file, ref position));
        Assert.Empty(RunStatus.ReadNew(file, ref position));
        File.AppendAllText(file, "f done\r\n");
        Assert.Equal(new[] { "half done" }, RunStatus.ReadNew(file, ref position));
    }

    [Fact]
    public void Old_run_logs_are_pruned_by_the_days_kept()
    {
        var runs = Path.Combine(_logs, RunLog.RunsName);
        Directory.CreateDirectory(runs);
        for (int day = 0; day < 20; day++)
            File.WriteAllText(Path.Combine(runs, RunLog.FileName(Now.AddDays(-day), "Clean")), "x");
        File.WriteAllText(Path.Combine(runs, "notes.txt"), "kept: not a run log");
        ReportRetention.Prune(runs, "*.log", Now, 7);
        Assert.Equal(7, Directory.EnumerateFiles(runs, "*.log").Count());
        Assert.True(File.Exists(Path.Combine(runs, "notes.txt")));
        Assert.True(File.Exists(Path.Combine(runs, RunLog.FileName(Now.AddDays(-6), "Clean"))));
        Assert.False(File.Exists(Path.Combine(runs, RunLog.FileName(Now.AddDays(-7), "Clean"))));
    }

    [Fact]
    public void File_names_are_safe()
    {
        Assert.Equal("2026-12-03 16-50-12 Uninstall Contoso  App.log", RunLog.FileName(Now, "Uninstall Contoso: App"));
        Assert.Equal("2026-12-03 16-50-12 Run.log", RunLog.FileName(Now, "///"));
    }

    [Fact]
    public void Item_progress_shows_on_status_and_logs_every_ten_percent()
    {
        var echoed = new List<string>();
        using var run = RunLog.StartFor(_logs, keepLog: true, "Command Line", "Clean Everything", Now, 4242, DateTime.UtcNow);
        run.Echo = echoed.Add;
        RunStatusEntry? seen = null;
        run.Changed += s => seen = s;
        run.Step(82, 83, "Advanced Cleaning: Wipe Free Space");
        for (int p = 0; p <= 100; p += 5)
            run.ItemProgress.Report(new KodiakCleaner.Core.Tools.TaskProgress($"Writing zeros: {p} GB of 100 GB", p));
        Assert.Equal("Advanced Cleaning: Wipe Free Space: Writing zeros: 100 GB of 100 GB", seen?.Now);
        Assert.Equal(100, seen?.ItemPercent);
        var log = File.ReadAllText(run.File!);
        Assert.Equal(11, Regex.Matches(log, "Writing zeros").Count); // 0%, 10% ... 100%
        Assert.Empty(echoed); // the bar shows it; the terminal list isn't filled with it
        Assert.Contains("(100% of this item)", RunStatus.Describe(new[] { seen! }, null, DateTime.UtcNow));
        run.Step(83, 83, "next");
        Assert.Null(run.Status.ItemPercent);
    }

    [Fact]
    public void Stop_after_this_item_is_asked_once_and_logged()
    {
        using var run = RunLog.StartFor(_logs, keepLog: true, "Command Line", "Clean", Now, 4242, DateTime.UtcNow);
        Assert.False(run.Token.IsCancellationRequested);
        run.Stop();
        Assert.True(run.Token.IsCancellationRequested);
        Assert.Contains("Stop asked for", File.ReadAllText(run.File!));
    }

    /// <summary>Every windowless cleaning writes a run log and offers the moving icon; /silent and /noicon leave the icon (and output) out.</summary>
    [Fact]
    public void Every_windowless_cleaning_logs_and_shows_the_icon()
    {
        var engine = Repo.Read("src", "KodiakCleaner.App", "CleanEngine.cs");
        Assert.Contains("using var run = StartRun(", engine);
        Assert.Contains("WorkingIcon.Show(run)", engine);
        var schedule = Repo.Read("src", "KodiakCleaner.App", "ScheduledCleaning.cs");
        Assert.Contains("AutoClean.StartRun(\"Scheduled Cleaning\"", schedule);
        Assert.Contains("WorkingIcon.Show(run)", schedule);
        var cli = Repo.Read("src", "KodiakCleaner.App", "CommandLine.cs");
        Assert.Contains("RunLog.Start(", cli);
        Assert.Contains("!silent && !Has(\"noicon\")", cli);
        // Progress is a setting (read from the ini each run), with /bar or /progress and /nobar or /noprogress for one run (Ted, 2026-12-03/04).
        Assert.Contains("ShowBar(Settings.Current.TerminalBar, Has(\"bar\"), noBar)", cli);
        Assert.Contains("=> !noBar && (bar || setting)", cli);
        Assert.Matches(new Regex(@"ini\.GetBool\(""General"", ""TerminalBar"""), Repo.Read("src", "KodiakCleaner.App", "Settings.cs"));
        Assert.Contains("IsChecked=\"{Binding TerminalBar}\"", Repo.Read("src", "KodiakCleaner.App", "Views", "SettingsView.xaml"));
        Assert.Contains("var console = !silent && Output.Attach(openWindow: Has(\"console\"))", cli);
        // The moving icon never draws its own colors: they come from the scheme.
        var icon = Repo.Read("src", "KodiakCleaner.App", "WorkingIcon.cs");
        // (Since the size review, 2026-12-09, the scheme's Primary and OnPrimary arrive through TrayMenuTheme.)
        Assert.Contains("theme.Primary", icon);
        Assert.Contains("theme.OnPrimary", icon);
        Assert.Matches(new Regex(@"Brush\(""Primary"""), Repo.Read("src", "KodiakCleaner.App", "TrayMenu.cs"));
        Assert.Contains("Settings.Current.WorkingIcon", icon);
        // It dances in every frame for the whole run (Ted, 2026-12-03), and the icon goes when the run ends, so idle stays still.
        Assert.Contains("DancePose(frame)", icon);
        Assert.Contains("new RotateTransform(angle", icon);
        Assert.Contains("_icon?.Dispose()", icon);
        Assert.Matches(new Regex(@"ini\.GetBool\(""General"", ""WorkingIcon"""), Repo.Read("src", "KodiakCleaner.App", "Settings.cs"));
        Assert.Contains("IsChecked=\"{Binding WorkingIcon}\"", Repo.Read("src", "KodiakCleaner.App", "Views", "SettingsView.xaml"));
        // The open window answers /status too.
        Assert.Contains("WindowStatus.Start()", Repo.Read("src", "KodiakCleaner.App", "App.xaml.cs"));
    }
}

public sealed class TerminalBarTests
{
    [Fact]
    public void Bar_shows_count_percent_time_and_item()
    {
        var text = TerminalBar.Render(11, 48, "Microsoft Edge: Cache", TimeSpan.FromSeconds(65), 0, 120, unicode: true);
        Assert.Equal("  ⠋ [█████░░░░░░░░░░░░░░░]  12/48   22%  1:05  Microsoft Edge: Cache", text);
        var plain = TerminalBar.Render(48, 48, "Done", TimeSpan.FromHours(1.5), 1, 120, unicode: false, blocks: false);
        Assert.Equal("  / [####################]  48/48  100%  1:30:00  Done", plain);
        Assert.StartsWith("  | [█████", TerminalBar.Render(12, 48, "x", TimeSpan.Zero, 0, 80, unicode: false)); // blocks, plain spinner
    }

    [Fact]
    public void A_long_item_moves_the_bar_between_items()
    {
        var text = TerminalBar.Render(3, 4, "Advanced Cleaning: Wipe Free Space", TimeSpan.Zero, 0, 120, unicode: true, itemPercent: 50);
        Assert.Contains("[██████████████████░░]  4/4   87%", text);
    }

    [Fact]
    public void Bar_never_wraps_and_slides_when_it_cant_count()
    {
        var text = TerminalBar.Render(1, 2, new string('x', 200), TimeSpan.Zero, 0, 60, unicode: true);
        Assert.Equal(59, text.Length);
        Assert.EndsWith("…", text);
        var a = TerminalBar.Render(0, 0, "Scanning the registry", TimeSpan.Zero, 0, 120, unicode: true);
        var b = TerminalBar.Render(0, 0, "Scanning the registry", TimeSpan.Zero, 5, 120, unicode: true);
        Assert.Contains("[████░░░░░░░░░░░░░░░░]", a);
        Assert.Contains("[░░░░░████░░░░░░░░░░░]", b);
        Assert.DoesNotContain("%", a);
    }

    [Fact]
    public void Windows_Terminal_taskbar_progress()
    {
        Assert.Equal("\u001b]9;4;1;25\u0007", TerminalBar.TaskbarProgress(25));
        Assert.Equal("\u001b]9;4;3;0\u0007", TerminalBar.TaskbarProgress(null, indeterminate: true));
        Assert.Equal("\u001b]9;4;0;0\u0007", TerminalBar.TaskbarProgress(null));
    }
}

/// <summary>Each step's own bar and clock, and the tools' own progress read from their output (Ted, 2026-12-03, 0.9.30).</summary>
public sealed class StepProgressTests
{
    [Fact]
    public void Registry_checks_count_and_problems_are_named_at_the_end()
    {
        var cli = Repo.Read("src", "KodiakCleaner.App", "CommandLine.cs");
        // A real count through the registry step: one per check, after Clean Everything's items (Ted, 0.9.33).
        Assert.Contains("RegistryScanner.Scan(cats, progress: (i, _, category) => Step(before + i, total,", cli);
        Assert.Contains("var grand = chosen.Count + (registry ? registryChecks.Count : 0);", cli);
        Assert.DoesNotContain("Step(0, 0, $\"Scanning the registry", cli);
        // No more "see above": the end lists each problem.
        Assert.DoesNotContain("(see above)", cli);
        Assert.Contains("Finished(scan ? \"Clean Everything scan\" : \"Clean Everything\");", cli);
        if (!OperatingSystem.IsWindows()) return; // the scan itself needs Windows' registry
        var seen = new List<(int, int, string)>();
        KodiakCleaner.Core.RegistryTools.RegistryScanner.Scan(new HashSet<string> { "Fonts", "Sound Events" }, progress: (d, t, c) => seen.Add((d, t, c)));
        Assert.Equal(new[] { (0, 2, "Fonts"), (1, 2, "Sound Events") }, seen);
    }

    [Fact]
    public void Progress_switch_prints_one_json_line_a_program_can_read()
    {
        var line = TerminalBar.ProgressLine("running", 29, 98, "Advanced Cleaning: Compress System Installation", "42,310 files compressed", null,
            TimeSpan.FromSeconds(210), TimeSpan.FromSeconds(250));
        Assert.StartsWith("@progress {", line);
        Assert.DoesNotContain('\n', line);
        using var doc = System.Text.Json.JsonDocument.Parse(line["@progress ".Length..]);
        var r = doc.RootElement;
        Assert.Equal("running", r.GetProperty("state").GetString());
        Assert.Equal(29, r.GetProperty("done").GetInt32());
        Assert.Equal(98, r.GetProperty("total").GetInt32());
        Assert.Equal(29.6, r.GetProperty("percent").GetDouble());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, r.GetProperty("stepPercent").ValueKind);
        Assert.Equal(210, r.GetProperty("stepSeconds").GetInt32());
        Assert.Equal("42,310 files compressed", r.GetProperty("detail").GetString());
        Assert.Equal(250, r.GetProperty("elapsedSeconds").GetInt32());

        var dism = TerminalBar.ProgressLine("running", 27, 98, "Advanced Cleaning: Windows Component Store", "60% done", 60, TimeSpan.FromSeconds(48), TimeSpan.FromSeconds(95));
        using var d = System.Text.Json.JsonDocument.Parse(dism["@progress ".Length..]);
        Assert.Equal(60, d.RootElement.GetProperty("stepPercent").GetDouble());
        Assert.Equal(28.2, d.RootElement.GetProperty("percent").GetDouble()); // (27 + 0.6) / 98

        Assert.Equal(System.Text.Json.JsonValueKind.Null, r.GetProperty("exitCode").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, r.GetProperty("problems").ValueKind);
        var end = TerminalBar.ProgressLine("done", 97, 98, "Fix the Registry", null, null, null, TimeSpan.FromMinutes(9), 1,
            new[] { "Windows: Temporary Files (User): Removed 120 files, 3 in use" });
        using var e = System.Text.Json.JsonDocument.Parse(end["@progress ".Length..]);
        Assert.Equal("Windows: Temporary Files (User): Removed 120 files, 3 in use", e.RootElement.GetProperty("problems")[0].GetString());
        Assert.Equal(100, e.RootElement.GetProperty("percent").GetDouble());
        Assert.Equal(1, e.RootElement.GetProperty("exitCode").GetInt32());
        Assert.True(TerminalBar.ProgressLine("running", 1, 2, "Caf\u00e9 Caché", null, null, null, TimeSpan.Zero).All(c => c < 128));

        var cli = Repo.Read("src", "KodiakCleaner.App", "CommandLine.cs");
        Assert.Contains("if (Has(\"progress\") && !noBar) Output.StartProgress(", cli);
        Assert.Contains("var noBar = Has(\"nobar\") || Has(\"noprogress\");", cli);
        // Captured output gets the lines automatically (Ted: progress on by default).
        var redirected = cli[cli.IndexOf("if (Console.IsOutputRedirected)", StringComparison.Ordinal)..];
        Assert.Contains("StartProgress(startedUtc);", redirected[..400]);
        Assert.Contains("/progress", CommandLineHelp.RunNote);
    }

    [Fact]
    public void A_narrow_window_keeps_the_live_part_readable()
    {
        const string now = "Advanced Cleaning: Compress System Installation: 42,310 files compressed";
        Assert.Equal(now, TerminalBar.Fit(now, 200, false));
        Assert.Equal("Compress System Installation: 42,310 files compressed", TerminalBar.Fit(now, 60, false));
        var tight = TerminalBar.Fit(now, 40, false);
        Assert.True(tight.Length <= 40, tight);
        Assert.EndsWith("~: 42,310 files compressed", tight);
        Assert.StartsWith("Compress", tight);
        var frame = TerminalBar.Render(29, 98, now, TimeSpan.FromMinutes(4), 3, 128, unicode: false, stepElapsed: TimeSpan.FromSeconds(210));
        Assert.True(frame.Length <= 127);
        Assert.EndsWith("42,310 files compressed", frame);
    }

    [Fact]
    public void A_long_step_gets_its_own_moving_bar_and_clock()
    {
        var quick = TerminalBar.Render(29, 98, "Advanced Cleaning: Compress System Installation", TimeSpan.FromMinutes(4), 3, 200, unicode: false,
            stepElapsed: TimeSpan.FromSeconds(1));
        Assert.DoesNotContain("step [", quick);
        var slow = TerminalBar.Render(29, 98, "Advanced Cleaning: Compress System Installation", TimeSpan.FromMinutes(4), 3, 200, unicode: false,
            stepElapsed: TimeSpan.FromSeconds(210));
        Assert.Contains("| step [", slow);
        Assert.Contains("3:30", slow);
        Assert.Contains("Compress System Installation", slow);
        // No percent from the tool: a block goes back and forth, so frames differ.
        var other = TerminalBar.Render(29, 98, "x", TimeSpan.FromMinutes(4), 6, 200, unicode: false, stepElapsed: TimeSpan.FromSeconds(210));
        Assert.NotEqual(slow[slow.IndexOf("step [", StringComparison.Ordinal)..][..18], other[other.IndexOf("step [", StringComparison.Ordinal)..][..18]);
    }

    [Fact]
    public void A_step_with_a_percent_fills_its_bar()
    {
        var text = TerminalBar.Render(29, 98, "DISM", TimeSpan.FromMinutes(4), 0, 200, unicode: false, blocks: false, itemPercent: 60, stepElapsed: TimeSpan.FromSeconds(30));
        Assert.Contains("step [######....]  60%  0:30", text);
    }

    [Fact]
    public void Dism_bar_becomes_a_percent()
    {
        Assert.Equal(60, ToolProgress.Dism("[==========================60.0%                          ]")!.Percent);
        Assert.Equal(100, ToolProgress.Dism("[==========================100.0%==========================]")!.Percent);
        Assert.Equal(7.5, ToolProgress.Dism("[====  7,5%   ]")!.Percent);
        Assert.Null(ToolProgress.Dism("Deployment Image Servicing and Management tool"));
    }

    [Fact]
    public void Compact_counts_files_and_names_the_folder()
    {
        var c = new ToolProgress.CompactCounter();
        Assert.Null(c.Read("Compacting OS binaries."));
        var p = c.Read(" Compressing files in C:\\Windows\\System32\\");
        Assert.Contains("now in C:\\Windows\\System32", p!.Text);
        c.Read("kernel32.dll           1052672 :       544768 = 1.9 to 1 [OK]");
        p = c.Read("ntdll.dll              2048000 :      1024000 = 2.0 to 1 [OK]");
        Assert.Equal(2, c.Files);
        Assert.Equal("2 files compressed", p!.Brief);
        Assert.Null(p.Percent);
    }

    [Fact]
    public void Splitter_cuts_at_line_ends_and_dism_redraws()
    {
        var pieces = new List<string>();
        var s = new ToolProgress.Splitter(pieces.Add);
        s.Add("line one\r\n[==  10.0%  ]".AsSpan());
        s.Add("\r[====  20.0%   ]\r\nend".AsSpan());
        s.End();
        Assert.Equal(new[] { "line one", "[==  10.0%  ]", "[====  20.0%   ]", "end" }, pieces);
    }

    [Fact]
    public void Disk_cleanup_freed_is_a_percent()
    {
        var p = ToolProgress.Freed(512L * 1024 * 1024, 2048L * 1024 * 1024)!;
        Assert.Equal(25, p.Percent);
        Assert.StartsWith("Freed ", p.Text);
        Assert.Null(ToolProgress.Freed(0, 0));
    }

    [Fact]
    public void Status_says_how_long_this_step_has_taken()
    {
        var now = new DateTime(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc);
        var s = new RunStatusEntry(1, now.AddMinutes(-5), "Command Line", "Clean Everything", now.AddMinutes(-5), now, "Advanced Cleaning: Compress System Installation",
            29, 98, null, true) { ItemStartedUtc = now.AddMinutes(-3) };
        Assert.Contains("This step: ", RunStatus.Describe(new[] { s }, null, now));
    }

    [Fact]
    public void Long_tools_report_their_progress()
    {
        var tasks = Repo.Read("src", "KodiakCleaner.App", "SystemTasks.cs");
        Assert.Contains("ToolProgress.Dism(piece)", tasks);
        Assert.Contains("counter.Read(piece)", tasks);
        Assert.Contains("DiskCleanup.Run(dc, ct, progress)", tasks);
        Assert.Contains("ToolProgress.Freed(spaceFreed, spaceToFree)", Repo.Read("src", "KodiakCleaner.App", "VolumeCacheHandler.cs"));
        Assert.Contains("stepElapsed: _itemStarted", Repo.Read("src", "KodiakCleaner.App", "CommandLine.cs"));
    }
}
