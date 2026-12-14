using System.IO;
using System.Net.Http;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Kodiak Cleaner's own update, as one thing every part of the window follows (Ted, 2026-12-10): the update banner at the top of
/// the window shows what it is doing in full words with a thin progress bar along its top edge (checking, downloading, checking
/// the download), then Restart to Update beside Dismiss; the Check for Updates buttons on About and Settings › Updates animate
/// while it downloads, whoever started it (that button, the banner's Download Update, the automatic check or the scheduled one).
/// One download at a time. Words are Core <see cref="UpdateBanner"/>'s.
/// </summary>
public sealed class UpdateFlow : ObservableObject
{
    public static UpdateFlow Current { get; } = new();

    private UpdateFlow()
    {
        DownloadCommand = new RelayCommand(async () => { if (Info is { } i) await DownloadAsync(i); }, () => CanDownload);
        RestartCommand = new RelayCommand(() => { RestartToUpdate(); return Task.CompletedTask; }, () => CanRestart);
        RetryCommand = new RelayCommand(async () => { if (Info is { } i) await DownloadAsync(i); }, () => CanRetry);
        WebsiteCommand = new RelayCommand(() =>
        {
            try { Shell.OpenUrl(AppInfo.HomepageUrl + "download/"); } catch (System.ComponentModel.Win32Exception) { }
            return Task.CompletedTask;
        });
        DismissCommand = new RelayCommand(() => { Dismissed = true; return Task.CompletedTask; });
    }

    private UpdateStage _stage;
    public UpdateStage Stage
    {
        get => _stage;
        private set
        {
            if (_stage == value) return;
            _stage = value;
            // A new stage comes back even when an earlier one was dismissed: Restart to Update after a download, or a failure.
            if (value is UpdateStage.Ready or UpdateStage.Failed or UpdateStage.Available or UpdateStage.Checked) _dismissed = false;
            OnPropertyChanged();
            foreach (var n in new[] { nameof(ShowBanner), nameof(ShowsBar), nameof(BarMoves), nameof(CanDownload), nameof(CanOpenWebsite),
                         nameof(CanRestart), nameof(CanRetry), nameof(IsBusy), nameof(ShowsResult), nameof(ResultBadge) })
                OnPropertyChanged(n);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private string _text = "";
    /// <summary>The banner's full sentence for what is happening now.</summary>
    public string Text { get => _text; private set => Set(ref _text, value); }

    private double _progress;
    /// <summary>How much has downloaded, 0 to 1 (the banner's bar and the Check for Updates button's edge).</summary>
    public double Progress { get => _progress; private set => Set(ref _progress, value); }

    private long _total;
    public bool ShowsBar => UpdateBanner.ShowsBar(Stage);
    public bool BarMoves => UpdateBanner.BarMoves(Stage, _total);

    private bool _dismissed;
    /// <summary>Dismiss hides the banner; a download carries on, and Restart to Update shows again once it is ready.</summary>
    public bool Dismissed
    {
        get => _dismissed;
        set { if (Set(ref _dismissed, value)) OnPropertyChanged(nameof(ShowBanner)); }
    }

    public bool ShowBanner => UpdateBanner.Shows(Stage, Dismissed, _onUpdatePage) && !_quiet;

    private bool _quiet;
    /// <summary>
    /// The automatic or scheduled check found or downloaded this update while Updates is turned off in Settings › General ›
    /// Notifications (Ted, 2026-12-14): the banner stays hidden, and Settings › Updates and About still show it. Anything the person
    /// starts (Check for Updates, Download Update) shows the banner again.
    /// </summary>
    private void Announce(bool asked)
    {
        bool quiet = !asked && !Settings.Current.Notices.Shows(NoticeTopic.Updates);
        if (quiet == _quiet) return;
        _quiet = quiet;
        OnPropertyChanged(nameof(ShowBanner));
    }

    private bool _onUpdatePage;
    /// <summary>
    /// Settings › Updates or About is showing: its Check for Updates button does all the work and shows it, so the banner stays
    /// out of the way there and only shows on the other pages (Ted, 2026-12-10).
    /// </summary>
    public bool OnUpdatePage
    {
        get => _onUpdatePage;
        set { if (Set(ref _onUpdatePage, value)) OnPropertyChanged(nameof(ShowBanner)); }
    }
    public bool IsBusy => Stage is UpdateStage.Checking or UpdateStage.Downloading or UpdateStage.Verifying;

    /// <summary>The version found (or being downloaded).</summary>
    public UpdateInfo? Info { get; private set; }

    public bool CanDownload => Stage == UpdateStage.Available && Info is { } i && UpdateService.CanInstall(i);
    public bool CanOpenWebsite => Stage == UpdateStage.Available && !CanDownload;
    public bool CanRestart => Stage == UpdateStage.Ready;
    public bool CanRetry => Stage == UpdateStage.Failed && Info is not null;

    public ICommand DownloadCommand { get; }
    public ICommand RestartCommand { get; }
    public ICommand RetryCommand { get; }
    public ICommand WebsiteCommand { get; }
    public ICommand DismissCommand { get; }

    private static string Version(UpdateInfo info) => info.Version.ToString(3);

    /// <summary>A check the person started (Check for Updates): the banner says so while it asks the website.</summary>
    public void Checking()
    {
        if (IsBusy || Stage == UpdateStage.Ready) return;
        Announce(asked: true);
        Text = UpdateBanner.Checking(AppInfo.Name);
        _dismissed = false;
        Stage = UpdateStage.Checking;
    }

    /// <summary>
    /// The check is over. Something found carries on (<see cref="Found"/>); otherwise the banner keeps the answer (Ted, 2026-12-11):
    /// "You have the latest version" with the green checkmark, or why the check failed with the warning sign, until Dismiss or the
    /// Notifications time (MainWindow's AutoHideNotice). With no answer (the check was cancelled) it just goes.
    /// </summary>
    public void CheckDone(UpdateCheckResult? result = null)
    {
        if (Stage != UpdateStage.Checking) return;
        if (result is null || result.Available) { Stage = UpdateStage.None; return; }
        ResultKind = result.Kind;
        Text = result.Message;
        Stage = UpdateStage.Checked;
    }

    /// <summary>How the last check's answer went: Good (latest version), Info (nothing published yet) or Warning (couldn't check).</summary>
    public NoticeKind ResultKind { get; private set; } = NoticeKind.Good;

    /// <summary>What the banner is, for Keep Warnings Until I Close Them: a failure or a check that couldn't be done is a warning.</summary>
    public NoticeKind NoticeKind => Stage switch
    {
        UpdateStage.Checked => ResultKind,
        UpdateStage.Failed => NoticeKind.Warning,
        _ => NoticeKind.Info,
    };

    /// <summary>The banner shows the check's answer with its badge instead of the update icon.</summary>
    public bool ShowsResult => Stage == UpdateStage.Checked;

    /// <summary>The NoticeBadge's Tag for the answer.</summary>
    public string ResultBadge => ResultKind.ToString();

    /// <summary>A new version was found: the banner says so, with Download Update (or the website when this copy can't install it).</summary>
    /// <paramref name="asked"/> is false for the automatic and scheduled checks, which follow the Updates notification switch.
    public void Found(UpdateInfo info, string message, bool asked = true)
    {
        if (IsBusy && Stage != UpdateStage.Checking) return;
        if (Stage == UpdateStage.Ready && UpdateService.PendingVersion == Version(info)) return;
        Announce(asked);
        Info = info;
        Text = UpdateBanner.Available(message, UpdateService.CanInstall(info), AppInfo.ShortName);
        Stage = UpdateStage.Available;
    }

    /// <summary>
    /// Downloads <paramref name="info"/> and checks it, showing each step in the banner. True once it is ready to install
    /// (Restart to Update, or when Kodiak Cleaner closes). A second call while one is running waits for nothing and returns false.
    /// </summary>
    public async Task<bool> DownloadAsync(UpdateInfo info, bool asked = true)
    {
        if (Stage is UpdateStage.Downloading or UpdateStage.Verifying) return false;
        if (Stage == UpdateStage.Ready && UpdateService.PendingVersion == Version(info)) return true;
        Announce(asked);
        Info = info;
        var v = Version(info);
        _total = 0;
        Progress = 0;
        Text = UpdateBanner.Downloading(AppInfo.Name, v, 0, 0);
        _dismissed = false;
        OnPropertyChanged(nameof(ShowBanner));
        Stage = UpdateStage.Downloading;
        try
        {
            await UpdateService.DownloadAsync(info,
                progress: new Progress<double>(p => Progress = p),
                bytes: new Progress<(long Done, long Total)>(b =>
                {
                    if (Stage != UpdateStage.Downloading) return;
                    if (_total != b.Total) { _total = b.Total; OnPropertyChanged(nameof(BarMoves)); }
                    Text = UpdateBanner.Downloading(AppInfo.Name, v, b.Done, b.Total);
                }),
                verifying: () => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    if (Stage != UpdateStage.Downloading) return;
                    Text = UpdateBanner.Verifying(AppInfo.Name, v);
                    Stage = UpdateStage.Verifying;
                }));
            Progress = 1;
            Text = UpdateBanner.Ready(AppInfo.Name, AppInfo.ShortName, v, Integration.Kind == InstallKind.Portable);
            Stage = UpdateStage.Ready;
            QuietUpdateWatch.UpdateReady(); // Install Right Away When Running as Administrator (Ted, 2026-12-14)
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException)
        {
            ActivityLog.Write("Updates", $"Download of {v} failed: {e.Message}");
            Progress = 0;
            Text = UpdateBanner.Failed(AppInfo.Name, v, e.Message);
            Stage = UpdateStage.Failed;
            return false;
        }
    }

    /// <summary>Restart to Update: closes Kodiak Cleaner (asking first about work still running), installs, and opens it again.</summary>
    public static void RestartToUpdate(string reopenAs = "--window")
    {
        if (UpdateService.PendingVersion is null) return;
        if (MainWindow.ConfirmExit()) UpdateService.InstallPendingNow(reopenAs);
    }
}
