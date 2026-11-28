using System.IO;
using System.Windows;
using KodiakCleaner.Core.Tools.Discs;

namespace KodiakCleaner.App;

/// <summary>A job in USB Writer History, ready for the table.</summary>
public sealed class UsbHistoryRow(JobRecord record)
{
    public JobRecord Record { get; } = record;
    public string WhenText => Record.When.ToString("g");
    public string Job => Record.Job;
    public string Image => Record.Image;
    public string Drive => Record.Drive;
    public string TimeText => JobHistory.Duration(Record.Seconds);
    public string Outcome => Record.Outcome;
}

/// <summary>One step of the selected job: its name, time, speed and a bar as long as its share of the job.</summary>
public sealed record UsbHistoryStep(string Name, string Time, string Speed, double BarWidth);

/// <summary>USB Writer History (Ted, 2026-11-28): see where the time goes; remove any job, clear all, or export as CSV.</summary>
public partial class UsbHistoryWindow : Window
{
    private readonly List<UsbHistoryRow> _rows = [];

    private UsbHistoryWindow()
    {
        InitializeComponent();
        Load();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    public static void ShowFor(Window? owner) => new UsbHistoryWindow { Owner = owner ?? Application.Current.MainWindow }.ShowDialog();

    private void Load()
    {
        _rows.Clear();
        _rows.AddRange(JobHistory.Load().Select(r => new UsbHistoryRow(r)));
        Jobs.ItemsSource = null;
        Jobs.ItemsSource = _rows;
        Empty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_rows.Count > 0) Jobs.SelectedIndex = 0;
        ShowDetail();
    }

    private UsbHistoryRow? Selected => Jobs.SelectedItem as UsbHistoryRow;

    private void Jobs_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => ShowDetail();

    private void ShowDetail()
    {
        var r = Selected?.Record;
        OpenLogButton.IsEnabled = r?.LogPath is { } log && File.Exists(log);
        if (r is null)
        {
            DetailTitle.Text = _rows.Count == 0 ? "" : "Select a job to see its steps.";
            DetailChoices.Text = DetailProblem.Text = "";
            Steps.ItemsSource = null;
            return;
        }
        DetailTitle.Text = $"{r.Job}: {r.Image} on {r.Drive}, {JobHistory.Duration(r.Seconds)} in all ({r.Outcome})";
        DetailChoices.Text = r.Choices.Length > 0 ? "Choices: " + r.Choices : "";
        DetailProblem.Text = r.Problem ?? "";
        double longest = Math.Max(1, r.Steps.Select(s => s.Seconds).DefaultIfEmpty(1).Max());
        Steps.ItemsSource = r.Steps.Select(s => new UsbHistoryStep(s.Name, JobHistory.Duration(s.Seconds), JobHistory.Speed(s), Math.Max(2, 240 * s.Seconds / longest))).ToList();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        var picked = Jobs.SelectedItems.OfType<UsbHistoryRow>().ToList();
        if (picked.Count == 0) return;
        JobHistory.Remove(picked.Select(p => p.Record.Id));
        Load();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Count == 0) return;
        if (!Dialogs.Confirm("Remove every job from USB Writer History? The logs stay in Reports.", "Clear History")) return;
        JobHistory.Clear();
        Load();
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Export USB Writer History", Filter = "CSV Files (*.csv)|*.csv", FileName = "USB Writer History.csv" };
        if (dialog.ShowDialog(this) != true) return;
        try { File.WriteAllText(dialog.FileName, JobHistory.ToCsv(_rows.Select(r => r.Record)), new System.Text.UTF8Encoding(true)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Dialogs.Error("Couldn't save the file: " + ex.Message); }
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (Selected?.Record.LogPath is { } log && File.Exists(log)) Shell.OpenFile(log);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
