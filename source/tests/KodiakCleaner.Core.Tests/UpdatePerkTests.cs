using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Updates inside the app are a Supporter perk (Ted, 2026-12-25); checking and the new-version notice stay free.</summary>
public class UpdatePerkTests
{
    [Theory]
    [InlineData(InstallKind.Installed, true, true)]
    [InlineData(InstallKind.Portable, true, true)]
    [InlineData(InstallKind.Installed, false, false)]
    [InlineData(InstallKind.Portable, false, false)]
    [InlineData(InstallKind.Store, true, false)]  // the Store updates its own copy
    [InlineData(InstallKind.Store, false, false)]
    public void Only_supporter_copies_install_website_updates(InstallKind kind, bool supporter, bool expected) =>
        Assert.Equal(expected, UpdatePerk.InstallsInApp(kind, supporter));

    [Fact]
    public void The_store_copy_never_asks_for_a_code() =>
        Assert.False(UpdatePerk.NeedsSupporter(InstallKind.Store, false));

    [Fact]
    public void Checking_stays_free() =>
        Assert.True(InstallKinds.ChecksForUpdates(InstallKind.Installed) && InstallKinds.ChecksForUpdates(InstallKind.Portable));

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(false, false, false, false)] // nothing was installing on its own, so nothing changes for them
    public void Free_copies_that_installed_by_themselves_are_told_once(bool auto, bool scheduled, bool admin, bool expected)
    {
        Assert.Equal(expected, UpdatePerk.ShowChangeNotice(InstallKind.Installed, false, false, auto, scheduled, admin));
        Assert.False(UpdatePerk.ShowChangeNotice(InstallKind.Installed, false, alreadyShown: true, auto, scheduled, admin));
        Assert.False(UpdatePerk.ShowChangeNotice(InstallKind.Installed, isSupporter: true, false, auto, scheduled, admin));
        Assert.False(UpdatePerk.ShowChangeNotice(InstallKind.Store, false, false, auto, scheduled, admin));
    }

    [Fact]
    public void The_words_never_say_donate()
    {
        foreach (var text in new[] { UpdatePerk.FreeNote("Kodiak Cleaner"), UpdatePerk.ChangeNotice("Kodiak Cleaner"), UpdatePerk.FreeAvailable("x.", "Kodiak Cleaner") })
            Assert.DoesNotContain("donat", text, StringComparison.OrdinalIgnoreCase);
    }
}
