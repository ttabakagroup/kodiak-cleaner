using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Error reports (Ted, 2026-12-20: "if the app or system detects an error caused by Kodiak Cleaner or one of its tools, it should log the
/// error and allow the user to copy it for submission ... a detailed log report that users can easily export with a click ... only the
/// specific information related to the error ... no data that could compromise the user's privacy ... as a zip file").
/// Core <see cref="ErrorLog"/> keeps each error in Logs\Errors (always on, on this PC only). Here: the start-up wiring, the check of
/// Windows' own Application log for Kodiak Cleaner crashes, the "closed unexpectedly" pop-up at the next start, and the three ways out
/// (Copy, Save as ZIP, Send after the preview). Nothing is ever sent on its own.
/// </summary>
public static class ErrorReports
{
    /// <summary>Sets what every record carries (version, Windows, admin) and the names to remove. Called once, early at start.</summary>
    public static void Start()
    {
        ErrorPrivacy.UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        ErrorPrivacy.UserName = Environment.UserName;
        ErrorPrivacy.MachineName = Environment.MachineName;
        ErrorLog.Context = Context;
        ErrorLog.CurrentTool = () => Application.Current?.Dispatcher.CheckAccess() == true
            ? (Application.Current.MainWindow?.DataContext as ViewModels.MainViewModel)?.CurrentTitle
            : null;
    }

    public static ErrorContext Context()
    {
        var d = AppInfo.Details;
        return new ErrorContext(d.VersionName, d.Windows, d.Administrator);
    }

    /// <summary>
    /// After start-up settles: reads Windows' Application log for Kodiak Cleaner crashes and hangs since the last look, then offers a
    /// report once for anything that closed Kodiak Cleaner (its own crash record or Windows'). Never during a quiet scheduled start.
    /// </summary>
    public static void CheckAfterStart(Dispatcher dispatcher)
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(8)).ConfigureAwait(false);
            try { ReadWindowsLog(); }
            catch (Exception e) { ActivityLog.Write("Error", "Couldn't read Windows' Application log for crashes: " + e.Message); }
            var closings = ErrorLog.UnseenClosings();
            if (closings.Count == 0)
            {
                // No error record, but the last start never got going (Windows' own record can be missing): Safe Mode alone is offered.
                if (SafeModeRun.LastRunCrashedWhileStarting && !SafeMode.Active)
                    _ = dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => WhenShown(OfferSafeModeOnly));
                return;
            }
            _ = dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => OfferWhenShown(closings));
        });
    }

    private static void OfferWhenShown(List<ErrorRecord> closings) => WhenShown(() => OfferAfterClosing(closings));

    private static void WhenShown(Action offer)
    {
        var w = Application.Current?.MainWindow;
        if (w is null) return;
        if (w.IsVisible && w.WindowState != WindowState.Minimized) { offer(); return; }
        // Started in the tray: asked the first time the window is opened, never as a surprise pop-up over other work.
        void Once(object? s, EventArgs e)
        {
            w.Activated -= Once;
            w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, offer);
        }
        w.Activated += Once;
    }

    private static void ReadWindowsLog()
    {
        var since = ErrorLog.LastSystemCheckUtc ?? DateTime.UtcNow.AddDays(-7);
        var now = DateTime.UtcNow;
        var days = Math.Max(1, (int)Math.Ceiling((now - since).TotalDays));
        var exe = Path.GetFileName(Environment.ProcessPath ?? "KodiakCleaner.exe");
        var xml = Wevtutil(["qe", "Application",
            "/q:*[System[(EventID=1000 or EventID=1002 or EventID=1026) and TimeCreated[timediff(@SystemTime) <= " + ((long)days * 86_400_000L) + "]]]",
            "/f:xml", "/rd:true", "/c:200"]);
        foreach (var r in SystemCrashes.Parse(xml, exe).Where(r => r.WhenUtc > since).Reverse())
            ErrorLog.RecordReported(r.WhenUtc, r.What, r.Message, r.Where);
        ErrorLog.LastSystemCheckUtc = now;
    }

    private static string Wevtutil(string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wevtutil.exe"))
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p is null) return "";
        var output = p.StandardOutput.ReadToEndAsync();
        if (!p.WaitForExit(20_000)) { try { p.Kill(); } catch (InvalidOperationException) { } return ""; }
        return output.Result;
    }

    /// <summary>The next start's pop-up: Kodiak Cleaner closed unexpectedly; one click saves or sends the report.</summary>
    public static void OfferAfterClosing(List<ErrorRecord> closings)
    {
        ErrorLog.MarkSeen(closings);
        var message = closings.Count == 1
            ? $"{AppInfo.Name} closed unexpectedly on {closings[0].WhenText}. Nothing else was changed."
            : $"{AppInfo.Name} closed unexpectedly {closings.Count} times since you last used it. Nothing else was changed.";
        Offer("Kodiak Cleaner Closed Unexpectedly", message, closings, offerSafeMode: !SafeMode.Active);
    }

    /// <summary>The last start closed while starting and nothing was recorded: Restart with Safe Start or Keep Going (Ted, 2026-12-20).</summary>
    private static void OfferSafeModeOnly()
    {
        int pick = Dialogs.Choose(MessageKind.Question, "Kodiak Cleaner Closed Unexpectedly",
            $"{AppInfo.Name} closed unexpectedly while it was starting last time. Nothing else was changed.\n\n" +
            "Restart with Safe Start pauses the settings that draw effects or run in the background, for one run, so you can see whether one of them is the cause. Nothing is lost.",
            null, ["Restart with Safe Start", "Keep Going"], 0, 1);
        if (pick == 0) SafeModeRun.RestartInSafeMode();
    }

    /// <summary>
    /// The buttons every error pop-up offers: Send Error Report (shows every word first), Copy Error Report, Save as ZIP, Close.
    /// <paramref name="records"/> are the errors the report is about.
    /// </summary>
    public static void Offer(string heading, string message, IReadOnlyList<ErrorRecord> records, bool offerSafeMode = false)
    {
        bool canSend = AppInfo.Feedback.IsConfigured;
        message += "\n\nAn error report was saved on this PC. It holds only what's needed to fix it, never your files, folder names, user name or PC name. " +
                   (canSend
                       ? "Send Error Report shows you every word, then sends it to Ted when you press Send. Copy Error Report puts it on the clipboard for the Contact Us form, and Save as ZIP makes a file you can attach."
                       : "Copy Error Report puts it on the clipboard, and Save as ZIP makes a file you can attach.");
        var buttons = canSend
            ? new[] { "Send Error Report", "Copy Error Report", "Save as ZIP", "Close" }
            : new[] { "Copy Error Report", "Save as ZIP", "Close" };
        // After a crash (Ted, 2026-12-20): Restart with Safe Start comes first, for one run with the risky settings paused.
        if (offerSafeMode)
        {
            message += "\n\nRestart with Safe Start pauses the settings that draw effects or run in the background, for one run, so you can see whether one of them is the cause.";
            buttons = ["Restart with Safe Start", .. buttons];
        }
        int pick = Dialogs.Choose(MessageKind.Problem, heading, message, null, buttons, 0, buttons.Length - 1);
        if (offerSafeMode)
        {
            if (pick == 0) { SafeModeRun.RestartInSafeMode(); return; }
            pick--;
        }
        if (!canSend) pick++;
        switch (pick)
        {
            case 0: Send(records); break;
            case 1: Copy(records); break;
            case 2: SaveZip(records); break;
        }
    }

    public static string Text(IReadOnlyList<ErrorRecord> records) =>
        ErrorReport.Build(AppInfo.Name, Context(), records, DateTime.Now);

    /// <summary>Copies the report; says so in a notice. Returns whether it reached the clipboard.</summary>
    public static bool Copy(IReadOnlyList<ErrorRecord> records)
    {
        var ok = ClipboardHelper.CopyOrExplain(Text(records));
        if (ok)
        {
            ActivityLog.Write("Feedback", $"Error report copied ({records.Count} error(s)).");
            Dialogs.Info("The error report is copied. Paste it (Ctrl+V) into the Contact Us form at www.kodiakcleaner.app/contact, or into an email, and add what you were doing.", "Error Report Copied");
        }
        return ok;
    }

    /// <summary>Saves the report as a ZIP on the Desktop (Documents if there's no Desktop) and shows it in File Explorer.</summary>
    public static string? SaveZip(IReadOnlyList<ErrorRecord> records)
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var path = Path.Combine(folder, ErrorReport.ZipName(AppInfo.Name, DateTime.Now));
        try
        {
            ErrorReport.SaveZip(path, Text(records), records);
            ActivityLog.Write("Feedback", $"Error report saved as a ZIP ({records.Count} error(s)).");
            try { Elevation.ShowInExplorer(path); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Dialogs.Error("The error report couldn't be saved: " + e.Message);
            return null;
        }
    }

    /// <summary>Opens the Send window with this report; it goes only when Send is pressed there.</summary>
    public static void Send(IReadOnlyList<ErrorRecord> records) =>
        ReportWindow.OpenError(Text(records), records.Count == 1 ? $"{records[0].ToolText}: {records[0].Summary}" : $"{records.Count} errors");
}
