using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>A row in one of Hidden Activity's tables. <c>Path</c> gives the table Copy Path and Open File Location.</summary>
public sealed record HiddenRow(string Name, string Path, string Status, string Detail, string When, string Extra, bool Warn)
{
    public string Details => DetailText.Lines(("Name", Name), ("File", Path), ("Status", Status), ("Details", Detail), ("When", When), ("More", Extra));
}

/// <summary>Resource Watch's Hidden Activity view (Ted, 2026-12-09).</summary>
public sealed partial class ResourceWatchViewModel
{
    private bool _hiddenHooked;

    private void EnsureHidden()
    {
        if (!_hiddenHooked)
        {
            _hiddenHooked = true;
            HiddenActivityService.Checked += () => Application.Current?.Dispatcher.BeginInvoke(ShowHiddenResult);
            CheckNowCommand = new RelayCommand(() => _ = CheckHiddenAsync(), () => !HiddenChecking);
            OpenHiddenReportCommand = new RelayCommand(OpenHiddenReport, () => HiddenActivityService.LastReport is not null);
            OpenWindowsSecurityCommand = new RelayCommand(OpenWindowsSecurity);
            OnPropertyChanged(nameof(CheckNowCommand));
            OnPropertyChanged(nameof(OpenHiddenReportCommand));
            OnPropertyChanged(nameof(OpenWindowsSecurityCommand));
        }
        ShowHiddenResult();
        // First visit with nothing checked yet: check now, once (it only reads).
        if (HiddenActivityService.Last is null && !HiddenActivityService.IsChecking) _ = CheckHiddenAsync();
    }

    public ICommand? CheckNowCommand { get; private set; }
    public ICommand? OpenHiddenReportCommand { get; private set; }
    public ICommand? OpenWindowsSecurityCommand { get; private set; }

    public ObservableCollection<HiddenRow> MinerRows { get; } = new();
    public ObservableCollection<HiddenRow> HiddenProcessRows { get; } = new();
    public ObservableCollection<HiddenRow> OnOffRows { get; } = new();
    public ObservableCollection<HiddenRow> NewServiceRows { get; } = new();
    public ObservableCollection<HiddenRow> AiRows { get; } = new();
    public ObservableCollection<HiddenRow> OwnUseRows { get; } = new();

    private bool _hiddenChecking;
    public bool HiddenChecking
    {
        get => _hiddenChecking;
        private set { if (Set(ref _hiddenChecking, value)) CommandManager.InvalidateRequerySuggested(); }
    }

    private string _hiddenHeadline = "Checking…";
    public string HiddenHeadline { get => _hiddenHeadline; private set => Set(ref _hiddenHeadline, value); }
    private string _hiddenChecked = "";
    public string HiddenChecked { get => _hiddenChecked; private set => Set(ref _hiddenChecked, value); }
    private bool _hiddenWarn;
    public bool HiddenWarn { get => _hiddenWarn; private set => Set(ref _hiddenWarn, value); }

    private string _unseenText = "";
    public string UnseenText { get => _unseenText; private set => Set(ref _unseenText, value); }
    private bool _unseenWarn;
    public bool UnseenWarn { get => _unseenWarn; private set => Set(ref _unseenWarn, value); }
    private string _ownUseText = "";
    public string OwnUseText { get => _ownUseText; private set => Set(ref _ownUseText, value); }
    private string _onOffText = "";
    public string OnOffText { get => _onOffText; private set => Set(ref _onOffText, value); }
    private string _quickText = "";
    public string QuickText { get => _quickText; private set => Set(ref _quickText, value); }

    public bool HasMiners => MinerRows.Count > 0;
    public bool HasHiddenProcesses => HiddenProcessRows.Count > 0;
    public bool HasAiTools => AiRows.Count > 0;
    /// <summary>Simple shows a card only when it has something to say; Advanced shows every card.</summary>
    public bool ShowMinersCard => HasMiners || !HiddenSimple;
    public bool ShowHiddenCard => HasHiddenProcesses || !HiddenSimple;
    public bool ShowUnseenCard => UnseenWarn || !HiddenSimple;
    public bool ShowOnOffCard => OnOffRows.Any(r => r.Warn) || !HiddenSimple;
    public bool ShowAiCard => HasAiTools || !HiddenSimple;

    public string MinerWarning => MinerCheck.Warning;
    public string AiWarning => AiWatchers.Warning;
    public string ServicesTitle => $"Services Added in the Last {HiddenDays} Days";

    // ---- Simple and Advanced (one-touch rule, Ted 2026-12-06) ----

    private bool _hiddenSimple = ToolView.StartsSimple("resources");
    public bool HiddenSimple
    {
        get => _hiddenSimple;
        set
        {
            if (!Set(ref _hiddenSimple, value)) return;
            ToolView.Remember("resources", value); // Hidden Activity's Simple | Advanced
            OnPropertyChanged(nameof(HiddenAdvanced));
            foreach (var n in new[] { nameof(ShowMinersCard), nameof(ShowHiddenCard), nameof(ShowUnseenCard), nameof(ShowOnOffCard), nameof(ShowAiCard) }) OnPropertyChanged(n);
        }
    }
    public bool HiddenAdvanced { get => !HiddenSimple; set => HiddenSimple = !value; }
    public string HiddenViewHint { get; } = ToolView.Hint("resources");

    // ---- Options ----

    public int HiddenDays
    {
        get => Settings.Current.HiddenActivityDays;
        set
        {
            if (Settings.Current.HiddenActivityDays == value) return;
            Settings.Current.HiddenActivityDays = value;
            Settings.Current.Save();
            foreach (var n in new[] { nameof(HiddenDays), nameof(Is30Days), nameof(Is60Days), nameof(Is90Days), nameof(ServicesTitle) }) OnPropertyChanged(n);
            _ = CheckHiddenAsync();
        }
    }
    public bool Is30Days { get => HiddenDays == 30; set { if (value) HiddenDays = 30; } }
    public bool Is60Days { get => HiddenDays == 60; set { if (value) HiddenDays = 60; } }
    public bool Is90Days { get => HiddenDays == 90; set { if (value) HiddenDays = 90; } }

    public bool HiddenAuto
    {
        get => Settings.Current.HiddenActivityAuto;
        set
        {
            Settings.Current.HiddenActivityAuto = value;
            Settings.Current.Save();
            HiddenActivityService.Apply();
            ActivityLog.Write("Resource Watch", value ? "Hidden Activity checks automatically" : "Hidden Activity checks only on Check Now");
            OnPropertyChanged();
        }
    }

    public bool HiddenQuick
    {
        get => Settings.Current.HiddenActivityQuick;
        set
        {
            Settings.Current.HiddenActivityQuick = value;
            Settings.Current.Save();
            HiddenActivityService.Apply();
            OnPropertyChanged();
            UpdateQuickText();
        }
    }

    private void UpdateQuickText() => QuickText = !Elevation.IsAdministrator
        ? "Needs administrator rights: restart Kodiak Cleaner as administrator to catch them. Without, programs that live at least 5 seconds are still counted."
        : HiddenActivityService.CatchesQuickPrograms ? "On: Windows tells Kodiak Cleaner about every program that starts."
        : HiddenQuick ? "Windows didn't start reporting new programs, so programs that live at least 5 seconds are counted. It tries again when Resource Watch restarts."
        : "Off: programs that live at least 5 seconds are still counted.";

    // ---- Checking ----

    private async Task CheckHiddenAsync()
    {
        if (HiddenChecking) return;
        HiddenChecking = true;
        HiddenHeadline = "Checking services, processes, miners and AI tools…";
        using var task = BackgroundTasks.Start(this, "Checking Hidden Activity");
        try { await HiddenActivityService.CheckAsync(automatic: false); }
        finally { HiddenChecking = false; }
        ShowHiddenResult();
    }

    private void ShowHiddenResult()
    {
        UpdateQuickText();
        var r = HiddenActivityService.Last;
        if (r is null)
        {
            HiddenHeadline = HiddenChecking || HiddenActivityService.IsChecking ? "Checking services, processes, miners and AI tools…" : "Not checked yet. Click Check Now.";
            return;
        }
        HiddenHeadline = r.Headline;
        HiddenWarn = r.HasWarnings;
        HiddenChecked = "Checked " + r.CheckedUtc.ToLocalTime().ToString("MMM d, h:mm tt", CultureInfo.CurrentCulture) +
                        (HiddenActivityService.LastReport is not null ? " · saved in Reports\\Resource Watch" : "");
        string Sig(SignatureKind k, string pub = "") => HiddenActivityReport.Signature(k, pub);

        Fill(MinerRows, r.Miners.Select(m => new HiddenRow(m.Name, m.Path, m.Certain ? "Crypto Miner" : "Likely a Miner", string.Join("; ", m.Signs),
            "", m.Pid > 0 ? $"Process {m.Pid}" : "", true)));
        Fill(HiddenProcessRows, r.Hidden.Select(h => new HiddenRow(h.Path.Length > 0 ? System.IO.Path.GetFileName(h.Path) : $"Process {h.Pid}", h.Path,
            "Hidden From the Process List", h.AccessDenied ? "Refused to be opened" : "Opened by its number", "", $"Process {h.Pid}", true)));
        Fill(OnOffRows, r.OnAndOff.Select(p => new HiddenRow(p.Name, p.Path, p.Unexplained ? "No Reason Found" : p.Explained,
            $"{p.Runs:N0} short runs{(p.Blinks > 0 ? $", {p.Blinks:N0} under 5 seconds" : "")} on {p.Days} days" + (p.ShortestSeconds > 0 ? $", shortest {p.ShortestSeconds} s" : ""),
            p.LastUtc.ToLocalTime().ToString("MMM d, h:mm tt", CultureInfo.CurrentCulture),
            (p.Parents.Count > 0 ? "Started by " + string.Join(", ", p.Parents) + " · " : "") + Sig(p.Signature),
            p.Unexplained && p.Signature != SignatureKind.Windows)));
        Fill(NewServiceRows, r.NewServices.Select(n => new HiddenRow(n.DisplayName, n.Program, n.State.Length > 0 ? n.State : "Unknown",
            $"{n.StartText}{(n.Pid > 0 ? $", process {n.Pid}" : "")}{(n.Account.Length > 0 ? $", runs as {n.Account}" : "")}",
            n.AddedUtc.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture),
            $"{Sig(n.Signature, n.Publisher)} · {n.AddedSource}", n.Signature == SignatureKind.Unsigned)));
        Fill(AiRows, r.AiTools.Select(a => new HiddenRow(a.Name, a.Path, a.Running ? "Running" : "Not Running",
            string.Join("; ", a.Signs), a.LastUsedUtc?.ToLocalTime().ToString("MMM d, h:mm tt", CultureInfo.CurrentCulture) ?? "",
            AiWatchers.SeesText(a.Sees) is { Length: > 0 } sees ? "Can see " + sees : "", false)));

        var u = r.Unseen;
        UnseenWarn = u.Warn;
        UnseenText = u.Hours == 0 ? "Not measured yet: Resource Watch needs to record for an hour first."
            : u.Warn ? UnseenUse.Warning + $" Last day: {u.LastDayPercent:0.0}% of the processor on average, {u.HighHours} of {u.Hours} hours over {UnseenUse.HighPercent}%."
            : $"Within the usual range. Last day: {u.LastDayPercent:0.0}% of the processor on average" +
              (u.UsualPercent >= 0 ? $", usually {u.UsualPercent:0.0}%." : ".") + " A little is normal: programs that start and end between two snapshots.";
        OnOffText = r.OnAndOff.Count == 0
            ? "No program started and stopped again in a pattern over several days."
            : $"{r.OnAndOff.Count(p => p.Unexplained && p.Signature != SignatureKind.Windows)} with no reason found, of {r.OnAndOff.Count} that run on and off. " +
              "\"No reason found\" means no scheduled task, service or startup entry starts it.";

        var o = r.OwnUse;
        OwnUseText = $"Processor {o.CpuPercent:0.00}% · memory {ByteSize.Format(o.Memory)} · history written today {ByteSize.Format(o.WrittenToday)}. {o.ModeText}.";
        Fill(OwnUseRows, new[]
        {
            new HiddenRow("Processor, Last 10 Minutes", "", $"{o.CpuPercent:0.00}%", $"Budget {OwnUseGuard.CpuBudget}%; over it for 10 minutes slows snapshots to every 15 seconds", "", "", o.CpuPercent > OwnUseGuard.CpuBudget),
            new HiddenRow("Memory", "", ByteSize.Format(o.Memory), $"At most {ByteSize.Format(o.PeakMemory)}; budget {ByteSize.Format(OwnUseGuard.MemoryBudget)}, then unused memory is handed back", "", "", o.Memory > OwnUseGuard.MemoryBudget),
            new HiddenRow("Memory Climbing Steadily", "", o.MemoryGrowing ? "Yes" : "No", "Checked every 10 minutes over 6 hours, to catch a leak", "", "", o.MemoryGrowing),
            new HiddenRow("Handles and Threads", "", $"{o.Handles:N0} and {o.Threads:N0}", $"Budget {OwnUseGuard.HandleBudget:N0} handles", "", "", o.Handles > OwnUseGuard.HandleBudget),
            new HiddenRow("History Written Today", "", ByteSize.Format(o.WrittenToday), $"Budget {ByteSize.Format(OwnUseGuard.DailyWriteBudget)} a day; minute rows are written every 5 minutes" + (o.MinuteRowsPaused ? "; minute rows paused until tomorrow" : ""), "", "", o.MinuteRowsPaused),
        }.Concat(o.Events.Select(e => new HiddenRow("Note", "", "", e, "", "", false))));

        foreach (var n in new[] { nameof(HasMiners), nameof(HasHiddenProcesses), nameof(HasAiTools), nameof(ShowMinersCard), nameof(ShowHiddenCard),
                     nameof(ShowUnseenCard), nameof(ShowOnOffCard), nameof(ShowAiCard) })
            OnPropertyChanged(n);
        CommandManager.InvalidateRequerySuggested();
    }

    private static void Fill(ObservableCollection<HiddenRow> to, IEnumerable<HiddenRow> rows)
    {
        to.Clear();
        foreach (var r in rows) to.Add(r);
    }

    private void OpenHiddenReport()
    {
        if (HiddenActivityService.LastReport is { } path && File.Exists(path)) Shell.OpenFile(path);
    }

    private static void OpenWindowsSecurity()
    {
        try { Process.Start(new ProcessStartInfo("windowsdefender://threat/") { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Dialogs.Error("Couldn't Open Windows Security", e.Message);
        }
    }
}
