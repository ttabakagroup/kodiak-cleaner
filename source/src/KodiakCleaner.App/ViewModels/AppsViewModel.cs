namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// Apps and Updates (Ted, 2026-12-06: consolidate the new tools): Built-In Apps and Program Updates as two tabs of one tool.
/// The old page keys still open their tab (--page=builtinapps, --page=programupdates).
/// </summary>
public sealed class AppsViewModel : ObservableObject, ILoadOnFirstVisit
{
    public AppsViewModel(BuiltInAppsViewModel builtIn, ProgramUpdatesViewModel updates) { BuiltIn = builtIn; Updates = updates; }

    public BuiltInAppsViewModel BuiltIn { get; }
    public ProgramUpdatesViewModel Updates { get; }

    /// <summary>The open tab's --page= key.</summary>
    public event Action<string>? TabChanged;
    private string _tab = "builtinapps";
    public string Tab
    {
        get => _tab;
        set
        {
            if (value is not ("builtinapps" or "programupdates") || !Set(ref _tab, value)) return;
            OnPropertyChanged(nameof(ShowBuiltIn)); OnPropertyChanged(nameof(ShowUpdates));
            EnsureLoaded();
            TabChanged?.Invoke(value);
        }
    }
    public bool ShowBuiltIn { get => Tab == "builtinapps"; set { if (value) Tab = "builtinapps"; } }
    public bool ShowUpdates { get => Tab == "programupdates"; set { if (value) Tab = "programupdates"; } }

    public void EnsureLoaded() { if (ShowBuiltIn) BuiltIn.EnsureLoaded(); }
}
