namespace KodiakCleaner.App;

/// <summary>
/// A tool's last choices, kept between runs (Ted, 2026-12-19, missing-settings audit): Duplicate Finder, Large Files, Crash and Wake,
/// Services, Hash Checker and Task Manager. Stored in KodiakCleaner.ini's [Tool Choices] as "tool.choice=value"; Use Defaults clears them.
/// </summary>
public static class ToolMemory
{
    public static string Get(string key, string fallback) => Settings.Current.Choice(key) ?? fallback;
    public static bool Get(string key, bool fallback) => Settings.Current.Choice(key, fallback);
    public static int Get(string key, int fallback) => Settings.Current.Choice(key, fallback);
    public static T Get<T>(string key, T fallback) where T : struct, Enum =>
        Enum.TryParse<T>(Settings.Current.Choice(key), true, out var v) && Enum.IsDefined(v) ? v : fallback;
    public static void Put(string key, string value) => Settings.Current.SetChoice(key, value);
    public static void Put(string key, bool value) => Settings.Current.SetChoice(key, value);
    public static void Put(string key, int value) => Settings.Current.SetChoice(key, value);
    public static void Put<T>(string key, T value) where T : struct, Enum => Settings.Current.SetChoice(key, value.ToString());
}
