using System.Windows;
using KodiakCleaner.App.Views;
using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// A small pop-up above the clock that answers the tray menu's Check for Updates (Ted, 2026-12-10): "You're Up to Date" with the green
/// checkmark, an update on its way with the info sign, a problem with the warning sign. One at a time; a newer answer replaces it.
/// </summary>
public partial class TrayNoticeWindow : Window
{
    private static TrayNoticeWindow? _open;
    private readonly AutoHideNotice _autoHide;
    private NoticeKind _kind = NoticeKind.Info;

    private TrayNoticeWindow()
    {
        InitializeComponent();
        _autoHide = new AutoHideNotice(Root, Close, kind: () => _kind);
        Loaded += (_, _) => PlaceByTheClock();
        SizeChanged += (_, _) => PlaceByTheClock();
    }

    /// <summary>Shows (or replaces) the pop-up. These answer a click in the tray menu, so they always show.</summary>
    public static void Show(NoticeKind kind, string text)
    {
        var w = _open ?? new TrayNoticeWindow();
        _open = w;
        w.Closed += (_, _) => { w._autoHide.Stop(); if (_open == w) _open = null; };
        w._kind = kind;
        w.Badge.Tag = kind.ToString();
        w.Heading.Text = TrayUpdate.ResultTitle(kind);
        w.Body.Text = text;
        System.Windows.Automation.AutomationProperties.SetName(w.Root, w.Heading.Text + ". " + text);
        ActivityLog.Write("Notifications", $"Tray pop-up ({kind}): {text}");
        if (!w.IsVisible) w.Show();
        else w._autoHide.Restart();
        // The pop-up never takes focus, so a screen reader hears it only as a notification (WCAG 4.1.3, audit 2026-12-22).
        Views.Announce.Say(w.Heading.Text + ". " + text, w.Root);
    }

    /// <summary>Bottom right of the work area (above the taskbar), where Windows' own notifications appear.</summary>
    private void PlaceByTheClock()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 16;
        Top = area.Bottom - ActualHeight - 16;
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => Close();
}
