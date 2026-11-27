namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>How Resource Watch judges a program right now.</summary>
public sealed record FlagResult(bool Flagged, bool IsNew, bool IsUnsigned, bool Trusted, IReadOnlyList<string> Reasons, DateTime? LastOverUtc)
{
    public static FlagResult None { get; } = new(false, false, false, false, Array.Empty<string>(), null);
}

/// <summary>
/// Decides which programs are flagged (Ted, 2026-11-27): a program is flagged when it went over one of the limits in at least
/// <see cref="ResourceLimits.TimesForKnown"/> different hours in the last 7 days. A new program (its file created and first seen
/// in the last 7 days) or an unsigned one is held to half the limits (when Stricter is on) and is flagged the first time.
/// Programs marked trusted are never flagged, but their reasons still show. Windows' own programs are never new or unsigned.
/// </summary>
public static class ResourceFlags
{
    public static bool IsNew(WatchedApp app, DateTime nowUtc) =>
        app.Signature != SignatureKind.Windows &&
        app.FileCreatedUtc is { } created && nowUtc - created <= ResourceLimits.Window &&
        nowUtc - app.FirstSeenUtc <= ResourceLimits.Window;

    public static bool IsUnsigned(WatchedApp app) => app.Signature == SignatureKind.Unsigned;

    public static FlagResult Judge(WatchedApp app, IEnumerable<LimitEvent> events, ResourceLimits limits, bool trusted, DateTime nowUtc)
    {
        bool isNew = IsNew(app, nowUtc), unsigned = IsUnsigned(app);
        bool strict = isNew || unsigned;
        var from = nowUtc - ResourceLimits.Window;
        var over = events.Where(e => e.Id == app.Id && e.Utc >= from && e.Value >= limits.LimitFor(e.Kind, strict)).ToList();
        int hours = over.Select(e => UsageAccumulator.Trim(e.Utc, TimeSpan.FromHours(1))).Distinct().Count();
        bool flagged = !trusted && hours >= (strict ? 1 : ResourceLimits.TimesForKnown);
        // One reason per kind: the highest value, with when it happened.
        var reasons = over.GroupBy(e => e.Kind).OrderBy(g => g.Key)
            .Select(g => g.MaxBy(e => e.Value)!)
            .Select(e => $"{limits.Describe(e.Kind, e.Value)} ({e.Utc.ToLocalTime():MMM d, h:mm tt})")
            .ToList();
        if (hours == 1 && !strict && !trusted)
            reasons.Add("Not flagged yet: a program has to go over a limit in two different hours");
        return new FlagResult(flagged, isNew, unsigned, trusted, reasons, over.Count > 0 ? over.Max(e => e.Utc) : null);
    }
}
