namespace KodiakCleaner.Core.Tools;

/// <summary>
/// Battery Health (clarity review feature, 0.9.43): how much charge a laptop battery holds now compared with when it was new,
/// from the numbers Windows reads from the battery (designed and full-charge capacity, in mWh) and its charge cycles.
/// </summary>
public static class BatteryHealth
{
    /// <summary>Full-charge capacity as a percent of the designed capacity (null when either is unknown).</summary>
    public static int? Percent(long? designedMwh, long? fullMwh) =>
        designedMwh is > 0 && fullMwh is > 0 ? (int)Math.Round(Math.Min(fullMwh.Value * 100.0 / designedMwh.Value, 100)) : null;

    /// <summary>Good from 80%, Worn from 60%, else Replace Soon (the usual laptop maker thresholds).</summary>
    public static string Verdict(int percent) => percent >= 80 ? "Good" : percent >= 60 ? "Worn" : "Replace Soon";

    /// <summary>"87% of its original capacity (Good)".</summary>
    public static string Describe(int percent) => $"{percent}% of its original capacity ({Verdict(percent)})";

    /// <summary>"48.2 Wh".</summary>
    public static string Wh(long mwh) => $"{mwh / 1000.0:0.#} Wh";
}
