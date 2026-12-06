using System.IO;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>Simple or Advanced for a tool page (one-click audit, Ted 2026-12-06). See <see cref="ToolViews"/>.</summary>
public static class ToolView
{
    public static bool StartsSimple(string key) =>
        ToolViews.StartsSimple(key, Settings.Current.OpenToolsIn, Settings.Current.ToolViews);

    /// <summary>"Recommended: Simple · Last used: Advanced", read when the page is made (so it says how the tool was left last time).</summary>
    public static string Hint(string key) => ToolViews.Hint(key, Settings.Current.ToolViews);

    /// <summary>Keeps the view the person switched to, for Open Tools In: Last Used.</summary>
    public static void Remember(string key, bool simple)
    {
        var s = Settings.Current;
        if (s.ToolViews.TryGetValue(key, out var was) && was == simple) return;
        s.ToolViews[key] = simple;
        try { s.Save(); }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
    }
}
