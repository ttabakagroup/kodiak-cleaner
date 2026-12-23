using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Troubleshooter (Ted, 2026-12-23): log entries sorted into areas, network drops near sleep ignored, the sleep answer, ranking.</summary>
public class TroubleshooterTests
{
    private const string Ns = "http://schemas.microsoft.com/win/2004/08/events/event";

    private static string Ev(string provider, int id, DateTime local, string data = "", string message = "") =>
        $"<Event xmlns=\"{Ns}\"><System><Provider Name=\"{provider}\"/><EventID>{id}</EventID><TimeCreated SystemTime=\"{local.ToUniversalTime():yyyy-MM-ddTHH:mm:ss.fffZ}\"/></System>"
        + $"<EventData>{data}</EventData>" + (message.Length > 0 ? $"<RenderingInfo Culture=\"en-US\"><Message>{message}</Message></RenderingInfo>" : "") + "</Event>";

    private static string D(string name, string value) => $"<Data Name=\"{name}\">{value}</Data>";

    private static readonly DateTime Now = DateTime.Now;
    private static readonly SleepSettings Thirty = new(1800, 900, 600, 300, false, true, false);

    [Fact]
    public void Entries_sort_into_areas()
    {
        var t = Now.AddHours(-5);
        var xml = string.Concat(
            Ev("Microsoft-Windows-Kernel-Power", 42, t, D("TargetState", "4") + D("EffectiveState", "4") + D("Reason", "7")),
            Ev("Display", 4101, t.AddMinutes(1), "<Data>nvlddmkm</Data><Data></Data>"),
            Ev("Microsoft-Windows-WER-SystemErrorReporting", 1001, t.AddMinutes(2), D("param1", "0x00000116 (0x1, 0x2)")),
            Ev("Microsoft-Windows-WLAN-AutoConfig", 8003, t.AddMinutes(3), D("SSID", "Home") + D("Reason", "163842")),
            Ev("Microsoft-Windows-WHEA-Logger", 18, t.AddMinutes(4)),
            Ev("disk", 7, t.AddMinutes(5)),
            Ev("Application Error", 1000, t.AddMinutes(6), D("AppName", "game.exe") + D("ModuleName", "nvwgf2umx.dll")),
            Ev("Unknown Thing", 5, t.AddMinutes(7)));
        var signs = Troubleshooter.Parse(xml);
        Assert.Equal(7, signs.Count);
        Assert.Equal(SignKind.ProgramCrash, signs[0].Kind);
        Assert.Equal(TroubleArea.Drivers, signs[0].Area);                    // crashed in the graphics driver
        Assert.Contains(signs, s => s.Kind == SignKind.Slept && s.Reason == "sleep:7" && s.Detail.Contains("idle"));
        Assert.Contains(signs, s => s.Kind == SignKind.GraphicsReset && s.Detail.StartsWith("nvlddmkm"));
        Assert.Contains(signs, s => s.Kind == SignKind.BlueScreen && s.Area == TroubleArea.Drivers && s.Detail.Contains("VIDEO_TDR_FAILURE"));
        Assert.Contains(signs, s => s.Kind == SignKind.NetDown && s.Detail.Contains("Home") && s.Detail.Contains("signal"));
        Assert.Contains(signs, s => s.Kind == SignKind.HardwareError);
        Assert.Contains(signs, s => s.Kind == SignKind.DriveError && s.Area == TroubleArea.Hardware);
        Assert.Empty(Troubleshooter.Parse("<oops"));
        Assert.Empty(Troubleshooter.Parse(""));
    }

    [Fact]
    public void Sleep_reason_codes_are_kernel_powers_own()
    {
        Assert.Equal("Power button or lid", CrashHistory.SleepReason("0"));
        Assert.Equal("Asked by a program or the Start menu", CrashHistory.SleepReason("4"));
        Assert.Equal("Left idle (the sleep timer)", CrashHistory.SleepReason("7"));
    }

    [Fact]
    public void Wake_reads_how_long_it_slept()
    {
        var w = Now.AddHours(-1);
        var xml = Ev("Microsoft-Windows-Power-Troubleshooter", 1, w,
            D("SleepTime", w.AddHours(-3).ToUniversalTime().ToString("o")) + D("WakeTime", w.ToUniversalTime().ToString("o"))
            + D("WakeSourceType", "1") + D("WakeSourceText", ""));
        var s = Assert.Single(Troubleshooter.Parse(xml));
        Assert.Equal(SignKind.Woke, s.Kind);
        Assert.Equal(3, (int)Math.Round(s.Asleep!.Value.TotalHours));
        Assert.Contains("power button", s.Detail);
    }

    [Fact]
    public void Network_drops_at_sleep_dont_count()
    {
        var sleep = Now.AddHours(-10);
        var signs = new List<TroubleSign>
        {
            new(sleep, SignKind.Slept, TroubleArea.Sleep, "Went to Sleep", "", "Kernel-Power", "sleep:7"),
            new(sleep.AddSeconds(-20), SignKind.NetDown, TroubleArea.Network, "Wi-Fi Dropped", "Wi-Fi Home: x", "WLAN AutoConfig", "wifi:Home"),
            new(sleep.AddHours(2), SignKind.Woke, TroubleArea.Sleep, "Woke Up", "", "Kernel-Power"),
            new(sleep.AddHours(2).AddMinutes(1), SignKind.NetDown, TroubleArea.Network, "Network Dropped", "", "Network Profile", "Home"),
        };
        var r = Troubleshooter.Analyze(signs, Thirty, [], Now.AddDays(-7));
        Assert.DoesNotContain(r.Findings, f => f.Area == TroubleArea.Network && f.Score > 0);

        // The same drop at noon while awake counts; three log entries about one drop count once.
        var noon = sleep.AddHours(5);
        signs.Add(new(noon, SignKind.NetDown, TroubleArea.Network, "Wi-Fi Dropped", "Wi-Fi Home: the signal was lost", "WLAN AutoConfig", "wifi:Home"));
        signs.Add(new(noon.AddSeconds(5), SignKind.NetDown, TroubleArea.Network, "Network Dropped", "", "Network Profile", "Home"));
        signs.Add(new(noon.AddSeconds(8), SignKind.NetDown, TroubleArea.Network, "Network Dropped", "", "TCP/IP", "adapter"));
        r = Troubleshooter.Analyze(signs, Thirty, [], Now.AddDays(-7));
        var net = Assert.Single(r.Findings, f => f.Area == TroubleArea.Network);
        Assert.Contains("Wi-Fi dropped once", net.Headline);
        Assert.Contains(net.Evidence, e => e.Contains("signal"));
        Assert.Equal("network", net.ToolKey);
    }

    [Fact]
    public void Sleep_answer_says_whether_it_slept_by_itself()
    {
        var t = Now.AddDays(-1);
        var idle = new List<TroubleSign>
        {
            new(t, SignKind.Slept, TroubleArea.Sleep, "Went to Sleep", "Left idle (the sleep timer)", "Kernel-Power", "sleep:7"),
            new(t.AddHours(6), SignKind.Woke, TroubleArea.Sleep, "Woke Up", "Woken by the power button after 6 h asleep", "Power Troubleshooter", "the power button", TimeSpan.FromHours(6)),
        };
        var a = Troubleshooter.SleepCheck(idle, Thirty, [], 7);
        Assert.Equal(SleepVerdict.Sleeps, a.Kind);
        Assert.False(a.IsProblem);
        Assert.Contains("asleep for 6 h", a.Verdict);

        // Only when asked, with something holding it awake.
        var asked = new List<TroubleSign> { new(t, SignKind.Slept, TroubleArea.Sleep, "Went to Sleep", "", "Kernel-Power", "sleep:0") };
        a = Troubleshooter.SleepCheck(asked, Thirty, [new AwakeRequest("SYSTEM", "chrome.exe", "Playing audio")], 7);
        Assert.Equal(SleepVerdict.SleepsWhenAsked, a.Kind);
        Assert.Contains("chrome.exe", a.Verdict);
        a = Troubleshooter.SleepCheck(asked, Thirty, [new AwakeRequest("SYSTEM", @"Driver: Realtek High Definition Audio (HDAUDIO\FUNC_01&VEN_10EC)", "An audio stream is currently in use.")], 7);
        Assert.Contains("the Realtek High Definition Audio driver is keeping it awake", a.Verdict);
        Assert.Contains("playing sound", a.Verdict);

        // Never set to sleep.
        a = Troubleshooter.SleepCheck([], Thirty with { SleepAc = 0 }, null, 7);
        Assert.Equal(SleepVerdict.SleepTurnedOff, a.Kind);
        Assert.Contains(a.Facts, f => f.Contains("administrator"));

        // Woke right back up, twice.
        var quick = new List<TroubleSign>
        {
            new(t, SignKind.Woke, TroubleArea.Sleep, "Woke Up", "", "Power Troubleshooter", "USB mouse", TimeSpan.FromMinutes(1)),
            new(t.AddHours(1), SignKind.Woke, TroubleArea.Sleep, "Woke Up", "", "Power Troubleshooter", "USB mouse", TimeSpan.FromMinutes(2)),
        };
        a = Troubleshooter.SleepCheck(quick, Thirty, [], 7);
        Assert.Equal(SleepVerdict.WakesRightAway, a.Kind);
        Assert.Contains("USB mouse", a.Verdict);

        // Fell over while asleep.
        var crashed = new List<TroubleSign>
        {
            new(t, SignKind.Slept, TroubleArea.Sleep, "Went to Sleep", "", "Kernel-Power", "sleep:7"),
            new(t.AddHours(3), SignKind.Unexpected, TroubleArea.Hardware, "Unexpected Shutdown", "", "Kernel-Power"),
        };
        a = Troubleshooter.SleepCheck(crashed, Thirty, [], 7);
        Assert.Equal(SleepVerdict.CrashedInSleep, a.Kind);
        var r = Troubleshooter.Analyze(crashed, Thirty, [], Now.AddDays(-7));
        Assert.StartsWith("Most likely: Sleep and Power.", r.Headline);
    }

    [Fact]
    public void Graphics_trouble_points_at_the_driver_and_the_install_before_it()
    {
        var t = Now.AddDays(-2);
        var signs = new List<TroubleSign>
        {
            new(t.AddDays(-1), SignKind.DriverInstalled, TroubleArea.Drivers, "Driver Installed", "NVIDIA GeForce 560.10", "Plug and Play", "NVIDIA GeForce"),
            new(t, SignKind.GraphicsReset, TroubleArea.Drivers, "Graphics Driver Reset", "nvlddmkm stopped responding", "Display", "nvlddmkm"),
            new(t.AddHours(2), SignKind.GraphicsReset, TroubleArea.Drivers, "Graphics Driver Reset", "nvlddmkm stopped responding", "Display", "nvlddmkm"),
        };
        var r = Troubleshooter.Analyze(signs, Thirty, [], Now.AddDays(-7));
        var f = r.Findings[0];
        Assert.Equal(TroubleArea.Drivers, f.Area);
        Assert.Equal("drivers", f.ToolKey);
        Assert.Contains(f.Evidence, e => e.Contains("after a driver was installed") && e.Contains("NVIDIA"));
        Assert.StartsWith("Most likely: Drivers.", r.Headline);
    }

    [Fact]
    public void Clean_logs_say_nothing_stands_out_and_a_chosen_symptom_is_answered()
    {
        var r = Troubleshooter.Analyze([], Thirty with { SleepAc = 0 }, [], Now.AddDays(-7));
        Assert.StartsWith("Nothing stands out.", r.Headline);
        // With a sleep timer set, never sleeping at all is worth saying.
        Assert.Equal(SleepVerdict.NeverSlept, Troubleshooter.Analyze([], Thirty, [], Now.AddDays(-7)).Sleep.Kind);
        r = Troubleshooter.Analyze([], Thirty, [], Now.AddDays(-7), TroubleSymptom.NetworkDrops);
        Assert.Equal(TroubleArea.Network, r.Findings[0].Area);
        Assert.Contains("router or the internet provider", r.Findings[0].Headline);
    }

    [Fact]
    public void Powercfg_output_parses()
    {
        const string q = """
            Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced)
              Subgroup GUID: 238c9fa8-0aad-41ed-83f4-97be242c8f20  (Sleep)
                Power Setting GUID: 29f6c1db-86da-48c5-9fdb-f2b67b1f44da  (Sleep after)
                  Minimum Possible Setting: 0x00000000
                  Maximum Possible Setting: 0xffffffff
                  Possible Settings increment: 0x00000001
                  Possible Settings units: Seconds
                Current AC Power Setting Index: 0x00000708
                Current DC Power Setting Index: 0x00000384
            """;
        Assert.Equal((1800, 900), Troubleshooter.ParseTimer(q));
        Assert.Equal((null, null), Troubleshooter.ParseTimer(""));
        const string a = """
            The following sleep states are available on this system:
                Standby (S0 Low Power Idle) Network Connected
                Hibernate
            The following sleep states are not available on this system:
                Standby (S3)
                    The system firmware does not support this standby state.
            """;
        Assert.Equal((true, false), Troubleshooter.ParseSleepStates(a));
        Assert.Equal("30 minutes", Troubleshooter.TimerText(1800));
        Assert.Equal("never", Troubleshooter.TimerText(0));
    }

    [Fact]
    public void Queries_stay_short_enough_for_windows()
    {
        foreach (var q in Troubleshooter.Queries(Now.AddDays(-7), Now))
        {
            Assert.Equal("qe", q[0]);
            Assert.True(q[2].Split("EventID=").Length - 1 <= 10, q[2]);
            Assert.Contains("/f:RenderedXml", q);
        }
    }

    [Fact]
    public void Report_lists_answer_causes_and_timeline()
    {
        var t = Now.AddDays(-1);
        var signs = new List<TroubleSign> { new(t, SignKind.GraphicsReset, TroubleArea.Drivers, "Graphics Driver Reset", "nvlddmkm stopped responding", "Display", "nvlddmkm") };
        var lines = Troubleshooter.ReportLines(Troubleshooter.Analyze(signs, Thirty, [], Now.AddDays(-7)), routine: false);
        Assert.Contains("Does It Really Sleep?", lines);
        Assert.Contains(lines, l => l.Contains("Drivers:"));
        Assert.Contains(lines, l => l.Contains("Graphics Driver Reset"));
    }

    [Fact]
    public void Events_mark_blue_screens_and_hard_shutdowns_red_and_say_what_happened()
    {
        var t = Now.AddHours(-10);
        var xml = string.Concat(
            // One stop recorded three ways at the next start: one event, a blue screen.
            Ev("Microsoft-Windows-Kernel-Power", 41, t, D("BugcheckCode", "278")),
            Ev("EventLog", 6008, t.AddSeconds(5)),
            Ev("Microsoft-Windows-WER-SystemErrorReporting", 1001, t.AddSeconds(40), D("param1", "0x00000116 (0x1, 0x2)")),
            // A hard shutdown on its own, hours later.
            Ev("Microsoft-Windows-Kernel-Power", 41, t.AddHours(3), D("BugcheckCode", "0")),
            // A graphics reset and a Wi-Fi drop while awake: yellow.
            Ev("Display", 4101, t.AddHours(5), "<Data>nvlddmkm</Data>"),
            Ev("Microsoft-Windows-WLAN-AutoConfig", 8003, t.AddHours(6), D("SSID", "Home") + D("Reason", "163842")));
        var signs = Troubleshooter.Parse(xml);
        Assert.All(signs, s => Assert.Contains(" event ", s.LogEntry));
        var events = Troubleshooter.Events(signs);
        Assert.Equal(4, events.Count);
        Assert.Equal(["Wi-Fi Dropped", "Graphics Driver Reset", "Hard Shutdown", "Blue Screen"], events.Select(e => e.Title));
        Assert.Equal([EventLevel.Warning, EventLevel.Warning, EventLevel.Serious, EventLevel.Serious], events.Select(e => e.Level));
        var blue = events[3];
        Assert.Contains("VIDEO_TDR_FAILURE", blue.Happened);
        Assert.Equal(3, blue.Entries.Count);
        Assert.Contains("Kernel-Power event 41", blue.DetailsText);
        Assert.NotEmpty(blue.Causes);
        Assert.Contains("turned off without shutting down", events[2].Happened);
        Assert.Contains("Home", events[0].Happened);
        Assert.Equal("2 serious events and 2 warnings in the last 7 days.", Troubleshooter.EventsSummary(events, "the last 7 days"));
        Assert.Equal("Nothing serious happened in the last day.", Troubleshooter.EventsSummary([], "the last day"));
    }

    [Fact]
    public void Events_leave_out_routine_entries_and_drops_at_sleep()
    {
        var t = Now.AddHours(-4);
        var xml = string.Concat(
            Ev("Microsoft-Windows-Kernel-Power", 42, t, D("Reason", "7")),
            Ev("Microsoft-Windows-WLAN-AutoConfig", 8003, t.AddSeconds(-20), D("SSID", "Home") + D("Reason", "163842")),
            Ev("Microsoft-Windows-Kernel-General", 12, t.AddHours(1)),
            Ev("Microsoft-Windows-DNS-Client", 1014, t.AddHours(2), D("QueryName", "example.com")));
        Assert.Empty(Troubleshooter.Events(Troubleshooter.Parse(xml)));
    }

    [Fact]
    public void A_shutdown_while_asleep_points_at_sleep()
    {
        var t = Now.AddHours(-8);
        var xml = string.Concat(
            Ev("Microsoft-Windows-Kernel-Power", 42, t, D("Reason", "7")),
            Ev("Microsoft-Windows-Kernel-Power", 41, t.AddHours(2), D("BugcheckCode", "0")));
        var e = Assert.Single(Troubleshooter.Events(Troubleshooter.Parse(xml)));
        Assert.Equal(TroubleArea.Sleep, e.Area);
        Assert.Contains("asleep", e.Happened);
        Assert.True(e.IsSerious);
    }

    [Fact]
    public void Power_and_sleep_tells_how_each_sudden_stop_happened()
    {
        var t = Now.AddDays(-3);
        var xml = string.Concat(
            // Held the power button.
            Ev("Microsoft-Windows-Kernel-Power", 41, t, D("BugcheckCode", "0") + D("PowerButtonTimestamp", "131728546170882432") + D("SleepInProgress", "0")),
            // On battery, then it went off: the battery ran out.
            Ev("Microsoft-Windows-Kernel-Power", 105, t.AddHours(5), D("AcOnline", "false") + D("RemainingCapacity", "2000") + D("FullChargeCapacity", "40000")),
            Ev("Microsoft-Windows-Kernel-Power", 42, t.AddHours(6), D("Reason", "2")),
            Ev("Microsoft-Windows-Kernel-Power", 107, t.AddHours(7)),
            Ev("Microsoft-Windows-Kernel-Power", 41, t.AddHours(8), D("BugcheckCode", "0") + D("PowerButtonTimestamp", "0")),
            // Plugged in again, then the power went off.
            Ev("Microsoft-Windows-Kernel-Power", 105, t.AddHours(20), D("AcOnline", "true")),
            Ev("Microsoft-Windows-Kernel-Power", 41, t.AddHours(30), D("BugcheckCode", "0") + D("PowerButtonTimestamp", "0")));
        var signs = Troubleshooter.Parse(xml);
        Assert.Contains(signs, s => s.Kind == SignKind.PowerSource && s.Detail == "Running on battery (5% left)");
        var events = Troubleshooter.Events(signs);
        Assert.Equal(["Hard Shutdown", "Battery Ran Out", "Battery Ran Low", "Turned Off With the Power Button"], events.Select(e => e.Title));
        Assert.All(events, e => Assert.Equal(TroubleArea.Sleep, e.Area));
        Assert.Contains("lost power", events[0].Happened);

        var r = Troubleshooter.Analyze(signs, Thirty, [], Now.AddDays(-7), TroubleSymptom.WontSleep);
        var power = r.Findings[0];
        Assert.Equal(TroubleArea.Sleep, power.Area);
        Assert.StartsWith("The PC turned off without shutting down 3 times: lost power once, power button held once, on battery once.", power.Headline);
        Assert.Contains(power.Evidence, e => e.StartsWith("Turned off by holding the power button: once"));
        Assert.Contains(power.Evidence, e => e.StartsWith("Turned off on battery, likely when it ran out: once"));
        Assert.Contains(power.Evidence, e => e.StartsWith("Lost power or turned off without shutting down: once"));
        Assert.DoesNotContain(r.Findings, f => f.Area == TroubleArea.Hardware);
    }

    [Fact]
    public void Not_sleeping_by_itself_is_an_event()
    {
        var r = Troubleshooter.Analyze([], Thirty, [], Now.AddDays(-7), TroubleSymptom.WontSleep);
        Assert.Equal(SleepVerdict.NeverSlept, r.Sleep.Kind);
        var e = Assert.Single(Troubleshooter.Events(r.Signs, r.Sleep));
        Assert.Equal("Doesn't Sleep by Itself", e.Title);
        Assert.False(e.IsSerious);
    }

    [Fact]
    public void Simple_shows_a_short_answer()
    {
        Assert.Equal("Most likely: Sleep and Power. The PC turned off without shutting down twice: power button held once, on battery once.",
            Troubleshooter.ShortHeadline("Most likely: Sleep and Power. The PC turned off without shutting down twice: power button held once, on battery once. It sleeps when asked (twice). Other causes are listed below."));
        Assert.Equal("Nothing stands out.", Troubleshooter.ShortHeadline("Nothing stands out. Try Watch from Now."));
    }
}
