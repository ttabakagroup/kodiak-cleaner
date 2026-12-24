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

    /// <summary>A prompt with its own buttons (left to right); returns the index of the one clicked, or <paramref name="cancelButton"/> for Esc.</summary>
    public static int Choose(MessageKind kind, string title, string message, string[] buttons, int defaultButton, int cancelButton, string? caution = null) =>
        Show(kind, title, message, caution, buttons, defaultButton, cancelButton);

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
    /// An error nothing else handled (audit, 2026-12-05): always written to the activity log and recorded in the error log (Ted,
    /// 2026-12-20), and shown in plain words instead of .NET's own text ("Object reference not set..."), with the error report's buttons.
    /// </summary>
    public static void Problem(Exception e)
    {
        KodiakCleaner.Core.Util.ErrorRecord? record = null;
        try
        {
            KodiakCleaner.Core.Util.ActivityLog.Error("Error", e, null);
            record = KodiakCleaner.Core.Util.ErrorLog.Record(e, KodiakCleaner.Core.Util.ErrorKind.Unhandled);
        }
        catch (Exception) { } // logging must never hide the message
        var message = KodiakCleaner.Core.Util.ActivityLog.IsUnexpected(e)
            ? $"Something went wrong inside {AppInfo.Name}, so that step stopped. Nothing else was changed."
            : $"That step stopped: {e.Message}";
        if (record is null) { Error(message); return; }
        ErrorReports.Offer("Something Needs Attention", message, [record]);
    }
}
