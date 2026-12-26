using System.Globalization;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// One setting Safe Mode pauses: where it is kept in the settings file, the value that is safe (off, Solid, 100%), its default when
/// the file doesn't have it yet, and the name and place a person knows it by.
/// </summary>
public sealed record SafeItem(string Section, string Key, string SafeValue, string DefaultValue, string Name, string Where);

/// <summary>A setting paused for this run: its real value (written back on every save) and whether it changed just before the crash.</summary>
public sealed class PausedSetting
{
    public PausedSetting(SafeItem item, string realValue, bool changedRecently)
    {
        Item = item;
        RealValue = realValue;
        ChangedRecently = changedRecently;
    }

    public SafeItem Item { get; }
    public string RealValue { get; }
    /// <summary>Different in the settings that last worked (the last time Kodiak Cleaner closed normally): the likely cause.</summary>
    public bool ChangedRecently { get; }
    /// <summary>Keep It Off: the safe value is saved for good instead of the real one.</summary>
    public bool KeepOff { get; set; }
    /// <summary>Changed by the person while in Safe Mode: their new value stands and it is no longer paused.</summary>
    public bool Released { get; set; }
}

/// <summary>Why this start is in Safe Mode.</summary>
public enum SafeReason
{
    None,
    /// <summary>Restart in Safe Mode, or the /safemode switch.</summary>
    Asked,
    /// <summary>Settings › Advanced › Safe Mode › Start in Safe Mode is on.</summary>
    AlwaysOn,
    /// <summary>It closed unexpectedly while starting, twice in a row: Safe Mode on its own.</summary>
    CrashedWhileStarting,
}

/// <summary>
/// What the last window start left behind (<c>Last Run.ini</c> in the data folder's Safe Mode folder): whether it is still open (never
/// closed normally), whether it got past start-up, how many starts in a row closed while starting, and Restart in Safe Mode's request.
/// </summary>
public sealed record SafeRunState(bool Open, bool Settled, int StartCrashesInARow, bool NextStartSafe, DateTime StartedUtc)
{
    public static readonly SafeRunState Empty = new(false, false, 0, false, DateTime.MinValue);

    public static SafeRunState Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Empty;
        var ini = IniFile.Parse(text);
        var started = DateTime.TryParse(ini.Get("Run", "StartedUtc"), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : DateTime.MinValue;
        return new SafeRunState(ini.GetBool("Run", "Open", false), ini.GetBool("Run", "Settled", false),
            Math.Clamp(ini.GetInt("Run", "StartCrashesInARow", 0), 0, 99), ini.GetBool("Run", "NextStartSafe", false), started);
    }

    public string Serialize()
    {
        var ini = new IniFile();
        ini.Set("Run", "Open", Open);
        ini.Set("Run", "Settled", Settled);
        ini.Set("Run", "StartCrashesInARow", StartCrashesInARow);
        ini.Set("Run", "NextStartSafe", NextStartSafe);
        ini.Set("Run", "StartedUtc", StartedUtc == DateTime.MinValue ? "" : StartedUtc.ToString("o", CultureInfo.InvariantCulture));
        return ini.Serialize("Kodiak Cleaner Safe Start: how the last start went. Safe to delete.");
    }
}

/// <summary>What a start decided: Safe Mode or not, why, whether the last run closed unexpectedly, and the state to save now.</summary>
public sealed record SafeStart(SafeReason Reason, bool LastRunUnclean, SafeRunState Now)
{
    public bool Safe => Reason != SafeReason.None;
}

/// <summary>
/// Safe Mode (Ted, 2026-12-20: "a safe mode option that disables specific settings that may have caused the crash ... also include a
/// 'Start in Safe Mode' toggle"). A start in Safe Mode reads the settings file as usual, then pauses the settings that draw effects or run in
/// the background (<see cref="WindowsItems"/>), for this run only: every save writes their real values back, so nothing is lost. The ones that
/// changed since Kodiak Cleaner last closed normally are named first as the likely cause. Keep It Off saves a paused one as off for good.
/// </summary>
public static class SafeMode
{
    /// <summary>The window start's switch, as /safemode or --safe-mode.</summary>
    public static readonly string[] Args = ["/safemode", "--safe-mode", "--safemode", "-safemode"];

    public static bool IsArg(string a) => Args.Contains(a, StringComparer.OrdinalIgnoreCase);

    /// <summary>Two starts in a row that closed before they got going turn Safe Mode on by themselves (with that setting on).</summary>
    public const int CrashesBeforeAutomatic = 2;

    /// <summary>How long a start runs before it counts as having got going.</summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(60);

    public const string FolderName = "Safe Mode";
    public const string StateFileName = "Last Run.ini";
    /// <summary>A copy of the settings file as it was the last time Kodiak Cleaner closed normally.</summary>
    public const string WorkedFileName = "Settings That Worked.ini";

    /// <summary>
    /// The Windows app's paused settings, in the order they are listed: looks and effects first, then what runs in the background. Never
    /// one that Windows itself holds (Recycle Bin menu, scheduled tasks), so Safe Mode never changes anything outside Kodiak Cleaner.
    /// </summary>
    public static readonly IReadOnlyList<SafeItem> WindowsItems =
    [
        new("Appearance", "WindowStyle", "Solid", "Solid", "Window Style", "Settings › Appearance"),
        new("Appearance", "Animations", "0", "1", "Animations", "Settings › Appearance"),
        new("Appearance", "LiquidAccent", "0", "0", "Liquid Glass Accent", "Settings › Appearance"),
        new("Appearance", "NightLight", "0", "0", "Night Light", "Settings › Appearance"),
        new("Appearance", "RainbowProgress", "0", "1", "Rainbow Progress", "Settings › Appearance"),
        new("Appearance", "TextSize", "100", "100", "Text Size", "Settings › Appearance"),
        new("Layout", "SnapToEdges", "0", "1", "Snap the Window to Screen Edges", "Settings › General › Window"),
        new("Performance", "ReadyAhead", "0", "1", "Ready the Tools You Use Most", "Settings › Tools"),
        new("Game Mode", "On", "0", "1", "Game Mode", "Settings › General"),
        new("Guards", "On", "0", "1", "Guard My Choices", "Settings › Guards and Lock"),
        new("General", "NotifyNewStartup", "0", "1", "Tell Me About New Startup Programs", "Settings › General › Pop-Ups and Alerts"),
        new("General", "WorkingIcon", "0", "1", "Show a Moving Icon While Cleaning Without a Window", "Settings › Cleaning › Automatic Cleaning"),
        new("Resource Watch", "Enabled", "0", "0", "Watch Resource Use", "Resource Watch"),
        new("Resource Watch", "HiddenActivity", "0", "1", "Check Automatically (Hidden Activity)", "Resource Watch"),
        new("Task Manager", "TrayReadout", "0", "0", "Show CPU and Memory by the Clock", "Task Manager"),
    ];

    // ----- This run -----

    public static SafeReason Reason { get; private set; }
    public static bool Active => Reason != SafeReason.None;
    public static IReadOnlyList<PausedSetting> Paused { get; private set; } = [];

    /// <summary>Starts Safe Mode for this run with what <see cref="Pause"/> paused.</summary>
    public static void Begin(SafeReason reason, IReadOnlyList<PausedSetting> paused)
    {
        Reason = reason;
        Paused = paused;
    }

    /// <summary>Back to normal (tests, and the app after Restart Normally hands over).</summary>
    public static void End()
    {
        Reason = SafeReason.None;
        Paused = [];
    }

    /// <summary>The paused settings still held off for this run, likely causes first.</summary>
    public static IReadOnlyList<PausedSetting> StillPaused => Paused.Where(p => !p.Released).ToList();

    // ----- Deciding at start -----

    /// <summary>
    /// Decides this window start from what the last one left behind. A start that is still marked open closed unexpectedly; one that closed
    /// before it got going (not <see cref="SafeRunState.Settled"/>) counts toward <see cref="CrashesBeforeAutomatic"/>.
    /// </summary>
    public static SafeStart Decide(SafeRunState last, DateTime nowUtc, bool startInSafeMode, bool asked, bool automaticAfterCrashes)
    {
        bool unclean = last.Open;
        int crashes = unclean && !last.Settled ? last.StartCrashesInARow + 1 : 0;
        var reason = asked || last.NextStartSafe ? SafeReason.Asked
            : startInSafeMode ? SafeReason.AlwaysOn
            : automaticAfterCrashes && crashes >= CrashesBeforeAutomatic ? SafeReason.CrashedWhileStarting
            : SafeReason.None;
        return new SafeStart(reason, unclean, new SafeRunState(true, false, crashes, false, nowUtc));
    }

    // ----- Pausing and saving -----

    /// <summary>
    /// Sets each item's safe value in <paramref name="settings"/> (the file just read, before the app reads it) and returns what was paused
    /// with its real value. Items already at the safe value aren't listed. <paramref name="worked"/> is the copy from the last normal close.
    /// </summary>
    public static List<PausedSetting> Pause(IniFile settings, IEnumerable<SafeItem> items, IniFile? worked)
    {
        var paused = new List<PausedSetting>();
        foreach (var item in items)
        {
            var real = settings.Get(item.Section, item.Key) ?? item.DefaultValue;
            if (Same(real, item.SafeValue)) continue;
            var before = worked is null ? null : worked.Get(item.Section, item.Key) ?? item.DefaultValue;
            paused.Add(new PausedSetting(item, real, before is not null && !Same(before, real)));
            settings.Set(item.Section, item.Key, item.SafeValue);
        }
        // Likely causes first, then the list's own order.
        return paused.Select((p, i) => (p, i)).OrderBy(x => x.p.ChangedRecently ? 0 : 1).ThenBy(x => x.i).Select(x => x.p).ToList();
    }

    /// <summary>
    /// Before the settings file is written in Safe Mode: puts each paused setting's real value back, unless Keep It Off was chosen or the
    /// person changed it themselves in Safe Mode (then their value stands and it is released).
    /// </summary>
    public static void WriteBack(IniFile settings, IEnumerable<PausedSetting> paused)
    {
        foreach (var p in paused)
        {
            if (p.Released || p.KeepOff) continue;
            var now = settings.Get(p.Item.Section, p.Item.Key);
            if (now is null || Same(now, p.Item.SafeValue)) settings.Set(p.Item.Section, p.Item.Key, p.RealValue);
            else p.Released = true;
        }
    }

    /// <summary>Equal as settings values: case doesn't matter, and 1/true/on and 0/false/off are the same.</summary>
    public static bool Same(string? a, string? b)
    {
        static string N(string? v) => (v ?? "").Trim().ToLowerInvariant() switch
        {
            "1" or "true" or "yes" or "on" => "1",
            "0" or "false" or "no" or "off" => "0",
            var s => s,
        };
        return N(a) == N(b);
    }

    // ----- Words -----

    /// <summary>The banner's line for this run.</summary>
    public static string BannerText(SafeReason reason, int paused, int likely)
    {
        var why = reason switch
        {
            SafeReason.AlwaysOn => "Always Use Safe Start is on",
            SafeReason.CrashedWhileStarting => $"Kodiak Cleaner closed unexpectedly while starting, {CrashesBeforeAutomatic} times in a row",
            _ => "you asked for it",
        };
        var what = paused == 0
            ? "Nothing needed pausing: your effects and background features were already off."
            : $"{Count(paused, "setting")} {(paused == 1 ? "is" : "are")} paused for now" +
              (likely > 0 ? $", {likely} of {(paused == 1 ? "it" : "them")} changed just before the problem." : ". Nothing is lost.");
        return $"Safe Start, because {why}. {what}";
    }

    /// <summary>One paused setting's line in the Safe Mode window.</summary>
    public static string Describe(PausedSetting p) =>
        $"{p.Item.Name} ({p.Item.Where}): {ValueText(p.RealValue)}, paused as {ValueText(p.Item.SafeValue)}" +
        (p.ChangedRecently ? ". Changed since Kodiak Cleaner last closed normally." : ".");

    public static string ValueText(string v) => Same(v, "1") ? "On" : Same(v, "0") ? "Off"
        : int.TryParse(v, out var n) && n >= 50 && n <= 300 ? n + "%"
        : !int.TryParse(v, out _) && Enum.TryParse<Appearance.WindowLook>(v, true, out var look) && Enum.IsDefined(look)
            ? Appearance.WindowLooks.All.First(a => a.Look == look).Name
            : v;

    private static string Count(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";
}
