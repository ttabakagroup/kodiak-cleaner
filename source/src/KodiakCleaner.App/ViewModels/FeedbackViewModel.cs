using System.Windows;
using System.Windows.Input;
using KodiakCleaner.Core.About;

namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// Settings › Contact &amp; Feedback. Each button opens the website's Contact Us form in the person's browser with the
/// topic picked (Ted, 0.8.56: no email address anywhere). The only thing Kodiak Cleaner sends itself is a Usage or Log Report the person
/// reads in full and sends with Send (Ted, 2026-12-11, <see cref="SendReports"/>).
/// </summary>
public sealed class FeedbackViewModel : ObservableObject
{
    public FeedbackViewModel()
    {
        SendFeedbackCommand = new RelayCommand(() => Send(FeedbackKind.Feedback), () => IsConfigured);
        ReportProblemCommand = new RelayCommand(() => Status = ReportProblem(), () => IsConfigured);
        RequestFeatureCommand = new RelayCommand(() => Send(FeedbackKind.Idea), () => IsConfigured);
        ReportSecurityCommand = new RelayCommand(() => Send(FeedbackKind.Security), () => IsConfigured);
        CopyDetailsCommand = new RelayCommand(() =>
        {
            if (ClipboardHelper.CopyOrExplain(Details)) Status = "Details copied. Paste them into your message.";
        });
        StarCommand = new RelayCommand(() => Shell.OpenUrl(AppInfo.ProjectUrl));
        SendUsageCommand = new RelayCommand(() => SendReports.OpenUsage());
        SendLogCommand = new RelayCommand(() => SendReports.OpenLog());
        OpenErrorsCommand = new RelayCommand(() => { ErrorReportsWindow.Open(); OnPropertyChanged(nameof(ErrorSummary)); });
        SaveErrorsCommand = new RelayCommand(() =>
        {
            var all = KodiakCleaner.Core.Util.ErrorLog.LoadAll();
            if (all.Count == 0) { Status = "No errors recorded, so there's nothing to save."; return; }
            if (ErrorReports.SaveZip(all) is { } path) Status = $"Saved {System.IO.Path.GetFileName(path)} on your Desktop, with {TargetRun.Plural(all.Count, "error")}.";
        });
    }

    /// <summary>Send a Report Directly (Ted, 2026-12-11): opt-in reports straight to Ted, each one read in full first.</summary>
    public string ReportIntro => $"Want to help shape {AppInfo.Name}? Send Ted a usage report (which tools you use and how often) or a log report (the errors it logged) straight from here. You see every word before it goes, and it never includes your files, folders, name or anything you cleaned.";
    /// <summary>Error Reports (Ted, 2026-12-20): how many errors are recorded, read each time the page asks.</summary>
    public string ErrorSummary
    {
        get
        {
            var n = KodiakCleaner.Core.Util.ErrorLog.LoadAll().Count;
            return n == 0
                ? $"No errors recorded. If something goes wrong inside {AppInfo.Name} or one of its tools, it's saved here so you can send Ted a report."
                : n == 1 ? "One error recorded on this PC." : $"{n:N0} errors recorded on this PC.";
        }
    }
    public ICommand OpenErrorsCommand { get; }
    public ICommand SaveErrorsCommand { get; }
    public ICommand SendUsageCommand { get; }
    public ICommand SendLogCommand { get; }

    public bool IsConfigured => AppInfo.Feedback.IsConfigured;
    public bool IsNotConfigured => !IsConfigured;

    /// <summary>Beta and Dev builds say so at the top.</summary>
    public string BuildNote => AppInfo.Channel switch
    {
        ReleaseChannel.Beta => $"You're using {AppInfo.ShortName} Beta. Your reports help shape the first full release.",
        ReleaseChannel.Dev => "Internal Test Build",
        _ => "",
    };
    public bool HasBuildNote => BuildNote.Length > 0;

    public string Intro => "Tell us what's working, what isn't, and what you'd like next. Missing a feature you'd like? Let us know and we'll look into it.";
    public string RateTitle => $"Rate {AppInfo.ShortName}";
    public string RateText => AppInfo.RepositoryIsPublic
        ? $"If {AppInfo.ShortName} has earned it, please give it a star on GitHub."
        : $"If {AppInfo.ShortName} has earned it, you'll be able to give it a star on GitHub once its source code is public.";
    /// <summary>Star on GitHub shows once the repository is public (version.json "repositoryPublic"); before that GitHub shows visitors a 404.</summary>
    public bool ShowStar => AppInfo.RepositoryIsPublic;
    public string RateNote => "Before leaving a negative review, please contact us first so we can address any issues and meet your needs.";

    /// <summary>Safe, non-personal facts: version, Windows, plan, install type, theme. Never files or folders.</summary>
    public string Details => AppInfo.Details.ToString();

    private string _status = "";
    public string Status { get => _status; private set => Set(ref _status, value); }

    public ICommand SendFeedbackCommand { get; }
    public ICommand ReportProblemCommand { get; }
    public ICommand RequestFeatureCommand { get; }
    public ICommand ReportSecurityCommand { get; }
    public ICommand CopyDetailsCommand { get; }
    public ICommand StarCommand { get; }

    /// <summary>
    /// Report a Problem (2026-12-10): one click copies the problem report (details + recent errors from the activity log, with the
    /// user folder, user name and PC name taken out) and opens the Contact Us form on Bug Report. Also offered by the error pop-up.
    /// Returns the line to show.
    /// </summary>
    public static string ReportProblem()
    {
        var errors = ProblemReport.RecentErrors(KodiakCleaner.Core.Util.ActivityLog.Folder, DateTime.Now);
        var text = ProblemReport.Scrub(ProblemReport.Build(AppInfo.Details, errors),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.UserName, Environment.MachineName);
        var copied = ClipboardHelper.TryCopy(text);
        var link = FeedbackLinks.Build(FeedbackKind.Bug, AppInfo.Feedback, AppInfo.Details);
        if (link is not null) Shell.OpenUrl(link);
        KodiakCleaner.Core.Util.ActivityLog.Write("Feedback", $"Report a Problem: report copied with {errors.Count} recent error line(s); the Contact Us form opened.");
        return copied
            ? "Your problem report is copied. In the form that just opened, click the message box, press Ctrl+V, add what happened and press Send Message."
            : "The Contact Us form opened, but the report couldn't be copied. Use Copy Details below and paste them into your message.";
    }

    /// <summary>Opens the Contact Us form for this kind of message (also used by About and other pages).</summary>
    public void Send(FeedbackKind kind)
    {
        var link = FeedbackLinks.Build(kind, AppInfo.Feedback, AppInfo.Details);
        if (link is null) return;
        Shell.OpenUrl(link);
        Status = kind == FeedbackKind.Bug
            ? "The Contact Us form opened in your browser. Copy Details below and paste them into your message."
            : "The Contact Us form opened in your browser.";
    }
}
