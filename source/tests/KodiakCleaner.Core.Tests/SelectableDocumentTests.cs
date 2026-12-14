using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// The built-in documents (FAQ, Terms of Use, Privacy Policy, Why It Was Made) can be highlighted and copied (Ted, 2026-12-14:
/// "select and copy text from FAQ"), like What's New and the changelog.
/// </summary>
public class SelectableDocumentTests
{
    [Fact]
    public void Document_text_is_selectable()
    {
        var xaml = Repo.Read("src", "KodiakCleaner.App", "Views", "DocumentView.xaml");
        Assert.Contains("<TextBox x:Name=\"Text\"", xaml);
        Assert.Contains("Style=\"{StaticResource SelectableText}\"", xaml);
        Assert.DoesNotContain("<TextBlock x:Name=\"Text\"", xaml);
        // SectionTitle is a TextBlock style and can't be put on the TextBox.
        Assert.DoesNotContain("SectionTitle", xaml);
    }

    [Fact]
    public void Faq_uses_the_document_view()
    {
        var settings = Repo.Read("src", "KodiakCleaner.App", "Views", "SettingsView.xaml");
        Assert.Contains("<DataTemplate x:Key=\"faqPage\"><views:DocumentView", settings);
    }
}
