// Registry enum values and pure text only; the App reads and writes the registry (Windows only).
#pragma warning disable CA1416
using KodiakCleaner.Core.Util;
using Microsoft.Win32;
using KodiakCleaner.Core.RegistryTools;

namespace KodiakCleaner.Core.Tools;

/// <summary>One registry value a privacy switch sets. <see cref="Default"/> null means Windows has no value there by default,
/// so turning the switch off deletes it. Values are DWORDs, or strings for the access switches.</summary>
public sealed record PrivacyValue(RegistryHive Hive, string SubKey, string Name, object Private, object? Default)
{
    public RegistryValueKind Kind => Private is string ? RegistryValueKind.String : RegistryValueKind.DWord;

    public bool IsPrivate(object? current) => current is not null && Same(current, Private);

    internal static bool Same(object a, object b) => a switch
    {
        int i => b is int j && i == j,
        string s => b is string t && string.Equals(s, t, StringComparison.OrdinalIgnoreCase),
        _ => Equals(a, b),
    };

    public string HiveName => Hive == RegistryHive.LocalMachine ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER";
}

/// <summary>A switch on the Privacy Switches page: On means the private choice is made.</summary>
public sealed record PrivacySwitch(string Title, string What, PrivacyValue[] Values)
{
    /// <summary>True when any value is in HKEY_LOCAL_MACHINE, so changing it needs administrator rights.</summary>
    public bool NeedsAdmin => Values.Any(v => v.Hive == RegistryHive.LocalMachine);

    /// <summary>On when every value already holds its private setting.</summary>
    public bool IsOn(Func<PrivacyValue, object?> read) => Values.All(v => v.IsPrivate(read(v)));

    /// <summary>The switch's command-line ID: its title in lower case with hyphens ("stop-tailored-experiences").</summary>
    public string Id => CliTable.Slug(Title);
}

/// <summary>
/// Privacy Switches (clarity review feature, 0.9.43): Windows' own privacy settings that are spread over Settings pages and
/// policies, in one list A to Z. Every switch only sets values Windows itself documents; turning it off puts Windows' default
/// back. Before each change the old values are saved as a .reg file (<see cref="Backup"/>) that also deletes values that
/// weren't there before.
/// </summary>
public static class PrivacySwitches
{
    private const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    private const string Consent = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";

    private static PrivacyValue User(string key, string name, object priv, object? def) => new(RegistryHive.CurrentUser, key, name, priv, def);
    private static PrivacyValue Machine(string key, string name, object priv, object? def) => new(RegistryHive.LocalMachine, key, name, priv, def);

    /// <summary>All switches, A to Z by title.</summary>
    public static readonly IReadOnlyList<PrivacySwitch> All = new PrivacySwitch[]
    {
        new("Block Apps From Using Your Location",
            "Apps can't ask where you are. Maps and weather then need you to type a place.",
            [User($@"{Consent}\location", "Value", "Deny", "Allow")]),
        new("Hide Suggestions in Settings",
            "Settings stops showing suggested content and offers.",
            [User(Cdm, "SubscribedContent-338393Enabled", 0, 1), User(Cdm, "SubscribedContent-353694Enabled", 0, 1),
             User(Cdm, "SubscribedContent-353696Enabled", 0, 1)]),
        new("Hide Suggestions in Start",
            "Start stops suggesting apps to install.",
            [User(Cdm, "SystemPaneSuggestionsEnabled", 0, 1), User(Cdm, "SubscribedContent-338388Enabled", 0, 1)]),
        new("Hide Tips About Windows",
            "Windows stops popping up tips, tricks and suggestions as you use it.",
            [User(Cdm, "SubscribedContent-338389Enabled", 0, 1), User(Cdm, "SoftLandingEnabled", 0, 1)]),
        new("Keep Fun Facts Off the Lock Screen",
            "The lock screen shows only its picture, without fun facts, tips and offers.",
            [User(Cdm, "RotatingLockScreenOverlayEnabled", 0, 1), User(Cdm, "SubscribedContent-338387Enabled", 0, 1)]),
        new("Keep Web Results Out of Start Search",
            "Searching from Start looks only on this PC, not on the web. Takes effect after you sign out.",
            [User(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, null),
             User(@"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0, null)]),
        new("Never Ask for Feedback",
            "Windows stops asking how it's doing.",
            [User(@"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0, null)]),
        new("Send Only Required Diagnostic Data",
            "Windows sends Microsoft only what it needs to stay secure and up to date, not how you use apps and features.",
            [Machine(@"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 1, null)]),
        new("Stop Activity History",
            "Windows stops keeping a list of the apps, files and sites you used for Timeline and \"pick up where you left off\".",
            [Machine(@"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0, null),
             Machine(@"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0, null)]),
        new("Stop Ads Based on Your Activity",
            "Turns off the advertising ID, so apps can't show you ads based on what you do in other apps.",
            [User(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0, 1)]),
        new("Stop Learning From Your Typing and Handwriting",
            "Windows stops collecting the words you type and write to build a personal dictionary.",
            [User(@"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1, 0),
             User(@"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1, 0),
             User(@"Software\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", 0, 1),
             User(@"Software\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", 0, 1)]),
        new("Stop Online Speech Recognition",
            "Voice typing and speech use only what's on this PC, so your voice isn't sent to Microsoft.",
            [User(@"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", 0, 1)]),
        new("Stop Recall Snapshots",
            "On Copilot+ PCs, Windows stops saving snapshots of your screen to search later.",
            [User(@"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, null),
             Machine(@"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, null)]),
        new("Stop Sharing Your Language List With Websites",
            "Websites can't read your list of languages to pick content for you.",
            [User(@"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut", 1, null)]),
        new("Stop Tailored Experiences",
            "Microsoft stops using your diagnostic data to show you personal tips, ads and recommendations.",
            [User(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, 1)]),
        new("Stop Tracking App Launches",
            "Start and search stop ranking apps by how often you open them.",
            [User(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs", 0, 1)]),
    };

    /// <summary>The values to write to make <paramref name="sw"/> on or off: (value, data); null data means delete.</summary>
    public static IEnumerable<(PrivacyValue Value, object? Data)> Changes(PrivacySwitch sw, bool on) =>
        sw.Values.Select(v => (v, on ? v.Private : v.Default));

    /// <summary>
    /// The saved report's lines (Ted, 2026-12-16: Privacy Switches saves a report like the other tools): what changed, what
    /// couldn't be, then every switch as it is now, A to Z.
    /// </summary>
    public static IReadOnlyList<string> ReportLines(IEnumerable<(string Title, bool On)> changed, IEnumerable<string> refused,
        IEnumerable<(string Title, bool On)> now)
    {
        static string State(bool on) => on ? "On (private)" : "Off (Windows' default)";
        var lines = new List<string> { "Changed:" };
        lines.AddRange(changed.Select(c => $"  {c.Title}: {State(c.On)}"));
        var no = refused.ToList();
        if (no.Count > 0)
        {
            lines.Add("");
            lines.Add("Not Changed:");
            lines.AddRange(no.Select(r => "  " + r));
        }
        var all = now.OrderBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        lines.Add("");
        lines.Add($"Every Switch Now ({all.Count(a => a.On)} of {all.Count} on):");
        lines.AddRange(all.Select(a => $"  {a.Title}: {State(a.On)}"));
        lines.Add("");
        lines.Add("Each change was backed up first in Backups\\Registry.");
        return lines;
    }

    /// <summary>
    /// A .reg file that puts the values back as they were: <paramref name="read"/> gives each value's current data, and a value
    /// that wasn't there is written as "name"=- so restoring the file removes it again.
    /// </summary>
    public static string Backup(IEnumerable<PrivacyValue> values, Func<PrivacyValue, object?> read)
    {
        var w = new RegFileWriter();
        foreach (var group in values.GroupBy(v => (v.Hive, v.SubKey)))
        {
            w.BeginKey($@"{group.First().HiveName}\{group.Key.SubKey}");
            foreach (var v in group)
            {
                var now = read(v);
                if (now is null) w.WriteDelete(v.Name);
                else w.WriteValue(v.Name, now is string ? RegistryValueKind.String : RegistryValueKind.DWord, now);
            }
        }
        return w.ToString();
    }
}
