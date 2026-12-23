using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace KodiakCleaner.Core.Tools;

/// <summary>What kind of moment a Crash and Wake History row is.</summary>
public enum CrashKind { BlueScreen, UnexpectedShutdown, ProgramCrash, ProgramHang, WokeUp, WentToSleep, Started, ShutDown }

/// <summary>One moment from Windows' own logs: a crash, a sleep or a wake.</summary>
/// <param name="What">"Blue Screen", "Woke Up", ...</param>
/// <param name="Cause">The plain cause: "Power button", "chrome.exe (in ntdll.dll)", "Driver problem (DRIVER_IRQL_NOT_LESS_OR_EQUAL)".</param>
/// <param name="Hint">What it usually means and what to try; "" for none.</param>
public sealed record CrashEvent(DateTime When, CrashKind Kind, string What, string Cause, string Hint, string Source)
{
    public string WhenText => When.ToString("g", CultureInfo.CurrentCulture);
    public bool IsCrash => Kind is CrashKind.BlueScreen or CrashKind.UnexpectedShutdown or CrashKind.ProgramCrash or CrashKind.ProgramHang;
    public bool IsPower => !IsCrash;
}

/// <summary>Something keeping the PC awake now, as powercfg /requests lists it.</summary>
public sealed record AwakeRequest(string Kind, string Who, string Why)
{
    public string KindText => Kind switch
    {
        "DISPLAY" => "Keeps the Screen On",
        "SYSTEM" => "Keeps the PC Awake",
        "AWAYMODE" => "Away Mode",
        "EXECUTION" => "Keeps a Program Running",
        "PERFBOOST" => "Performance Boost",
        "ACTIVELOCKSCREEN" => "Lock Screen",
        _ => Kind,
    };
}

/// <summary>A device that may wake the PC (powercfg /devicequery).</summary>
public sealed record WakeDevice(string Name, bool CanWake);

/// <summary>
/// Crash and Wake History (Ted, 2026-12-15): blue screens, unexpected shutdowns, program crashes and hangs, and when the PC slept, woke
/// and why, read from Windows' own System and Application logs (wevtutil) and powercfg. Read-only, except turning a device's wake
/// permission off or on again (powercfg /devicedisablewake, /deviceenablewake).
/// </summary>
public static partial class CrashHistory
{
    /// <summary>wevtutil arguments for the System log's crash, power and start/stop events in the last <paramref name="days"/> days.</summary>
    public static string[] SystemQuery(int days) =>
        ["qe", "System", "/q:*[System[(EventID=41 or EventID=42 or EventID=107 or EventID=1 or EventID=1001 or EventID=6008 or EventID=12 or EventID=13 or EventID=1074) and TimeCreated[timediff(@SystemTime) <= " + Ms(days) + "]]]",
         "/f:xml", "/rd:true", "/c:2000"];

    /// <summary>wevtutil arguments for program crashes (1000) and hangs (1002) in the Application log.</summary>
    public static string[] ApplicationQuery(int days) =>
        ["qe", "Application", "/q:*[System[(EventID=1000 or EventID=1002) and TimeCreated[timediff(@SystemTime) <= " + Ms(days) + "]]]",
         "/f:xml", "/rd:true", "/c:2000"];

    private static string Ms(int days) => ((long)Math.Clamp(days, 1, 3650) * 86_400_000L).ToString(CultureInfo.InvariantCulture);

    /// <summary>The events wevtutil printed (several &lt;Event&gt; elements, no root), newest first. Events it doesn't know are left out.</summary>
    public static List<CrashEvent> Parse(string xml)
    {
        var list = new List<CrashEvent>();
        XElement root;
        try { root = XElement.Parse("<Events>" + xml + "</Events>"); }
        catch (System.Xml.XmlException) { return list; }
        XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
        foreach (var ev in root.Elements(ns + "Event"))
        {
            var sys = ev.Element(ns + "System");
            if (sys is null) continue;
            var provider = sys.Element(ns + "Provider")?.Attribute("Name")?.Value ?? "";
            if (!int.TryParse(sys.Element(ns + "EventID")?.Value, out int id)) continue;
            if (!DateTime.TryParse(sys.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc)) continue;
            var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var plain = new List<string>();
            foreach (var d in ev.Element(ns + "EventData")?.Elements(ns + "Data") ?? [])
            {
                if (d.Attribute("Name")?.Value is { } n) named[n] = d.Value; else plain.Add(d.Value);
            }
            foreach (var d in ev.Element(ns + "UserData")?.Descendants() ?? [])
                if (!d.HasElements) named.TryAdd(d.Name.LocalName, d.Value);
            if (From(provider, id, utc.ToLocalTime(), named, plain) is { } e) list.Add(e);
        }
        return list.OrderByDescending(e => e.When).ToList();
    }

    private static string Get(Dictionary<string, string> named, List<string> plain, string name, int index) =>
        named.TryGetValue(name, out var v) ? v : index < plain.Count ? plain[index] : "";

    private static CrashEvent? From(string provider, int id, DateTime when, Dictionary<string, string> named, List<string> plain)
    {
        string p = provider.ToLowerInvariant();
        switch (p, id)
        {
            case ("microsoft-windows-kernel-power", 41):
                var code = Get(named, plain, "BugcheckCode", 0);
                if (long.TryParse(code, out long bc) && bc != 0)
                    return Blue(when, bc, "Kernel-Power");
                return new(when, CrashKind.UnexpectedShutdown, "Unexpected Shutdown", "The PC stopped without shutting down properly",
                    "Usually a power cut, holding the power button, or the PC freezing. Several in a row can mean a failing power supply, overheating or a driver problem.", "Kernel-Power");
            case ("eventlog", 6008):
                return new(when, CrashKind.UnexpectedShutdown, "Unexpected Shutdown", "Windows found the last shutdown wasn't clean", "", "Event Log");
            case ("microsoft-windows-wer-systemerrorreporting" or "bugcheck", 1001):
                var param = Get(named, plain, "param1", 0);
                return Blue(when, ParseCode(param), "Windows Error Reporting", DumpOf(Get(named, plain, "param2", 1)));
            case ("microsoft-windows-kernel-power", 42):
                return new(when, CrashKind.WentToSleep, "Went to Sleep", SleepReason(Get(named, plain, "Reason", 0)), "", "Kernel-Power");
            case ("microsoft-windows-kernel-power", 107):
                return new(when, CrashKind.WokeUp, "Woke Up", "Resumed from sleep", "", "Kernel-Power");
            case ("microsoft-windows-power-troubleshooter", 1):
                var source = Get(named, plain, "WakeSourceText", 3);
                return new(when, CrashKind.WokeUp, "Woke Up", WakeSource(source, Get(named, plain, "WakeSourceType", 2)),
                    source.Length == 0 ? "" : "If it wakes by itself, turn off that device's or task's permission to wake the PC.", "Power Troubleshooter");
            case ("microsoft-windows-kernel-general", 12):
                return new(when, CrashKind.Started, "Started", "Windows started", "", "Kernel-General");
            case ("microsoft-windows-kernel-general", 13):
                return new(when, CrashKind.ShutDown, "Shut Down", "Windows shut down", "", "Kernel-General");
            case ("user32", 1074):
                var who = Path.GetFileName(Get(named, plain, "param1", 0).Split(' ')[0]);
                var reason = Get(named, plain, "param3", 2);
                var kind = Get(named, plain, "param5", 4);
                return new(when, CrashKind.ShutDown, kind.Contains("restart", StringComparison.OrdinalIgnoreCase) ? "Restarted" : "Shut Down",
                    who.Length > 0 ? $"Asked by {who}" + (reason.Length > 0 ? $": {reason}" : "") : reason, "", "User32");
            case ("application error", 1000):
                var app = Get(named, plain, "AppName", 0);
                var module = Get(named, plain, "ModuleName", 3);
                return new(when, CrashKind.ProgramCrash, "Program Crash",
                    module.Length > 0 && !module.Equals(app, StringComparison.OrdinalIgnoreCase) ? $"{app} (in {module})" : app,
                    ModuleHint(module), "Application Error");
            case ("application hang", 1002):
                return new(when, CrashKind.ProgramHang, "Stopped Responding", Get(named, plain, "AppName", 0),
                    "Windows closed it after it stopped answering.", "Application Hang");
        }
        return null;
    }

    private static CrashEvent Blue(DateTime when, long code, string source, string dump = "")
    {
        var (name, hint) = BugCheck(code);
        return new(when, CrashKind.BlueScreen, "Blue Screen", code == 0 ? "Stop code unknown" : $"{name} (0x{code:X8})",
            hint + (dump.Length > 0 ? $" Crash file: {dump}" : ""), source);
    }

    /// <summary>"0x0000009f" or "0x9f" or "159" to its number.</summary>
    public static long ParseCode(string text)
    {
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex)) return hex;
        // "0x0000009f (0x0000000000000003, ...)": the stop code is the first number
        var m = HexRx().Match(text);
        if (m.Success && long.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var first)) return first;
        return long.TryParse(text, out var n) ? n : 0;
    }

    [GeneratedRegex(@"0x([0-9a-fA-F]+)")]
    private static partial Regex HexRx();

    private static string DumpOf(string path) => path.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase) ? path : "";

    /// <summary>The common stop codes, by name, with what they usually mean. Unknown codes get a general hint.</summary>
    public static (string Name, string Hint) BugCheck(long code) => code switch
    {
        0x0A => ("IRQL_NOT_LESS_OR_EQUAL", "Usually a driver. Update or roll back the driver you changed last, then graphics, network and storage drivers."),
        0x1A => ("MEMORY_MANAGEMENT", "Often the memory (RAM). Run Integrity Check's Memory Test."),
        0x1E => ("KMODE_EXCEPTION_NOT_HANDLED", "Usually a driver. Update the drivers you changed last."),
        0x3B => ("SYSTEM_SERVICE_EXCEPTION", "Usually a driver or security program. Update graphics drivers and anything installed just before."),
        0x50 => ("PAGE_FAULT_IN_NONPAGED_AREA", "A driver or the memory. Update drivers and run Integrity Check's Memory Test."),
        0x7E => ("SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "Usually a driver. Update the drivers you changed last."),
        0x7F => ("UNEXPECTED_KERNEL_MODE_TRAP", "Often hardware: memory, overheating or overclocking."),
        0x9F => ("DRIVER_POWER_STATE_FAILURE", "A driver didn't handle sleep or waking. Update network, graphics and USB drivers."),
        0xC2 => ("BAD_POOL_CALLER", "Usually a driver. Update the drivers you changed last."),
        0xD1 => ("DRIVER_IRQL_NOT_LESS_OR_EQUAL", "A driver, very often network or Wi-Fi. Update it from the PC or adapter maker."),
        0xEF => ("CRITICAL_PROCESS_DIED", "A part of Windows stopped. Run Integrity Check's Check and Repair."),
        0xF4 => ("CRITICAL_OBJECT_TERMINATION", "A part of Windows stopped, sometimes from a failing drive. Check Drive Health."),
        0x101 => ("CLOCK_WATCHDOG_TIMEOUT", "The processor stopped answering: overheating, overclocking or a BIOS that needs updating."),
        0x109 => ("CRITICAL_STRUCTURE_CORRUPTION", "Windows' memory was changed: a bad driver or memory. Run the Memory Test."),
        0x116 => ("VIDEO_TDR_FAILURE", "The graphics card stopped answering. Update the graphics driver; check it isn't overheating."),
        0x117 => ("VIDEO_TDR_TIMEOUT_DETECTED", "The graphics card stopped answering. Update the graphics driver."),
        0x119 => ("VIDEO_SCHEDULER_INTERNAL_ERROR", "The graphics driver. Update or reinstall it."),
        0x124 => ("WHEA_UNCORRECTABLE_ERROR", "The hardware reported an error: processor, memory, overheating or power. Check temperatures and undo any overclock."),
        0x133 => ("DPC_WATCHDOG_VIOLATION", "A driver took too long, often storage (SSD firmware or SATA driver). Update the SSD firmware and storage drivers."),
        0x139 => ("KERNEL_SECURITY_CHECK_FAILURE", "A driver or damaged Windows files. Update drivers; run Integrity Check's Check and Repair."),
        0x154 => ("UNEXPECTED_STORE_EXCEPTION", "Often the drive. Check Drive Health."),
        0x7A => ("KERNEL_DATA_INPAGE_ERROR", "Windows couldn't read from the drive. Check Drive Health and the cable."),
        0x77 => ("KERNEL_STACK_INPAGE_ERROR", "Windows couldn't read from the drive. Check Drive Health."),
        0xC000021A => ("STATUS_SYSTEM_PROCESS_TERMINATED", "A core Windows part stopped. Run Integrity Check's Check and Repair."),
        _ => ("Stop Code", "Note the code and search Microsoft's stop code list; recently changed drivers are the usual cause."),
    };

    /// <summary>Kernel-Power 42's Reason in plain words (0 button or lid, 2 battery, 4 a program or the Start menu, 6 hibernating after
    /// sleeping a while, 7 left idle). Before 0.9.80.1 this read 1/4/6/7 as power button, lid, idle and sleep button, which was wrong.</summary>
    public static string SleepReason(string reason) => reason.Trim() switch
    {
        "0" => "Power button or lid",
        "2" => "Battery low",
        "4" => "Asked by a program or the Start menu",
        "6" => "Hibernated after sleeping a while",
        "7" => "Left idle (the sleep timer)",
        _ => "Went to sleep",
    };

    private static string WakeSource(string text, string type)
    {
        text = text.Trim();
        if (text.Length > 0 && !text.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) return text;
        return type switch
        {
            "0" => "Unknown",
            "1" => "Power button",
            "3" => "A device (keyboard, mouse or network)",
            "4" => "A scheduled task or wake timer",
            "5" => "Lid opened",
            _ => "Unknown",
        };
    }

    private static string ModuleHint(string module) => module.ToLowerInvariant() switch
    {
        "" => "",
        "ntdll.dll" or "kernelbase.dll" or "ucrtbase.dll" => "Crashed inside Windows' common code, usually the program's own fault. Update or reinstall it.",
        _ when module.Contains("nvwgf", StringComparison.OrdinalIgnoreCase) || module.Contains("atidxx", StringComparison.OrdinalIgnoreCase)
               || module.Contains("igd", StringComparison.OrdinalIgnoreCase) => "Crashed in the graphics driver. Update it.",
        _ => "",
    };

    /// <summary>powercfg /requests: what is keeping the PC (or screen) awake right now.</summary>
    public static List<AwakeRequest> ParseRequests(string text)
    {
        var list = new List<AwakeRequest>();
        string kind = "";
        string? who = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            var t = line.Trim();
            if (t.EndsWith(':') && t == t.ToUpperInvariant() && !t.Contains(' ')) { Flush(); kind = t.TrimEnd(':'); continue; }
            if (t.Equals("None.", StringComparison.OrdinalIgnoreCase)) continue;
            if (t.StartsWith('['))
            {
                Flush();
                int close = t.IndexOf(']');
                var path = close > 0 ? t[(close + 1)..].Trim() : t;
                who = path.Contains('\\') ? Path.GetFileName(path) : path;
                if (t.StartsWith("[DRIVER]", StringComparison.OrdinalIgnoreCase)) who = "Driver: " + path;
                if (t.StartsWith("[SERVICE]", StringComparison.OrdinalIgnoreCase)) who = "Service: " + path;
                continue;
            }
            if (who is not null && kind.Length > 0) { list.Add(new AwakeRequest(kind, who, t)); who = null; }
        }
        Flush();
        return list;

        void Flush()
        {
            if (who is not null && kind.Length > 0) list.Add(new AwakeRequest(kind, who, ""));
            who = null;
        }
    }

    /// <summary>powercfg /devicequery output: one device name a line ("NONE" when there are none).</summary>
    public static List<string> ParseDevices(string text) =>
        text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.Equals("NONE", StringComparison.OrdinalIgnoreCase)).Distinct().ToList();

    /// <summary>Devices that may wake the PC (programmable), each marked whether it can now (armed).</summary>
    public static List<WakeDevice> Devices(IEnumerable<string> programmable, IEnumerable<string> armed)
    {
        var on = armed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return programmable.Concat(on).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(n => new WakeDevice(n, on.Contains(n))).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>One line on what happened: counts and the newest crash's cause.</summary>
    /// <summary>A Check What Happened report (Ted, 2026-12-15): the summary, every event newest first, what keeps the PC awake,
    /// wake timers and the devices that may wake it.</summary>
    public static List<string> ReportLines(string summary, string lastWake, IEnumerable<CrashEvent> events, IEnumerable<AwakeRequest> awake,
                                           IEnumerable<WakeDevice> devices, IEnumerable<string> timers)
    {
        var lines = new List<string> { summary };
        if (lastWake.Length > 0) lines.Add(lastWake);
        lines.Add("");
        var list = events.ToList();
        lines.Add("Crashes and Shutdowns");
        lines.AddRange(list.Where(e => e.IsCrash).Select(Line).DefaultIfEmpty("  None."));
        lines.Add("");
        lines.Add("Sleep and Wake");
        lines.AddRange(list.Where(e => e.IsPower).Select(Line).DefaultIfEmpty("  None."));
        lines.Add("");
        lines.Add("Keeping It Awake");
        lines.AddRange(awake.Select(a => $"  {a.KindText}: {a.Who}" + (a.Why.Length > 0 ? $" ({a.Why})" : "")).DefaultIfEmpty("  Nothing listed."));
        lines.AddRange(timers.Select(t => "  " + t));
        lines.Add("");
        lines.Add("Devices That May Wake the PC");
        lines.AddRange(devices.Select(d => $"  {d.Name}: {(d.CanWake ? "may wake it" : "can't wake it")}").DefaultIfEmpty("  None."));
        return lines;

        static string Line(CrashEvent e) =>
            $"  {e.WhenText}  {e.What}" + (e.Cause.Length > 0 ? $". {e.Cause}" : "") + (e.Hint.Length > 0 ? $" {e.Hint}" : "");
    }

    public static string Summary(IReadOnlyList<CrashEvent> events, int days)
    {
        int blue = events.Count(e => e.Kind == CrashKind.BlueScreen);
        int sudden = events.Count(e => e.Kind == CrashKind.UnexpectedShutdown);
        int programs = events.Count(e => e.Kind is CrashKind.ProgramCrash or CrashKind.ProgramHang);
        int wakes = events.Count(e => e.Kind == CrashKind.WokeUp);
        var parts = new List<string>();
        if (blue > 0) parts.Add($"{blue} blue screen{(blue == 1 ? "" : "s")}");
        if (sudden > 0) parts.Add($"{sudden} unexpected shutdown{(sudden == 1 ? "" : "s")}");
        if (programs > 0) parts.Add($"{programs} program crash{(programs == 1 ? "" : "es")}");
        var crashes = parts.Count == 0 ? $"No crashes in the last {days} days." : $"In the last {days} days: {string.Join(", ", parts)}.";
        var newest = events.FirstOrDefault(e => e.Kind is CrashKind.BlueScreen or CrashKind.UnexpectedShutdown);
        var last = newest is null ? "" : $" Newest: {newest.What.ToLowerInvariant()} on {newest.WhenText}, {newest.Cause}.";
        var woke = wakes > 0 ? $" Woke from sleep {wakes} time{(wakes == 1 ? "" : "s")}." : "";
        return crashes + last + woke;
    }
}
