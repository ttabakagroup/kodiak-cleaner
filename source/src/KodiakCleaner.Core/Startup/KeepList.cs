using System.Text.Json;
using System.Text.Json.Serialization;

namespace KodiakCleaner.Core.Startup;

/// <summary>What starts with Windows: a startup entry, a scheduled task that runs at sign-in or startup, or a service.</summary>
public enum KeepKind { Startup, Task, Service }

/// <summary>
/// One thing that starts with Windows, as the Keep List sees it. <see cref="On"/> means it starts with Windows now; Windows' own
/// (and Kodiak Cleaner's own) are <see cref="IsWindows"/> and always stay on. <see cref="Handle"/> is the page's own object for it.
/// </summary>
public sealed record KeepCandidate(KeepKind Kind, string Key, string Name, string Program, bool On, bool IsWindows)
{
    [JsonIgnore] public object? Handle { get; init; }
    /// <summary>Who signed the program file (checked offline), "" when it isn't signed. Allowed publishers start without asking (Ted, 2026-12-20).</summary>
    public string Publisher { get; init; } = "";
    /// <summary>One of the Kodiak apps (Kodiak Cleaner, Kodiak Snap and the rest): always allowed, like Windows' own (Ted, 2026-12-20).</summary>
    public bool IsKodiak { get; init; }
    public string Id => KeepList.IdOf(Kind, Key);
    public string KindText => KeepList.KindText(Kind);
}

/// <summary>A record of something the Keep List (or you) turned off: when, why, and what it was before.</summary>
public sealed class TurnedOffRecord
{
    public KeepKind Kind { get; set; }
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Program { get; set; } = "";
    public DateTime TurnedOff { get; set; }
    public string Why { get; set; } = "";
    /// <summary>A service's start type before it was turned off ("Automatic", "AutomaticDelayed"), so it can be put back.</summary>
    public string? StartBefore { get; set; }
    /// <summary>When it was turned back on; null while it is still off.</summary>
    public DateTime? TurnedBackOn { get; set; }
    /// <summary>"You" when it was turned back on in Kodiak Cleaner; "Something else" when it was found on again.</summary>
    public string? TurnedBackOnBy { get; set; }
    /// <summary>When the review pop-up (or you) went over it; it isn't asked about again after that.</summary>
    public DateTime? Reviewed { get; set; }

    [JsonIgnore] public string Id => KeepList.IdOf(Kind, Key);
    [JsonIgnore] public bool IsOff => TurnedBackOn is null;
    /// <summary>Turned off by the Keep List, then found on again without Kodiak Cleaner: the program most likely turned itself back on.</summary>
    [JsonIgnore] public bool CameBack => TurnedBackOn is not null && TurnedBackOnBy == KeepList.SomethingElse;
}

/// <summary>
/// The Keep List (Ted, 2026-12-06): the startup programs, startup tasks and services you want to start with Windows. One button
/// keeps everything that's on now; one button turns off everything that isn't kept (turned off, never deleted, so it can be turned
/// back on). Every turn-off is recorded with when and why, and after <see cref="ReviewDays"/> days the review asks whether any should
/// come back. Kept in Backups\Startup History\keep-list.json.
/// </summary>
public sealed class KeepList
{
    public const string FileName = "keep-list.json";
    public const string SomethingElse = "Something else";
    public const string WhyNotKept = "Not allowed to start";
    public const string WhyYou = "You turned it off";
    public const int DefaultReviewDays = 7;
    /// <summary>The choices for "Ask me after"; 0 never asks.</summary>
    public static readonly int[] ReviewChoices = { 3, 7, 14, 30, 0 };

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public List<string> Kept { get; set; } = new();
    /// <summary>Allowed publishers (Ted, 2026-12-20): everything signed by one of these may start with Windows, now and when it's new.</summary>
    public List<string> Publishers { get; set; } = new();
    public List<TurnedOffRecord> TurnedOff { get; set; } = new();
    /// <summary>Days after a turn-off before the review asks about it; 0 = don't ask.</summary>
    public int ReviewDays { get; set; } = DefaultReviewDays;
    /// <summary>When Keep Everything That's On (or a Keep tick) was first used; until then the list is empty on purpose.</summary>
    public DateTime? SetUp { get; set; }

    /// <summary>Ask Me Later on the review pop-up: no pop-up before this time.</summary>
    public DateTime? AskAfter { get; set; }

    [JsonIgnore] public bool IsSetUp => SetUp is not null;

    /// <summary>True when the review should pop up now: something to review and not asked to wait.</summary>
    public bool MayAsk(DateTime now) => (AskAfter is null || now >= AskAfter) && ToReview(now).Count > 0;

    public static string IdOf(KeepKind kind, string key) => $"{kind}|{key}".ToUpperInvariant();

    public static string KindText(KeepKind kind) => kind switch
    {
        KeepKind.Startup => "Startup Program",
        KeepKind.Task => "Startup Task",
        KeepKind.Service => "Service",
        _ => kind.ToString(),
    };

    public static KeepList Load(string folder)
    {
        try
        {
            var path = Path.Combine(folder, FileName);
            if (!File.Exists(path)) return new KeepList();
            var list = JsonSerializer.Deserialize<KeepList>(File.ReadAllText(path), Json) ?? new KeepList();
            if (!ReviewChoices.Contains(list.ReviewDays)) list.ReviewDays = DefaultReviewDays;
            return list;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new KeepList();
        }
    }

    public void Save(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, path, overwrite: true);
    }

    public bool IsKept(KeepCandidate c) => c.IsWindows || c.IsKodiak || Kept.Contains(c.Id, StringComparer.OrdinalIgnoreCase) || IsAllowedPublisher(c.Publisher);

    /// <summary>Allowed by its own tick (not because it's Windows', a Kodiak app or from an allowed publisher).</summary>
    public bool IsKeptItself(KeepCandidate c) => Kept.Contains(c.Id, StringComparer.OrdinalIgnoreCase);

    public bool IsAllowedPublisher(string? publisher) =>
        !string.IsNullOrWhiteSpace(publisher) && Publishers.Contains(publisher.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Adds the publisher to (or takes it off) the allowed publishers. Returns true when the list changed.</summary>
    public bool AllowPublisher(string publisher, bool allow, DateTime now)
    {
        publisher = publisher.Trim();
        if (publisher.Length == 0) return false;
        var had = IsAllowedPublisher(publisher);
        Publishers.RemoveAll(p => p.Equals(publisher, StringComparison.OrdinalIgnoreCase));
        if (allow)
        {
            Publishers.Add(publisher);
            Publishers.Sort(StringComparer.CurrentCultureIgnoreCase);
        }
        SetUp ??= now;
        return had != allow;
    }

    /// <summary>
    /// One of the Kodiak apps (Ted, 2026-12-20: "automatically whitelist any Kodiak app"): the program file's name starts with
    /// "Kodiak" and its version information names Ted Tabaka as the company or a Kodiak product. Both have to match, so a program
    /// that only calls itself Kodiak isn't let through.
    /// </summary>
    public static bool IsKodiakProgram(string? program, string? company, string? product)
    {
        if (string.IsNullOrWhiteSpace(program)) return false;
        var file = (program.Replace('/', '\\').Split('\\').Last());
        if (!file.StartsWith("Kodiak", StringComparison.OrdinalIgnoreCase)) return false;
        return string.Equals(company?.Trim(), "Ted Tabaka", StringComparison.OrdinalIgnoreCase) ||
               (product?.Trim().StartsWith("Kodiak ", StringComparison.OrdinalIgnoreCase) ?? false);
    }

    public void Keep(KeepCandidate c, bool keep, DateTime now)
    {
        Kept.RemoveAll(k => k.Equals(c.Id, StringComparison.OrdinalIgnoreCase));
        if (keep) Kept.Add(c.Id);
        SetUp ??= now;
    }

    /// <summary>Keep Everything That's On: every non-Windows item that starts with Windows now joins the list. Returns how many were added.</summary>
    public int KeepAllOn(IEnumerable<KeepCandidate> items, DateTime now)
    {
        var added = 0;
        foreach (var c in items.Where(c => c.On && !c.IsWindows && !IsKept(c)))
        {
            Kept.Add(c.Id);
            added++;
        }
        SetUp ??= now;
        return added;
    }

    /// <summary>What Turn Off What's Not Kept turns off: on now, not Windows' own, not kept. A to Z.</summary>
    public List<KeepCandidate> ToTurnOff(IEnumerable<KeepCandidate> items) =>
        items.Where(c => c.On && !IsKept(c)).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>The newest record for the item, if it was ever turned off here.</summary>
    public TurnedOffRecord? Latest(string id) =>
        TurnedOff.Where(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).MaxBy(r => r.TurnedOff);

    public TurnedOffRecord NoteTurnedOff(KeepCandidate c, string why, DateTime now, string? startBefore = null)
    {
        var r = new TurnedOffRecord
        {
            Kind = c.Kind, Key = c.Key, Name = c.Name, Program = c.Program, TurnedOff = now, Why = why, StartBefore = startBefore,
        };
        TurnedOff.Add(r);
        return r;
    }

    /// <summary>Turned back on in Kodiak Cleaner: closes the record (it counts as reviewed) and, with <paramref name="keep"/>, keeps it.</summary>
    public void NoteTurnedOn(KeepCandidate c, DateTime now, bool keep)
    {
        if (Latest(c.Id) is { IsOff: true } r)
        {
            r.TurnedBackOn = now;
            r.TurnedBackOnBy = "You";
            r.Reviewed ??= now;
        }
        if (keep) Keep(c, true, now);
    }

    /// <summary>
    /// Looks at what starts with Windows now. Anything recorded as turned off that is on again, without Kodiak Cleaner, is marked
    /// as turned back on by something else (usually the program itself, when it starts or updates). Returns those.
    /// </summary>
    public List<TurnedOffRecord> Observe(IEnumerable<KeepCandidate> items, DateTime now)
    {
        var on = items.Where(c => c.On).Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var back = new List<TurnedOffRecord>();
        foreach (var r in TurnedOff.Where(r => r.IsOff && on.Contains(r.Id)).ToList())
        {
            if (Latest(r.Id) != r) continue;
            r.TurnedBackOn = now;
            r.TurnedBackOnBy = SomethingElse;
            r.Reviewed = null; // ask about it, even if it was reviewed while it was off
            back.Add(r);
        }
        return back;
    }

    /// <summary>
    /// What the review asks about: things still off that were turned off at least <see cref="ReviewDays"/> days ago and not yet
    /// reviewed, and things that turned themselves back on and haven't been looked at. Empty when the review is off.
    /// </summary>
    public List<TurnedOffRecord> ToReview(DateTime now)
    {
        if (ReviewDays <= 0) return new();
        var due = now - TimeSpan.FromDays(ReviewDays);
        return TurnedOff
            .Where(r => r.Reviewed is null && Latest(r.Id) == r && ((r.IsOff && r.TurnedOff <= due) || r.CameBack))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Everything still turned off here, newest first, for the review's "everything turned off" list.</summary>
    public List<TurnedOffRecord> StillOff() =>
        TurnedOff.Where(r => r.IsOff && Latest(r.Id) == r).OrderByDescending(r => r.TurnedOff).ToList();

    public void MarkReviewed(IEnumerable<TurnedOffRecord> records, DateTime now)
    {
        foreach (var r in records) r.Reviewed = now;
    }

    /// <summary>"Turned off Dec 6, 2026 · Not allowed to start" for a list row.</summary>
    public static string Describe(TurnedOffRecord r) =>
        r.CameBack ? $"Turned off {r.TurnedOff:MMM d}, then turned itself back on {r.TurnedBackOn:MMM d}"
        : r.IsOff ? $"Turned off {r.TurnedOff:MMM d, yyyy} · {r.Why}"
        : $"Turned off {r.TurnedOff:MMM d}, turned back on {r.TurnedBackOn:MMM d}";

    /// <summary>The review pop-up's heading, in Ted's words.</summary>
    public static string ReviewIntro(int days, int count) =>
        $"{(count == 1 ? "This was" : "These were")} turned off in the past {Math.Max(days, 1)} days, or turned {(count == 1 ? "itself" : "themselves")} back on. " +
        "Some programs change over time and may need to start with Windows again. Would you like to turn any back on?";
}
