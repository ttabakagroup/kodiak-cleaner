using System.Globalization;

namespace KodiakCleaner.Core.Tools;

/// <summary>A likely cause or an event the person dismissed.</summary>
/// <param name="IsEvent">An event (What Happened) rather than a likely cause.</param>
/// <param name="Key">What it matches: <see cref="TroubleFinding.DismissKey"/>, or <see cref="Troubleshooter.EventKey"/>.</param>
/// <param name="Name">What the Dismissed list calls it ("Hard Shutdown", "Network: the Wi-Fi dropped 4 times").</param>
/// <param name="Always">Never Show Again; otherwise Hide for Now (it comes back if it happens again).</param>
/// <param name="When">Hide for Now: the newest occurrence it covers (an event's time; for a cause, when it was hidden).</param>
public sealed record TroubleDismissal(bool IsEvent, string Key, string Name, bool Always, DateTime When)
{
    public string KindText => IsEvent ? "Event" : "Likely Cause";
    public string HowText => Always ? "Never Show Again" : "Hidden Until It Happens Again";
    public string WhenText => When.ToString("g", CultureInfo.CurrentCulture);
}

/// <summary>
/// Dismissing Troubleshooter items (Ted, 2026-12-24: "hide specific troubleshooting actions that have been resolved manually or are
/// issues you're already aware of ... an option to permanently dismiss an event ... a long-standing issue that may not have a
/// resolution"). Hide for Now hides a likely cause until its area logs something new, or an event until the same kind happens
/// again; Never Show Again hides that cause or that kind of event for good. Advanced lists them with Show Again. Kept in
/// [Tool Choices] troubleshoot.dismissed (<see cref="Format"/>), on Linux and Mac in the same form.
/// </summary>
public static partial class Troubleshooter
{
    /// <summary>One kind of event: its title and area ("Hard Shutdown|Sleep").</summary>
    public static string EventKey(TroubleEvent e) => e.Title + "|" + e.Area;

    public static TroubleDismissal HideFinding(TroubleFinding f, bool always, DateTime now) =>
        new(false, f.DismissKey, $"{f.AreaText}: {f.Headline}", always, now);

    public static TroubleDismissal HideEvent(TroubleEvent e, bool always) =>
        new(true, EventKey(e), e.Title, always, e.When);

    /// <summary>Is this cause dismissed? Hide for Now lasts until a non-routine entry in its area (for a program, that program)
    /// is newer than when it was hidden.</summary>
    public static bool IsDismissed(TroubleFinding f, IReadOnlyList<TroubleSign> signs, IReadOnlyList<TroubleDismissal> all)
    {
        string key = f.DismissKey;
        foreach (var d in all)
        {
            if (d.IsEvent || d.Key != key) continue;
            if (d.Always) return true;
            string program = key.StartsWith("Programs:", StringComparison.Ordinal) ? key["Programs:".Length..] : "";
            bool newer = signs.Any(s => s.When > d.When && !s.IsRoutine && s.Area == f.Area
                                        && (program.Length == 0 || string.Equals(s.Reason, program, StringComparison.OrdinalIgnoreCase)));
            if (!newer) return true;
        }
        return false;
    }

    /// <summary>Is this event dismissed? Hide for Now covers that event and older ones of its kind; a newer one shows.</summary>
    public static bool IsDismissed(TroubleEvent e, IReadOnlyList<TroubleDismissal> all)
    {
        string key = EventKey(e);
        return all.Any(d => d.IsEvent && d.Key == key && (d.Always || e.When <= d.When));
    }

    /// <summary>The result without dismissed causes, its headline worked out again from what's left.</summary>
    public static TroubleResult WithoutDismissed(TroubleResult r, IReadOnlyList<TroubleDismissal> all, DateTime now)
    {
        if (all.Count == 0) return r;
        var left = r.Findings.Where(f => !IsDismissed(f, r.Signs, all)).ToList();
        if (left.Count == r.Findings.Count) return r;
        int days = Math.Max(1, (int)Math.Round((now - r.From).TotalDays));
        return r with { Findings = left, Headline = HeadlineFor(left, days) };
    }

    /// <summary>Adds or replaces (same kind and key) a dismissal.</summary>
    public static List<TroubleDismissal> Add(IReadOnlyList<TroubleDismissal> all, TroubleDismissal d) =>
        all.Where(x => x.IsEvent != d.IsEvent || x.Key != d.Key).Append(d).ToList();

    /// <summary>Saved form: one entry per item, ';' between entries, '|' between fields, each field escaped.</summary>
    public static string Format(IEnumerable<TroubleDismissal> all) =>
        string.Join(";", all.Select(d => string.Join("|",
            d.IsEvent ? "e" : "f", Uri.EscapeDataString(d.Key), Uri.EscapeDataString(d.Name), d.Always ? "1" : "0",
            d.When.Ticks.ToString(CultureInfo.InvariantCulture))));

    /// <summary>Reads <see cref="Format"/>; a broken entry is skipped.</summary>
    public static List<TroubleDismissal> ParseDismissed(string? text)
    {
        var list = new List<TroubleDismissal>();
        foreach (var entry in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = entry.Split('|');
            if (p.Length != 5 || p[0] is not ("e" or "f") || p[3] is not ("0" or "1")
                || !long.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks)
                || ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks) continue;
            try { list.Add(new(p[0] == "e", Uri.UnescapeDataString(p[1]), Uri.UnescapeDataString(p[2]), p[3] == "1", new DateTime(ticks))); }
            catch (UriFormatException) { }
        }
        return list;
    }
}
