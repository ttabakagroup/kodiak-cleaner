using System.Windows;

namespace KodiakCleaner.App;

/// <summary>
/// Every message Kodiak Cleaner shows. They use the themed <see cref="MessageWindow"/>, and fall back to the plain Windows box
/// only when the theme isn't loaded yet (an error very early during start-up).
/// </summary>
public static class Dialogs
{
    // No on the left, Yes on the right as the default (Enter) button; Esc or closing the window still means No (Ted, 0.8.50).
    private static readonly string[] YesNo = { "No", "Yes" };

    private static int Show(MessageKind kind, string heading, string message, string? caution, string[] buttons, int defaultButton, int cancelButton)
    {
        var app = Application.Current;
        if (app is null || !app.Resources.Contains("AccentButton"))
            return Fallback(kind, heading, message + (caution is null ? "" : "\n\n" + caution), buttons, defaultButton, cancelButton);
        if (!app.Dispatcher.CheckAccess())
            return app.Dispatcher.Invoke(() => Show(kind, heading, message, caution, buttons, defaultButton, cancelButton));
        return MessageWindow.Show(kind, heading, message, caution, buttons, defaultButton, cancelButton);
    }

    private static int Fallback(MessageKind kind, string heading, string message, string[] buttons, int defaultButton, int cancelButton)
    {
        var icon = kind switch
        {
            MessageKind.Warning or MessageKind.Problem or MessageKind.Danger => MessageBoxImage.Warning,
            MessageKind.Info => MessageBoxImage.Information,
            _ => MessageBoxImage.Question,
        };
        var set = buttons.Length switch { 1 => MessageBoxButton.OK, 2 => MessageBoxButton.YesNo, _ => MessageBoxButton.YesNoCancel };
        // The Windows box has its own button order, so match ours by label; custom labels map to Yes, No, Cancel in order.
        MessageBoxResult[] byPosition = buttons.Length == 1 ? [MessageBoxResult.OK] : [MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel];
        var map = buttons.Select((label, n) => label switch
        {
            "Yes" => MessageBoxResult.Yes,
            "No" => MessageBoxResult.No,
            "Cancel" => MessageBoxResult.Cancel,
            "OK" => MessageBoxResult.OK,
            _ => byPosition[n],
        }).ToArray();
        var r = MessageBox.Show(message, heading, set, icon, map[defaultButton]);
        var i = Array.IndexOf(map, r);
        return i < 0 ? cancelButton : i;
    }

    public static bool Confirm(string message, string? title = null) =>
        Show(MessageKind.Question, title ?? "Please Confirm", message, null, YesNo, 1, 0) == 1;

    /// <summary>
    /// A Yes/No question for steps that need care, with its <paramref name="caution"/> in a highlighted box. Yes is the default
    /// (Ted, 0.8.50) and shown as the risky choice; Esc or closing the window means No.
    /// </summary>
    public static bool Warn(string message, string? title = null, string? caution = null) =>
        Show(MessageKind.Warning, title ?? "Caution", message, caution, YesNo, 1, 0) == 1;

    /// <summary>
    /// The one prompt for every step that deletes, erases or removes (Ted, 2026-12-07: the same warning throughout). It looks like the
    /// pages' danger banner, and its box always ends with <see cref="DangerText.Standard"/>. Yes is the default; Esc or closing means No.
    /// </summary>
    public static bool Delete(string message, string? title = null, string? caution = null) =>
        Show(MessageKind.Danger, title ?? "Please Confirm", message, caution, YesNo, 1, 0) == 1;

    /// <returns>true = Yes, false = No, null = Cancel.</returns>
    public static bool? YesNoCancel(string message, string? title = null) =>
        Show(MessageKind.Question, title ?? "Please Choose", message, null, new[] { "No", "Yes", "Cancel" }, 1, 2) switch
        {
            1 => true,
            0 => false,
            _ => null,
        };

    /// <summary>A question with its own button labels. Returns the index of the button clicked (<paramref name="cancelButton"/> if closed).</summary>
    public static int Choose(MessageKind kind, string heading, string message, string? caution, string[] buttons, int defaultButton, int cancelButton) =>
        Show(kind, heading, message, caution, buttons, defaultButton, cancelButton);

    public static void Info(string message, string? title = null) =>
        Show(MessageKind.Info, title ?? AppInfo.Name, message, null, new[] { "OK" }, 0, 0);

    public static void Error(string message, string? title = null) =>
        Show(MessageKind.Problem, title ?? "Something Needs Attention", message, null, new[] { "OK" }, 0, 0);

    /// <summary>
    /// An error nothing else handled (audit, 2026-12-05): always written to the activity log, and a mistake in Kodiak Cleaner
    /// itself is shown in plain words instead of .NET's own text ("Object reference not set...").
    /// </summary>
    public static void Problem(Exception e)
    {
        try { KodiakCleaner.Core.Util.ActivityLog.Error("Error", e); } catch (Exception) { } // logging must never hide the message
        if (!KodiakCleaner.Core.Util.ActivityLog.IsUnexpected(e)) { Error(e.Message); return; }
        // A mistake in Kodiak Cleaner itself: Report a Problem right here (2026-12-10), one click to copy the report and open the form.
        var message = $"Something went wrong inside {AppInfo.Name}, so that step stopped. Nothing else was changed.\n\n" +
                      "The details were saved to the activity log. Send Log Report shows you a short report (never your files or name) and sends it to Ted when you press Send, so it can be fixed. Report a Problem copies it and opens the Contact Us form instead.";
        if (!AppInfo.Feedback.IsConfigured) { Error(message); return; }
        // Send Log Report (Ted, 2026-12-11) beside Report a Problem: the same report, sent from here after the preview.
        switch (Show(MessageKind.Problem, "Something Needs Attention", message, null, new[] { "Report a Problem", "Send Log Report", "OK" }, 2, 2))
        {
            case 0: Info(ViewModels.FeedbackViewModel.ReportProblem(), "Report a Problem"); break;
            case 1: SendReports.OpenLog(); break;
        }
    }
}
