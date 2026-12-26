using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Tools.TaskManager;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One process in the Task Manager's table. Numbers change with every Resource Watch sample (every 5 seconds).</summary>
public sealed class ProcessRow : ObservableObject
{
    public ProcessRow(LiveProcess p)
    {
        Key = p.Key;
        Pid = p.Pid;
        Created = p.CreateTime;
        Name = p.ImageName;
        Path = p.Path ?? "";
        AppId = p.AppId ?? "";
        ParentPid = p.ParentPid;
    }

    public (int Pid, long CreateTime) Key { get; }
    public int Pid { get; }
    public long Created { get; }
    public string Name { get; }
    public string Path { get; }
    public string AppId { get; }
    public int ParentPid { get; }
    public bool HasPath => Path.Length > 0;

    private double _cpu, _disk, _gpu;
    private long _memory;
    private double? _net;
    private int _connections, _threads, _handles;

    public double Cpu { get => _cpu; private set { if (Set(ref _cpu, value)) OnPropertyChanged(nameof(CpuText)); } }
    public long Memory { get => _memory; private set { if (Set(ref _memory, value)) OnPropertyChanged(nameof(MemoryText)); } }
    public double Disk { get => _disk; private set { if (Set(ref _disk, value)) OnPropertyChanged(nameof(DiskText)); } }
    public double Gpu { get => _gpu; private set { if (Set(ref _gpu, value)) OnPropertyChanged(nameof(GpuText)); } }
    /// <summary>Bytes per second sent plus received over TCP (administrator only), else null.</summary>
    public double? Net { get => _net; private set { if (Set(ref _net, value)) OnPropertyChanged(nameof(NetText)); } }
    public int Connections { get => _connections; private set { if (Set(ref _connections, value)) OnPropertyChanged(nameof(NetText)); } }
    public int Threads { get => _threads; private set => Set(ref _threads, value); }
    public int Handles { get => _handles; private set => Set(ref _handles, value); }

    public string CpuText => Cpu < 0.05 ? "0%" : Cpu.ToString(Cpu < 10 ? "0.0" : "0", CultureInfo.CurrentCulture) + "%";
    public string MemoryText => ByteSize.Format(Memory);
    public string DiskText => TaskManagerViewModel.Rate(Disk);
    public string GpuText => Gpu < 0.05 ? "" : Gpu.ToString(Gpu < 10 ? "0.0" : "0", CultureInfo.CurrentCulture) + "%";
    public string NetText => Net is { } n ? TaskManagerViewModel.Rate(n) : Connections == 0 ? "" : Connections == 1 ? "1 connection" : $"{Connections} connections";

    /// <summary>Recent processor and memory samples for the details pane's graphs (5 minutes at Every 2 Seconds).</summary>
    public RollingValues CpuHistory { get; } = new(RollingValues.GraphPoints);
    public RollingValues MemoryHistory { get; } = new(RollingValues.GraphPoints);

    public void Update(LiveProcess p, double? net, int connections)
    {
        Cpu = p.Cpu;
        Memory = p.Memory;
        Disk = p.ReadsPerSecond + p.WritesPerSecond;
        Gpu = p.Gpu;
        Threads = p.Threads;
        Handles = p.Handles;
        Net = net;
        Connections = connections;
        CpuHistory.Add(p.Cpu);
        MemoryHistory.Add(p.Memory);
    }

    // ---- Shown details ----------------------------------------------------------------------------------------------

    private string _description = "", _publisher = "";
    /// <summary>The program's own description, or the services inside a service host.</summary>
    public string Description { get => _description; set => Set(ref _description, value); }
    public string Publisher { get => _publisher; set => Set(ref _publisher, value); }
    /// <summary>Read once in the background so Search finds it.</summary>
    public string? CommandLine { get; set; }

    private ImageSource? _icon;
    public ImageSource? Icon { get => _icon; set { if (Set(ref _icon, value)) OnPropertyChanged(nameof(NoIcon)); } }
    public bool NoIcon => Icon is null;

    // ---- Tree ------------------------------------------------------------------------------------------------------------

    private int _depth;
    private bool _hasChildren, _isExpanded = true;
    public int Depth { get => _depth; set { if (Set(ref _depth, value)) OnPropertyChanged(nameof(Indent)); } }
    public Thickness Indent => new(Depth * 18, 0, 0, 0);
    public bool HasChildren { get => _hasChildren; set => Set(ref _hasChildren, value); }
    public bool IsExpanded { get => _isExpanded; set => Set(ref _isExpanded, value); }

    // ---- Badges ------------------------------------------------------------------------------------------------------

    private bool _isSuspended;
    private string _startup = "";
    private bool _flagged;
    /// <summary>Suspended from this page (Windows has no simple way to ask whether another program paused it).</summary>
    public bool IsSuspended { get => _isSuspended; set { if (Set(ref _isSuspended, value)) OnPropertyChanged(nameof(Status)); } }
    /// <summary>"Starts with Windows", with the impact Boot Timer measured if it did.</summary>
    public string Startup { get => _startup; set { if (Set(ref _startup, value)) OnPropertyChanged(nameof(Status)); } }
    /// <summary>Resource Watch flagged this program for heavy use.</summary>
    public bool Flagged { get => _flagged; set { if (Set(ref _flagged, value)) OnPropertyChanged(nameof(Status)); } }

    public string Status => string.Join(" · ", new[] { IsSuspended ? "Suspended" : "", Flagged ? "Flagged by Resource Watch" : "", Startup }.Where(s => s.Length > 0));
}

/// <summary>A fixed number of the latest values, oldest first, for the small graphs.</summary>
public sealed class RollingValues
{
    /// <summary>Points in each Task Manager graph: 5 minutes at Every 2 Seconds, the usual Update Speed.</summary>
    public const int GraphPoints = 150;

    private readonly double[] _values;
    private int _start, _count;
    public RollingValues(int capacity) => _values = new double[capacity];
    public int Count => _count;
    public void Add(double v)
    {
        _values[(_start + _count) % _values.Length] = v;
        if (_count < _values.Length) _count++;
        else _start = (_start + 1) % _values.Length;
    }
    public double[] ToArray() => Enumerable.Range(0, _count).Select(i => _values[(_start + i) % _values.Length]).ToArray();
}

/// <summary>A row of the Network segment.</summary>
public sealed class ConnectionRow
{
    public ConnectionRow(NetConnection c, string program) { Connection = c; Program = program; }
    public NetConnection Connection { get; }
    public string Program { get; }
    public int Pid => Connection.Pid;
    public string Protocol => Connection.Protocol;
    public string Local => Connection.Local;
    public string Remote => Connection.Remote;
    public string Where => Connection.Where;
    public string State => Connection.State;
    public ImageSource? Icon { get; set; }
}

/// <summary>A row of the Locked Files segment.</summary>
public sealed class LockerRow : ObservableObject
{
    public LockerRow(FileLocker l, string? path) { Locker = l; Path = path ?? ""; }
    public FileLocker Locker { get; }
    public int Pid => Locker.Pid;
    public string Name => Locker.Name;
    public string Kind => Locker.ServiceName is { } s ? $"{Locker.Kind} ({s})" : Locker.Kind;
    public string Path { get; }
}

/// <summary>One processor core in the Processor Cores picker.</summary>
public sealed class CoreChoice : ObservableObject
{
    public CoreChoice(int index, bool on) { Index = index; _isChecked = on; }
    public int Index { get; }
    public string Label => $"Core {Index + 1}";
    private bool _isChecked;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }
}

/// <summary>
/// Task Manager (Ted, 2026-11-27): every running process as a parent and child tree (or a flat list) with processor, memory,
/// disk, GPU and network use, search, a details pane (path, command line, publisher and signature, account, services, startup,
/// priority, processor cores, recent use and Resource Watch history), End Process and End Process Tree, Suspend and Resume,
/// every network connection, and which program is locking a file. Numbers come from Resource Watch's sampler (one timer for
/// both tools), and only while this page is open: nothing is read in the background otherwise.
/// </summary>
public sealed class TaskManagerViewModel : ObservableObject, ILoadOnFirstVisit, IFileDropTarget
{
    private readonly Action<string> _navigate;
    private readonly Dictionary<(int, long), ProcessRow> _rows = new();
    private readonly SystemUsage _usage = new();
    private ResourceWatcher.LiveSubscription? _subscription;
    private Dictionary<int, List<ServiceInProcess>> _services = new();
    private DateTime _servicesRead = DateTime.MinValue;
    private Dictionary<int, (ulong Sent, ulong Received)>? _lastTcp;
    private DateTime _lastTcpAt;
    private Dictionary<string, string> _startup = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Description, string Publisher)> _fileInfo = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<(int, long)> _suspended = new();
    private HashSet<string> _flagged = new();
    private DateTime _flagsRead = DateTime.MinValue;

    private readonly Action<string> _showInResourceWatch;

    public TaskManagerViewModel(Action<string> navigate, Action<string> showInResourceWatch)
    {
        _navigate = navigate;
        _showInResourceWatch = showInResourceWatch;
        foreach (var c in Columns) c.Owner = this;
        _flatList = Settings.Current.TaskManagerFlatList;
        EndCommand = new RelayCommand(() => EndAsync(tree: false), () => Targets().Count > 0);
        EndTreeCommand = new RelayCommand(() => EndAsync(tree: true), () => Targets().Count > 0);
        SuspendCommand = new RelayCommand(() => SuspendAsync(true), () => Targets().Any(r => !r.IsSuspended));
        ResumeCommand = new RelayCommand(() => SuspendAsync(false), () => Targets().Any(r => r.IsSuspended));
        OpenLocationCommand = new RelayCommand(() => { if (Selected is { HasPath: true } r) Elevation.ShowInExplorer(r.Path); }, () => Selected?.HasPath == true);
        SearchOnlineCommand = new RelayCommand(() =>
        {
            if (Selected is { } r) Shell.OpenUrl("https://duckduckgo.com/?q=" + Uri.EscapeDataString($"\"{r.Name}\" process"));
        }, () => Selected is not null);
        CopyPathCommand = new RelayCommand(() => ClipboardHelper.CopyOrExplain(Selected!.Path), () => Selected?.HasPath == true);
        CopyCommandLineCommand = new RelayCommand(() => ClipboardHelper.CopyOrExplain(Details?.CommandLine ?? ""), () => Details?.CommandLine is { Length: > 0 });
        ShowConnectionsCommand = new RelayCommand(() =>
        {
            if (Selected is null) return;
            ConnectionFilter = Selected.Pid.ToString(CultureInfo.InvariantCulture);
            Segment = 2;
        }, () => Selected is not null);
        ShowHistoryCommand = new RelayCommand(() =>
        {
            if (Selected is { AppId.Length: > 0 } r) _showInResourceWatch(r.AppId);
            else _navigate("resources");
        });
        OpenStartupCommand = new RelayCommand(() => _navigate("startup"));
        OpenBootTimerCommand = new RelayCommand(() => _navigate("boottimer"));
        ToggleExpandCommand = new RelayCommand<ProcessRow>(r => { r.IsExpanded = !r.IsExpanded; Arrange(); });
        ExpandAllCommand = new RelayCommand(() => { foreach (var r in _rows.Values) r.IsExpanded = true; Arrange(); });
        CollapseAllCommand = new RelayCommand(() => { foreach (var r in _rows.Values) r.IsExpanded = false; Arrange(); });
        ApplyPriorityCommand = new RelayCommand<ProcessPriority>(p => SetPriority(p));
        ApplyCoresCommand = new RelayCommand(ApplyCores, () => Selected is not null && Cores.Any(c => c.IsChecked));
        AllCoresCommand = new RelayCommand(() => { foreach (var c in Cores) c.IsChecked = true; });
        PickFilesCommand = new RelayCommand(PickFiles);
        PickFolderCommand = new RelayCommand(PickFolder);
        AskToCloseCommand = new RelayCommand(AskToCloseAsync, () => Lockers.Count > 0 && !IsBusy);
        EndLockerCommand = new RelayCommand(EndLockersAsync, () => LockerTargets().Count > 0 && !IsBusy);
        ShowLockerCommand = new RelayCommand(() =>
        {
            if (LockerTargets().FirstOrDefault() is not { } l) return;
            Segment = 0;
            Filter = "";
            SelectByPid?.Invoke(l.Pid);
        }, () => LockerTargets().Count > 0);
        RecheckCommand = new RelayCommand(() => CheckLocksAsync(_lockPaths), () => _lockPaths.Count > 0 && !IsBusy);
        ToggleReplaceCommand = new RelayCommand(ToggleReplace);
    }

    // ---- Page lifetime ----------------------------------------------------------------------------------------------------

    public void EnsureLoaded() => _ = ReadStartupAsync();

    /// <summary>The view calls this when the page is shown and hidden: samples are only taken while someone is looking.</summary>
    public void SetVisible(bool visible)
    {
        if (visible && _subscription is null)
        {
            _usage.CpuPercent();
            _subscription = TaskManagerTools.Watcher.Subscribe(OnSample, Every);
        }
        else if (!visible && _subscription is not null)
        {
            _subscription.Dispose();
            _subscription = null;
        }
    }

    // ---- Segments ----------------------------------------------------------------------------------------------------

    private int _segment;
    /// <summary>0 Processes, then A to Z: 1 Locked Files, 2 Network, 3 Options.</summary>
    public int Segment
    {
        get => _segment;
        set
        {
            if (!Set(ref _segment, value)) return;
            OnPropertyChanged(nameof(ShowProcesses));
            OnPropertyChanged(nameof(ShowLocks));
            OnPropertyChanged(nameof(ShowNetwork));
            OnPropertyChanged(nameof(ShowOptions));
            if (value == 3) RefreshRemembered();
        }
    }
    public bool ShowProcesses { get => Segment == 0; set { if (value) Segment = 0; } }
    public bool ShowLocks { get => Segment == 1; set { if (value) Segment = 1; } }
    public bool ShowNetwork { get => Segment == 2; set { if (value) Segment = 2; } }
    public bool ShowOptions { get => Segment == 3; set { if (value) Segment = 3; } }

    // ---- Summary tiles ---------------------------------------------------------------------------------------------------

    private string _cpuTotal = "", _memoryTotal = "", _diskTotal = "", _gpuTotal = "", _netTotal = "", _processCount = "";
    public string CpuTotal { get => _cpuTotal; private set => Set(ref _cpuTotal, value); }
    public string MemoryTotal { get => _memoryTotal; private set => Set(ref _memoryTotal, value); }
    public string DiskTotal { get => _diskTotal; private set => Set(ref _diskTotal, value); }
    public string GpuTotal { get => _gpuTotal; private set => Set(ref _gpuTotal, value); }
    public string NetTotal { get => _netTotal; private set => Set(ref _netTotal, value); }
    public string ProcessCount { get => _processCount; private set => Set(ref _processCount, value); }
    public RollingValues CpuGraph { get; } = new(RollingValues.GraphPoints);
    public RollingValues MemoryGraph { get; } = new(RollingValues.GraphPoints);
    public RollingValues DiskGraph { get; } = new(RollingValues.GraphPoints);
    public RollingValues GpuGraph { get; } = new(RollingValues.GraphPoints);
    public RollingValues NetGraph { get; } = new(RollingValues.GraphPoints);
    private int _graphVersion;
    /// <summary>Changes after every sample so the graphs redraw.</summary>
    public int GraphVersion { get => _graphVersion; private set => Set(ref _graphVersion, value); }
    private bool _gpuAvailable = true;
    public bool GpuAvailable { get => _gpuAvailable; private set => Set(ref _gpuAvailable, value); }
    private bool _waiting = true;
    /// <summary>True until the first numbers arrive (about 5 seconds after opening).</summary>
    public bool Waiting { get => _waiting; private set => Set(ref _waiting, value); }

    public static string Rate(double bytesPerSecond) =>
        bytesPerSecond < 1024 ? (bytesPerSecond < 1 ? "0 KB/s" : "<1 KB/s") : ByteSize.Format((long)bytesPerSecond) + "/s";

    // ---- Sampling -------------------------------------------------------------------------------------------------------

    /// <summary>From the sampler's thread: the extra reads (network, services) happen here too, then the page updates once.</summary>
    private void OnSample(LiveSnapshot snapshot)
    {
        // Update Speed (Ted, 2026-12-19/20): Every Second and Every 2 Seconds use each sample, Every 6 Seconds every third, Paused none after the first.
        var oneIn = UpdateSpeeds.OneIn(UpdateSpeed);
        var n = Interlocked.Increment(ref _samplesSeen);
        if (n > 1 && (oneIn == 0 || n % oneIn != 0)) return;
        var connections = ProcessNetwork.List();
        var tcp = ProcessNetwork.TcpBytes(connections);
        var now = DateTime.UtcNow;
        Dictionary<int, double>? rates = null;
        if (tcp is not null && _lastTcp is not null)
        {
            var seconds = Math.Max(1, (now - _lastTcpAt).TotalSeconds);
            rates = new();
            foreach (var (pid, t) in tcp)
                if (_lastTcp.TryGetValue(pid, out var before) && t.Sent >= before.Sent && t.Received >= before.Received)
                    rates[pid] = (t.Sent - before.Sent + t.Received - before.Received) / seconds;
                else rates[pid] = 0;
        }
        _lastTcp = tcp;
        _lastTcpAt = now;
        Dictionary<int, List<ServiceInProcess>>? services = null;
        if (now - _servicesRead > TimeSpan.FromSeconds(30))
        {
            services = ProcessDetails.ServicesByProcess();
            _servicesRead = now;
        }
        var cpu = _usage.CpuPercent();
        var memory = SystemUsage.Memory();
        HashSet<string>? flagged = null;
        if (now - _flagsRead > TimeSpan.FromMinutes(1))
        {
            try { flagged = TaskManagerFeed.FlaggedIds(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            _flagsRead = now;
        }
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (flagged is not null) _flagged = flagged;
            Apply(snapshot, connections, rates, tcp is not null, services, cpu, memory);
        });
    }

    private void Apply(LiveSnapshot snapshot, List<NetConnection> connections, Dictionary<int, double>? rates, bool admin,
        Dictionary<int, List<ServiceInProcess>>? services, double? cpu, (ulong Used, ulong Total, int Percent)? memory)
    {
        if (_subscription is null) return; // the page closed while this was on its way
        if (services is not null) _services = services;
        var counts = connections.GroupBy(c => c.Pid).ToDictionary(g => g.Key, g => g.Count());
        var seen = new HashSet<(int, long)>();
        var added = new List<ProcessRow>();
        foreach (var p in snapshot.Processes)
        {
            seen.Add(p.Key);
            if (!_rows.TryGetValue(p.Key, out var row))
            {
                row = new ProcessRow(p);
                _rows[p.Key] = row;
                added.Add(row);
            }
            double? net = rates is null ? null : rates.GetValueOrDefault(p.Pid);
            row.Update(p, net, counts.GetValueOrDefault(p.Pid));
            row.IsSuspended = _suspended.Contains(p.Key);
            row.Flagged = _flagged.Contains(row.AppId);
        }
        bool changed = added.Count > 0;
        foreach (var gone in _rows.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _rows.Remove(gone);
            _suspended.Remove(gone);
            changed = true;
        }
        foreach (var row in _rows.Values)
            if (row.Name.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase) && _services.TryGetValue(row.Pid, out var list))
                row.Description = "Service Host: " + string.Join(", ", list.Select(s => s.DisplayName));
        if (added.Count > 0) DescribeAsync(added);

        // Summary.
        if (cpu is { } c) CpuGraph.Add(c);
        CpuTotal = cpu is { } cc ? $"{cc:0}%" : "";
        if (memory is { } m)
        {
            MemoryGraph.Add(m.Percent);
            MemoryTotal = $"{m.Percent}% of {ByteSize.Format((long)m.Total)}";
        }
        var disk = snapshot.Processes.Sum(p => p.ReadsPerSecond + p.WritesPerSecond);
        DiskGraph.Add(disk);
        DiskTotal = Rate(disk);
        GpuAvailable = snapshot.GpuAvailable;
        var gpu = Math.Min(100, snapshot.Processes.Count == 0 ? 0 : snapshot.Processes.Max(p => p.Gpu));
        GpuGraph.Add(gpu);
        GpuTotal = snapshot.GpuAvailable ? $"{gpu:0}%" : "Not Available";
        if (rates is not null)
        {
            var net = rates.Values.Sum();
            NetGraph.Add(net);
            NetTotal = Rate(net);
        }
        else
        {
            NetGraph.Add(connections.Count(x => x.State == "Established"));
            NetTotal = admin ? "Measuring…" : $"{connections.Count(x => x.State == "Established")} connections";
        }
        ProcessCount = snapshot.Processes.Count == 1 ? "1 process" : $"{snapshot.Processes.Count} processes";
        GraphVersion++;
        Waiting = false;

        // Network segment.
        var names = _rows.Values.GroupBy(r => r.Pid).ToDictionary(g => g.Key, g => g.First());
        AllConnections = connections
            .Select(x => new ConnectionRow(x, names.TryGetValue(x.Pid, out var r) ? r.Name : x.Pid == 4 ? "System" : $"Process {x.Pid}")
            { Icon = names.TryGetValue(x.Pid, out var rr) ? rr.Icon : null })
            .OrderBy(x => x.Program, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Local, StringComparer.Ordinal).ToList();
        FilterConnections();

        if (changed || SortMember != "Name") Arrange();
        if (Selected is not null && !_rows.ContainsKey(Selected.Key)) Selected = null;
        OnPropertyChanged(nameof(Summary));
        if (Selected is not null) OnPropertyChanged(nameof(SelectedGraphs));
    }

    /// <summary>Descriptions, publishers, icons and command lines for new processes, read once each in the background.</summary>
    private async void DescribeAsync(List<ProcessRow> rows)
    {
        var info = await Task.Run(() => rows.Select(r =>
        {
            (string, string)? file = null;
            if (r.HasPath && !_fileInfo.ContainsKey(r.Path))
            {
                try
                {
                    var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(r.Path);
                    file = ((v.FileDescription ?? "").Trim(), (v.CompanyName ?? "").Trim());
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { file = ("", ""); }
            }
            string? commandLine = null;
            try { commandLine = ProcessDetails.Read(r.Pid, r.Path, _services).CommandLine; }
            catch (Exception e) when (e is SystemException) { }
            return (Row: r, File: file, CommandLine: commandLine);
        }).ToList());
        foreach (var (row, file, commandLine) in info)
        {
            if (file is { } f) _fileInfo[row.Path] = f;
            if (row.HasPath && _fileInfo.TryGetValue(row.Path, out var known))
            {
                if (row.Description.Length == 0) row.Description = known.Description;
                row.Publisher = known.Publisher;
            }
            row.CommandLine = commandLine;
            if (_startup.TryGetValue(row.Path, out var s)) row.Startup = s;
        }
        FileIcons.LoadInto(rows.Where(r => r.HasPath).ToList(), r => r.Path, (r, icon) => r.Icon = icon);
        if (Filter.Length > 0) Arrange();
    }

    /// <summary>Which programs start with Windows, and Boot Timer's impact for them if it measured one.</summary>
    private async Task ReadStartupAsync()
    {
        _startup = await Task.Run(() =>
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, BootImpact> impact = new(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var i in BootTimer.Load(BootProbe.StateFile).Last?.Items ?? new())
                    if (i.Path.Length > 0) impact[i.Path] = i.Impact;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
            try
            {
                foreach (var item in StartupManager.List())
                    if (item.Enabled && item.FilePath is { Length: > 0 } path)
                        map[path] = impact.TryGetValue(path, out var i) && i != BootImpact.None
                            ? $"Starts with Windows ({i} Impact)" : "Starts with Windows";
            }
            catch (Exception e) when (e is SystemException) { }
            return map;
        });
        foreach (var row in _rows.Values) row.Startup = _startup.GetValueOrDefault(row.Path, "");
    }

    // ---- Table: tree, list, search, sort --------------------------------------------------------------------------------

    public ObservableCollection<ProcessRow> Rows { get; } = new();

    private bool _flatList;
    public bool FlatList
    {
        get => _flatList;
        set
        {
            if (!Set(ref _flatList, value)) return;
            OnPropertyChanged(nameof(TreeView));
            Settings.Current.TaskManagerFlatList = value;
            Settings.Current.Save();
            Arrange();
        }
    }
    public bool TreeView { get => !FlatList; set => FlatList = !value; }

    // ---- Focus on one kind of use (Ted, 2026-12-07) ------------------------------------------------------------------------
    // Clicking a summary tile shows only the processes using that right now, busiest first, as one list: Processor, Disk,
    // Graphics and Network leave out the ones at zero; Memory keeps every process, highest first. Clicking it again shows all.

    private UsageFocus? _focus;
    public UsageFocus? Focus
    {
        get => _focus;
        set
        {
            if (!Set(ref _focus, value)) return;
            if (value is { } f)
            {
                SortMember = FocusMember(f);
                SortDescending = true;
                Segment = 0;
                SortChanged?.Invoke();
            }
            foreach (var n in new[] { nameof(FocusCpu), nameof(FocusMemory), nameof(FocusDisk), nameof(FocusGpu), nameof(FocusNet), nameof(IsFocused) })
                OnPropertyChanged(n);
            Arrange();
        }
    }
    public bool IsFocused => _focus is not null;
    public bool FocusCpu { get => _focus == UsageFocus.Cpu; set => Toggle(UsageFocus.Cpu, value); }
    public bool FocusMemory { get => _focus == UsageFocus.Memory; set => Toggle(UsageFocus.Memory, value); }
    public bool FocusDisk { get => _focus == UsageFocus.Disk; set => Toggle(UsageFocus.Disk, value); }
    public bool FocusGpu { get => _focus == UsageFocus.Gpu; set => Toggle(UsageFocus.Gpu, value); }
    public bool FocusNet { get => _focus == UsageFocus.Net; set => Toggle(UsageFocus.Net, value); }
    private void Toggle(UsageFocus f, bool on) => Focus = on ? f : _focus == f ? null : _focus;

    /// <summary>The sort changed from here (a tile), so the view moves the column arrow.</summary>
    public event Action? SortChanged;

    public static string FocusMember(UsageFocus f) => f switch
    {
        UsageFocus.Cpu => "Cpu",
        UsageFocus.Memory => "Memory",
        UsageFocus.Disk => "Disk",
        UsageFocus.Gpu => "Gpu",
        _ => "Net",
    };

    /// <summary>Whether a row is using the focused kind right now (Memory: every row).</summary>
    public static bool InFocus(ProcessRow r, UsageFocus? f) => f switch
    {
        null or UsageFocus.Memory => true,
        UsageFocus.Cpu => r.Cpu > 0,
        UsageFocus.Disk => r.Disk > 0,
        UsageFocus.Gpu => r.Gpu > 0,
        _ => (r.Net ?? 0) > 0 || r.Connections > 0,
    };

    private static string FocusWords(UsageFocus f) => f switch
    {
        UsageFocus.Cpu => "using the processor now, busiest first",
        UsageFocus.Memory => "by memory, most first",
        UsageFocus.Disk => "reading or writing the disk now, busiest first",
        UsageFocus.Gpu => "using the graphics processor now, busiest first",
        _ => (Elevation.IsAdministrator ? "sending or receiving now" : "with network connections open") + ", busiest first",
    };

    /// <summary>Opens on one program (Resource Watch's End Program hands off here, Ted 2026-12-26): the Programs list, searched for it.</summary>
    public void ShowProgram(string name)
    {
        Segment = 0;
        Filter = name;
    }

    private string _filter = "";
    public string Filter { get => _filter; set { if (Set(ref _filter, value ?? "")) Arrange(); } }

    /// <summary>The column the table is sorted by and which way. Name A to Z out of the box.</summary>
    public string SortMember { get; private set; } = "Name";
    public bool SortDescending { get; private set; }

    /// <summary>A column header was clicked: the view passes its sort name.</summary>
    public void SortBy(string member)
    {
        if (SortMember == member) SortDescending = !SortDescending;
        else
        {
            SortMember = member;
            SortDescending = member is "Cpu" or "Memory" or "Disk" or "Gpu" or "Net"; // biggest first, as people look for them
        }
        Arrange();
    }

    private int Compare(ProcessRow a, ProcessRow b)
    {
        int c = SortMember switch
        {
            "Pid" => a.Pid.CompareTo(b.Pid),
            "Cpu" => a.Cpu.CompareTo(b.Cpu),
            "Memory" => a.Memory.CompareTo(b.Memory),
            "Disk" => a.Disk.CompareTo(b.Disk),
            "Gpu" => a.Gpu.CompareTo(b.Gpu),
            "Net" => (a.Net ?? a.Connections).CompareTo(b.Net ?? b.Connections),
            "Description" => string.Compare(a.Description, b.Description, StringComparison.OrdinalIgnoreCase),
            "Publisher" => string.Compare(a.Publisher, b.Publisher, StringComparison.OrdinalIgnoreCase),
            "Status" => string.Compare(a.Status, b.Status, StringComparison.OrdinalIgnoreCase),
            _ => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase),
        };
        if (SortDescending) c = -c;
        return c != 0 ? c : SortMember == "Name" ? a.Pid.CompareTo(b.Pid) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
    }

    public bool Matches(ProcessRow r)
    {
        if (!InFocus(r, _focus)) return false;
        if (Filter.Length == 0) return true;
        foreach (var word in Filter.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (!(r.Name.Contains(word, StringComparison.OrdinalIgnoreCase) || r.Path.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                  r.Description.Contains(word, StringComparison.OrdinalIgnoreCase) || r.Publisher.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                  (r.CommandLine?.Contains(word, StringComparison.OrdinalIgnoreCase) ?? false) ||
                  r.Pid.ToString(CultureInfo.InvariantCulture) == word))
                return false;
        return true;
    }

    /// <summary>Puts the rows in the order shown. Rows are moved, never replaced, so the highlighted ones stay highlighted.</summary>
    public void Arrange()
    {
        List<ProcessRow> target;
        if (FlatList || _focus is not null) // a tile's focus is always one list, busiest first
        {
            target = _rows.Values.Where(Matches).ToList();
            target.Sort(Compare);
            foreach (var r in target) { r.Depth = 0; r.HasChildren = false; }
        }
        else
        {
            var roots = ProcessTree.Build(_rows.Values, r => r.Pid, r => r.ParentPid, r => r.Created, r => r.Name);
            void Resort(List<ProcessNode<ProcessRow>> list)
            {
                list.Sort((a, b) => Compare(a.Item, b.Item));
                foreach (var n in list) Resort(n.Children);
            }
            Resort(roots);
            if (Filter.Length == 0 && _focus is null)
            {
                target = new();
                foreach (var n in ProcessTree.Flatten(roots, r => r.IsExpanded))
                {
                    n.Item.Depth = n.Depth;
                    n.Item.HasChildren = n.Children.Count > 0;
                    target.Add(n.Item);
                }
            }
            else
            {
                // A search shows each match with the processes above it, so its place in the tree stays clear.
                var keep = new HashSet<ProcessRow>();
                void Mark(ProcessNode<ProcessRow> n)
                {
                    if (Matches(n.Item))
                        for (var p = n; p is not null && keep.Add(p.Item); p = p.Parent) { }
                    foreach (var c in n.Children) Mark(c);
                }
                foreach (var r in roots) Mark(r);
                target = new();
                foreach (var n in ProcessTree.Flatten(roots, _ => true))
                {
                    if (!keep.Contains(n.Item)) continue;
                    n.Item.Depth = n.Depth;
                    n.Item.HasChildren = n.Children.Count > 0;
                    target.Add(n.Item);
                }
            }
        }
        ListSync.Apply(Rows, target);
        OnPropertyChanged(nameof(Summary));
    }

    public string Summary
    {
        get
        {
            if (Waiting) return "Reading what's running…";
            var shown = Rows.Count;
            var all = _rows.Count;
            var text = _focus is { } f
                ? $"{shown} of {all} processes, {FocusWords(f)}{(Filter.Length > 0 ? ", that match the search" : "")}. Click the tile again to show them all."
                : Filter.Length > 0 ? $"{shown} of {all} processes match the search." : $"{all} processes running.";
            if (!Elevation.IsAdministrator) text += " Some details of Windows' and other accounts' processes need administrator rights.";
            return text;
        }
    }

    // ---- Selection and actions ----------------------------------------------------------------------------------------

    /// <summary>Rows highlighted with Ctrl-click, Shift-click or a drag; the buttons and right-click menu act on all of them.</summary>
    public IReadOnlyList<ProcessRow> Highlighted { get; set; } = Array.Empty<ProcessRow>();
    private List<ProcessRow> Targets() => Highlighted.Count > 0 ? Highlighted.ToList() : Selected is null ? new() : new() { Selected };

    /// <summary>The view highlights a row by number (Show in Processes from the Locked Files segment).</summary>
    public Action<int>? SelectByPid { get; set; }

    private ProcessRow? _selected;
    public ProcessRow? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(SelectedGraphs));
            _ = LoadDetailsAsync(value);
        }
    }
    public bool HasSelection => Selected is not null;
    /// <summary>Raised for the details graphs to redraw.</summary>
    public ProcessRow? SelectedGraphs => Selected;

    private ProcessDetailsInfo? _details;
    public ProcessDetailsInfo? Details
    {
        get => _details;
        private set
        {
            Set(ref _details, value);
            foreach (var p in new[] { nameof(DetailPath), nameof(DetailCommandLine), nameof(DetailUser), nameof(DetailStarted),
                         nameof(DetailDescription), nameof(DetailPublisher), nameof(DetailVersion), nameof(DetailServices), nameof(HasServices),
                         nameof(DetailStartup), nameof(HasStartup), nameof(PriorityText), nameof(SelectedPriority), nameof(IsCritical), nameof(RememberPriority),
                         nameof(RememberCores), nameof(CoresText), nameof(DetailSignature) })
                OnPropertyChanged(p);
        }
    }

    private static string Hidden => Elevation.IsAdministrator ? "Windows didn't share this." : "Windows only shares this with administrators.";
    public string DetailPath => Selected?.HasPath == true ? Selected.Path : Details is null ? "" : Hidden;
    public string DetailCommandLine => Details?.CommandLine ?? (Details is null ? "" : Hidden);
    public string DetailUser => Details?.User is { } u ? u + (Details.Elevated == true ? " (as administrator)" : "") : Details is null ? "" : Hidden;
    public string DetailStarted => Details?.Started is { } s ? s.ToString("g", CultureInfo.CurrentCulture) : "";
    public string DetailDescription => Details?.Description ?? "";
    public string DetailPublisher => Details?.Company ?? "";
    public string DetailVersion => Details?.Version ?? "";
    public string DetailServices => Details is null ? "" : string.Join("\n", Details.Services.Select(s => $"{s.DisplayName} ({s.Name})"));
    public bool HasServices => Details?.Services.Count > 0;
    public string DetailStartup => Selected?.Startup ?? "";
    public bool HasStartup => DetailStartup.Length > 0;
    public bool IsCritical => Details?.Critical == true || Selected is { } r && ProcessControl.WindowsCritical.Contains(r.Name);

    private string _signature = "";
    /// <summary>Who signed the program file, from Resource Watch's program list (it checks signatures once per program).</summary>
    public string DetailSignature { get => _signature; private set => Set(ref _signature, value); }

    private async Task LoadDetailsAsync(ProcessRow? row)
    {
        if (row is null) { Details = null; Cores.Clear(); return; }
        var services = _services;
        var info = await Task.Run(() => ProcessDetails.Read(row.Pid, row.HasPath ? row.Path : null, services));
        var affinity = await Task.Run(() => ProcessControl.GetAffinity(row.Pid));
        if (Selected != row) return;
        DetailSignature = TaskManagerFeed.SignatureOf(row.AppId);
        _ = LoadHistoryAsync(row);
        Cores.Clear();
        int count = Math.Min(Environment.ProcessorCount, 64);
        for (int i = 0; i < count; i++) Cores.Add(new CoreChoice(i, affinity is not { } a || (a.Process & (1UL << i)) != 0));
        CanSetCores = affinity is not null;
        _coresMask = affinity?.Process;
        Details = info;
    }

    /// <summary>The last 6 hours from Resource Watch (per minute), when it has been recording.</summary>
    public RollingValues LongCpu { get; private set; } = new(360);
    private string _historyNote = "";
    public string HistoryNote { get => _historyNote; private set => Set(ref _historyNote, value); }
    private bool _hasLongHistory;
    public bool HasLongHistory { get => _hasLongHistory; private set => Set(ref _hasLongHistory, value); }

    private async Task LoadHistoryAsync(ProcessRow row)
    {
        var minutes = await Task.Run(() => TaskManagerFeed.RecentMinutes(row.AppId, 6));
        if (Selected != row) return;
        var values = new RollingValues(360);
        foreach (var m in minutes) values.Add(m.Cpu);
        LongCpu = values;
        OnPropertyChanged(nameof(LongCpu));
        HasLongHistory = minutes.Count > 1;
        HistoryNote = minutes.Count > 1
            ? $"Processor, last {Math.Max(1, (int)Math.Round((DateTime.UtcNow - minutes[0].Utc).TotalHours))} hours (Resource Watch)"
            : TaskManagerTools.Watcher.IsRecording ? "Resource Watch has no history for this program yet."
            : "Turn on Resource Watch to keep hours and days of use for every program.";
    }

    // ---- End, Suspend, Resume ------------------------------------------------------------------------------------------

    private async Task EndAsync(bool tree)
    {
        var picked = Targets();
        if (picked.Count == 0) return;
        var list = picked.ToList();
        if (tree)
        {
            var roots = ProcessTree.Build(_rows.Values, r => r.Pid, r => r.ParentPid, r => r.Created, r => r.Name);
            var nodes = Walk(roots).Where(n => picked.Contains(n.Item)).ToList();
            list = nodes.SelectMany(ProcessTree.EndOrder).Distinct().ToList();
        }
        var refused = list.Select(r => ProcessControl.Refusal(r.Pid, r.Name)).OfType<string>().Distinct().ToList();
        var allowed = list.Where(r => ProcessControl.Refusal(r.Pid, r.Name) is null).ToList();
        if (allowed.Count == 0)
        {
            Dialogs.Info(refused.FirstOrDefault() ?? "Nothing to end.", "Can't End This Process");
            return;
        }
        var names = string.Join(", ", allowed.Take(5).Select(r => r.Name)) + (allowed.Count > 5 ? $" and {allowed.Count - 5} more" : "");
        var what = tree ? $"End {names} and everything it started?" : allowed.Count == 1 ? $"End {names}?" : $"End these {allowed.Count} processes: {names}?";
        if (!Dialogs.Delete(what, tree ? "End Process Tree" : "End Process",
                "Anything not saved in them is lost. Programs usually close more safely with their own Close or Exit.")) return;
        var results = await Task.Run(() => allowed.Select(r => ProcessControl.End(r.Pid, r.Created, r.Name)).ToList());
        Report(results, "Ended", "end");
    }

    private static IEnumerable<ProcessNode<ProcessRow>> Walk(IEnumerable<ProcessNode<ProcessRow>> nodes)
    {
        foreach (var n in nodes)
        {
            yield return n;
            foreach (var c in Walk(n.Children)) yield return c;
        }
    }

    private async Task SuspendAsync(bool suspend)
    {
        var picked = Targets().Where(r => r.IsSuspended != suspend).ToList();
        if (picked.Count == 0) return;
        if (suspend && !Dialogs.Confirm($"Pause {string.Join(", ", picked.Take(5).Select(r => r.Name))}{(picked.Count > 5 ? " and more" : "")}? " +
                "A paused program stops answering until you Resume it here (or restart the PC).", "Suspend")) return;
        var results = await Task.Run(() => picked.Select(r => suspend
            ? ProcessControl.Suspend(r.Pid, r.Created, r.Name) : ProcessControl.Resume(r.Pid, r.Created, r.Name)).ToList());
        foreach (var (row, result) in picked.Zip(results))
        {
            if (!result.Done) continue;
            if (suspend) _suspended.Add(row.Key); else _suspended.Remove(row.Key);
            row.IsSuspended = suspend;
        }
        Report(results, suspend ? "Suspended" : "Resumed", suspend ? "suspend" : "resume");
    }

    private static void Report(List<ControlResult> results, string done, string verb)
    {
        foreach (var r in results)
            ActivityLog.Write("Task Manager", r.Done ? $"{done} {r.Name} ({r.Pid})" : $"Couldn't {verb} {r.Name} ({r.Pid}): {r.Problem}");
        var failed = results.Where(r => !r.Done).ToList();
        if (failed.Count == 0) return;
        var text = string.Join("\n", failed.Take(8).Select(r => "•  " + r.Problem));
        if (failed.Any(r => r.Problem?.Contains("administrator") == true) && !Elevation.IsAdministrator)
            Elevation.OfferRestart($"Kodiak Cleaner couldn't {verb} some processes:\n\n{text}");
        else Dialogs.Error(text, $"Couldn't {char.ToUpper(verb[0])}{verb[1..]} Everything");
    }

    public ICommand EndCommand { get; }
    public ICommand EndTreeCommand { get; }
    public ICommand SuspendCommand { get; }
    public ICommand ResumeCommand { get; }
    public ICommand OpenLocationCommand { get; }
    public ICommand SearchOnlineCommand { get; }
    public ICommand CopyPathCommand { get; }
    public ICommand CopyCommandLineCommand { get; }
    public ICommand ShowConnectionsCommand { get; }
    public ICommand ShowHistoryCommand { get; }
    public ICommand OpenStartupCommand { get; }
    public ICommand OpenBootTimerCommand { get; }
    public ICommand ToggleExpandCommand { get; }
    public ICommand ExpandAllCommand { get; }
    public ICommand CollapseAllCommand { get; }

    // ---- Priority and processor cores ----------------------------------------------------------------------------------

    /// <summary>Lowest to highest: a scale, not A to Z. Realtime is never offered.</summary>
    public IReadOnlyList<PriorityChoice> Priorities { get; } = new[]
    {
        ProcessPriority.Low, ProcessPriority.BelowNormal, ProcessPriority.Normal, ProcessPriority.AboveNormal, ProcessPriority.High,
    }.Select(p => new PriorityChoice(p)).ToList();

    /// <summary>The drop-down's choice: picking another one changes the process's priority at once.</summary>
    public PriorityChoice? SelectedPriority
    {
        get => Priorities.FirstOrDefault(p => p.Value == Details?.Priority);
        set { if (value is not null && Details is not null && value.Value != Details.Priority) SetPriority(value.Value); }
    }

    public string PriorityText => Details?.Priority is { } p ? ProcessRules.PriorityName(p) : Details is null ? "" : "Unknown";
    public ICommand ApplyPriorityCommand { get; }

    private void SetPriority(ProcessPriority priority)
    {
        if (Selected is not { } row) return;
        var result = ProcessControl.SetPriority(row.Pid, row.Created, row.Name, priority);
        Report(new() { result }, $"Set the priority to {ProcessRules.PriorityName(priority)} for", "change the priority of");
        if (result.Done && RememberPriority) Remember(row, priority, null, setPriority: true, setAffinity: false);
        _ = LoadDetailsAsync(row);
    }

    public bool RememberPriority
    {
        get => Selected is { HasPath: true } r && ProcessRules.For(Settings.Current.TaskManagerRules, r.Path)?.Priority is not null;
        set
        {
            if (Selected is not { HasPath: true } row) return;
            Remember(row, value ? Details?.Priority is { } p and not ProcessPriority.Realtime ? p : ProcessPriority.Normal : null, null, setPriority: true, setAffinity: false);
            OnPropertyChanged();
        }
    }

    public ObservableCollection<CoreChoice> Cores { get; } = new();
    private bool _canSetCores;
    public bool CanSetCores { get => _canSetCores; private set => Set(ref _canSetCores, value); }
    private ulong? _coresMask;
    public string CoresText => _coresMask is { } m ? ProcessRules.CoresText(m, Environment.ProcessorCount) : Details is null ? "" : "Unknown";
    public bool ManyCores => Environment.ProcessorCount > 64;
    public ICommand ApplyCoresCommand { get; }
    public ICommand AllCoresCommand { get; }

    private ulong CheckedMask() => Cores.Where(c => c.IsChecked).Aggregate(0UL, (m, c) => m | (1UL << c.Index));

    private void ApplyCores()
    {
        if (Selected is not { } row) return;
        var mask = CheckedMask();
        var result = ProcessControl.SetAffinity(row.Pid, row.Created, row.Name, mask);
        Report(new() { result }, $"Set the processor cores ({ProcessRules.CoresText(mask, Environment.ProcessorCount)}) for", "change the processor cores of");
        if (result.Done && RememberCores) Remember(row, null, mask, setPriority: false, setAffinity: true);
        _ = LoadDetailsAsync(row);
    }

    public bool RememberCores
    {
        get => Selected is { HasPath: true } r && ProcessRules.For(Settings.Current.TaskManagerRules, r.Path)?.Affinity is not null;
        set
        {
            if (Selected is not { HasPath: true } row) return;
            Remember(row, null, value ? CheckedMask() : null, setPriority: false, setAffinity: true);
            OnPropertyChanged();
        }
    }

    private void Remember(ProcessRow row, ProcessPriority? priority, ulong? affinity, bool setPriority, bool setAffinity)
    {
        Settings.Current.TaskManagerRules = ProcessRules.With(Settings.Current.TaskManagerRules, row.Path, priority, affinity, setPriority, setAffinity);
        Settings.Current.Save();
        ActivityLog.Write("Task Manager", ProcessRules.For(Settings.Current.TaskManagerRules, row.Path) is { } r
            ? $"Remembering {row.Name}'s {(setPriority ? "priority" : "processor cores")}" : $"No longer remembering settings for {row.Name}");
        TaskManagerTools.UpdateListening();
    }

    // ---- Network segment ----------------------------------------------------------------------------------------------

    private List<ConnectionRow> AllConnections { get; set; } = new();
    public ObservableCollection<ConnectionRow> Connections { get; } = new();
    private string _connectionFilter = "";
    public string ConnectionFilter { get => _connectionFilter; set { if (Set(ref _connectionFilter, value ?? "")) FilterConnections(); } }
    public string ConnectionSummary { get; private set; } = "";
    public bool NetworkNeedsAdmin => !Elevation.IsAdministrator;

    private void FilterConnections()
    {
        var words = ConnectionFilter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var shown = AllConnections.Where(c => words.All(w =>
            c.Program.Contains(w, StringComparison.OrdinalIgnoreCase) || c.Local.Contains(w, StringComparison.OrdinalIgnoreCase) ||
            c.Remote.Contains(w, StringComparison.OrdinalIgnoreCase) || c.Where.Contains(w, StringComparison.OrdinalIgnoreCase) ||
            c.State.Contains(w, StringComparison.OrdinalIgnoreCase) || c.Protocol.Equals(w, StringComparison.OrdinalIgnoreCase) ||
            c.Pid.ToString(CultureInfo.InvariantCulture) == w)).ToList();
        // Rows are rebuilt each sample, so the table is refilled rather than moved.
        Connections.Clear();
        foreach (var c in shown) Connections.Add(c);
        var internet = shown.Count(c => c.Where == "Internet" && c.State == "Established");
        ConnectionSummary = $"{shown.Count} of {AllConnections.Count} connections and listening ports shown; {internet} connected to the internet. " +
                            "Addresses are never looked up online.";
        OnPropertyChanged(nameof(ConnectionSummary));
    }

    // ---- Locked Files segment ------------------------------------------------------------------------------------------

    private List<string> _lockPaths = new();
    private List<string> _lockFiles = new();
    public ObservableCollection<LockerRow> Lockers { get; } = new();
    public IReadOnlyList<LockerRow> HighlightedLockers { get; set; } = Array.Empty<LockerRow>();
    private LockerRow? _selectedLocker;
    public LockerRow? SelectedLocker { get => _selectedLocker; set => Set(ref _selectedLocker, value); }
    private List<LockerRow> LockerTargets() => HighlightedLockers.Count > 0 ? HighlightedLockers.ToList() : SelectedLocker is null ? new() : new() { SelectedLocker };

    private string _lockSummary = "Drop a file or folder here, or pick one, to see which programs have it open.";
    public string LockSummary { get => _lockSummary; private set => Set(ref _lockSummary, value); }
    private string _lockTarget = "";
    public string LockTarget { get => _lockTarget; private set => Set(ref _lockTarget, value); }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    public ICommand PickFilesCommand { get; }
    public ICommand PickFolderCommand { get; }
    public ICommand AskToCloseCommand { get; }
    public ICommand EndLockerCommand { get; }
    public ICommand ShowLockerCommand { get; }
    public ICommand RecheckCommand { get; }

    private void PickFiles()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Pick the Locked Files", Multiselect = true, CheckFileExists = true };
        if (dialog.ShowDialog() == true) _ = CheckLocksAsync(dialog.FileNames.ToList());
    }

    private void PickFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Pick the Locked Folder" };
        if (dialog.ShowDialog() == true) _ = CheckLocksAsync(new List<string> { dialog.FolderName });
    }

    /// <summary>Files or folders dropped on the page (also as administrator, through ElevatedFileDrop) go to Locked Files.</summary>
    public Task DropAsync(IReadOnlyList<string> paths)
    {
        Segment = 1;
        return CheckLocksAsync(paths.ToList());
    }

    private async Task CheckLocksAsync(List<string> paths)
    {
        if (paths.Count == 0) return;
        _lockPaths = paths;
        LockTarget = paths.Count == 1 ? paths[0] : $"{paths[0]} and {paths.Count - 1} more";
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Finding Locking Programs");
        try
        {
            var (files, capped) = await Task.Run(() => FileLocks.FilesToCheck(paths));
            _lockFiles = files;
            var found = await Task.Run(() => FileLocks.Find(files));
            Fill(found);
            LockSummary = found.Count == 0
                ? (files.Count == 0 ? "That folder has no files to check." : "Nothing has it open. It can be moved, renamed or deleted.")
                : (found.Count == 1 ? "1 program has it open." : $"{found.Count} programs have it open.") +
                  " Ask to Close lets them save first; End Process closes them at once.";
            if (capped) LockSummary += $" Only the first {FileLocks.MaxFiles} files in the folder were checked.";
            ActivityLog.Write("Task Manager", $"Checked {files.Count} files for locks: {found.Count} programs had them open");
        }
        finally { IsBusy = false; }
    }

    private void Fill(List<FileLocker> found)
    {
        Lockers.Clear();
        var paths = _rows.Values.GroupBy(r => r.Pid).ToDictionary(g => g.Key, g => g.First().Path);
        foreach (var l in found) Lockers.Add(new LockerRow(l, paths.GetValueOrDefault(l.Pid)));
    }

    private async Task AskToCloseAsync()
    {
        if (!Dialogs.Confirm("Ask every program in the list to close? Each one gets the chance to save first, the way Windows asks before an update.",
                "Ask to Close")) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Asking Programs to Close");
        try
        {
            var names = Lockers.Select(l => l.Name).ToList();
            var left = await Task.Run(() => FileLocks.AskToClose(_lockFiles));
            Fill(left);
            LockSummary = left.Count == 0 ? "They closed. Nothing has it open now." :
                $"{left.Count} still {(left.Count == 1 ? "has" : "have")} it open. End Process closes them at once (unsaved work is lost).";
            ActivityLog.Write("Task Manager", $"Asked {string.Join(", ", names)} to close; {left.Count} still open");
        }
        finally { IsBusy = false; }
    }

    private async Task EndLockersAsync()
    {
        var picked = LockerTargets();
        var allowed = picked.Where(l => ProcessControl.Refusal(l.Pid, l.Name) is null && l.Locker.Kind != "Windows").ToList();
        if (allowed.Count == 0)
        {
            Dialogs.Info("That is part of Windows, so Kodiak Cleaner leaves it alone. Restarting the PC frees the file.", "Can't End This Process");
            return;
        }
        if (!Dialogs.Delete($"End {string.Join(", ", allowed.Select(l => l.Name))}?", "End Process", "Anything not saved in them is lost.")) return;
        var results = await Task.Run(() => allowed.Select(l => ProcessControl.End(l.Pid, l.Locker.Started, l.Name)).ToList());
        Report(results, "Ended", "end");
        await CheckLocksAsync(_lockPaths);
    }

    // ---- Options --------------------------------------------------------------------------------------------------------

    public bool CanReplaceTaskManager => TaskManagerTools.CanReplaceTaskManager;
    public string ReplaceNote => CanReplaceTaskManager
        ? "Ctrl+Shift+Esc, Ctrl+Alt+Del and the taskbar menu open this page instead of Windows Task Manager. Turn it off to go back. Needs administrator rights."
        : Integration.IsStore
            ? "Not available in the Microsoft Store copy: it would need to change a Windows setting the Store doesn't allow."
            : "Only for the installed copy: if this portable copy were moved or deleted, Ctrl+Shift+Esc would open nothing.";
    public bool ReplaceTaskManager
    {
        get => CanReplaceTaskManager && TaskManagerTools.ReplacesTaskManager;
        set => ToggleReplaceCommand.Execute(value);
    }
    public ICommand ToggleReplaceCommand { get; }

    private void ToggleReplace()
    {
        bool on = !ReplaceTaskManager;
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Opening Running Programs with Ctrl+Shift+Esc changes a Windows setting for every account, which needs administrator rights.");
            OnPropertyChanged(nameof(ReplaceTaskManager));
            return;
        }
        try { TaskManagerTools.SetReplaceTaskManager(on); }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Dialogs.Error($"Windows didn't allow the change: {e.Message}");
        }
        OnPropertyChanged(nameof(ReplaceTaskManager));
    }

    // ---- Update Speed and Columns (Ted, 2026-12-19: every task manager people know has both) ----

    private int _samplesSeen;
    private UpdateSpeed _updateSpeed = ToolMemory.Get("taskmanager.speed", UpdateSpeeds.Default);
    public UpdateSpeed UpdateSpeed
    {
        get => _updateSpeed;
        set
        {
            if (!Set(ref _updateSpeed, value)) return;
            ToolMemory.Put("taskmanager.speed", value);
            OnPropertyChanged(nameof(IsPaused));
            if (_subscription is not null) _subscription.Every = Every;
        }
    }
    public bool IsPaused => UpdateSpeed == UpdateSpeed.Paused;
    /// <summary>How often the open page asks for a snapshot (Paused asks for nothing extra).</summary>
    private TimeSpan? Every => UpdateSpeed == UpdateSpeed.Paused ? null : TimeSpan.FromSeconds(UpdateSpeeds.BaseSeconds(UpdateSpeed));
    public IReadOnlyList<SpeedOption> UpdateSpeedChoices { get; } =
        Enum.GetValues<UpdateSpeed>().Select(s => new SpeedOption(s, UpdateSpeeds.Label(s))).ToList();

    /// <summary>The process table's columns that can be hidden (Name always shows), with a tick each.</summary>
    public static readonly string[] HideableColumns = ["CPU", "Description", "Disk", "GPU", "Memory", "Network", "Number", "Publisher", "Status"];
    public ObservableCollection<ColumnChoice> Columns { get; } = new(HideableColumns.Select(c => new ColumnChoice(c, !HiddenColumnSet().Contains(c))));
    /// <summary>Raised when a column is shown or hidden, so the view updates the table.</summary>
    public event Action? ColumnsChanged;

    private static HashSet<string> HiddenColumnSet() =>
        ToolMemory.Get("taskmanager.hidden", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public bool IsColumnShown(string header) => Columns.FirstOrDefault(c => c.Header == header)?.IsShown ?? true;

    public void SetColumnShown(string header, bool shown)
    {
        if (Columns.FirstOrDefault(c => c.Header == header) is not { } col || col.IsShown == shown) return;
        col.IsShown = shown;
    }

    internal void ColumnToggled()
    {
        ToolMemory.Put("taskmanager.hidden", string.Join(",", Columns.Where(c => !c.IsShown).Select(c => c.Header)));
        ColumnsChanged?.Invoke();
    }

    public bool TrayReadout
    {
        get => Settings.Current.TaskManagerTrayReadout;
        set
        {
            Settings.Current.TaskManagerTrayReadout = value;
            Settings.Current.Save();
            TaskManagerTools.UpdateListening();
            OnPropertyChanged();
        }
    }

    /// <summary>Programs whose priority or cores are remembered, A to Z, each with Forget.</summary>
    public ObservableCollection<RememberedRule> Remembered { get; } = new();

    private void RefreshRemembered()
    {
        Remembered.Clear();
        foreach (var r in Settings.Current.TaskManagerRules) Remembered.Add(new RememberedRule(r, Forget));
    }

    private void Forget(RememberedRule rule)
    {
        Settings.Current.TaskManagerRules = Settings.Current.TaskManagerRules.Where(r => r != rule.Rule).ToList();
        Settings.Current.Save();
        ActivityLog.Write("Task Manager", $"No longer remembering settings for {rule.Name}");
        TaskManagerTools.UpdateListening();
        RefreshRemembered();
        OnPropertyChanged(nameof(RememberPriority));
        OnPropertyChanged(nameof(RememberCores));
    }
}

/// <summary>A row of Options › Remembered Programs.</summary>
public sealed class RememberedRule
{
    public RememberedRule(ProcessRule rule, Action<RememberedRule> forget)
    {
        Rule = rule;
        ForgetCommand = new RelayCommand(() => forget(this));
    }
    public ProcessRule Rule { get; }
    public string Name => System.IO.Path.GetFileName(Rule.Path);
    public string Path => Rule.Path;
    public string What => string.Join(" · ", new[]
    {
        Rule.Priority is { } p ? $"Priority {ProcessRules.PriorityName(p)}" : "",
        Rule.Affinity is { } a ? ProcessRules.CoresText(a, Environment.ProcessorCount) : "",
    }.Where(x => x.Length > 0));
    public ICommand ForgetCommand { get; }
}

/// <summary>A priority in the Priority drop-down.</summary>
public sealed record PriorityChoice(ProcessPriority Value)
{
    public string Label => ProcessRules.PriorityName(Value);
    public override string ToString() => Label;
}

/// <summary>The summary tile a Task Manager list is focused on.</summary>
public enum UsageFocus { Cpu, Memory, Disk, Gpu, Net }

/// <summary>One Update Speed choice.</summary>
public sealed record SpeedOption(UpdateSpeed Speed, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One Task Manager column with its Show tick (Ted, 2026-12-19).</summary>
public sealed class ColumnChoice : ObservableObject
{
    public ColumnChoice(string header, bool shown) { Header = header; _isShown = shown; }
    public string Header { get; }
    private bool _isShown;
    public bool IsShown
    {
        get => _isShown;
        set { if (Set(ref _isShown, value)) Owner?.ColumnToggled(); }
    }
    internal TaskManagerViewModel? Owner { get; set; }
}
