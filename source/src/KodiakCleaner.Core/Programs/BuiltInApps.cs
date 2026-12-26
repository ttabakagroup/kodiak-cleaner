using System.Text.Json;

namespace KodiakCleaner.Core.Programs;

/// <summary>One Store app installed for this user (Get-AppxPackage).</summary>
public sealed record StoreApp(string Name, string FullName, string FamilyName, string Version, string Publisher)
{
    /// <summary>A friendly name ("Weather" for Microsoft.BingWeather), or the package name with its publisher prefix dropped.</summary>
    public string Title => BuiltInApps.Known.TryGetValue(Name, out var k) ? k.Title : BuiltInApps.Tidy(Name);
    /// <summary>What it is and whether removing it is wise.</summary>
    public string Advice => BuiltInApps.Known.TryGetValue(Name, out var k) ? k.Advice : "";
    /// <summary>Windows needs it or you'd lose a way to get apps back: removing asks twice.</summary>
    public bool Keep => BuiltInApps.Known.TryGetValue(Name, out var k) && k.Keep;
}

/// <summary>
/// Built-In Apps (clarity review feature, 0.9.43): the Store apps that came with Windows or were added later, for this user, with
/// plain names and advice, and removal through Windows' own Remove-AppxPackage. A removed app can be installed again from the
/// Microsoft Store. Frameworks, system apps and apps Windows marks as non-removable are never listed.
/// </summary>
public static class BuiltInApps
{
    /// <summary>The PowerShell that lists them as JSON (one object, or an array).</summary>
    public const string ListScript =
        "Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.NonRemovable -and $_.SignatureKind -ne 'System' } | " +
        "Select-Object Name, PackageFullName, PackageFamilyName, @{n='Version';e={$_.Version.ToString()}}, Publisher | ConvertTo-Json -Compress";

    public static string RemoveScript(string fullName) => $"Remove-AppxPackage -Package '{fullName.Replace("'", "''")}'";

    /// <summary>Opens the app's page in the Microsoft Store, to install it again.</summary>
    public static string StoreLink(string familyName) => "ms-windows-store://pdp/?PFN=" + Uri.EscapeDataString(familyName);

    public static List<StoreApp> Parse(string json)
    {
        var list = new List<StoreApp>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        using var doc = JsonDocument.Parse(json);
        var items = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : new List<JsonElement> { doc.RootElement };
        foreach (var e in items)
        {
            string S(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var name = S("Name");
            if (name.Length == 0 || S("PackageFullName").Length == 0 || IsSupportPackage(name)) continue;
            var publisher = S("Publisher");
            var cn = publisher.Split(',').Select(p => p.Trim()).FirstOrDefault(p => p.StartsWith("CN=", StringComparison.OrdinalIgnoreCase));
            list.Add(new StoreApp(name, S("PackageFullName"), S("PackageFamilyName"), S("Version"), cn?[3..] ?? publisher));
        }
        return list.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// A Store app you added rather than one that came with Windows: not in <see cref="Known"/> (Windows' own apps, with their plain
    /// names and advice) and not published by Microsoft. Programs lists these beside the desktop programs (Ted, 2026-12-26).
    /// </summary>
    public static bool IsAddedByYou(StoreApp a) =>
        !Known.ContainsKey(a.Name) && !a.Name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) &&
        !a.Name.StartsWith("MicrosoftWindows.", StringComparison.OrdinalIgnoreCase) &&
        !a.Name.StartsWith("Windows.", StringComparison.OrdinalIgnoreCase) &&
        !a.Publisher.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase);

    /// <summary>"Clipchamp.Clipchamp" -> "Clipchamp"; "5319275A.WhatsAppDesktop" -> "WhatsAppDesktop" (the publisher prefix dropped).
    /// Version parts at the end stay with the name ("Contoso.Viewer.2.8" -> "Viewer 2.8"), never shown on their own: names
    /// like "0-x6" and "8" in review 0.9.75.3 were the last part of runtime package names (Ted, 2026-12-15).</summary>
    public static string Tidy(string name)
    {
        var parts = name.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return name;
        var end = parts.Length;
        while (end > 1 && char.IsDigit(parts[end - 1][0])) end--;
        if (end <= 1) return name;
        var version = string.Join('.', parts[end..]);
        return version.Length == 0 ? parts[end - 1] : parts[end - 1] + " " + version;
    }

    /// <summary>Pieces other apps run on (Windows App Runtime and its DDLM helpers, VCLibs, UI.Xaml, .NET Native, Store engagement
    /// and ads libraries, DirectX runtime). Windows doesn't always mark them as frameworks, but removing one breaks the apps that
    /// use it, so they're never listed (Ted, 2026-12-15: "What are these apps? 0-x6 and numbers?").</summary>
    public static bool IsSupportPackage(string name) =>
        SupportMarks.Any(m => name.Contains(m, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] SupportMarks =
    {
        "WinAppRuntime", "WindowsAppRuntime", "WindowsAppSDK", ".VCLibs", ".UI.Xaml", ".NET.Native", "Services.Store.Engagement",
        "Advertising.Xaml", "DirectXRuntime",
    };

    public sealed record KnownApp(string Title, string Advice, bool Keep = false);

    /// <summary>The apps Windows 10 and 11 come with, A to Z by package name.</summary>
    public static readonly IReadOnlyDictionary<string, KnownApp> Known = new Dictionary<string, KnownApp>(StringComparer.OrdinalIgnoreCase)
    {
        ["Clipchamp.Clipchamp"] = new("Clipchamp", "Video editor. Safe to remove if you don't edit videos."),
        ["Microsoft.549981C3F5F10"] = new("Cortana", "The old voice assistant. Safe to remove."),
        ["Microsoft.BingNews"] = new("News", "News headlines. Safe to remove."),
        ["Microsoft.BingSearch"] = new("Bing Search", "Web results in the Start menu search. Safe to remove."),
        ["Microsoft.BingWeather"] = new("Weather", "Weather forecasts. Safe to remove."),
        ["Microsoft.Copilot"] = new("Copilot", "Microsoft's AI assistant. Safe to remove."),
        ["Microsoft.DesktopAppInstaller"] = new("App Installer", "Installs apps and gives you winget, which Program Updates uses. Keep it.", Keep: true),
        ["Microsoft.GamingApp"] = new("Xbox", "The Xbox app for PC games and Game Pass. Safe to remove if you don't use it."),
        ["Microsoft.GetHelp"] = new("Get Help", "Microsoft's support app. Safe to remove."),
        ["Microsoft.Getstarted"] = new("Tips", "Tips about Windows. Safe to remove."),
        ["Microsoft.MicrosoftOfficeHub"] = new("Microsoft 365 (Office)", "A starter page for Office. Your Office programs stay. Safe to remove."),
        ["Microsoft.MicrosoftSolitaireCollection"] = new("Solitaire Collection", "Card games. Safe to remove."),
        ["Microsoft.MicrosoftStickyNotes"] = new("Sticky Notes", "Notes on your desktop. Remove only if you don't keep notes in it."),
        ["Microsoft.OutlookForWindows"] = new("Outlook (new)", "Microsoft's mail app. Safe to remove if you use another mail program."),
        ["Microsoft.Paint"] = new("Paint", "Simple drawing and picture editing."),
        ["Microsoft.People"] = new("People", "Contacts. Safe to remove."),
        ["Microsoft.PowerAutomateDesktop"] = new("Power Automate", "Automates tasks. Safe to remove if you don't use it."),
        ["Microsoft.ScreenSketch"] = new("Snipping Tool", "Screenshots (Windows key + Shift + S). Most people keep it."),
        ["Microsoft.SecHealthUI"] = new("Windows Security", "Your antivirus and firewall settings. Keep it.", Keep: true),
        ["Microsoft.StorePurchaseApp"] = new("Store Purchase App", "Lets the Microsoft Store take payments. Keep it.", Keep: true),
        ["Microsoft.Todos"] = new("Microsoft To Do", "To-do lists. Safe to remove if you don't use it."),
        ["Microsoft.Windows.Photos"] = new("Photos", "Opens your pictures. Keep it unless another program opens them."),
        ["Microsoft.WindowsAlarms"] = new("Clock", "Alarms, timers and world clocks."),
        ["Microsoft.WindowsCalculator"] = new("Calculator", "Most people keep it."),
        ["Microsoft.WindowsCamera"] = new("Camera", "Uses your webcam. Safe to remove if you don't have one."),
        ["Microsoft.WindowsFeedbackHub"] = new("Feedback Hub", "Sends feedback to Microsoft. Safe to remove."),
        ["Microsoft.WindowsMaps"] = new("Maps", "Offline maps. Safe to remove."),
        ["Microsoft.WindowsNotepad"] = new("Notepad", "Plain text editor. Kodiak Cleaner's Edit opens text files in it. Keep it.", Keep: true),
        ["Microsoft.WindowsSoundRecorder"] = new("Sound Recorder", "Records audio. Safe to remove."),
        ["Microsoft.WindowsStore"] = new("Microsoft Store", "Without it you can't install or reinstall Store apps. Keep it.", Keep: true),
        ["Microsoft.WindowsTerminal"] = new("Terminal", "Command Prompt and PowerShell in tabs. Keep it if you use the command line."),
        ["Microsoft.Xbox.TCUI"] = new("Xbox Live In-Game", "Xbox sign-in inside games. Remove only if you don't play Xbox PC games."),
        ["Microsoft.XboxGameOverlay"] = new("Xbox Game Bar Plugin", "Part of Game Bar. Safe to remove if you don't play games."),
        ["Microsoft.XboxGamingOverlay"] = new("Xbox Game Bar", "The Windows key + G overlay. Safe to remove if you don't play games."),
        ["Microsoft.XboxIdentityProvider"] = new("Xbox Identity Provider", "Xbox sign-in. Remove only if you don't play Xbox PC games."),
        ["Microsoft.XboxSpeechToTextOverlay"] = new("Xbox Speech to Text", "Game chat captions. Safe to remove."),
        ["Microsoft.YourPhone"] = new("Phone Link", "Connects an Android phone or iPhone. Safe to remove if you don't use it."),
        ["Microsoft.ZuneMusic"] = new("Media Player", "Plays music and videos. Keep it unless another player opens them."),
        ["Microsoft.ZuneVideo"] = new("Movies & TV", "Plays videos. Safe to remove if Media Player or another player opens them."),
        ["MicrosoftCorporationII.QuickAssist"] = new("Quick Assist", "Lets someone you trust help remotely. Safe to remove if you don't use it."),
        ["MicrosoftTeams"] = new("Microsoft Teams (free)", "Chat and calls. Safe to remove if you don't use it."),
        ["MSTeams"] = new("Microsoft Teams", "Chat and calls. Remove only if your work or school doesn't use it."),
    };
}
