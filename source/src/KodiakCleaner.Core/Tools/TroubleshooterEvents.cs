using System.Globalization;

namespace KodiakCleaner.Core.Tools;

/// <summary>How bad one event was: Serious (red: a blue screen, a hard shutdown, a hardware error) or Warning (yellow).</summary>
public enum EventLevel { Serious, Warning }

/// <summary>
/// One thing that happened, in plain words (Ted, 2026-12-23: "red or yellow exclamation points to indicate that an event occurred,
/// what it shows, and what may have happened ... hard shutdowns and blue screens"). Simple shows the title, time, what happened and
/// the likely causes; Advanced adds what to try and the log entries behind it.
/// </summary>
public sealed record TroubleEvent(DateTime When, EventLevel Level, TroubleArea Area, string Title, string Happened,
                                  IReadOnlyList<string> Causes, IReadOnlyList<string> ToTry, IReadOnlyList<TroubleSign> Entries)
{
    public string WhenText => When.ToString("g", CultureInfo.CurrentCulture);
    public string LevelText => Level == EventLevel.Serious ? "Serious" : "Warning";
    public bool IsSerious => Level == EventLevel.Serious;
    public string AreaText => Troubleshooter.AreaName(Area);
    public string CausesText => string.Join("\n", Causes.Select(c => "• " + c));
    public string ToTryText => string.Join("\n", ToTry.Select(c => "• " + c));
    public string DetailsText => string.Join("\n", Entries.Select(Troubleshooter.EntryLine));
}

public static partial class Troubleshooter
{
    /// <summary>"12/22/2026 3:04 PM  Kernel-Power event 41: Unexpected Shutdown. The PC stopped ... — Windows' own words".</summary>
    public static string EntryLine(TroubleSign s) =>
        $"{s.WhenText}  {(s.LogEntry.Length > 0 ? s.LogEntry : s.Source)}: {s.What}. {s.Detail}"
        + (s.Message.Length > 0 && !s.Message.Equals(s.Detail, StringComparison.OrdinalIgnoreCase) ? $"\n    Windows says: {s.Message}" : "");

    /// <summary>Entries of one kind close together (within <paramref name="seconds"/> of the one before) make one group; oldest first.</summary>
    private static List<List<TroubleSign>> Groups(IEnumerable<TroubleSign> signs, double seconds)
    {
        var groups = new List<List<TroubleSign>>();
        foreach (var s in signs.OrderBy(s => s.When))
        {
            if (groups.Count > 0 && (s.When - groups[^1][^1].When).TotalSeconds <= seconds) groups[^1].Add(s);
            else groups.Add([s]);
        }
        return groups;
    }

    private static readonly string[] StopCauses = ["The power went out or the power cable came loose",
        "The power button was held down because the computer froze",
        "Overheating: the computer turns itself off to protect itself",
        "A failing power supply, or a laptop battery or charger"];

    private static readonly string[] SleepStopCauses = ["A driver that can't handle sleep (graphics, network or USB)",
        "The BIOS or chipset driver needs an update",
        "Fast Startup or hibernation not waking properly"];

    private static List<string> BlueCauses(TroubleArea area) => area switch
    {
        TroubleArea.Sleep => ["A driver couldn't handle going to sleep or waking up (often network, graphics or USB)", "The BIOS or chipset driver needs an update"],
        TroubleArea.Hardware => ["A hardware problem: the memory, the processor or a drive", "Overheating, an overclock or a failing power supply"],
        TroubleArea.Windows => ["Damaged Windows files", "A failing drive damaging files"],
        _ => ["A driver crashed: most often graphics, network, storage or audio", "A driver or program installed or updated recently", "Overheating or an overclock"],
    };

    /// <summary>
    /// The events worth showing, newest first: blue screens and hard shutdowns (one event even when several logs record the same
    /// stop), hardware errors (red); graphics resets, drive problems, network drops while awake, adapter resets, address and name
    /// problems, Wi-Fi that couldn't connect, services and programs that crashed, wakes right after sleeping (yellow). Routine
    /// entries (sleeping, waking, starting, connecting) and drops as the PC slept, woke, started or shut down are left out.
    /// </summary>
    /// <summary>The events plus, when <paramref name="sleep"/> says the PC doesn't go to sleep by itself, one event saying so
    /// (Ted, 2026-12-23 21:50Z: "fails to sleep").</summary>
    public static List<TroubleEvent> Events(IReadOnlyList<TroubleSign> signs, SleepAnswer? sleep)
    {
        var events = Events(signs);
        if (sleep is { IsProblem: true, Kind: SleepVerdict.NeverSlept or SleepVerdict.SleepsWhenAsked })
            events.Insert(0, new(DateTime.Now, EventLevel.Warning, TroubleArea.Sleep, "Doesn't Sleep by Itself", sleep.Verdict,
                ["Something keeps it awake: media playing, a download, a game launcher, a shared folder or a remote session",
                 "A device or program asking Windows to stay awake", "The sleep timer is longer than the time it's left alone"],
                SleepTipList(sleep.Kind), []));
        return events;
    }

    public static List<TroubleEvent> Events(IReadOnlyList<TroubleSign> signs)
    {
        var ordered = signs.OrderBy(s => s.When).ToList();
        var events = new List<TroubleEvent>();

        TroubleSign? DriverBefore(DateTime when) => ordered.LastOrDefault(s => s.Kind == SignKind.DriverInstalled && s.When <= when && s.When >= when.AddDays(-3));
        bool AsleepBefore(DateTime when) =>
            ordered.LastOrDefault(t => t.When < when.AddMinutes(-2) && t.Kind is SignKind.Slept or SignKind.Woke or SignKind.Started or SignKind.ShutDown) is { Kind: SignKind.Slept } t2
            && (when - t2.When).TotalDays < 3;

        // Blue screens and hard shutdowns: Kernel-Power 41, Event Log 6008 and the bugcheck 1001 for one stop come together at the next start.
        foreach (var g in Groups(ordered.Where(s => s.Kind is SignKind.BlueScreen or SignKind.Unexpected), 600))
        {
            var when = g[0].When;
            var blue = g.FirstOrDefault(s => s.Kind == SignKind.BlueScreen && s.Reason is not ("" or "0")) ?? g.FirstOrDefault(s => s.Kind == SignKind.BlueScreen);
            bool asleep = AsleepBefore(when);
            if (blue is not null)
            {
                long.TryParse(blue.Reason, out long code);
                var (name, hint) = CrashHistory.BugCheck(code);
                var causes = BlueCauses(blue.Area);
                if (asleep && blue.Area != TroubleArea.Sleep) causes.Insert(0, "It happened while the computer was asleep: often a driver that can't handle sleep");
                if (DriverBefore(when) is { } d) causes.Insert(0, $"A driver installed just before it, on {d.WhenText}: {d.Detail}");
                events.Add(new(when, EventLevel.Serious, blue.Area, "Blue Screen",
                    "Windows hit a serious error and had to restart the computer" + (code != 0 ? $" (stop code {name})." : "."),
                    causes, [hint, "Crash and Wake History shows each blue screen with what it usually means."], g));
            }
            else
            {
                // How it went off (Ted, 2026-12-23 21:50Z: "find if the computer turned off because of a power issue").
                var how = asleep ? "sleep" : StopHow(g, ordered);
                events.Add(how switch
                {
                    "button" => new(when, EventLevel.Serious, TroubleArea.Sleep, "Turned Off With the Power Button",
                        "The power button was held down to turn the computer off, usually because it had frozen. Anything unsaved was lost.",
                        ["The computer froze: often the graphics driver, overheating or a program that hung", "The screen stayed black after waking from sleep"],
                        ["Look for a graphics driver reset or a blue screen just before it in this list.", "Check temperatures and clean dust from the fans.",
                         "If it was after waking, update the graphics and chipset drivers."], g),
                    "battery" => new(when, EventLevel.Serious, TroubleArea.Sleep, "Battery Ran Out",
                        "The computer was running on battery and turned off without shutting down, most likely because the battery ran out.",
                        ["The battery ran flat", "An old battery dropping out with charge still showing", "The charger or its cable not charging"],
                        ["Plug in sooner, and set the battery's critical action to Hibernate so it saves your work first.",
                         "Check the battery's health; replace it if it holds much less than it used to."], g),
                    "sleep" => new(when, EventLevel.Serious, TroubleArea.Sleep, "Hard Shutdown",
                        "The computer went off while it was asleep and didn't wake up properly, so it started from scratch.",
                        SleepStopCauses, SleepTipList(SleepVerdict.CrashedInSleep), g),
                    _ => new(when, EventLevel.Serious, TroubleArea.Sleep, "Hard Shutdown",
                        "The computer lost power or turned off without shutting down properly, then started again. Anything unsaved was lost.",
                        StopCauses,
                        ["Check the power cable and the outlet or power strip.", "Check temperatures and clean dust from the fans.",
                         "If it froze first, note what was running and look for a graphics driver reset just before."], g),
                });
            }
        }

        foreach (var g in Groups(ordered.Where(s => s.Kind == SignKind.HardwareError), 600))
            events.Add(new(g[0].When, EventLevel.Serious, TroubleArea.Hardware, "Hardware Error",
                "A part of the computer reported an error it couldn't fix. This often comes right before a blue screen or a restart.",
                ["The processor or the memory", "Overheating or an overclock", "A card in the computer (graphics, NVMe drive or Wi-Fi)"],
                ["Check temperatures and clean dust from the fans; undo any overclock.", "Test the memory with Integrity Check's Memory Test."], g));

        foreach (var g in Groups(ordered.Where(s => s.Kind == SignKind.GraphicsReset), 600))
        {
            var causes = new List<string> { "An outdated or faulty graphics driver", "The graphics card running too hot", "A game or app pushing the graphics card hard" };
            if (DriverBefore(g[0].When) is { } d) causes.Insert(0, $"A driver installed just before it, on {d.WhenText}: {d.Detail}");
            events.Add(new(g[0].When, EventLevel.Warning, TroubleArea.Drivers, "Graphics Driver Reset",
                "The graphics driver stopped responding and Windows restarted it" + (g.Count > 1 ? $" ({Times(g.Count)})" : "") + ". The screen may have gone black or flickered for a moment.",
                causes, ["Install the newest graphics driver from NVIDIA, AMD or Intel. If it began after an update, go back one version.",
                         "For a clean start, remove the old driver with Driver Cleaner first, then install the new one."], g));
        }

        foreach (var g in Groups(ordered.Where(s => s.Kind == SignKind.DriveError), 1800))
            events.Add(new(g[0].When, g.Count >= 5 ? EventLevel.Serious : EventLevel.Warning, TroubleArea.Hardware, "Drive Problem",
                "Windows had trouble reading from or writing to a drive" + (g.Count > 1 ? $" ({Times(g.Count)})" : "") + ". Files may open slowly or come back damaged.",
                ["The drive is starting to fail", "A loose or worn cable, or a USB drive pulled out", "The drive's controller driver"],
                ["Check the drive in Drive Health and back up anything important."], g));

        // Network: drops while the PC was awake only.
        var transitions = ordered.Where(IsTransition).ToList();
        bool Routine(TroubleSign d) => NearTransition(d.When, transitions) || d.Detail.EndsWith(SleepDrop, StringComparison.Ordinal) || d.Detail.EndsWith(WifiOff, StringComparison.Ordinal);
        foreach (var g in Groups(ordered.Where(s => s.Kind == SignKind.NetDown), 60).Where(g => !g.Any(Routine)))
        {
            var main = g.FirstOrDefault(d => d.Source == "WLAN AutoConfig") ?? g[0];
            bool wifi = g.Any(d => d.Reason.StartsWith("wifi", StringComparison.Ordinal));
            events.Add(new(g[0].When, EventLevel.Warning, TroubleArea.Network, wifi ? "Wi-Fi Dropped" : "Network Dropped",
                $"The computer lost its {(wifi ? "Wi-Fi" : "network")} connection while it was in use. {main.Detail.TrimEnd('.')}.",
                wifi ? ["A weak Wi-Fi signal or interference", "The router restarted or dropped the connection", "The Wi-Fi adapter's driver or its power saving"]
                     : ["A loose or damaged network cable", "The router or switch restarted", "The network adapter's driver or its power saving"],
                ["If other devices drop at the same time, it's the router or the internet provider.", "Run Network Repair's Test the Network next time it happens."], g));
        }
        foreach (var g in Groups(ordered.Where(s => s.Kind == SignKind.AdapterReset), 600))
            events.Add(new(g[0].When, EventLevel.Warning, TroubleArea.Network, "Network Adapter Reset",
                "The network adapter stopped answering and Windows had to reset it. The connection drops while that happens.",
                ["The network adapter's driver", "Power saving turning the adapter off", "The adapter running hot or failing"],
                ["Update the network adapter's driver from the PC or adapter maker's website."], g));
        foreach (var g in Groups(ordered.Where(s => s.Kind == SignKind.AddressProblem), 600))
        {
            bool conflict = g.Any(s => s.Reason == "conflict");
            events.Add(new(g[0].When, EventLevel.Warning, TroubleArea.Network, conflict ? "Address Conflict" : "No Network Address",
                conflict ? "Another device on the network was using this computer's address, so the connection didn't work."
                         : "The router didn't give the computer a network address in time, so it couldn't get online.",
                conflict ? ["Two devices set to the same fixed address", "The router handing out an address twice"] : ["The router was busy or restarting", "A weak Wi-Fi signal", "The network adapter's driver"],
                ["Restart the router.", "Run Network Repair: it gets a fresh address and resets Windows' network settings."], g));
        }
        foreach (var g in Groups(ordered.Where(s => s.Kind == SignKind.NameLookupSlow), 3600).Where(g => g.Count >= 3))
            events.Add(new(g[0].When, EventLevel.Warning, TroubleArea.Network, "Websites Slow to Open",
                $"Website names couldn't be looked up in time ({Times(g.Count)}), so pages were slow to open or didn't open.",
                ["The internet connection was down or very slow", "The DNS server (the router's or the provider's) didn't answer", "A VPN or security program filtering the connection"],
                ["Run Network Repair: it clears the DNS cache and tests the connection."], g));
        foreach (var g in Groups(ordered.Where(s => s.Kind == SignKind.WifiFailed), 600))
            events.Add(new(g[0].When, EventLevel.Warning, TroubleArea.Network, "Wi-Fi Couldn't Connect",
                "The computer tried to join a Wi-Fi network and couldn't" + (g.Count > 1 ? $" ({Times(g.Count)})" : "") + ".",
                ["A changed Wi-Fi password", "A weak signal", "The router refusing new devices"], ["Forget the network and join it again."], g));

        // Services and programs.
        foreach (var g in ordered.Where(s => s.Kind == SignKind.ServiceCrash).GroupBy(s => s.Reason).SelectMany(x => Groups(x, 600)))
            events.Add(new(g[0].When, EventLevel.Warning, TroubleArea.Drivers, "Service Stopped",
                $"{(g[0].Reason.Length > 0 ? g[0].Reason : "A Windows service")} stopped unexpectedly" + (g.Count > 1 ? $" ({Times(g.Count)})" : "") + ".",
                ["A bug in the program the service belongs to", "A damaged install of that program"], ["Update or reinstall the program the service belongs to."], g));
        foreach (var g in ordered.Where(s => s.Kind is SignKind.ProgramCrash or SignKind.ProgramHang).GroupBy(s => s.Reason.ToLowerInvariant()).SelectMany(x => Groups(x, 600)))
        {
            bool graphics = g.Any(s => s.Area == TroubleArea.Drivers);
            bool hang = g.All(s => s.Kind == SignKind.ProgramHang);
            var app = g[0].Reason.Length > 0 ? g[0].Reason : "A program";
            events.Add(new(g[0].When, EventLevel.Warning, graphics ? TroubleArea.Drivers : TroubleArea.Programs, hang ? "Program Froze" : "Program Crashed",
                hang ? $"{app} stopped responding." : $"{app} closed unexpectedly" + (graphics ? " inside the graphics driver." : "."),
                graphics ? ["The graphics driver", "The program itself"] : ["A bug in the program", "A damaged install or settings of the program", "An add-on or plug-in it loads"],
                [$"Update or reinstall {app}." + (graphics ? " Update the graphics driver too." : "")], g));
        }

        // Power: the battery ran low and it went to sleep to save it.
        foreach (var lb in ordered.Where(s => s.Kind == SignKind.Slept && s.Reason == "sleep:2"))
            events.Add(new(lb.When, EventLevel.Warning, TroubleArea.Sleep, "Battery Ran Low",
                "The battery got so low that Windows put the computer to sleep to save it.",
                ["Running on battery for a long time", "An old battery that no longer holds a full charge", "The charger not charging"],
                ["Plug in sooner, and check the battery's health."], [lb]));

        // Woke right after going to sleep.
        foreach (var w in ordered.Where(s => s.Kind == SignKind.Woke && s.Asleep is { TotalMinutes: < 5 }))
            events.Add(new(w.When, EventLevel.Warning, TroubleArea.Sleep, "Woke Right Away",
                $"The computer went to sleep but woke up again after {Duration(w.Asleep!.Value)}, woken by {(w.Reason.Length > 0 ? w.Reason : "something Windows didn't name")}.",
                ["A mouse, keyboard or network adapter allowed to wake it", "A wake timer or scheduled task", "Windows Update or maintenance"],
                SleepTipList(SleepVerdict.WakesRightAway), [w]));

        var corrected = ordered.Where(s => s.Kind == SignKind.HardwareWarning).ToList();
        if (corrected.Count >= 10)
            events.Add(new(corrected[^1].When, EventLevel.Warning, TroubleArea.Hardware, "Corrected Hardware Errors",
                $"A part of the computer reported {corrected.Count} errors it fixed by itself. A few are normal; many can come before bigger trouble.",
                ["A card in the computer (often graphics, NVMe or Wi-Fi) on a busy or worn connection", "The memory or processor", "Overheating"],
                ["Check temperatures; reseat the card if it's a desktop.", "Update the chipset driver and the BIOS."], corrected.TakeLast(5).ToList()));

        return events.OrderByDescending(e => e.When).Take(300).ToList();
    }

    /// <summary>"2 serious events and 5 warnings in the last 7 days" for the top of What Happened.</summary>
    public static string EventsSummary(IReadOnlyList<TroubleEvent> events, string span)
    {
        int red = events.Count(e => e.IsSerious), yellow = events.Count - red;
        if (events.Count == 0) return $"Nothing serious happened in {span}.";
        var parts = new List<string>();
        if (red > 0) parts.Add(Count(red, "serious event"));
        if (yellow > 0) parts.Add(Count(yellow, "warning"));
        return string.Join(" and ", parts) + $" in {span}.";
    }
}
