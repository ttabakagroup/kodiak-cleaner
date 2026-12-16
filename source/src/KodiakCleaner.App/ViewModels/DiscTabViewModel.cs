using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools.Archives;
using KodiakCleaner.Core.Tools.Discs;

namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// What every Archives and Discs tab beyond the archive itself shares (Burn, USB Drives, Audio CD, Windows Image, Sector Viewer):
/// one step at a time off the main thread, a progress bar with the step in words, Cancel, a step-by-step log in
/// Reports\Archives and Discs, and the result in words. Since 0.9.37 (Ted: each tool stays separate) each is its own tool in the
/// sidebar; Audio CD and Disc Burner share the Disc Burner page.
/// </summary>
public abstract class DiscTabViewModel : ObservableObject
{
    private CancellationTokenSource? _cts;

    /// <summary>What Use Image Open in Archives does (Ted, 2026-11-28: the old "Use the Open Image" wasn't clear), shown by its small i.</summary>
    public const string OpenImageHelp =
        "Archives and Discs opens ISO and disk images so you can look inside or change them. " +
        "Use Image Open in Archives picks the image open there, so you don't have to find it again; any changes you made there are saved first. " +
        "It's grayed out while nothing is open in Archives and Discs.";
    public ICommand AboutOpenImageCommand => _aboutOpenImage ??= new RelayCommand(() => Dialogs.Info(OpenImageHelp, "Use Image Open in Archives"));
    private ICommand? _aboutOpenImage;

    /// <param name="page">The page the corner card opens: the tool itself (null), or the page it sits on (Disc Burner's two parts).</param>
    protected DiscTabViewModel(object? page)
    {
        Page = page ?? this;
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy && CanCancel);
        OpenLastLogCommand = new RelayCommand(() => { JustDone = false; if (LastLog is { } f && File.Exists(f)) Shell.OpenFile(f); }, () => LastLog is not null);
        SeenResultCommand = new RelayCommand(() => JustDone = false);
    }

    /// <summary>The page these tabs sit on (the corner card opens it).</summary>
    public object Page { get; }

    public ICommand CancelCommand { get; }
    public ICommand OpenLastLogCommand { get; }
    /// <summary>The finished message was clicked: it stops pulsing.</summary>
    public ICommand SeenResultCommand { get; }
    private bool _justDone;
    /// <summary>A job just finished well (Ted, 2026-11-28): its message pulses in rainbow colors until clicked or the log is opened.</summary>
    public bool JustDone { get => _justDone; private set => Set(ref _justDone, value); }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { if (Set(ref _isBusy, value)) { OnPropertyChanged(nameof(IsIdle)); CommandManager.InvalidateRequerySuggested(); } } }
    public bool IsIdle => !_isBusy;

    // ------------------------------------------------------------------ the Simple 1-2-3 view (Ted, 2026-11-27)

    private bool _showAdvanced;
    /// <summary>Advanced Settings opened below the three steps (closed by default: the defaults suit most jobs).</summary>
    public bool ShowAdvanced { get => _showAdvanced; set => Set(ref _showAdvanced, value); }

    /// <summary>A step tile's state: "done", "now" (the next thing to do) or "wait" (an earlier step comes first).</summary>
    protected static string StepState(bool done, bool reachable) => done ? "done" : reachable ? "now" : "wait";

    /// <summary>Erasing a disc and a few DISM steps can't be stopped part way.</summary>
    private bool _canCancel = true;
    protected bool CanCancel { get => _canCancel; set { _canCancel = value; CommandManager.InvalidateRequerySuggested(); } }

    private string _busyText = "";
    public string BusyText { get => _busyText; private set => Set(ref _busyText, value); }

    private double _progress;
    public double Progress { get => _progress; private set => Set(ref _progress, value); }

    private bool _isIndeterminate;
    public bool IsIndeterminate { get => _isIndeterminate; private set => Set(ref _isIndeterminate, value); }

    private string _result = "";
    /// <summary>How the last step went, in words (shown under the actions).</summary>
    public string Result { get => _result; protected set { if (Set(ref _result, value)) OnPropertyChanged(nameof(HasResult)); } }
    public bool HasResult => _result.Length > 0;

    private bool _resultIsProblem;
    public bool ResultIsProblem { get => _resultIsProblem; private set => Set(ref _resultIsProblem, value); }

    private string? _lastLog;
    public string? LastLog { get => _lastLog; private set { if (Set(ref _lastLog, value)) OnPropertyChanged(nameof(HasLog)); } }
    public bool HasLog => _lastLog is not null;

    /// <summary>
    /// Runs one step off the main thread. <paramref name="work"/> gets the log, a progress reporter (step text and share done;
    /// null share = a moving bar) and the Cancel token, and returns the result text. Errors become the result, in words.
    /// </summary>
    protected async Task<bool> RunAsync(string title, Func<ArchiveLog, IProgress<UsbProgress>, CancellationToken, Task<string>> work)
    {
        _cts = new CancellationTokenSource();
        IsBusy = true; BusyText = title; Progress = 0; IsIndeterminate = true; Result = ""; ResultIsProblem = false; JustDone = false;
        using var task = BackgroundTasks.Start(Page, title);
        task.Stopper = _cts;
        using var autoPlay = AutoPlayGuard.Hold(); // no AutoPlay windows for the partitions being made
        using var log = ArchiveLog.Start(title);
        LastLog = log.FilePath;
        var progress = new Progress<UsbProgress>(p =>
        {
            BusyText = p.Step;
            IsIndeterminate = p.Fraction is null;
            if (p.Fraction is { } f) { Progress = Math.Clamp(f * 100, 0, 100); task.Percent = Progress; }
            else task.Percent = null;
        });
        try
        {
            Result = await work(log, progress, _cts.Token);
            log.Line("Done: " + Result);
            JustDone = true;
            return true;
        }
        catch (OperationCanceledException)
        {
            task.Stopped();
            log.Line("Stopped");
            Result = "Stopped.";
            return false;
        }
        catch (UnauthorizedAccessException ex) when (!Elevation.IsAdministrator)
        {
            log.Error(ex);
            Result = ex.Message;
            ResultIsProblem = true;
            Elevation.OfferRestart(ex.Message);
            return false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            log.Error(ex);
            Result = ex is System.Runtime.InteropServices.COMException com ? DiscBurner.Explain(com)
                : ex is ArchiveException or IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException ? ex.Message
                : $"Something unexpected went wrong: {ex.Message}";
            ResultIsProblem = true;
            return false;
        }
        finally
        {
            IsBusy = false; BusyText = ""; Progress = 0; IsIndeterminate = false; CanCancel = true;
            _cts.Dispose(); _cts = null;
        }
    }

    /// <summary>Sets a result without running anything (a choice that can't go ahead).</summary>
    protected void Problem(string text) { Result = text; ResultIsProblem = true; }

    protected static IProgress<double> Share(IProgress<UsbProgress> p, string step) =>
        new SyncProgress<double>(f => p.Report(new UsbProgress($"{step} {f:P0}", f)));

    public static string ByteText(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : b >= 1L << 20 ? $"{b / (double)(1L << 20):0} MB" : $"{b / 1024.0:0} KB";

    /// <summary>Hands values straight on (the outer Progress already moves them to the main thread).</summary>
    protected sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
