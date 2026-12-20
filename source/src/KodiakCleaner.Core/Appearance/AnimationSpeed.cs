namespace KodiakCleaner.Core.Appearance;

/// <summary>
/// Animation Speed (Ted, 2026-12-20, from Kodiak Snap's Animations page): Fast, Medium (as before) or Slow, under Settings >
/// Appearance > Motion. Only how long motions take changes; their easing never overshoots (no spring, Ted 2026-12-07).
/// The same three choices and factors on Windows, Linux and Mac.
/// </summary>
public static class AnimationSpeed
{
    public const string Fast = "Fast", Medium = "Medium", Slow = "Slow";
    public static readonly IReadOnlyList<string> Choices = [Fast, Medium, Slow];

    /// <summary>How long a motion takes compared with Medium.</summary>
    public static double Factor(string? speed) => Normalize(speed) switch
    {
        Fast => 0.7,
        Slow => 1.5,
        _ => 1.0,
    };

    public static string Normalize(string? speed) =>
        Choices.FirstOrDefault(c => c.Equals(speed?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Medium;
}
