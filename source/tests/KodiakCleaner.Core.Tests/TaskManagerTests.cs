using System.Collections.ObjectModel;
using System.Net;
using KodiakCleaner.Core.Tools.TaskManager;

namespace KodiakCleaner.Core.Tests;

/// <summary>Task Manager (Ted, 2026-11-27): the tree, the remembered rules, Ctrl+Shift+Esc and the safety rules.</summary>
public class TaskManagerTests
{
    private sealed record P(int Pid, int Parent, long Created, string Name);

    private static List<ProcessNode<P>> Tree(params P[] items) =>
        ProcessTree.Build(items, p => p.Pid, p => p.Parent, p => p.Created, p => p.Name);

    [Fact]
    public void Children_sit_under_their_parent_A_to_Z()
    {
        var roots = Tree(new P(10, 4, 100, "explorer.exe"), new P(20, 10, 200, "notepad.exe"), new P(30, 10, 150, "Code.exe"),
            new P(4, 0, 0, "System"));
        var system = Assert.Single(roots);
        Assert.Equal("System", system.Item.Name);
        var explorer = Assert.Single(system.Children);
        Assert.Equal(new[] { "Code.exe", "notepad.exe" }, explorer.Children.Select(c => c.Item.Name));
        Assert.Equal(2, explorer.Children[0].Depth);
    }

    [Fact]
    public void A_reused_number_never_adopts_an_older_process()
    {
        // 50's parent (number 10) closed; a newer process got number 10 afterwards. 50 must not show under it.
        var roots = Tree(new P(10, 1, 900, "new.exe"), new P(50, 10, 500, "orphan.exe"));
        Assert.Equal(2, roots.Count);
        Assert.All(roots, r => Assert.Empty(r.Children));
    }

    [Fact]
    public void Processes_naming_each_other_dont_loop()
    {
        var roots = Tree(new P(1, 2, 100, "a.exe"), new P(2, 1, 100, "b.exe"));
        Assert.Equal(2, ProcessTree.Flatten(roots, _ => true).Count());
    }

    [Fact]
    public void End_process_tree_ends_the_deepest_first()
    {
        var roots = Tree(new P(1, 0, 1, "parent.exe"), new P(2, 1, 2, "child.exe"), new P(3, 2, 3, "grandchild.exe"));
        Assert.Equal(new[] { "grandchild.exe", "child.exe", "parent.exe" }, ProcessTree.EndOrder(roots[0]).Select(p => p.Name));
    }

    [Fact]
    public void Collapsed_processes_hide_their_children()
    {
        var roots = Tree(new P(1, 0, 1, "a.exe"), new P(2, 1, 2, "b.exe"), new P(3, 0, 1, "c.exe"));
        Assert.Equal(new[] { "a.exe", "c.exe" }, ProcessTree.Flatten(roots, p => p.Name != "a.exe").Select(n => n.Item.Name));
    }

    [Fact]
    public void List_sync_moves_rows_instead_of_replacing_them()
    {
        string a = "a", b = "b", c = "c", d = "d";
        var shown = new ObservableCollection<string> { a, b, c };
        int resets = 0;
        shown.CollectionChanged += (_, e) => { if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset) resets++; };
        ListSync.Apply(shown, new[] { c, a, d });
        Assert.Equal(new[] { c, a, d }, shown);
        Assert.Equal(0, resets);
    }

    [Theory]
    [InlineData("csrss.exe")]
    [InlineData("lsass.exe")]
    [InlineData("System")]
    [InlineData("wininit.exe")]
    public void Windows_critical_processes_are_never_ended(string name) =>
        Assert.NotNull(ProcessControl.Refusal(1234, name));

    [Fact]
    public void Kodiak_Cleaner_never_ends_itself_and_the_display_is_never_paused()
    {
        Assert.NotNull(ProcessControl.Refusal(Environment.ProcessId, "KodiakCleaner.exe"));
        Assert.NotNull(ProcessControl.Refusal(800, "dwm.exe", suspend: true));
        Assert.Null(ProcessControl.Refusal(800, "dwm.exe"));
        Assert.Null(ProcessControl.Refusal(900, "notepad.exe", suspend: true));
        Assert.NotNull(ProcessControl.Refusal(900, "notepad.exe", critical: true));
    }

    [Fact]
    public void Realtime_is_never_set_or_remembered()
    {
        Assert.False(ProcessControl.SetPriority(999999, 0, "x.exe", ProcessPriority.Realtime).Done);
        Assert.Null(ProcessRules.Parse(@"C:\x.exe|Realtime|"));
    }

    [Fact]
    public void Rules_survive_the_ini()
    {
        var rule = new ProcessRule(@"C:\Program Files\My App, Inc\app.exe", ProcessPriority.BelowNormal, 0b1011);
        Assert.Equal(rule, ProcessRules.Parse(ProcessRules.Format(rule)));
        Assert.Null(ProcessRules.Parse("garbage"));
        Assert.Null(ProcessRules.Parse(@"C:\x.exe||"));
    }

    [Fact]
    public void Clearing_both_parts_forgets_the_program()
    {
        var rules = ProcessRules.With(new List<ProcessRule>(), @"C:\a.exe", ProcessPriority.High, null, true, false);
        rules = ProcessRules.With(rules, @"C:\A.EXE", null, 3, false, true);
        Assert.Equal(new ProcessRule(@"C:\a.exe", ProcessPriority.High, 3), Assert.Single(rules) with { Path = @"C:\a.exe" });
        rules = ProcessRules.With(rules, @"C:\a.exe", null, null, true, true);
        Assert.Empty(rules);
    }

    [Theory]
    [InlineData(0b1111UL, 4, "All Cores")]
    [InlineData(0b0001UL, 4, "Core 1")]
    [InlineData(0b1011UL, 8, "Cores 1-2, 4")]
    public void Cores_read_plainly(ulong mask, int count, string text) => Assert.Equal(text, ProcessRules.CoresText(mask, count));

    [Fact]
    public void Ctrl_Shift_Esc_value_is_recognized_and_others_are_left_alone()
    {
        var exe = @"C:\Program Files\Kodiak Cleaner\KodiakCleaner.exe";
        var value = TaskManagerKey.ValueFor(exe);
        Assert.True(TaskManagerKey.IsOurs(value));
        Assert.True(TaskManagerKey.PointsAt(value, exe));
        Assert.False(TaskManagerKey.PointsAt(value, @"D:\Portable\KodiakCleaner.exe"));
        Assert.False(TaskManagerKey.IsOurs(@"""C:\Tools\other.exe"""));
        Assert.False(TaskManagerKey.IsOurs(null));
    }

    [Fact]
    public void Another_programs_value_is_kept_in_the_admin_only_key_never_the_ini()
    {
        // Only another program's value comes back; one of ours (or nothing) means the Debugger value is removed.
        Assert.Equal(@"""C:\Tools\other.exe""", TaskManagerKey.Restore(@"""C:\Tools\other.exe"""));
        Assert.Null(TaskManagerKey.Restore(TaskManagerKey.ValueFor(@"C:\Program Files\Kodiak Cleaner\KodiakCleaner.exe")));
        Assert.Null(TaskManagerKey.Restore(""));
        Assert.Null(TaskManagerKey.Restore(null));
        // KodiakCleaner.ini can be edited by every account, so nothing that Windows runs as administrator may come from it.
        var settings = Repo.Read("src", "KodiakCleaner.App", "Settings.cs");
        Assert.DoesNotContain("PreviousDebugger", settings);
        var tools = Repo.Read("src", "KodiakCleaner.App", "TaskManagerTools.cs");
        Assert.Contains("PreviousValueName", tools);
    }

    [Theory]
    [InlineData(@"C:\WINDOWS\system32\taskmgr.exe", true)]
    [InlineData(@"""C:\Windows\System32\Taskmgr.exe""", true)]
    [InlineData("/4", true)]
    [InlineData("/0", true)]
    [InlineData("/startup", true)]
    [InlineData("--page=registry", false)]
    [InlineData("/clean", false)]
    [InlineData(@"C:\Users\Ted\Downloads\file.zip", false)]
    public void Windows_Task_Manager_arguments_are_ignored(string arg, bool ignored) =>
        Assert.Equal(ignored, TaskManagerKey.IsTaskManagerArg(arg));

    [Theory]
    [InlineData("127.0.0.1", "This PC")]
    [InlineData("192.168.1.20", "Local network")]
    [InlineData("10.0.0.5", "Local network")]
    [InlineData("172.20.0.1", "Local network")]
    [InlineData("8.8.8.8", "Internet")]
    [InlineData("fe80::1", "Local network")]
    [InlineData("2606:4700::1111", "Internet")]
    public void Addresses_are_described_without_looking_them_up(string address, string where) =>
        Assert.Equal(where, ProcessNetwork.Describe(IPAddress.Parse(address)));

    [Fact]
    public void Busy_processor_time_leaves_out_idle()
    {
        Assert.Equal(25, SystemUsage.Busy(idle: 75, kernel: 80, user: 20));
        Assert.Equal(0, SystemUsage.Busy(0, 0, 0));
    }

    [Fact]
    public void Restart_Manager_kinds_read_plainly()
    {
        Assert.Equal("Service", FileLocks.KindName(3));
        Assert.Equal("Windows", FileLocks.KindName(1000));
    }

    // ---- Rules checked in the app's source ----------------------------------------------------------------------------

    [Fact]
    public void Task_Manager_reads_from_Resource_Watch_and_never_runs_its_own_sampler()
    {
        foreach (var file in Directory.GetFiles(Repo.File("src", "KodiakCleaner.Core", "Tools", "TaskManager"), "*.cs"))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("NtQuerySystemInformation", text);
            Assert.DoesNotContain("PdhOpenQuery", text);
        }
        Assert.Contains("ResourceWatchService.Watcher", Repo.Read("src", "KodiakCleaner.App", "TaskManagerTools.cs"));
        // Samples only while the page is on screen.
        var view = Repo.Read("src", "KodiakCleaner.App", "Views", "TaskManagerView.xaml.cs");
        Assert.Contains("SetVisible(true)", view);
        Assert.Contains("SetVisible(false)", view);
    }

    [Fact]
    public void Ctrl_Shift_Esc_is_undone_on_uninstall_and_by_Remove_Windows_Changes()
    {
        var cleanup = Repo.Read("src", "KodiakCleaner.App", "UninstallCleanup.cs");
        Assert.Equal(2, cleanup.Split("TaskManagerTools.RemoveReplacement").Length - 1);
        // Started in Task Manager's place, Windows' extra arguments must never open taskmgr.exe as an archive.
        var window = Repo.Read("src", "KodiakCleaner.App", "MainWindow.xaml.cs");
        Assert.True(window.IndexOf("IsTaskManagerArg", StringComparison.Ordinal) < window.IndexOf("File.Exists(a)", StringComparison.Ordinal));
        // Only the installed copy offers it.
        Assert.Contains("CanReplaceTaskManager => Integration.IsInstalled", Repo.Read("src", "KodiakCleaner.App", "TaskManagerTools.cs"));
    }
}
