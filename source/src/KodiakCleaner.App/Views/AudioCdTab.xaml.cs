using System.Windows.Controls;
using KodiakCleaner.App.ViewModels;

namespace KodiakCleaner.App.Views;

public partial class AudioCdTab : UserControl
{
    public AudioCdTab() => InitializeComponent();

    private void FileGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is AudioCdViewModel vm) vm.HighlightedFiles = FileGrid.SelectedItems.Cast<AudioFileRow>().ToList();
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }
}
