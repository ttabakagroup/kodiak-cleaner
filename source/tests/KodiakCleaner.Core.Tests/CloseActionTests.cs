using KodiakCleaner.Core.Updates;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class CloseActionTests
{
    [Theory]
    [InlineData(false, false, CloseAction.Exit)]
    [InlineData(true, false, CloseAction.HideToTray)]
    [InlineData(false, true, CloseAction.InstallUpdate)]
    [InlineData(true, true, CloseAction.InstallUpdate)] // Close to System Tray must not keep a downloaded update waiting forever
    public void Close_button(bool closeToTray, bool updateWaiting, CloseAction expected) =>
        Assert.Equal(expected, CloseActions.Decide(closeToTray, updateWaiting));
}
