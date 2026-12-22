using System.Windows;
using System.Windows.Input;
using KodiakCleaner.Core.About;

namespace KodiakCleaner.App.ViewModels;

/// <summary>Settings › About: version and channel, plan, what's new, privacy, credits and links.</summary>
public sealed class AboutViewModel : ObservableObject
{
    private readonly SettingsViewModel _settings;

    public AboutViewModel(SettingsViewModel settings)
    {
        _settings = settings;
        SeeAllChangesCommand = new RelayCommand(() => { ShowHistory = false; ShowChangelog = true; });
        AllChangesSinceStartCommand = new RelayCommand(() => { ShowHistory = true; ShowChangelog = true; });
        BackCommand = new RelayCommand(() => ShowChangelog = false);
        OpenSupporterCommand = new RelayCommand(() => _settings.Open("supporter"));
        OpenFeedbackCommand = new RelayCommand(() => _settings.Open("feedback"));
        OpenStoryCommand = new RelayCommand(() => _settings.Open("story"));
        // Report a Problem (Ted, 2026-12-20: "a send-error reporter or feedback option in the About section, just below Check for
        // Updates"). Send Error Report opens the same preview as everywhere else; nothing goes until Send is pressed there.
        SendErrorReportCommand = new RelayCommand(() =>
        {
            var all = KodiakCleaner.Core.Util.ErrorLog.LoadAll();
            if (all.Count == 0) { ReportStatus = "No errors recorded, so there's no error report to send. Use Send Feedback to tell Ted what happened."; return; }
            ReportStatus = "";
            ErrorReports.Send(all);
        });
        SaveErrorZipCommand = new RelayCommand(() =>
        {
            var all = KodiakCleaner.Core.Util.ErrorLog.LoadAll();
            if (all.Count == 0) { ReportStatus = "No errors recorded, so there's nothing to save."; return; }
            if (ErrorReports.SaveZip(all) is { } path) ReportStatus = $"Saved {System.IO.Path.GetFileName(path)} on your Desktop, with {TargetRun.Plural(all.Count, "error")}.";
        });
        SendFeedbackCommand = new RelayCommand(() =>
        {
            var link = FeedbackLinks.Build(FeedbackKind.Feedback, AppInfo.Feedback, AppInfo.Details);
            if (link is null) { _settings.Open("feedback"); return; }
            Shell.OpenUrl(link);
            ReportStatus = "The Contact Us form opened in your browser.";
        });
        GettingStartedCommand = new RelayCommand(() => WelcomeWindow.ShowFor(Application.Current.MainWindow));
        PrivacyPolicyCommand = new RelayCommand(() =>
        {
            if (AppInfo.PrivacyUrl.Length > 0) Shell.OpenUrl(AppInfo.PrivacyUrl);
            else _settings.Open("privacy");
        });
        ProjectPageCommand = new RelayCommand(() => Shell.OpenUrl(AppInfo.ProjectUrl));
        WebsiteCommand = new RelayCommand(() => Shell.OpenUrl(AppInfo.HomepageUrl));
        ShowUpdateHistoryCommand = new RelayCommand(() => ShowUpdateHistory?.Invoke());
        UpdateHistoryService.Changed += () => OnPropertyChanged(nameof(InstalledText));
        Supporter.Changed += () =>
        {
            OnPropertyChanged(nameof(PlanName));
            OnPropertyChanged(nameof(HowUnlocked));
            OnPropertyChanged(nameof(UnlockedText));
        };
    }

    public string Name => AppInfo.Name;

    public ICommand SendErrorReportCommand { get; }
    public ICommand SaveErrorZipCommand { get; }
    public ICommand SendFeedbackCommand { get; }

    /// <summary>How many errors are recorded, read each time the page asks (the same line as Contact and Feedback's Error Reports).</summary>
    public string ErrorSummary
    {
        get
        {
            var n = KodiakCleaner.Core.Util.ErrorLog.LoadAll().Count;
            return n == 0 ? $"No errors recorded. If something goes wrong inside {AppInfo.Name} or one of its tools, you can send Ted a report from here."
                : n == 1 ? "One error recorded on this PC, ready to send." : $"{n:N0} errors recorded on this PC, ready to send.";
        }
    }

    private string _reportStatus = "";
    public string ReportStatus { get => _reportStatus; set { _reportStatus = value; OnPropertyChanged(); OnPropertyChanged(nameof(ErrorSummary)); } }

    /// <summary>Opens Update History on Kodiak Cleaner's own records (set by the main window).</summary>
    public Action? ShowUpdateHistory { get; set; }
    public ICommand ShowUpdateHistoryCommand { get; }

    /// <summary>
    /// When this copy was first used on this PC and last updated, from Update History (Ted, 2026-12-01): "First used on Nov 2,
    /// 2026 · Updated to 0.9.24 Beta on Dec 1, 2026 (from 0.9.23)". Empty until Update History has a record.
    /// </summary>
    public string InstalledText => UpdateHistoryService.SelfSummary();
    public string VersionName => AppInfo.VersionName;
    public string Channel => AppInfo.ChannelLabel;
    /// <summary>"· Released Dec 20, 2026", in the same date style as the line under it (polish audit, Ted 2026-12-21: it read
    /// "Version 0.9.78 Beta 2026-12-20", run together and in another date format).</summary>
    public string ReleaseDate =>
        DateTime.TryParseExact(CurrentRelease?.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
            ? $"· Released {d:MMM d, yyyy}" : "";
    /// <summary>Which copy is running: Installed, Portable or Microsoft Store (a chip beside the channel, as Kodiak Snap).</summary>
    public string CopyKind => KodiakCleaner.Core.Util.InstallKinds.CopyLabel(Integration.Kind);

    /// <summary>Check for Updates is on About (0.8.41, Ted) as well as Settings > Updates; both share SettingsViewModel's check and status.</summary>
    public SettingsViewModel Updates => _settings;

    public string PlanName => Supporter.PlanName;
    public string HowUnlocked => Supporter.HowUnlocked;
    /// <summary>"· unlocked by: Supporter code" after the plan name; nothing at all on the free plan (never "unlocked by: None").</summary>
    public string UnlockedText => Supporter.IsSupporter ? "· unlocked by: " + HowUnlocked : "";

    /// <summary>This version's CHANGELOG.md entry (bundled into the app; no network request).</summary>
    public ChangelogRelease? CurrentRelease => AppInfo.Releases.FirstOrDefault(r => r.Version == AppInfo.Version) ?? AppInfo.Releases.FirstOrDefault();
    public List<ChangelogRelease> Releases => AppInfo.Releases;

    /// <summary>
    /// The full changelog, only while it is open. Built while hidden, its 90-odd releases made About take most of a
    /// second to open every time (Ted, 2026-10-23).
    /// </summary>
    public List<ChangelogRelease>? ShownReleases => ShowChangelog ? (ShowHistory ? AppInfo.History : Releases) : null;

    private bool _showHistory;
    /// <summary>
    /// All Changes Since the Start: the changelog started fresh with 0.9.0 Beta (Ted), so this adds the Dev builds' history
    /// (0.8.0 to 0.8.121, bundled with the app) below it. See All Changes shows only the current changelog.
    /// </summary>
    public bool ShowHistory
    {
        get => _showHistory;
        set { if (Set(ref _showHistory, value)) { OnPropertyChanged(nameof(ShownReleases)); OnPropertyChanged(nameof(ChangelogHeading)); OnPropertyChanged(nameof(ChangelogNote)); } }
    }
    public string ChangelogHeading => ShowHistory ? "All Changes Since the Start" : "All Changes";
    public string ChangelogNote => ShowHistory
        ? $"Every change to {AppInfo.ShortName}, including the Dev builds from 0.8.0 to 0.8.121 that came before the first Beta."
        : $"Every change to {AppInfo.ShortName} since the first Beta, 0.9.0, newest first.";

    public string PrivacySummary =>
        $"{AppInfo.ShortName} works entirely on this PC. It sends no usage data, crash reports or identifiers, and shows no ads. " +
        "Your settings, backups and activity log are saved in plain files on this PC and never leave your computer. " +
        "The only time it goes online is to check its website for a new version, and only when you click Check for Updates or turn on " +
        "automatic updates or the scheduled update check. Contact and Feedback opens the Contact Us form on the website in your browser, so nothing is sent unless you send it.";

    public IReadOnlyList<Credit> Credits => global::KodiakCleaner.App.Credits.All;

    private bool _showChangelog;
    public bool ShowChangelog { get => _showChangelog; set { if (Set(ref _showChangelog, value)) { OnPropertyChanged(nameof(ShowAbout)); OnPropertyChanged(nameof(ShownReleases)); } } }
    public bool ShowAbout => !ShowChangelog;

    public ICommand SeeAllChangesCommand { get; }
    public ICommand AllChangesSinceStartCommand { get; }
    public ICommand BackCommand { get; }
    public ICommand OpenSupporterCommand { get; }
    public ICommand OpenFeedbackCommand { get; }
    public ICommand OpenStoryCommand { get; }
    public string Slogan => AppInfo.Slogan;
    public ICommand GettingStartedCommand { get; }
    public ICommand PrivacyPolicyCommand { get; }
    public ICommand ProjectPageCommand { get; }
    public ICommand WebsiteCommand { get; }
}
