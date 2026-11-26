using System.Windows.Controls;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;

namespace KodiakCleaner.App.Views;

public partial class SectorViewerTab : UserControl
{
    public SectorViewerTab() => InitializeComponent();

    private void GoTo_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not SectorViewerViewModel vm) return;
        ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        if (vm.GoCommand.CanExecute(null)) vm.GoCommand.Execute(null);
        e.Handled = true;
    }

    private void JumpBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (JumpBox.SelectedItem is not Pick<long> jump || DataContext is not SectorViewerViewModel vm) return;
        vm.JumpCommand.Execute(jump);
        JumpBox.SelectedItem = null;
    }
}
