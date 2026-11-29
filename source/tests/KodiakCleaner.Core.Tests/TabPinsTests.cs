using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class TabPinsTests
{
    [Fact]
    public void DefaultIsArchivesAndUsbWriter()
    {
        Assert.Equal(["open", "usb"], TabPins.Parse(null));
        Assert.Equal(["open", "usb"], TabPins.Parse(""));
    }

    [Fact]
    public void ArchivesAlwaysPinnedAndOrderFixed()
    {
        Assert.Equal(["open", "audio", "image"], TabPins.Parse("image, audio, nonsense"));
        Assert.Equal(["open", "usb"], TabPins.Unpin(["open", "usb"], "open"));
        Assert.Equal(["open"], TabPins.Unpin(["open", "usb"], "usb"));
        Assert.Equal(["open", "burn", "usb"], TabPins.Pin(["open", "usb"], "burn"));
        Assert.Equal("open,burn,usb", TabPins.Save(["usb", "burn"]));
    }

    [Fact]
    public void UnpinningEverythingStillSavesSomething()
    {
        // An empty value would read back as the default, so unpinning USB Writer must still save "open".
        var pins = TabPins.Unpin(["open", "usb"], "usb");
        Assert.Equal(["open"], TabPins.Parse(TabPins.Save(pins)));
    }
}
