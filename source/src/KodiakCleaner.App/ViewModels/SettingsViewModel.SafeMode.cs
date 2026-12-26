using System.Windows.Input;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>Settings > Advanced > Safe Mode (Ted, 2026-12-20): Restart in Safe Mode, Start in Safe Mode and Turn On Safe Mode After Crashes.</summary>
public sealed partial class SettingsViewModel
{
    public bool InSafeMode => SafeMode.Active;

    public bool StartInSafeMode
    {
        get => S.StartInSafeMode;
        set
        {
            Apply(value, v => S.StartInSafeMode = v);
            ActivityLog.Write("Safe Mode", value ? "Always Use Safe Start turned on." : "Always Use Safe Start turned off.");
        }
    }

    public bool SafeModeAfterCrashes
    {
        get => S.SafeModeAfterCrashes;
        set => Apply(value, v => S.SafeModeAfterCrashes = v);
    }

    public ICommand RestartInSafeModeCommand => _restartSafe ??= new RelayCommand(SafeModeRun.RestartInSafeMode);
    public ICommand RestartNormallyCommand => _restartNormal ??= new RelayCommand(SafeModeRun.RestartNormally);
    public ICommand PausedSettingsCommand => _pausedSettings ??= new RelayCommand(() => SafeModeWindow.Open());
    private ICommand? _restartSafe, _restartNormal, _pausedSettings;
}
