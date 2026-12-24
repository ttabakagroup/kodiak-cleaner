using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace KodiakCleaner.Core.Tools;

/// <summary>Where a Troubleshooter finding points: the kind of problem people ask about.</summary>
public enum TroubleArea { Sleep, Network, Drivers, Hardware, Windows, Programs }

/// <summary>What one Windows log entry says happened.</summary>
public enum SignKind
{
    Slept, Woke, Started, ShutDown, Unexpected, BlueScreen, GraphicsReset, HardwareError, HardwareWarning, DriveError,
    DriverInstalled, ServiceCrash, NetDown, NetUp, WifiFailed, AdapterReset, AddressProblem, NameLookupSlow, ProgramCrash, ProgramHang,
    PowerSource,
}

/// <summary>What the person says is wrong (Troubleshooter's first step). NotSure looks at everything equally.</summary>
/// <remarks>WontSleep is shown as Power and Sleep (Ted, 2026-12-23 21:50Z): sleep plus every power trouble (sudden power loss, the
/// power button held, a flat battery, not sleeping). The name stays so saved choices still read.</remarks>
public enum TroubleSymptom { NotSure, WontSleep, NetworkDrops, Crashes }

/// <summary>One moment from Windows' logs, sorted into an area.</summary>
/// <param name="What">"Went to Sleep", "Network Dropped", "Blue Screen" ...</param>
/// <param name="Detail">Plain words: "Left idle (the sleep timer)", "Wi-Fi Home: the router dropped the connection".</param>
/// <param name="Reason">Machine-readable extra: sleep reason code, wake source, stop code, network name.</param>
/// <param name="Asleep">How long the PC slept before this wake, when Windows logged it.</param>
public sealed record TroubleSign(DateTime When, SignKind Kind, TroubleArea Area, string What, string Detail, string Source,
                                 string Reason = "", TimeSpan? Asleep = null)
{
    public string WhenText => When.ToString("g", CultureInfo.CurrentCulture);
    public string AreaText => Troubleshooter.AreaName(Area);
    /// <summary>Starting, shutting down, connecting and installing drivers: normal, hidden from the timeline unless asked for.</summary>
    /// <summary>Which log entry this came from ("Kernel-Power event 41"), for Advanced.</summary>
    public string LogEntry { get; init; } = "";
    /// <summary>Windows' own words for the entry (shortened), for Advanced.</summary>
    public string Message { get; init; } = "";
    public bool IsRoutine => Kind is SignKind.Started or SignKind.ShutDown or SignKind.NetUp or SignKind.DriverInstalled or SignKind.Woke or SignKind.Slept
                             or SignKind.HardwareWarning or SignKind.PowerSource;
}

/// <summary>A likely cause, with the log entries behind it and what to try.</summary>
/// <param name="Score">How strongly the logs point here; 10 or more is worth acting on.</param>
/// <param name="ToolKey">The page that helps next (--page= key), "" for none.</param>
public sealed record TroubleFinding(TroubleArea Area, int Score, string Headline, IReadOnlyList<string> Evidence,
                                    IReadOnlyList<string> ToTry, string ToolKey, string ToolName)
{
    public string AreaText => Troubleshooter.AreaName(Area);
    /// <summary>What a dismissal remembers it by (counts in the headline change between scans): the area, or "Programs:name".</summary>
    public string Key { get; init; } = "";
    public string DismissKey => Key.Length > 0 ? Key : Area.ToString();
    public bool HasTool => ToolKey.Length > 0;
    public string EvidenceText => string.Join("\n", Evidence.Select(e => "• " + e));
    public string ToTryText => string.Join("\n", ToTry.Select(e => "• " + e));
}

/// <summary>Sleep and screen timers and the kinds of sleep the PC has (powercfg /q and /a).</summary>
/// <param name="SleepAc">Seconds idle before sleeping when plugged in; 0 = never; null = unknown.</param>
public sealed record SleepSettings(int? SleepAc, int? SleepDc, int? ScreenAc, int? ScreenDc, bool ModernStandby, bool ClassicSleep, bool HasBattery)
{
    public static SleepSettings Unknown { get; } = new(null, null, null, null, false, false, false);
}

/// <summary>Does it really sleep: one plain answer plus the facts behind it.</summary>
public enum SleepVerdict { Sleeps, SleepsWhenAsked, NeverSlept, WakesRightAway, CrashedInSleep, SleepTurnedOff }

public sealed record SleepAnswer(SleepVerdict Kind, string Verdict, IReadOnlyList<string> Facts, bool IsProblem)
{
    public string FactsText => string.Join("\n", Facts);
}

/// <summary>Everything one Scan Now run found.</summary>
public sealed record TroubleResult(DateTime From, string Headline, IReadOnlyList<TroubleFinding> Findings, SleepAnswer Sleep,
                                   IReadOnlyList<TroubleSign> Signs);

/// <summary>
/// Troubleshooter (Ted, 2026-12-23: "click a button and the tool runs diagnostics ... determine whether the issue is network-related,
/// power-related, or even caused by a driver", and "whether a computer is actually going to sleep after a period of time"). Reads
/// Windows' System, Application, network-profile and Wi-Fi logs (wevtutil, RenderedXml) and powercfg, sorts each entry into Sleep,
/// Network, Drivers, Hardware, Windows or Programs, and ranks the likely causes with their evidence. Read-only: it changes nothing.
/// The logs alone can't always settle it, and the headline says so then.
/// </summary>
public static partial class Troubleshooter
{
    public static string AreaName(TroubleArea area) => area switch
    {
        TroubleArea.Sleep => "Sleep and Power",
        TroubleArea.Network => "Network",
        TroubleArea.Drivers => "Drivers",
        TroubleArea.Hardware => "Hardware",
        TroubleArea.Windows => "Windows Files",
        _ => "Programs",
    };

    public static string SymptomArea(TroubleSymptom s) => s switch
    {
        TroubleSymptom.WontSleep => "sleep",
        TroubleSymptom.NetworkDrops => "network",
        TroubleSymptom.Crashes => "crash",
        _ => "",
    };

    // ---------- Reading ----------

    private static string Ms(DateTime since, DateTime now) =>
        ((long)Math.Clamp((now - since).TotalMilliseconds, 60_000, 3650d * 86_400_000)).ToString(CultureInfo.InvariantCulture);

    private static string[] Query(string log, string ids, DateTime since, DateTime now) =>
        ["qe", log, $"/q:*[System[({ids}) and TimeCreated[timediff(@SystemTime) <= {Ms(since, now)}]]]", "/f:RenderedXml", "/rd:true", "/c:3000"];

    private static string Ids(params int[] ids) => string.Join(" or ", ids.Select(i => "EventID=" + i.ToString(CultureInfo.InvariantCulture)));

    /// <summary>The Scan Now ring's percentage after <paramref name="done"/> of <paramref name="total"/> reads: up to 95 while
    /// reading (the last 5 is working out the answer), never past it, 0 for nothing done.</summary>
    public static int ScanPercent(int done, int total) =>
        total <= 0 || done <= 0 ? 0 : Math.Min(95, (int)Math.Round(95.0 * done / total));

    /// <summary>
    /// The wevtutil runs, each kept to ten event numbers or fewer (Windows refuses long queries). The two Operational logs may be
    /// missing (no Wi-Fi adapter); an empty answer is fine.
    /// </summary>
    public static IReadOnlyList<string[]> Queries(DateTime since, DateTime now) =>
    [
        Query("System", Ids(41, 42, 107, 1, 1001, 6008, 12, 13, 1074, 105), since, now),
        Query("System", Ids(506, 507, 4101, 17, 18, 19, 47, 20001, 7031, 7034), since, now),
        Query("System", Ids(4199, 4201, 4202, 10400, 1014, 1003, 27, 32), since, now),
        Query("System", Ids(7, 11, 51, 52, 55, 98, 129, 153, 154), since, now),
        Query("Application", Ids(1000, 1002), since, now),
        Query("Microsoft-Windows-NetworkProfile/Operational", Ids(10000, 10001), since, now),
        Query("Microsoft-Windows-WLAN-AutoConfig/Operational", Ids(8001, 8002, 8003), since, now),
    ];

    /// <summary>powercfg runs for the sleep answer (any account can run these).</summary>
    public static readonly string[] SleepTimerArgs = ["/q", "SCHEME_CURRENT", "SUB_SLEEP", "STANDBYIDLE"];
    public static readonly string[] ScreenTimerArgs = ["/q", "SCHEME_CURRENT", "SUB_VIDEO", "VIDEOIDLE"];
    public static readonly string[] SleepStatesArgs = ["/a"];

    private sealed record Raw(string Provider, int Id, DateTime When, Dictionary<string, string> Named, List<string> Plain, string Message)
    {
        public string Get(string name, int index) => Named.TryGetValue(name, out var v) ? v : index >= 0 && index < Plain.Count ? Plain[index] : "";
    }

    /// <summary>Turns wevtutil's output (Events with no root, XML or RenderedXml) into signs, newest first. Unknown entries are left out.</summary>
    public static List<TroubleSign> Parse(string xml)
    {
        var list = new List<TroubleSign>();
        if (string.IsNullOrWhiteSpace(xml)) return list;
        XElement root;
        try { root = XElement.Parse("<Events>" + xml + "</Events>"); }
        catch (System.Xml.XmlException) { return list; }
        XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
        foreach (var ev in root.Elements(ns + "Event"))
        {
            var sys = ev.Element(ns + "System");
            if (sys is null || !int.TryParse(sys.Element(ns + "EventID")?.Value, out int id)) continue;
            var provider = sys.Element(ns + "Provider")?.Attribute("Name")?.Value ?? "";
            if (!TryUtc(sys.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value, out var utc)) continue;
            var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var plain = new List<string>();
            foreach (var d in ev.Element(ns + "EventData")?.Elements(ns + "Data") ?? [])
            {
                if (d.Attribute("Name")?.Value is { } n) named[n] = d.Value.Trim(); else plain.Add(d.Value.Trim());
            }
            foreach (var d in ev.Element(ns + "UserData")?.Descendants() ?? [])
                if (!d.HasElements) named.TryAdd(d.Name.LocalName, d.Value.Trim());
            var message = Regex.Replace(ev.Element(ns + "RenderingInfo")?.Element(ns + "Message")?.Value ?? "", @"\s+", " ").Trim();
            if (From(new Raw(provider, id, utc.ToLocalTime(), named, plain, message)) is { } sign)
                list.Add(sign with
                {
                    LogEntry = $"{ShortProvider(provider)} event {id.ToString(CultureInfo.InvariantCulture)}",
                    Message = message.Length > 400 ? message[..400].TrimEnd() + "…" : message,
                });
        }
        return list.OrderByDescending(s => s.When).ToList();
    }

    private static string ShortProvider(string provider) => provider.StartsWith("Microsoft-Windows-", StringComparison.OrdinalIgnoreCase) ? provider[18..] : provider;

    private static bool TryUtc(string? text, out DateTime utc) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc);

    private static TroubleSign? From(Raw e)
    {
        string p = e.Provider.ToLowerInvariant();
        switch (p, e.Id)
        {
            // ----- Sleep and power -----
            case ("microsoft-windows-kernel-power", 42):
            {
                var reason = e.Get("Reason", 2);
                return new(e.When, SignKind.Slept, TroubleArea.Sleep, "Went to Sleep", CrashHistory.SleepReason(reason), "Kernel-Power", "sleep:" + reason);
            }
            case ("microsoft-windows-kernel-power", 506):
            {
                var why = ReasonOf(e.Message);
                return new(e.When, SignKind.Slept, TroubleArea.Sleep, "Went to Sleep",
                    "Modern Standby" + (why.Length > 0 ? ": " + why : ""), "Kernel-Power",
                    why.Contains("idle", StringComparison.OrdinalIgnoreCase) || why.Contains("timeout", StringComparison.OrdinalIgnoreCase) ? "sleep:7" : "sleep:standby");
            }
            case ("microsoft-windows-kernel-power", 107):
                return new(e.When, SignKind.Woke, TroubleArea.Sleep, "Woke Up", "Resumed from sleep", "Kernel-Power");
            case ("microsoft-windows-kernel-power", 507):
            {
                var why = ReasonOf(e.Message);
                return new(e.When, SignKind.Woke, TroubleArea.Sleep, "Woke Up", "Left Modern Standby" + (why.Length > 0 ? ": " + why : ""), "Kernel-Power", why);
            }
            case ("microsoft-windows-power-troubleshooter", 1):
            {
                var source = WakeSource(e.Get("WakeSourceText", 3), e.Get("WakeSourceType", 2));
                TimeSpan? asleep = TryUtc(e.Get("SleepTime", 0), out var s) && TryUtc(e.Get("WakeTime", 1), out var w) && w > s ? w - s : null;
                return new(e.When, SignKind.Woke, TroubleArea.Sleep, "Woke Up",
                    "Woken by " + source + (asleep is { } a ? $" after {Duration(a)} asleep" : ""), "Power Troubleshooter", source, asleep);
            }
            case ("microsoft-windows-kernel-power", 41):
            {
                long.TryParse(e.Get("BugcheckCode", 0), out long code);
                if (code != 0) return Blue(e.When, code, "Kernel-Power");
                // PowerButtonTimestamp is set when the power button was held to turn it off; SleepInProgress when it stopped
                // while going to sleep or asleep (Microsoft's "Event ID 41" troubleshooting page).
                bool button = e.Get("PowerButtonTimestamp", -1) is { Length: > 0 } pb && pb != "0";
                bool sleeping = e.Get("SleepInProgress", -1) is { Length: > 0 } sp && sp != "0" && !sp.Equals("false", StringComparison.OrdinalIgnoreCase);
                return new(e.When, SignKind.Unexpected, TroubleArea.Sleep, "Unexpected Shutdown",
                    button ? "The power button was held down to turn the PC off"
                    : sleeping ? "The PC lost power or stopped while going to sleep or asleep"
                    : "The PC stopped without shutting down: the power went off, or it froze and was turned off", "Kernel-Power",
                    button ? "button" : sleeping ? "sleep" : "");
            }
            case ("eventlog", 6008):
                return new(e.When, SignKind.Unexpected, TroubleArea.Sleep, "Unexpected Shutdown", "Windows found the last shutdown wasn't clean", "Event Log", "6008");
            case ("microsoft-windows-kernel-power", 105):
            {
                bool ac = !e.Get("AcOnline", 0).Equals("false", StringComparison.OrdinalIgnoreCase) && e.Get("AcOnline", 0) != "0";
                return new(e.When, SignKind.PowerSource, TroubleArea.Sleep, ac ? "Plugged In" : "On Battery",
                    ac ? "Running on the charger" : "Running on battery" + (e.Get("RemainingCapacity", -1) is { Length: > 0 } rc && e.Get("FullChargeCapacity", -1) is { Length: > 0 } fc
                        && long.TryParse(rc, out long r) && long.TryParse(fc, out long f) && f > 0 ? $" ({r * 100 / f}% left)" : ""),
                    "Kernel-Power", ac ? "ac" : "battery");
            }
            case ("microsoft-windows-wer-systemerrorreporting" or "bugcheck", 1001):
                return Blue(e.When, CrashHistory.ParseCode(e.Get("param1", 0)), "Windows Error Reporting");
            case ("microsoft-windows-kernel-general", 12):
                return new(e.When, SignKind.Started, TroubleArea.Sleep, "Started", "Windows started", "Kernel-General");
            case ("microsoft-windows-kernel-general", 13):
                return new(e.When, SignKind.ShutDown, TroubleArea.Sleep, "Shut Down", "Windows shut down", "Kernel-General");
            case ("user32", 1074):
            {
                var who = Path.GetFileName(e.Get("param1", 0).Split(' ')[0]);
                var restart = e.Get("param5", 4).Contains("restart", StringComparison.OrdinalIgnoreCase);
                return new(e.When, SignKind.ShutDown, TroubleArea.Sleep, restart ? "Restarted" : "Shut Down",
                    who.Length > 0 ? "Asked by " + who : "Asked to", "User32");
            }

            // ----- Drivers -----
            case ("display", 4101):
            {
                var driver = e.Get("", 0);
                return new(e.When, SignKind.GraphicsReset, TroubleArea.Drivers, "Graphics Driver Reset",
                    (driver.Length > 0 ? driver : "The display driver") + " stopped responding and Windows restarted it (the screen may have gone black for a moment)",
                    "Display", driver);
            }
            case ("microsoft-windows-userpnp", 20001):
            {
                var name = First(e.Get("DriverProvider", -1) + " " + e.Get("DeviceDescription", -1), e.Get("DriverName", -1), e.Get("DeviceInstanceID", -1));
                var version = e.Get("DriverVersion", -1);
                var status = e.Get("InstallStatus", -1);
                bool failed = status.Length > 0 && status != "0" && !status.Equals("0x0", StringComparison.OrdinalIgnoreCase);
                return new(e.When, SignKind.DriverInstalled, TroubleArea.Drivers, failed ? "Driver Install Failed" : "Driver Installed",
                    name.Trim() + (version.Length > 0 ? " " + version : ""), "Plug and Play", name.Trim());
            }
            case ("service control manager", 7031 or 7034):
            {
                var service = e.Get("param1", 0);
                return new(e.When, SignKind.ServiceCrash, TroubleArea.Drivers, "Service Stopped Unexpectedly",
                    (service.Length > 0 ? service : "A service") + " ended without being asked", "Service Control Manager", service);
            }

            // ----- Hardware -----
            case ("microsoft-windows-whea-logger", 18):
                return new(e.When, SignKind.HardwareError, TroubleArea.Hardware, "Hardware Error",
                    "The processor or another part reported an error it couldn't correct", "WHEA", "18");
            case ("microsoft-windows-whea-logger", 17 or 19 or 47):
                return new(e.When, SignKind.HardwareWarning, TroubleArea.Hardware, "Corrected Hardware Error",
                    e.Id switch { 17 => "A PCI Express device (often graphics, NVMe or Wi-Fi) reported an error it fixed", 47 => "The memory reported an error it fixed", _ => "The processor reported an error it fixed" },
                    "WHEA", e.Id.ToString(CultureInfo.InvariantCulture));
            case (_, 7 or 11 or 51 or 52 or 55 or 98 or 129 or 153 or 154) when IntegrityCheck.Meaning(e.Provider, e.Id) is { } meaning:
                return new(e.When, SignKind.DriveError, TroubleArea.Hardware, "Drive Problem", meaning, IntegrityCheck.SourceName(e.Provider));

            // ----- Network -----
            case ("microsoft-windows-networkprofile", 10001):
                return new(e.When, SignKind.NetDown, TroubleArea.Network, "Network Dropped",
                    "Disconnected from " + First(e.Get("Name", 0), "the network"), "Network Profile", First(e.Get("Name", 0), "network"));
            case ("microsoft-windows-networkprofile", 10000):
                return new(e.When, SignKind.NetUp, TroubleArea.Network, "Network Connected",
                    "Connected to " + First(e.Get("Name", 0), "the network"), "Network Profile", First(e.Get("Name", 0), "network"));
            case ("microsoft-windows-wlan-autoconfig", 8003):
            {
                var ssid = First(e.Get("SSID", -1), e.Get("ProfileName", -1), "Wi-Fi");
                var why = WifiReason(e.Get("Reason", -1), e.Message);
                return new(e.When, SignKind.NetDown, TroubleArea.Network, "Wi-Fi Dropped", $"Wi-Fi {ssid}: {why}", "WLAN AutoConfig", "wifi:" + ssid);
            }
            case ("microsoft-windows-wlan-autoconfig", 8001):
                return new(e.When, SignKind.NetUp, TroubleArea.Network, "Wi-Fi Connected", "Wi-Fi " + First(e.Get("SSID", -1), e.Get("ProfileName", -1), ""), "WLAN AutoConfig", "wifi");
            case ("microsoft-windows-wlan-autoconfig", 8002):
            {
                var ssid = First(e.Get("SSID", -1), e.Get("ProfileName", -1), "Wi-Fi");
                return new(e.When, SignKind.WifiFailed, TroubleArea.Network, "Wi-Fi Couldn't Connect",
                    $"Wi-Fi {ssid}: " + First(e.Get("FailureReason", -1), ReasonOf(e.Message), "Windows couldn't connect"), "WLAN AutoConfig", "wifi:" + ssid);
            }
            case ("tcpip", 4202):
                return new(e.When, SignKind.NetDown, TroubleArea.Network, "Network Dropped", "A network adapter lost its connection (cable, Wi-Fi or the router)", "TCP/IP", "adapter");
            case ("tcpip", 4201):
                return new(e.When, SignKind.NetUp, TroubleArea.Network, "Network Connected", "A network adapter connected", "TCP/IP", "adapter");
            case ("tcpip", 4199):
                return new(e.When, SignKind.AddressProblem, TroubleArea.Network, "Address Conflict",
                    "Another device on the network is using this PC's address", "TCP/IP", "conflict");
            case ("microsoft-windows-dhcp-client" or "dhcp", 1003):
                return new(e.When, SignKind.AddressProblem, TroubleArea.Network, "No Address From the Router",
                    "The router didn't give this PC an address in time", "DHCP Client", "dhcp");
            case ("ndis" or "microsoft-windows-ndis", 10400):
                return new(e.When, SignKind.AdapterReset, TroubleArea.Network, "Network Adapter Reset",
                    "The network adapter stopped answering and Windows reset it: usually its driver", "NDIS");
            case ("microsoft-windows-dns-client", 1014):
                return new(e.When, SignKind.NameLookupSlow, TroubleArea.Network, "Name Lookup Timed Out",
                    "A website name couldn't be looked up in time (DNS)", "DNS Client", First(e.Get("QueryName", 0), ""));
            case (_, 27) when p.StartsWith("e1", StringComparison.Ordinal) || p.StartsWith("e2f", StringComparison.Ordinal):
                return new(e.When, SignKind.NetDown, TroubleArea.Network, "Network Dropped", "The network cable link went down", "Intel Ethernet", "cable");
            case (_, 32) when p.StartsWith("e1", StringComparison.Ordinal) || p.StartsWith("e2f", StringComparison.Ordinal):
                return new(e.When, SignKind.NetUp, TroubleArea.Network, "Network Connected", "The network cable link came up", "Intel Ethernet", "cable");

            // ----- Programs -----
            case ("application error", 1000):
            {
                var app = e.Get("AppName", 0);
                var module = e.Get("ModuleName", 3);
                bool graphics = IsGraphicsModule(module);
                return new(e.When, SignKind.ProgramCrash, graphics ? TroubleArea.Drivers : TroubleArea.Programs, "Program Crash",
                    module.Length > 0 && !module.Equals(app, StringComparison.OrdinalIgnoreCase) ? $"{app} (in {module})" : app,
                    "Application Error", app);
            }
            case ("application hang", 1002):
            {
                var app = e.Get("AppName", 0);
                return new(e.When, SignKind.ProgramHang, TroubleArea.Programs, "Stopped Responding", app, "Application Hang", app);
            }
        }
        return null;
    }

    private static string First(params string[] values) => values.FirstOrDefault(v => v.Trim().Length > 0)?.Trim() ?? "";

    /// <summary>"Reason: Idle Timeout" (or similar) from a rendered message; "" when there is none.</summary>
    public static string ReasonOf(string message)
    {
        var m = ReasonRx().Match(message);
        return m.Success ? m.Groups[1].Value.Trim().TrimEnd('.') : "";
    }

    [GeneratedRegex(@"Reason(?: Code)?:\s*([^\r\n.]{1,80})", RegexOptions.IgnoreCase)]
    private static partial Regex ReasonRx();

    private const string SleepDrop = "Windows was going to sleep";
    private const string WifiOff = "the Wi-Fi was turned off";

    private static string WifiReason(string code, string message)
    {
        var rendered = ReasonOf(message);
        if (rendered.Length > 0 && !rendered.All(char.IsDigit)) return rendered;
        // The common WLAN reason codes (wlanapi.h WLAN_REASON_CODE_*).
        return code.Trim() switch
        {
            "0" or "" => "disconnected",
            "163842" or "0x28002" => "the signal was lost (moved too far from the router, or the router restarted)",
            "163843" => "the network was unavailable",
            "163846" => "Windows switched to another network",
            "163855" or "0x2800F" => "the router stopped answering",
            "229377" => "the router asked the PC to leave",
            "229378" or "229380" => "the password or security check failed",
            "524290" => SleepDrop,
            "524292" => WifiOff,
            _ => $"reason {code}",
        };
    }

    private static string WakeSource(string text, string type)
    {
        text = text.Trim();
        if (text.Length > 0 && !text.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) return text;
        return type.Trim() switch
        {
            "1" => "the power button",
            "3" => "a device (keyboard, mouse or network)",
            "4" => "a scheduled task or wake timer",
            "5" => "opening the lid",
            _ => "something Windows didn't name",
        };
    }

    public static bool IsGraphicsModule(string module) =>
        module.Contains("nvwgf", StringComparison.OrdinalIgnoreCase) || module.Contains("nvoglv", StringComparison.OrdinalIgnoreCase)
        || module.Contains("nvlddmkm", StringComparison.OrdinalIgnoreCase) || module.Contains("atidxx", StringComparison.OrdinalIgnoreCase)
        || module.Contains("amdxx", StringComparison.OrdinalIgnoreCase) || module.StartsWith("igd", StringComparison.OrdinalIgnoreCase)
        || module.StartsWith("igxel", StringComparison.OrdinalIgnoreCase);

    private static TroubleSign Blue(DateTime when, long code, string source)
    {
        var (name, _) = CrashHistory.BugCheck(code);
        var area = StopCodeArea(code);
        return new(when, SignKind.BlueScreen, area, "Blue Screen", code == 0 ? "Stop code unknown" : $"{name} (0x{code:X8})", source,
            code.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Where a stop code usually points.</summary>
    public static TroubleArea StopCodeArea(long code) => code switch
    {
        0x9F or 0x15F or 0xA0 => TroubleArea.Sleep,
        0x116 or 0x117 or 0x119 or 0x0A or 0x1E or 0x3B or 0x7E or 0xC2 or 0xD1 or 0x133 or 0xC4 or 0xD5 => TroubleArea.Drivers,
        0x124 or 0x101 or 0x7F or 0x1A or 0x50 or 0x7A or 0x77 or 0xF4 or 0x154 => TroubleArea.Hardware,
        0xEF or 0x139 or 0xC000021A or 0x109 => TroubleArea.Windows,
        _ => TroubleArea.Drivers,
    };

    /// <summary>"3 h 20 min", "45 min", "under a minute".</summary>
    public static string Duration(TimeSpan t)
    {
        if (t.TotalMinutes < 1) return "under a minute";
        if (t.TotalHours < 1) return $"{(int)t.TotalMinutes} min";
        if (t.TotalDays < 1) return $"{(int)t.TotalHours} h" + (t.Minutes > 0 ? $" {t.Minutes} min" : "");
        return $"{(int)t.TotalDays} day{((int)t.TotalDays == 1 ? "" : "s")}" + (t.Hours > 0 ? $" {t.Hours} h" : "");
    }

    // ---------- powercfg ----------

    /// <summary>powercfg /q for one setting: the AC and DC values (the last two hex numbers it prints), in seconds.</summary>
    public static (int? Ac, int? Dc) ParseTimer(string text)
    {
        var hex = HexValueRx().Matches(text).Select(m => m.Groups[1].Value).ToList();
        if (hex.Count < 2) return (null, null);
        static int? Of(string h) => int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : null;
        return (Of(hex[^2]), Of(hex[^1]));
    }

    [GeneratedRegex(@":\s*0x([0-9a-fA-F]{1,8})\s*$", RegexOptions.Multiline)]
    private static partial Regex HexValueRx();

    /// <summary>powercfg /a: whether the PC uses Modern Standby (S0) or classic sleep (S3). Only the "available" part counts.</summary>
    public static (bool Modern, bool Classic) ParseSleepStates(string text)
    {
        var available = text;
        int notAt = text.IndexOf("not available", StringComparison.OrdinalIgnoreCase);
        if (notAt > 0) available = text[..notAt];
        return (available.Contains("S0 Low Power Idle", StringComparison.OrdinalIgnoreCase),
                Regex.IsMatch(available, @"Standby \(S3\)", RegexOptions.IgnoreCase));
    }

    public static string TimerText(int? seconds) => seconds switch
    {
        null => "unknown",
        0 => "never",
        < 60 => $"{seconds} seconds",
        < 3600 => $"{seconds / 60} minute{(seconds / 60 == 1 ? "" : "s")}",
        _ => $"{seconds / 3600.0:0.#} hour{(seconds == 3600 ? "" : "s")}",
    };

    // ---------- Working it out ----------

    /// <summary>Sleeps, wakes, starts and shutdowns: network drops near one of these are normal.</summary>
    private static bool IsTransition(TroubleSign s) => s.Kind is SignKind.Slept or SignKind.Woke or SignKind.Started or SignKind.ShutDown or SignKind.Unexpected;

    /// <summary>A drop is "while awake" unless it came within 2 minutes before a sleep or shutdown, or 3 minutes after a wake or start.</summary>
    public static bool NearTransition(DateTime when, IReadOnlyList<TroubleSign> transitions) =>
        transitions.Any(t => t.Kind is SignKind.Slept or SignKind.ShutDown
            ? when <= t.When.AddSeconds(30) && when >= t.When.AddMinutes(-2)
            : when >= t.When.AddSeconds(-30) && when <= t.When.AddMinutes(3));

    /// <summary>Drop entries from several logs about the same moment (within a minute) count once; newest first.</summary>
    public static List<List<TroubleSign>> Cluster(IEnumerable<TroubleSign> drops)
    {
        var groups = new List<List<TroubleSign>>();
        foreach (var d in drops.OrderByDescending(d => d.When))
        {
            if (groups.Count > 0 && (groups[^1][^1].When - d.When).TotalSeconds <= 60) groups[^1].Add(d);
            else groups.Add([d]);
        }
        return groups;
    }

    /// <summary>Does it really sleep, from the signs, the timers and what keeps it awake (null requests = not an administrator).</summary>
    public static SleepAnswer SleepCheck(IReadOnlyList<TroubleSign> signs, SleepSettings settings, IReadOnlyList<AwakeRequest>? requests, int days)
    {
        var ordered = signs.OrderBy(s => s.When).ToList();
        var sleeps = ordered.Where(s => s.Kind == SignKind.Slept).ToList();
        var idle = sleeps.Where(s => s.Reason == "sleep:7").ToList();
        var wakes = ordered.Where(s => s.Kind == SignKind.Woke).ToList();
        var facts = new List<string>();
        string span = days == 1 ? "the last day" : $"the last {days} days";

        // Woke within 5 minutes: from the Power Troubleshooter's own times, or a wake right after a sleep entry.
        var quick = wakes.Where(w => w.Asleep is { } a ? a.TotalMinutes < 5
            : sleeps.LastOrDefault(s => s.When <= w.When) is { } s && (w.When - s.When).TotalMinutes < 5 && w.Source == "Power Troubleshooter").ToList();

        // An unexpected shutdown while asleep: the newest power change before it was a sleep, with no wake in between.
        var crashedAsleep = ordered.Where(s => s.Kind is SignKind.Unexpected or SignKind.BlueScreen).Where(c =>
        {
            var before = ordered.LastOrDefault(t => t.When < c.When && t.Kind is SignKind.Slept or SignKind.Woke or SignKind.Started or SignKind.ShutDown);
            return before?.Kind == SignKind.Slept && (c.When - before.When).TotalDays < 3;
        }).ToList();

        if (settings.SleepAc is not null || settings.SleepDc is not null)
            facts.Add($"Sleeps after: {TimerText(settings.SleepAc)} plugged in" + (settings.HasBattery ? $", {TimerText(settings.SleepDc)} on battery" : ""));
        if (settings.ScreenAc is not null)
            facts.Add($"Screen turns off after: {TimerText(settings.ScreenAc)} plugged in" + (settings.HasBattery ? $", {TimerText(settings.ScreenDc)} on battery" : ""));
        if (settings.ModernStandby) facts.Add("Sleep type: Modern Standby (like a phone: it naps with the screen off, can stay connected and may wake briefly for updates)");
        else if (settings.ClassicSleep) facts.Add("Sleep type: classic sleep (everything stops until it's woken)");
        if (sleeps.Count > 0) facts.Add($"Went to sleep {Times(sleeps.Count)} in {span}, {Times(idle.Count)} by itself after being left alone");
        if (sleeps.LastOrDefault() is { } last) facts.Add($"Last went to sleep: {last.WhenText} ({last.Detail})");
        if (wakes.LastOrDefault(w => w.Source == "Power Troubleshooter") is { } lw) facts.Add($"Last woke: {lw.WhenText}" + (lw.Detail.Length > 0 ? ", " + char.ToLowerInvariant(lw.Detail[0]) + lw.Detail[1..] : ""));
        else if (wakes.LastOrDefault() is { } lw2) facts.Add($"Last woke: {lw2.WhenText}");
        var keeping = requests?.Where(r => r.Kind is "SYSTEM" or "AWAYMODE" or "EXECUTION").Select(r => r with { Who = Plain(r.Who) }).ToList();
        if (keeping is { Count: > 0 }) facts.Add("Keeping it awake now: " + string.Join("; ", keeping.Take(4).Select(r => r.Who + (r.Why.Length > 0 ? $" ({r.Why})" : ""))));
        else if (keeping is not null) facts.Add("Keeping it awake now: nothing (only things keeping the screen on, if any)");
        else facts.Add("Keeping it awake now: Windows tells only administrators. Restart as administrator to see it.");
        if (settings.ScreenAc is > 0 && settings.SleepAc is > 0 && settings.ScreenAc < settings.SleepAc)
            facts.Add("A dark screen isn't sleep: the screen turns off first, and the PC sleeps only after the longer timer.");

        string Keeping() => keeping is { Count: > 0 } ? $" Right now {keeping[0].Who} is keeping it awake" + (keeping[0].Why.Length > 0 ? $" ({keeping[0].Why.TrimEnd('.')})" : "") + "."
            + (keeping.Any(k => (k.Who + k.Why).Contains("audio", StringComparison.OrdinalIgnoreCase)) ? " That's usually a browser tab, video, game or call app playing sound, even silently: close it and sleep works again." : "")
            : keeping is null ? " Restart as administrator to see what keeps it awake." : "";

        if (crashedAsleep.Count > 0)
            return new(SleepVerdict.CrashedInSleep,
                $"It went to sleep but didn't wake properly {Times(crashedAsleep.Count)}: Windows had to restart instead. That's usually a driver that can't handle sleep (graphics, network or USB) or the PC's BIOS.",
                facts, true);
        if (quick.Count >= 2 || (quick.Count == 1 && sleeps.Count <= 2))
        {
            var top = quick.GroupBy(q => q.Reason).OrderByDescending(g => g.Count()).First().Key;
            return new(SleepVerdict.WakesRightAway,
                $"It goes to sleep but wakes again within minutes ({Times(quick.Count)}), most often woken by {(top.Length > 0 ? top : "something Windows didn't name")}.",
                facts, true);
        }
        if (idle.Count > 0)
        {
            var l = idle[^1];
            var after = wakes.FirstOrDefault(w => w.When > l.When);
            var slept = after?.Asleep ?? (after is null ? null : after.When - l.When);
            return new(SleepVerdict.Sleeps,
                $"Yes. It went to sleep by itself {Times(idle.Count)} in {span}. Last time: {l.WhenText}" + (slept is { } d ? $", asleep for {Duration(d)}." : "."),
                facts, false);
        }
        if (settings.SleepAc == 0)
            return new(SleepVerdict.SleepTurnedOff,
                "No: sleep is set to Never when plugged in, so Windows won't put it to sleep by itself. Change it in Windows Settings > System > Power.",
                facts, false);
        if (sleeps.Count > 0)
            return new(SleepVerdict.SleepsWhenAsked,
                $"It sleeps when asked ({Times(sleeps.Count)}) but never went to sleep by itself in {span}, even with the {TimerText(settings.SleepAc)} timer." + Keeping(),
                facts, true);
        return new(SleepVerdict.NeverSlept, $"It hasn't gone to sleep at all in {span}." + Keeping(), facts, settings.SleepAc is > 0);
    }

    /// <summary>"Driver: Realtek High Definition Audio (HDAUDIO\FUNC_01&amp;...)" to "the Realtek High Definition Audio driver"; "chrome.exe" stays.</summary>
    public static string Plain(string who)
    {
        var w = Regex.Replace(who, @"\s*\([^)]*\\[^)]*\)\s*$", "").Trim();
        if (w.StartsWith("Driver: ", StringComparison.Ordinal)) return "the " + w[8..] + " driver";
        if (w.StartsWith("Service: ", StringComparison.Ordinal)) return "the " + w[9..] + " service";
        return w;
    }

    private static string Times(int n) => n == 1 ? "once" : n == 2 ? "twice" : $"{n} times";

    /// <summary>How one sudden stop happened: "button" (power button held), "sleep" (while asleep or going to sleep),
    /// "battery" (on battery, so it likely ran out) or "" (the power went off, or it froze and was turned off).</summary>
    /// <summary>
    /// Simple's short answer (Ted, 2026-12-23 23:02Z: "simplify it"): "Most likely: Sleep and Power." and the first sentence after it;
    /// Advanced shows the whole answer.
    /// </summary>
    public static string ShortHeadline(string headline)
    {
        var parts = System.Text.RegularExpressions.Regex.Split(headline.Trim(), @"(?<=[.!?])\s+(?=[A-Z])");
        int keep = parts.Length > 1 && parts[0].StartsWith("Most likely:", StringComparison.Ordinal) ? 2 : 1;
        return string.Join(" ", parts.Take(keep));
    }

    public static string StopHow(IReadOnlyList<TroubleSign> stop, IReadOnlyList<TroubleSign> all)
    {
        if (stop.Any(s => s.Reason == "button")) return "button";
        var when = stop.Min(s => s.When);
        var before = all.Where(t => t.When < when.AddMinutes(-2) && t.Kind is SignKind.Slept or SignKind.Woke or SignKind.Started or SignKind.ShutDown)
                        .OrderBy(t => t.When).LastOrDefault();
        if (stop.Any(s => s.Reason == "sleep") || before is { Kind: SignKind.Slept } && (when - before.When).TotalDays < 3) return "sleep";
        var source = all.Where(t => t.Kind == SignKind.PowerSource && t.When < when).OrderBy(t => t.When).LastOrDefault();
        return source?.Reason == "battery" ? "battery" : "";
    }

    /// <summary>Ranks the likely causes. <paramref name="symptom"/> puts its own area first and says so when its logs are clean.</summary>
    public static TroubleResult Analyze(IReadOnlyList<TroubleSign> all, SleepSettings settings, IReadOnlyList<AwakeRequest>? requests,
                                        DateTime from, TroubleSymptom symptom = TroubleSymptom.NotSure)
    {
        var signs = all.Where(s => s.When >= from).OrderByDescending(s => s.When).ToList();
        int days = Math.Max(1, (int)Math.Round((DateTime.Now - from).TotalDays));
        var findings = new List<TroubleFinding>();
        var sleep = SleepCheck(signs, settings, requests, days);
        var transitions = signs.Where(IsTransition).ToList();

        // Sleep and power
        if (sleep.IsProblem)
        {
            var ev = new List<string>();
            foreach (var w in signs.Where(s => s.Kind == SignKind.Woke && s.Asleep is { TotalMinutes: < 5 }).Take(3)) ev.Add($"{w.WhenText}: {w.Detail}");
            foreach (var b in signs.Where(s => s.Kind == SignKind.BlueScreen && s.Area == TroubleArea.Sleep).Take(2)) ev.Add($"{b.WhenText}: blue screen {b.Detail}");
            int score = sleep.Kind switch { SleepVerdict.CrashedInSleep => 40, SleepVerdict.WakesRightAway => 25, SleepVerdict.SleepsWhenAsked => 15, _ => 12 };
            findings.Add(new(TroubleArea.Sleep, score, sleep.Verdict, ev, SleepTips(sleep.Kind, requests is not null), "crashwake", "Crash and Wake History"));
        }
        else if (signs.Any(s => s.Kind == SignKind.BlueScreen && s.Area == TroubleArea.Sleep))
        {
            var b = signs.Where(s => s.Kind == SignKind.BlueScreen && s.Area == TroubleArea.Sleep).ToList();
            findings.Add(new(TroubleArea.Sleep, 30 * b.Count, $"{Count(b.Count, "blue screen")} happened while going to sleep or waking.",
                b.Take(3).Select(x => $"{x.WhenText}: {x.Detail}").ToList(), SleepTips(SleepVerdict.CrashedInSleep, requests is not null), "crashwake", "Crash and Wake History"));
        }

        // Power (Ted, 2026-12-23 21:50Z: "find if the computer turned off because of a power issue"): sudden stops sorted by how
        // they happened, a battery that ran low, with the sleep finding when there is one.
        var blues = signs.Where(s => s.Kind == SignKind.BlueScreen).Select(s => s.When).ToList();
        var stops = Cluster(signs.Where(s => s.Kind == SignKind.Unexpected)).Select(g => g.OrderBy(s => s.When).ToList())
            .Where(g => !g.Any(s => blues.Any(b => Math.Abs((s.When - b).TotalMinutes) <= 5))).ToList();   // a blue screen is its own cause
        var lowBattery = signs.Where(s => s.Kind == SignKind.Slept && s.Reason == "sleep:2").ToList();
        if (stops.Count > 0 || lowBattery.Count > 0)
        {
            var ev = new List<string>();
            int button = 0, battery = 0, asleep = 0, lost = 0;
            foreach (var g in stops)
            {
                var how = StopHow(g, signs);
                if (how == "button") button++; else if (how == "battery") battery++; else if (how == "sleep") asleep++; else lost++;
            }
            if (lost > 0) ev.Add($"Lost power or turned off without shutting down: {Times(lost)}");
            if (button > 0) ev.Add($"Turned off by holding the power button: {Times(button)}");
            if (battery > 0) ev.Add($"Turned off on battery, likely when it ran out: {Times(battery)}");
            if (asleep > 0) ev.Add($"Went off while asleep or going to sleep: {Times(asleep)}");
            if (lowBattery.Count > 0) ev.Add($"Went to sleep because the battery was low: {Times(lowBattery.Count)} (newest {lowBattery[0].WhenText})");
            if (stops.Count > 0) ev.Add($"Newest sudden stop: {stops[0][0].WhenText}");
            int n = stops.Count;
            var kinds = new List<string>();
            if (lost > 0) kinds.Add($"lost power {Times(lost)}");
            if (button > 0) kinds.Add($"power button held {Times(button)}");
            if (battery > 0) kinds.Add($"on battery {Times(battery)}");
            if (asleep > 0) kinds.Add($"while asleep {Times(asleep)}");
            string headline = n == 0 ? $"The battery ran low {Times(lowBattery.Count)}."
                : kinds.Count > 1 ? $"The PC turned off without shutting down {Times(n)}: {string.Join(", ", kinds)}."
                : button > lost && button >= battery ? $"The PC was turned off with the power button {Times(button)}: it likely froze first."
                : battery > 0 && battery >= lost ? $"The PC turned off on battery {Times(battery)}: the battery likely ran out."
                : asleep > 0 && asleep >= lost ? $"The PC went off while asleep {Times(asleep)}."
                : $"The PC lost power or turned off without shutting down {Times(n)}.";
            var tips = new List<string>();
            if (lost > 0) tips.Add("Check the power cable, the outlet and any power strip or surge protector; a desktop's power supply may be failing.");
            if (lost > 0 || button > 0) tips.Add("Check temperatures and clean dust from the fans: an overheating PC turns itself off.");
            if (button > 0) tips.Add("If it froze before you held the button, look for a graphics driver reset or a blue screen just before (What Happened).");
            if (battery > 0 || lowBattery.Count > 0) tips.Add("Charge the battery sooner, and check its health; an old battery can drop out with charge still showing.");
            if (asleep > 0) tips.AddRange(SleepTips(SleepVerdict.CrashedInSleep, requests is not null));
            int score = (n >= 2 ? n * 8 : n * 4) + button * 2 + lowBattery.Count * 3;
            int at = findings.FindIndex(f => f.Area == TroubleArea.Sleep);
            if (at >= 0)
                findings[at] = findings[at] with { Score = findings[at].Score + score, Evidence = [.. findings[at].Evidence, .. ev],
                                                   Headline = n > 0 ? headline + " " + findings[at].Headline : findings[at].Headline,
                                                   ToTry = [.. findings[at].ToTry, .. tips.Where(t => !findings[at].ToTry.Contains(t))] };
            else
                findings.Add(new(TroubleArea.Sleep, score, headline, ev, tips, "crashwake", "Crash and Wake History"));
        }

        // Network
        var drops = signs.Where(s => s.Kind == SignKind.NetDown).ToList();
        bool Routine(TroubleSign d) => NearTransition(d.When, transitions) || d.Detail.EndsWith(SleepDrop, StringComparison.Ordinal) || d.Detail.EndsWith(WifiOff, StringComparison.Ordinal);
        var awakeDrops = Cluster(drops.Where(d => !Routine(d))).Where(g => !g.Any(Routine)).ToList();
        int nearSleep = Cluster(drops.Where(Routine)).Count;
        var resets = signs.Where(s => s.Kind == SignKind.AdapterReset).ToList();
        var address = signs.Where(s => s.Kind == SignKind.AddressProblem).ToList();
        var dns = signs.Where(s => s.Kind == SignKind.NameLookupSlow).ToList();
        var wifiFails = signs.Where(s => s.Kind == SignKind.WifiFailed).ToList();
        int netScore = awakeDrops.Count * 10 + resets.Count * 12 + address.Count * 8 + Math.Min(10, dns.Count) + wifiFails.Count * 3;
        if (netScore > 0)
        {
            bool wifi = awakeDrops.Any(g => g.Any(d => d.Reason.StartsWith("wifi", StringComparison.Ordinal))) || wifiFails.Count > 0;
            var ev = new List<string>();
            foreach (var g in awakeDrops.Take(4))
                ev.Add($"{g[0].WhenText}: " + (g.FirstOrDefault(d => d.Source == "WLAN AutoConfig") ?? g[0]).Detail);
            if (resets.Count > 0) ev.Add($"The network adapter stopped answering and was reset {Times(resets.Count)} (newest {resets[0].WhenText})");
            if (address.Count > 0) ev.Add($"{address[0].What} {Times(address.Count)} (newest {address[0].WhenText})");
            if (dns.Count > 0) ev.Add($"Website names timed out {Times(dns.Count)}");
            if (nearSleep > 0) ev.Add($"{Count(nearSleep, "more drop")} came right as the PC slept, woke, started or shut down. That's normal.");
            string headline = awakeDrops.Count > 0
                ? $"The {(wifi ? "Wi-Fi" : "network")} dropped {Times(awakeDrops.Count)} while the PC was awake."
                : resets.Count > 0 ? "The network adapter stopped answering and Windows had to reset it."
                : address.Count > 0 ? "The PC had trouble getting a network address."
                : "Website names were slow to look up.";
            var tips = new List<string>();
            if (resets.Count > 0 || awakeDrops.Count >= 3)
                tips.Add($"Update the {(wifi ? "Wi-Fi" : "network")} adapter's driver from the PC or adapter maker's website (Windows Update's is often older).");
            if (awakeDrops.Count > 0)
                tips.Add("In Device Manager, open the network adapter > Power Management and untick \"Allow the computer to turn off this device to save power\".");
            if (wifi && awakeDrops.Count > 0) tips.Add("Check the signal: move closer to the router, or restart the router. If other devices drop at the same times, it's the router or the internet provider.");
            else if (awakeDrops.Count > 0) tips.Add("Check the network cable and try another port on the router.");
            if (address.Any(a => a.Reason == "conflict")) tips.Add("Restart the router so it hands out fresh addresses; if a device has a fixed address, change it.");
            if (dns.Count > 0 || address.Count > 0) tips.Add("Run Network Repair: it tests the connection and resets Windows' network settings.");
            findings.Add(new(TroubleArea.Network, netScore, headline, ev, tips, "network", "Network Repair"));
        }
        else if (drops.Count > 0)
            findings.Add(new(TroubleArea.Network, 0, $"No network drops while the PC was awake ({Count(nearSleep, "drop")} only as it slept, woke, started or shut down, which is normal).",
                [], [], "network", "Network Repair"));

        // Drivers
        var gfx = signs.Where(s => s.Kind == SignKind.GraphicsReset).ToList();
        var driverBlue = signs.Where(s => s.Kind == SignKind.BlueScreen && s.Area == TroubleArea.Drivers).ToList();
        var gfxCrash = signs.Where(s => s.Kind == SignKind.ProgramCrash && s.Area == TroubleArea.Drivers).ToList();
        var services = signs.Where(s => s.Kind == SignKind.ServiceCrash).ToList();
        int drvScore = gfx.Count * 12 + driverBlue.Count * 30 + gfxCrash.Count * 4 + Math.Min(9, services.Count * 3);
        if (drvScore > 0)
        {
            var ev = new List<string>();
            if (gfx.Count > 0) ev.Add($"The graphics driver stopped responding {Times(gfx.Count)} (newest {gfx[0].WhenText}: {gfx[0].Detail})");
            foreach (var b in driverBlue.Take(3)) ev.Add($"{b.WhenText}: blue screen {b.Detail}");
            if (gfxCrash.Count > 0) ev.Add($"{Count(gfxCrash.Count, "program crash", "program crashes")} inside the graphics driver (newest {gfxCrash[0].Detail})");
            foreach (var g in services.GroupBy(s => s.Reason).OrderByDescending(g => g.Count()).Take(2))
                ev.Add($"{(g.Key.Length > 0 ? g.Key : "A service")} stopped unexpectedly {Times(g.Count())}");
            var firstTrouble = gfx.Concat(driverBlue).Concat(gfxCrash).OrderBy(s => s.When).FirstOrDefault();
            if (firstTrouble is not null && signs.Where(s => s.Kind == SignKind.DriverInstalled && s.When <= firstTrouble.When && s.When >= firstTrouble.When.AddDays(-3))
                    .OrderByDescending(s => s.When).FirstOrDefault() is { } installed)
                ev.Add($"It started after a driver was installed on {installed.WhenText}: {installed.Detail}");
            bool graphics = gfx.Count + gfxCrash.Count + driverBlue.Count(b => b.Reason is "278" or "279" or "281") > 0;
            string headline = graphics
                ? (gfx.Count > 0 ? $"The graphics driver keeps failing: it stopped responding {Times(gfx.Count)}." : "The graphics driver is involved in the crashes.")
                : driverBlue.Count > 0 ? $"A driver caused {Count(driverBlue.Count, "blue screen")}." : "Windows services keep stopping unexpectedly.";
            var tips = new List<string>();
            if (graphics)
            {
                tips.Add("Install the newest graphics driver from NVIDIA, AMD or Intel. If it began after an update, go back one version.");
                tips.Add("For a clean start, remove the old driver with Driver Cleaner first, then install the new one.");
                tips.Add("Check the graphics card isn't overheating, and undo any overclock.");
            }
            else if (driverBlue.Count > 0)
            {
                tips.Add("Update or roll back the driver you changed last, then the network, storage and chipset drivers.");
                tips.Add("Crash and Wake History shows each stop code with what it usually means.");
            }
            if (services.Count > 0) tips.Add("Reinstall or update the program the stopping service belongs to.");
            findings.Add(new(TroubleArea.Drivers, drvScore, headline, ev, tips, graphics ? "drivers" : "crashwake", graphics ? "Driver Cleaner" : "Crash and Wake History"));
        }

        // Hardware
        var fatal = signs.Where(s => s.Kind == SignKind.HardwareError).ToList();
        var corrected = signs.Where(s => s.Kind == SignKind.HardwareWarning).ToList();
        var drive = signs.Where(s => s.Kind == SignKind.DriveError).ToList();
        var hwBlue = signs.Where(s => s.Kind == SignKind.BlueScreen && s.Area == TroubleArea.Hardware).ToList();
        // Sudden stops are Sleep and Power's (Ted, 2026-12-23 21:50Z), counted in the power finding above.
        int hwScore = fatal.Count * 30 + (corrected.Count >= 10 ? 10 : 0) + Math.Min(30, drive.Count * 5) + hwBlue.Count * 30;
        if (hwScore > 0)
        {
            var ev = new List<string>();
            if (fatal.Count > 0) ev.Add($"Hardware errors that couldn't be corrected: {fatal.Count} (newest {fatal[0].WhenText})");
            if (corrected.Count > 0) ev.Add($"Hardware errors that were corrected: {corrected.Count}. {corrected[0].Detail}.");
            foreach (var b in hwBlue.Take(2)) ev.Add($"{b.WhenText}: blue screen {b.Detail}");
            foreach (var g in drive.GroupBy(d => d.Detail).OrderByDescending(g => g.Count()).Take(2)) ev.Add($"{g.Key} ({Times(g.Count())})");
            string headline = drive.Count >= 3 || hwBlue.Any(b => b.Reason is "122" or "119" or "244" or "340")
                ? $"A drive is reporting errors ({Times(drive.Count)})."
                : fatal.Count > 0 || hwBlue.Count > 0 ? "The hardware reported serious errors."
                : "The hardware reported errors.";
            var tips = new List<string>();
            if (drive.Count > 0) tips.Add("Check the drive in Drive Health, back up anything important, and reseat or replace its cable.");
            if (hwBlue.Any(b => b.Reason is "26" or "80") || corrected.Any(c => c.Reason == "47")) tips.Add("Test the memory with Integrity Check's Memory Test.");
            if (fatal.Count > 0)
            {
                tips.Add("Check temperatures and clean dust from the fans; undo any overclock.");
            }
            bool driveMain = drive.Count > 0 && fatal.Count == 0;
            findings.Add(new(TroubleArea.Hardware, hwScore, headline, ev, tips, driveMain ? "drivehealth" : "integrity", driveMain ? "Drive Health" : "Integrity Check"));
        }

        // Windows files
        var winBlue = signs.Where(s => s.Kind == SignKind.BlueScreen && s.Area == TroubleArea.Windows).ToList();
        if (winBlue.Count > 0)
            findings.Add(new(TroubleArea.Windows, winBlue.Count * 30, $"A core part of Windows failed {Times(winBlue.Count)}.",
                winBlue.Take(3).Select(b => $"{b.WhenText}: blue screen {b.Detail}").ToList(),
                ["Run Integrity Check's Check and Repair to fix damaged Windows files.", "Check Drive Health too: a failing drive can damage files."],
                "integrity", "Integrity Check"));

        // Programs
        var programs = signs.Where(s => s.Kind is SignKind.ProgramCrash or SignKind.ProgramHang && s.Area == TroubleArea.Programs).ToList();
        var worst = programs.GroupBy(p => p.Reason, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).FirstOrDefault();
        if (worst is not null && worst.Count() >= 3)
            findings.Add(new(TroubleArea.Programs, Math.Min(15, worst.Count() * 2), $"{worst.Key} crashed or froze {Times(worst.Count())}.",
                programs.GroupBy(p => p.Reason, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(3)
                    .Select(g => $"{g.Key}: {Times(g.Count())}, newest {g.First().WhenText}").ToList(),
                [$"Update or reinstall {worst.Key}. If it crashes inside a graphics file, update the graphics driver."], "programs", "Programs")
                { Key = "Programs:" + worst.Key });

        // The chosen symptom first; a clean area says so.
        var focus = symptom switch { TroubleSymptom.WontSleep => TroubleArea.Sleep, TroubleSymptom.NetworkDrops => TroubleArea.Network, _ => (TroubleArea?)null };
        var ranked = findings.OrderByDescending(f => focus == f.Area || (symptom == TroubleSymptom.Crashes && f.Area is not TroubleArea.Network and not TroubleArea.Sleep) ? 1 : 0)
            .ThenByDescending(f => f.Score).ToList();
        if (focus == TroubleArea.Network && !ranked.Any(f => f.Area == TroubleArea.Network && f.Score > 0))
            ranked.Insert(0, new(TroubleArea.Network, 0,
                "Windows logged no network drops while the PC was awake. If the internet still cuts out, the connection is staying up and the trouble is past the PC: the router or the internet provider.",
                [], ["Run Network Repair's Test the Network while it's happening: it shows which step fails (adapter, router, names or the internet)."], "network", "Network Repair"));
        if (focus == TroubleArea.Sleep && !ranked.Any(f => f.Area == TroubleArea.Sleep))
            ranked.Insert(0, new(TroubleArea.Sleep, 0, sleep.Verdict, [], SleepTips(sleep.Kind, requests is not null), "crashwake", "Crash and Wake History"));

        return new(from, HeadlineFor(ranked, days), ranked, sleep, signs);
    }

    /// <summary>The page's headline for these ranked causes over <paramref name="days"/> days (also after dismissals).</summary>
    public static string HeadlineFor(IReadOnlyList<TroubleFinding> ranked, int days)
    {
        var top = ranked.FirstOrDefault(f => f.Score >= 10);
        string spanText = days == 1 ? "the last day" : $"the last {days} days";
        string headlineText = top is not null
            ? $"Most likely: {AreaName(top.Area)}. {top.Headline}" + (ranked.Count(f => f.Score >= 10) > 1 ? " Other causes are listed below." : "")
            : ranked.Any(f => f.Score > 0)
                ? $"Nothing stands out strongly in {spanText}. The logs show only small things, listed below; if the problem keeps happening, use Watch from Now and check again right after it does."
                : $"Nothing stands out. Windows logged no crashes, network drops while awake, or driver and hardware errors in {spanText}.";
        return headlineText;
    }

    private static string Count(int n, string one, string? many = null) => $"{n} {(n == 1 ? one : many ?? one + "s")}";

    private static List<string> SleepTips(SleepVerdict kind, bool admin) =>
        SleepTipList(kind).Where(t => !admin || !t.StartsWith("Run Kodiak Cleaner as administrator", StringComparison.Ordinal)).ToList();

    private static List<string> SleepTipList(SleepVerdict kind) => kind switch
    {
        SleepVerdict.CrashedInSleep =>
        [
            "Update the graphics, network and chipset drivers from the PC maker's website, and the BIOS.",
            "Turn off Fast Startup (Control Panel > Power Options > Choose what the power buttons do) and test sleep again.",
        ],
        SleepVerdict.WakesRightAway =>
        [
            "In Crash and Wake History > Advanced, turn off waking for the device that wakes it (often the mouse or network adapter).",
            "If a scheduled task or wake timer wakes it, turn off \"Allow wake timers\" in the power plan's advanced settings.",
        ],
        SleepVerdict.SleepTurnedOff => ["Set a sleep time in Windows Settings > System > Power and battery > Screen and sleep."],
        _ =>
        [
            "Something that keeps running stops sleep: media playing, a download, a game launcher, a shared folder or a remote session. Close them and test again.",
            "Run Kodiak Cleaner as administrator so it can show exactly what keeps the PC awake.",
            "To test: press Watch from Now in Advanced, leave the PC alone for longer than its sleep time, then come back and press Scan Now.",
        ],
    };

    /// <summary>The saved report: headline, sleep answer, each finding with its evidence and what to try, then the timeline.</summary>
    public static List<string> ReportLines(TroubleResult r, bool routine)
    {
        var lines = new List<string> { r.Headline, "", "What Happened" };
        var events = Events(r.Signs, r.Sleep);
        if (events.Count == 0) lines.Add("  Nothing serious.");
        foreach (var e in events)
        {
            lines.Add($"  [{e.LevelText}] {e.WhenText}  {e.Title}. {e.Happened}");
            lines.AddRange(e.Causes.Select(c => "    Likely: " + c));
            lines.AddRange(e.ToTry.Select(c => "    Try: " + c));
            lines.AddRange(e.Entries.Select(x => "    Log: " + EntryLine(x)));
        }
        lines.AddRange(["", "Does It Really Sleep?", "  " + r.Sleep.Verdict]);
        lines.AddRange(r.Sleep.Facts.Select(f => "  " + f));
        lines.Add("");
        lines.Add("Likely Causes");
        if (r.Findings.Count == 0) lines.Add("  None.");
        foreach (var f in r.Findings)
        {
            lines.Add($"  {f.AreaText}: {f.Headline}");
            lines.AddRange(f.Evidence.Select(e => "    - " + e));
            lines.AddRange(f.ToTry.Select(e => "    Try: " + e));
        }
        lines.Add("");
        lines.Add("Timeline (newest first)");
        var shown = r.Signs.Where(s => routine || !s.IsRoutine).ToList();
        lines.AddRange(shown.Select(s => $"  {s.WhenText}  {s.AreaText}  {s.What}. {s.Detail}").DefaultIfEmpty("  Nothing."));
        return lines;
    }
}
