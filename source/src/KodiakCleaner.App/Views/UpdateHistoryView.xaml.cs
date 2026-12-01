using System.Windows;
using System.Windows.Controls;
using KodiakCleaner.App.ViewModels;

namespace KodiakCleaner.App.Views;

public partial class UpdateHistoryView : UserControl
{
    private bool _syncing;

    public UpdateHistoryView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is UpdateHistoryViewModel old)
            {
                old.ProgramsCleared -= ClearPicked;
                old.ProgramsPicked -= Pick;
            }
            if (e.NewValue is UpdateHistoryViewModel vm)
            {
                vm.ProgramsCleared += ClearPicked;
                vm.ProgramsPicked += Pick;
            }
        };
    }

    /// <summary>Click, Ctrl-click, Shift-click or drag in the Programs list picks whose records show.</summary>
    private void Programs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || DataContext is not UpdateHistoryViewModel vm) return;
        vm.PickPrograms(ProgramList.SelectedItems.OfType<HistoryProgram>());
    }

    private void ClearPicked()
    {
        _syncing = true;
        try { ProgramList.UnselectAll(); }
        finally { _syncing = false; }
    }

    private void Pick(IReadOnlyCollection<string> keys)
    {
        if (DataContext is not UpdateHistoryViewModel vm) return;
        var items = vm.Programs.Where(p => keys.Contains(p.Key)).ToList();
        _syncing = true;
        try
        {
            ProgramList.SelectedItems.Clear();
            foreach (var item in items) ProgramList.SelectedItems.Add(item);
            if (items.Count > 0) ProgramList.ScrollIntoView(items[0]);
        }
        finally { _syncing = false; }
    }
}
