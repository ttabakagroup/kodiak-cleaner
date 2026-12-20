using System.Collections.ObjectModel;
using System.Windows.Input;
using KodiakCleaner.Core.Guards;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One guard's switch under Guard My Choices.</summary>
public sealed class GuardRow : ObservableObject
{
    private readonly Action<GuardRow, bool> _changed;
    public GuardRow(GuardInfo info, bool on, Action<GuardRow, bool> changed) { Info = info; _on = on; _changed = changed; }
    public GuardInfo Info { get; }
    public string Title => Info.Title;
    public string What => Info.What;
    private bool _on;
    public bool IsOn { get => _on; set { if (Set(ref _on, value)) _changed(this, value); } }
}

/// <summary>One tool Kodiak Lock can lock (a checkmark: it's a batch selection).</summary>
public sealed class LockToolRow : ObservableObject
{
    private readonly Func<LockToolRow, bool, bool> _changed;
    public LockToolRow(LockableTool tool, bool on, Func<LockToolRow, bool, bool> changed) { Tool = tool; _on = on; _changed = changed; }
    public LockableTool Tool { get; }
    public string Title => Tool.Title;
    private bool _on;
    public bool IsLocked
    {
        get => _on;
        set
        {
            if (value == _on) return;
            if (_changed(this, value)) _on = value;
            OnPropertyChanged(); // a refused change ticks back
        }
    }
}

/// <summary>A Lock Again After choice.</summary>
public sealed record RelockOption(int Minutes, string Label);

/// <summary>Settings › Guards and Lock (Ted, 2026-12-20): Guard My Choices and Kodiak Lock.</summary>
public sealed partial class SettingsViewModel
{
    // ---- Guard My Choices ----

    private ObservableCollection<GuardRow>? _guards;
    /// <summary>The guards, A to Z; Built-In Apps Guard is on Windows only (the other two apps have no built-in apps tab).</summary>
    public ObservableCollection<GuardRow> Guards => _guards ??= new(ChoiceGuards.All.Select(g => new GuardRow(g, !S.GuardsOff.Contains(g.Kind), GuardChanged)));

    public bool GuardMyChoices
    {
        get => S.GuardMyChoices;
        set => Apply(value, v =>
        {
            S.GuardMyChoices = v;
            if (v) ChoiceGuard.TurnedOn();
            ActivityLog.Write(ChoiceGuard.Tool, v ? "Turned on." : "Turned off.");
        });
    }

    private void GuardChanged(GuardRow row, bool on)
    {
        if (on) S.GuardsOff.Remove(row.Info.Kind); else S.GuardsOff.Add(row.Info.Kind);
        S.Save();
        ActivityLog.Write(ChoiceGuard.Tool, $"{row.Title} turned {(on ? "on" : "off")}.");
    }

    public ICommand OpenGuardReportsCommand => _openGuardReports ??= new RelayCommand(() => ToolReports.Open(ChoiceGuard.Tool));
    public ICommand CheckGuardsNowCommand => _checkGuardsNow ??= new RelayCommand(async () =>
    {
        await ChoiceGuard.CheckAsync();
        (System.Windows.Application.Current as App)?.Notify("Every guard has looked. Anything it found is in the notices or its own pop-up.", "guards", NoticeTopic.Guards, NoticeKind.Good, asked: true);
    });
    private ICommand? _openGuardReports, _checkGuardsNow;

    // ---- Kodiak Lock ----

    /// <summary>Lock Risky Tools: turning it on asks for a new PIN; turning it off asks for the PIN.</summary>
    public bool LockRiskyTools
    {
        get => S.LockOn;
        set
        {
            if (value == S.LockOn) return;
            if (value)
            {
                var hash = S.LockHash ?? LockWindow.SetUp(change: false);
                if (hash is null) { OnPropertyChanged(); return; }
                Apply(true, _ => { S.LockHash = hash; S.LockOn = true; });
                ActivityLog.Write("Kodiak Lock", "Turned on.");
            }
            else
            {
                if (!LockGate.ConfirmChange("turn Kodiak Lock off")) { OnPropertyChanged(); return; }
                // Off forgets the PIN too, so turning it on again always starts with a new one.
                Apply(false, _ => { S.LockOn = false; S.LockHash = null; });
                ActivityLog.Write("Kodiak Lock", "Turned off.");
            }
            OnPropertyChanged(nameof(LockStatus));
        }
    }

    public string LockStatus => S.LockOn
        ? $"Locked: {ChoiceGuards.JoinNames(KodiakLock.Tools.Where(t => S.LockTools.Contains(t.Key)).Select(t => t.Title).ToList())}."
        : "Off. Turn it on to pick a PIN or password.";

    public string LockHonest => KodiakLock.Honest;

    private ObservableCollection<LockToolRow>? _lockTools;
    public ObservableCollection<LockToolRow> LockTools => _lockTools ??= new(KodiakLock.Tools.Select(t => new LockToolRow(t, S.LockTools.Contains(t.Key), LockToolChanged)));

    private bool LockToolChanged(LockToolRow row, bool locked)
    {
        if (!locked && !LockGate.ConfirmChange($"stop locking {row.Title}")) return false;
        S.LockTools.RemoveAll(k => k == row.Tool.Key);
        if (locked) S.LockTools.Add(row.Tool.Key);
        S.Save();
        ActivityLog.Write("Kodiak Lock", $"{row.Title} {(locked ? "is locked now" : "isn't locked any more")}.");
        OnPropertyChanged(nameof(LockStatus));
        return true;
    }

    public IReadOnlyList<RelockOption> RelockChoices { get; } = KodiakLock.RelockChoices.Select(c => new RelockOption(c.Minutes, c.Label)).ToList();

    public int LockRelock
    {
        get => S.LockRelock;
        set
        {
            if (value == S.LockRelock) return;
            // Waiting longer to lock again makes the lock weaker, so it asks; locking sooner never does.
            var weaker = value < 0 || (S.LockRelock >= 0 && value > S.LockRelock);
            if (weaker && !LockGate.ConfirmChange("change when Kodiak Lock locks again")) { OnPropertyChanged(); return; }
            S.LockRelock = value;
            S.Save();
            OnPropertyChanged();
        }
    }

    public bool LockUseHello
    {
        get => S.LockUseHello;
        set
        {
            if (value == S.LockUseHello) return;
            if (!LockGate.ConfirmChange("change how Kodiak Lock unlocks")) { OnPropertyChanged(); return; }
            Apply(value, v => S.LockUseHello = v);
        }
    }

    public ICommand ChangePinCommand => _changePin ??= new RelayCommand(() =>
    {
        if (!S.LockOn || !LockGate.ConfirmChange("change the PIN")) return;
        if (LockWindow.SetUp(change: true) is not { } hash) return;
        S.LockHash = hash;
        S.Save();
        ActivityLog.Write("Kodiak Lock", "The PIN or password was changed.");
        Dialogs.Info("The new PIN or password works from now on.", "PIN Changed");
    });

    public ICommand LockNowCommand => _lockNow ??= new RelayCommand(() =>
    {
        LockGate.LockNow();
        (System.Windows.Application.Current as App)?.Notify("Locked. The locked tools ask for the PIN again.", "guards", NoticeTopic.Guards, NoticeKind.Good, asked: true);
    });
    private ICommand? _changePin, _lockNow;
}
