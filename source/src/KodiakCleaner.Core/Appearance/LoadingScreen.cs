namespace KodiakCleaner.Core.Appearance;

/// <summary>
/// The loading screen (Ted, 2026-12-14: "It seems to flash white when it loads. Is it possible to have it immediately say loading
/// with the accent color instead of white?"). It fills the place the window is about to open in with the accent color and says
/// "Loading" until the window has drawn itself, so a start never shows an empty white window. The same on Linux and Mac.
/// </summary>
public static class LoadingScreen
{
    /// <summary>What it says under the name. The dots after it come and go while it waits (see <see cref="Dots"/>).</summary>
    public const string Text = "Loading";

    /// <summary>How often a dot is added, in milliseconds.</summary>
    public const int DotEveryMs = 400;

    /// <summary>
    /// How long a window that is opened again (from the system tray) may take before the loading screen shows: one that is ready
    /// in time just appears, without a flash of color before it. A first start shows it straight away.
    /// </summary>
    public const int ReopenDelayMs = 250;

    /// <summary>The loading screen never stays longer than this, whatever happens to the window.</summary>
    public const int LongestMs = 60_000;

    /// <summary>The dots after <see cref="Text"/> at the given tick: none, one, two, three, then again. Motion off: always three.</summary>
    public static string Dots(int tick, bool motion) => motion ? new string('.', ((tick % 4) + 4) % 4) : "...";

    /// <summary>
    /// The text color on the accent: whichever of the scheme's two text-ready colors (its page background and its text, one light
    /// and one dark in every scheme) stands out more against it, so the words are readable on any accent, light or dark.
    /// </summary>
    public static string TextOn(string accentHex, string firstHex, string secondHex) =>
        AccentShades.Contrast(accentHex, firstHex) >= AccentShades.Contrast(accentHex, secondHex) ? firstHex : secondHex;
}
