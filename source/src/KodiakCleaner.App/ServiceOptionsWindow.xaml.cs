using System.Windows;
using System.Windows.Controls;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.App;

/// <summary>
/// Services > Service Options (Ted, 2026-12-07): one pop-up for the highlighted services with the four start types as choices (what each
/// means underneath) and Start, Stop and Restart. Everything goes through <see cref="ServicesViewModel"/>, so the page's rules stay in
/// one place: administrator rights, the protected list, the .reg backup, the Stop and Disable confirmations and the activity log.
/// </summary>
public partial class ServiceOptionsWindow : Window
{
    private readonly ServicesViewModel _vm;
    private List<ServiceInfo> _services;
    private readonly Dictionary<ServiceStart, RadioButton> _choices = new();

    private ServiceOptionsWindow(ServicesViewModel vm, List<ServiceInfo> services)
    {
        InitializeComponent();
        _vm = vm;
        _services = services;
        foreach (var start in vm.StartChoices.Select(c => c.Value))
        {
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = WindowsServices.StartText(start), Style = (Style)FindResource("SettingTitle") });
            text.Children.Add(new TextBlock { Text = WindowsServices.StartHelp(start), Style = (Style)FindResource("Caption"), TextWrapping = TextWrapping.Wrap });
            var choice = new RadioButton { GroupName = "ServiceStart", Style = (Style)FindResource("ChoiceCard"), Content = text };
            System.Windows.Automation.AutomationProperties.SetName(choice, WindowsServices.StartText(start));
            choice.Checked += (_, _) => UpdateButtons();
            _choices[start] = choice;
            Choices.Children.Add(choice);
        }
        Show(services, pickCurrent: true);
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>Opens the pop-up over the main window for these services.</summary>
    public static void Show(ServicesViewModel vm, List<ServiceInfo> services)
    {
        var w = new ServiceOptionsWindow(vm, services) { Owner = Application.Current.MainWindow };
        w.ShowDialog();
    }

    private ServiceStart? Picked => _choices.Where(c => c.Value.IsChecked == true).Select(c => (ServiceStart?)c.Key).FirstOrDefault();

    private void Show(List<ServiceInfo> services, bool pickCurrent)
    {
        _services = services;
        var one = services.Count == 1 ? services[0] : null;
        Heading.Text = one?.DisplayName ?? $"{services.Count} Services";
        Title = one is null ? "Service Options" : $"Service Options: {one.DisplayName}";
        Subheading.Text = one is null
            ? string.Join(", ", services.Select(s => s.DisplayName))
            : one.Description.Length > 0 ? one.Description : $"Windows has no description for {one.Name}.";

        var running = services.Count(s => s.IsRunning);
        StatusText.Text = one is not null
            ? $"{(one.State.Length > 0 ? one.State : "Unknown")}. Service name: {one.Name}."
            : $"{running} of {services.Count} running.";

        var starts = services.Select(s => s.Start).Distinct().ToList();
        StartNow.Text = starts.Count == 1
            ? $"Now set to {WindowsServices.StartText(starts[0])}."
            : "These are set to different start types now: " + string.Join(", ", services.Select(s => $"{s.DisplayName} ({s.StartText})")) + ".";
        if (pickCurrent)
        {
            foreach (var c in _choices.Values) c.IsChecked = false;
            if (starts.Count == 1 && _choices.TryGetValue(starts[0], out var current)) current.IsChecked = true;
        }

        var protectedOnes = services.Where(s => s.IsProtected).ToList();
        var notes = new List<string>();
        if (protectedOnes.Count > 0) notes.Add(WindowsServices.Refusal(protectedOnes[0], ServiceStart.Manual)!);
        if (services.Any(s => s.Start == ServiceStart.Unknown && !s.IsProtected))
            notes.Add(WindowsServices.Refusal(services.First(s => s.Start == ServiceStart.Unknown && !s.IsProtected), ServiceStart.Manual)!);
        if (!Elevation.IsAdministrator) notes.Add("Changing services needs administrator rights; Kodiak Cleaner offers to restart as administrator when you pick one.");
        else if (notes.Count == 0) notes.Add("The old start type is backed up to a .reg file before it changes.");
        Note.Text = string.Join(" ", notes);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var changeable = _services.Where(s => !s.IsProtected).ToList();
        var busy = _vm.IsBusy;
        StartButton.IsEnabled = !busy && changeable.Any(s => !s.IsRunning && s.Start != ServiceStart.Disabled);
        StopButton.IsEnabled = !busy && changeable.Any(s => s.IsRunning);
        RestartButton.IsEnabled = !busy && changeable.Any(s => s.IsRunning);
        var settable = changeable.Where(s => s.Start != ServiceStart.Unknown).ToList();
        foreach (var c in _choices.Values) c.IsEnabled = !busy && settable.Count > 0;
        SaveButton.IsEnabled = !busy && Picked is { } to && settable.Any(s => s.Start != to);
        Busy.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
    }

    private async Task<string?> Act(Func<Task<string?>> action, bool pickCurrent = false)
    {
        var task = action();
        UpdateButtons(); // the page is busy now
        var problem = await task;
        // Re-read the rows the page reloaded, by name, and keep the person's pick.
        Show(_services.Select(_vm.Current).ToList(), pickCurrent && problem is null);
        if (!string.IsNullOrEmpty(problem)) Note.Text = problem;
        else if (problem is null) Note.Text = _vm.LastResult;
        return problem;
    }

    private async void Start_Click(object sender, RoutedEventArgs e) => await Act(() => _vm.RunAsync(_services, "start"));
    private async void Stop_Click(object sender, RoutedEventArgs e) => await Act(() => _vm.RunAsync(_services, "stop"));
    private async void Restart_Click(object sender, RoutedEventArgs e) => await Act(() => _vm.RunAsync(_services, "restart"));

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (Picked is not { } to) return;
        await Act(() => _vm.ChangeStartAsync(_services, to), pickCurrent: true);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
