using System.Windows;
using System.Windows.Interop;
using KodiakCleaner.Core.Guards;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Kodiak Lock's pop-up (Ted, 2026-12-20): Unlock asks for the PIN or password (and starts Windows Hello by itself when it's set up and
/// Unlock With Windows Hello is on); Set Up asks for a new one twice. Wrong tries in a row make the next one wait (Core
/// <see cref="KodiakLock.WaitAfter"/>).
/// </summary>
public partial class LockWindow : Window
{
    private readonly bool _setUp;
    private readonly string _why;
    private static int _wrongInARow;
    private static DateTime _waitUntil = DateTime.MinValue;

    /// <summary>The new PIN's hash after Set Up.</summary>
    public string? NewHash { get; private set; }

    private LockWindow(bool setUp, string heading, string intro, string why)
    {
        InitializeComponent();
        _setUp = setUp;
        _why = why;
        Heading.Text = heading;
        Intro.Text = intro;
        if (setUp)
        {
            AgainPanel.Visibility = Visibility.Visible;
            FirstLabel.Text = "New PIN or Password";
            OkText.Text = "Save PIN";
            Note.Text = $"At least {KodiakLock.MinLength} characters: numbers, letters or both. " + KodiakLock.Honest;
        }
        else Note.Text = "Forgot it? The FAQ explains how to turn Kodiak Lock off without it.";
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Loaded += async (_, _) =>
        {
            First.Focus();
            if (_setUp || !Settings.Current.LockUseHello || !await WindowsHello.IsAvailableAsync()) return;
            HelloButton.Visibility = Visibility.Visible;
            await TryHelloAsync(); // one touch: Windows Hello opens by itself, the PIN box stays for when it's cancelled
        };
    }

    /// <summary>Asks for the PIN to open <paramref name="what"/>. True when it was given (or Windows Hello verified you).</summary>
    public static bool Unlock(string what, string why)
    {
        var self = what == "Kodiak Lock";
        var w = new LockWindow(false, self ? what : "Unlock " + what,
            self ? $"Type your PIN or password to {why}." : $"{what} is locked with Kodiak Lock. Type your PIN or password to {why}.", why)
        { Owner = OwnerWindow() };
        return w.ShowDialog() == true;
    }

    /// <summary>Asks for a new PIN twice; its hash, or null when cancelled.</summary>
    public static string? SetUp(bool change)
    {
        var w = new LockWindow(true, change ? "Change the PIN" : "Set Up Kodiak Lock",
            change ? "Type the new PIN or password you'll use to open the locked tools."
                   : "Pick a PIN or password. Kodiak Cleaner asks for it before the locked tools open.", "")
        { Owner = OwnerWindow() };
        return w.ShowDialog() == true ? w.NewHash : null;
    }

    private static Window? OwnerWindow() =>
        Application.Current.MainWindow is { IsVisible: true } m ? m : null;

    private void Pin_Changed(object sender, RoutedEventArgs e)
    {
        Problem.Visibility = Visibility.Collapsed;
        OkButton.IsEnabled = First.Password.Length > 0 && (!_setUp || Again.Password.Length > 0);
    }

    private async void Hello_Click(object sender, RoutedEventArgs e) => await TryHelloAsync();

    private async Task TryHelloAsync()
    {
        HelloButton.IsEnabled = false;
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (await WindowsHello.VerifyAsync(handle, $"Kodiak Lock: {_why}"))
            {
                Passed("Windows Hello");
                return;
            }
        }
        finally { HelloButton.IsEnabled = true; }
        First.Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (_setUp)
        {
            if (KodiakLock.Problem(First.Password, Again.Password) is { } problem) { Show(problem); return; }
            NewHash = KodiakLock.Hash(First.Password);
            DialogResult = true;
            return;
        }
        if (DateTime.Now < _waitUntil)
        {
            Show($"Too many wrong tries. Try again in {Math.Ceiling((_waitUntil - DateTime.Now).TotalSeconds):N0} seconds.");
            return;
        }
        if (KodiakLock.Verify(First.Password, Settings.Current.LockHash)) { Passed("the PIN"); return; }
        _wrongInARow++;
        _waitUntil = DateTime.Now + KodiakLock.WaitAfter(_wrongInARow);
        ActivityLog.Write("Kodiak Lock", "A wrong PIN or password was typed.");
        First.Clear();
        Show(_waitUntil > DateTime.Now ? $"That isn't it. Too many wrong tries: wait {KodiakLock.WaitAfter(_wrongInARow).TotalSeconds:N0} seconds." : "That isn't it. Try again.");
    }

    private void Passed(string how)
    {
        _wrongInARow = 0;
        ActivityLog.Write("Kodiak Lock", $"Unlocked with {how} to {_why}.");
        DialogResult = true;
    }

    private void Show(string text)
    {
        Problem.Text = text;
        Problem.Visibility = Visibility.Visible;
    }
}
