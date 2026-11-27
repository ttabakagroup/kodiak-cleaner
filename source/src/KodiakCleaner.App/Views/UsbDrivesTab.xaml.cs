using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace KodiakCleaner.App.Views;

public partial class UsbDrivesTab : UserControl
{
    public UsbDrivesTab() => InitializeComponent();

    /// <summary>Download Linux opens its list of systems under the button.</summary>
    private void DownloadLinux_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } b) return;
        menu.PlacementTarget = b;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
