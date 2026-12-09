using System.IO;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>This PC's own step times, in Logs\Step Times.csv (Ted, 2026-12-09). Read on first use; written as each step finishes.</summary>
public static class StepTimesStore
{
    public static string FilePath => Path.Combine(Settings.Data.Logs, "Step Times.csv");

    private static StepTimes? _times;
    private static StepTimes Times => _times ??= Load();

    private static StepTimes Load()
    {
        try { return new StepTimes(FilePath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return new StepTimes(); }
    }

    public static StepTimes.Summary? For(string key, string scope = "")
    {
        try { return Times.For(key, scope); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { return null; }
    }

    public static void Add(string key, string scope, TimeSpan took, DateTime whenUtc)
    {
        try { Times.Add(key, scope, took, whenUtc); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }
}
