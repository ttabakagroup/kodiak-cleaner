// WMI and the registry are read in the App on Windows; this file is pure rules and text.
#pragma warning disable CA1416
using Microsoft.Win32;
using KodiakCleaner.Core.RegistryTools;

namespace KodiakCleaner.Core.Tools;

public enum ServiceStart { Automatic, AutomaticDelayed, Manual, Disabled, Unknown }

/// <summary>One Windows service as Win32_Service describes it.</summary>
public sealed record ServiceInfo(string Name, string DisplayName, string Description, ServiceStart Start, string State, string Path, bool IsWindows)
{
    public string StartText => WindowsServices.StartText(Start);
    public bool IsRunning => State.Equals("Running", StringComparison.OrdinalIgnoreCase);
    /// <summary>Services Windows can't do without: never stopped or changed here.</summary>
    public bool IsProtected => WindowsServices.NeverChange.Contains(Name);
}

/// <summary>
/// Services (clarity review feature, 0.9.43): rules for the Services tool. Changes go through Windows' own sc.exe; the old Start
/// and DelayedAutostart values are saved to a .reg file first (<see cref="Backup"/>). Windows' own services are hidden unless asked.
/// </summary>
public static class WindowsServices
{
    /// <summary>Services Windows needs to start, sign in, stay secure or update; changing them can leave a PC that won't start.</summary>
    public static readonly HashSet<string> NeverChange = new(StringComparer.OrdinalIgnoreCase)
    {
        "AudioEndpointBuilder", "Audiosrv", "BFE", "BrokerInfrastructure", "CoreMessagingRegistrar", "CryptSvc", "DcomLaunch", "Dhcp",
        "Dnscache", "EventLog", "gpsvc", "LSM", "mpssvc", "NlaSvc", "nsi", "Power", "ProfSvc", "RpcEptMapper", "RpcSs", "SamSs",
        "Schedule", "SecurityHealthService", "SENS", "SgrmBroker", "StateRepository", "SystemEventsBroker", "Themes", "TrustedInstaller",
        "UserManager", "WinDefend", "WinHttpAutoProxySvc", "Winmgmt", "wscsvc", "wuauserv", "WdNisSvc", "BITS", "msiserver", "KeyIso",
        "VaultSvc", "AppXSvc", "ClipSVC", "camsvc", "TimeBrokerSvc", "tiledatamodelsvc", "Wcmsvc", "WlanSvc", "PlugPlay", "LanmanWorkstation",
    };

    public static string StartText(ServiceStart s) => s switch
    {
        ServiceStart.Automatic => "Automatic",
        ServiceStart.AutomaticDelayed => "Automatic (Delayed)",
        ServiceStart.Manual => "Manual",
        ServiceStart.Disabled => "Disabled",
        _ => "Unknown",
    };

    /// <summary>Win32_Service StartMode ("Auto", "Manual", "Disabled", "Boot", "System") plus DelayedAutoStart.</summary>
    public static ServiceStart ParseStart(string? mode, bool delayed) => mode?.Trim().ToLowerInvariant() switch
    {
        "auto" or "automatic" => delayed ? ServiceStart.AutomaticDelayed : ServiceStart.Automatic,
        "manual" => ServiceStart.Manual,
        "disabled" => ServiceStart.Disabled,
        _ => ServiceStart.Unknown,
    };

    /// <summary>sc.exe's arguments to set the start type; null for a type that can't be set.</summary>
    public static string[]? ScArgs(string name, ServiceStart start) => start switch
    {
        ServiceStart.Automatic => ["config", name, "start=", "auto"],
        ServiceStart.AutomaticDelayed => ["config", name, "start=", "delayed-auto"],
        ServiceStart.Manual => ["config", name, "start=", "demand"],
        ServiceStart.Disabled => ["config", name, "start=", "disabled"],
        _ => null,
    };

    /// <summary>The state in <c>sc query</c>'s output ("STATE : 4  RUNNING" -> "RUNNING"), or "" when there is none.</summary>
    public static string StateFromQuery(string? output)
    {
        foreach (var raw in (output ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("STATE", StringComparison.OrdinalIgnoreCase)) continue;
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var words = line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return words.Length >= 2 ? words[1].ToUpperInvariant() : "";
        }
        return "";
    }

    /// <summary>sc.exe codes that mean the service is already where it was asked to be: 1056 already running, 1062 not started.</summary>
    public static bool IsDone(int code, string verb) => code == 0 || (verb == "start" && code == 1056) || (verb == "stop" && code == 1062);

    /// <summary>What a start type means, for the Service Options pop-up.</summary>
    public static string StartHelp(ServiceStart s) => s switch
    {
        ServiceStart.Automatic => "Starts with Windows.",
        ServiceStart.AutomaticDelayed => "Starts a minute or two after Windows, so signing in is quicker.",
        ServiceStart.Manual => "Starts only when Windows or a program asks for it.",
        ServiceStart.Disabled => "Never starts, even when asked. Programs that need it stop working.",
        _ => "",
    };

    /// <summary>The program a service runs (ImagePath with its quotes and arguments removed).</summary>
    public static string ProgramOf(string? pathName) => RightClickMenu.ProgramOf(pathName);

    /// <summary>Windows' own: runs from the Windows folder (svchost.exe, lsass.exe...).</summary>
    public static bool IsWindowsPath(string? pathName, string windowsDir) => RightClickMenu.IsWindowsFile(ProgramOf(pathName), windowsDir);

    public static string KeyFor(string name) => $@"SYSTEM\CurrentControlSet\Services\{name}";

    /// <summary>A .reg file that puts Start and DelayedAutostart back (DelayedAutostart deleted when it wasn't there).</summary>
    public static string Backup(IEnumerable<(string Name, int? Start, int? Delayed)> services)
    {
        var w = new RegFileWriter();
        foreach (var (name, start, delayed) in services)
        {
            w.BeginKey($@"HKEY_LOCAL_MACHINE\{KeyFor(name)}");
            if (start is int s) w.WriteValue("Start", RegistryValueKind.DWord, s);
            if (delayed is int d) w.WriteValue("DelayedAutostart", RegistryValueKind.DWord, d);
            else w.WriteDelete("DelayedAutostart");
        }
        return w.ToString();
    }

    /// <summary>Why a change is refused, or null when it may go ahead.</summary>
    public static string? Refusal(ServiceInfo s, ServiceStart to) =>
        s.IsProtected ? $"{s.DisplayName} is one Windows needs to start or stay secure, so Kodiak Cleaner leaves it alone."
        : to == ServiceStart.Unknown ? "Pick a start type first."
        : s.Start == ServiceStart.Unknown ? $"{s.DisplayName} is a driver Windows starts itself, so its start type can't be changed here."
        : null;
}
