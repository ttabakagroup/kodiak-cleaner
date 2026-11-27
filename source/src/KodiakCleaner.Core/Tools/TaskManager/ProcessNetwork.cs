using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace KodiakCleaner.Core.Tools.TaskManager;

/// <summary>One open network connection or listening port and the process that owns it.</summary>
public sealed record NetConnection(int Pid, string Protocol, IPAddress LocalAddress, int LocalPort,
    IPAddress? RemoteAddress, int RemotePort, string State)
{
    public string Local => Endpoint(LocalAddress, LocalPort);
    public string Remote => RemoteAddress is null || IsUnspecified(RemoteAddress) ? "" : Endpoint(RemoteAddress, RemotePort);
    /// <summary>Where the other end is, in plain words.</summary>
    public string Where => RemoteAddress is null || IsUnspecified(RemoteAddress) ? "" : ProcessNetwork.Describe(RemoteAddress);

    private static bool IsUnspecified(IPAddress a) => a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any);
    private static string Endpoint(IPAddress a, int port) =>
        a.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{a}]:{port}" : $"{a}:{port}";
}

/// <summary>
/// Which processes use the network (Task Manager, Ted 2026-11-27): every TCP and UDP connection from Windows' own tables
/// (GetExtendedTcpTable/GetExtendedUdpTable), and, as administrator, bytes sent and received per TCP connection from Windows'
/// connection statistics (turned on for each connection the first time it's seen). Addresses are never looked up online.
/// </summary>
public static class ProcessNetwork
{
    public static List<NetConnection> List()
    {
        var list = new List<NetConnection>();
        try
        {
            ReadTcp4(list);
            ReadTcp6(list);
            ReadUdp(list, AF_INET);
            ReadUdp(list, AF_INET6);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        return list;
    }

    /// <summary>"This PC", "Local network" or "Internet", from the address alone.</summary>
    public static string Describe(IPAddress a)
    {
        if (IPAddress.IsLoopback(a)) return "This PC";
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (a.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = a.GetAddressBytes();
            if (b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 ||
                b[0] == 100 && b[1] is >= 64 and <= 127)
                return "Local network";
            if (b[0] >= 224) return "Local network"; // multicast and broadcast never leave the network
            return "Internet";
        }
        if (a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6Multicast || (a.GetAddressBytes()[0] & 0xFE) == 0xFC) return "Local network";
        return "Internet";
    }

    // --- Bytes per connection (administrator only) ---------------------------------------------------------------------

    /// <summary>Total TCP bytes (sent, received) so far for each process, or null without administrator rights. Calling it
    /// twice and subtracting gives the speed.</summary>
    public static Dictionary<int, (ulong Sent, ulong Received)>? TcpBytes(IEnumerable<NetConnection> connections)
    {
        var totals = new Dictionary<int, (ulong, ulong)>();
        bool denied = false;
        foreach (var c in connections)
        {
            if (c.Protocol != "TCP" || c.State != "Established" || c.RemoteAddress is null) continue;
            var bytes = c.LocalAddress.AddressFamily == AddressFamily.InterNetwork ? Stats4(c, ref denied) : Stats6(c, ref denied);
            if (denied) return null;
            if (bytes is not { } b) continue;
            totals[c.Pid] = totals.TryGetValue(c.Pid, out var t) ? (t.Item1 + b.Sent, t.Item2 + b.Received) : b;
        }
        return totals;
    }

    private static (ulong Sent, ulong Received)? Stats4(NetConnection c, ref bool denied)
    {
        var row = new MIB_TCPROW
        {
            dwState = 5, // ESTABLISHED
            dwLocalAddr = BitConverter.ToUInt32(c.LocalAddress.GetAddressBytes()),
            dwLocalPort = Port(c.LocalPort),
            dwRemoteAddr = BitConverter.ToUInt32(c.RemoteAddress!.GetAddressBytes()),
            dwRemotePort = Port(c.RemotePort),
        };
        return Stats(ref denied,
            rw => SetPerTcpConnectionEStats(ref row, TcpConnectionEstatsData, rw, 0, 1, 0),
            rod => GetPerTcpConnectionEStats(ref row, TcpConnectionEstatsData, IntPtr.Zero, 0, 0, IntPtr.Zero, 0, 0, rod, 0, RodSize));
    }

    private static (ulong Sent, ulong Received)? Stats6(NetConnection c, ref bool denied)
    {
        var row = new MIB_TCP6ROW
        {
            State = 5,
            LocalAddr = c.LocalAddress.GetAddressBytes(),
            dwLocalScopeId = (uint)c.LocalAddress.ScopeId,
            dwLocalPort = Port(c.LocalPort),
            RemoteAddr = c.RemoteAddress!.GetAddressBytes(),
            dwRemoteScopeId = (uint)c.RemoteAddress.ScopeId,
            dwRemotePort = Port(c.RemotePort),
        };
        return Stats(ref denied,
            rw => SetPerTcp6ConnectionEStats(ref row, TcpConnectionEstatsData, rw, 0, 1, 0),
            rod => GetPerTcp6ConnectionEStats(ref row, TcpConnectionEstatsData, IntPtr.Zero, 0, 0, IntPtr.Zero, 0, 0, rod, 0, RodSize));
    }

    /// <summary>TCP_ESTATS_DATA_ROD_v0 is 88 bytes: DataBytesOut at 0, DataBytesIn at 16.</summary>
    private const int RodSize = 88;
    private const int TcpConnectionEstatsData = 1;

    private static (ulong, ulong)? Stats(ref bool denied, Func<IntPtr, uint> enable, Func<IntPtr, uint> read)
    {
        var rod = Marshal.AllocHGlobal(RodSize);
        var rw = Marshal.AllocHGlobal(1);
        try
        {
            uint r = read(rod);
            // A connection whose statistics aren't turned on reads as zeros (or not at all): turn them on (administrator
            // only) and read it next time.
            if (r != 0 || Marshal.ReadInt64(rod) == 0 && Marshal.ReadInt64(rod, 16) == 0)
            {
                Marshal.WriteByte(rw, 1);
                uint e = enable(rw);
                if (e == 5) denied = true;
                return null;
            }
            return ((ulong)Marshal.ReadInt64(rod), (ulong)Marshal.ReadInt64(rod, 16));
        }
        finally
        {
            Marshal.FreeHGlobal(rod);
            Marshal.FreeHGlobal(rw);
        }
    }

    private static uint Port(int port) => (uint)(((port & 0xFF) << 8) | ((port >> 8) & 0xFF));
    private static int Port(uint netOrder) => (int)(((netOrder & 0xFF) << 8) | ((netOrder >> 8) & 0xFF));

    // --- Tables ---------------------------------------------------------------------------------------------------------

    private const int AF_INET = 2, AF_INET6 = 23, TCP_TABLE_OWNER_PID_ALL = 5, UDP_TABLE_OWNER_PID = 1;

    internal static readonly string[] TcpStates =
    {
        "", "Closed", "Listening", "Syn Sent", "Syn Received", "Established", "Fin Wait 1", "Fin Wait 2", "Close Wait",
        "Closing", "Last Ack", "Time Wait", "Delete TCB",
    };

    private static string State(uint s) => s < TcpStates.Length ? TcpStates[s] : "";

    private static IntPtr Table(Func<IntPtr, int, uint> call)
    {
        int size = 0;
        call(IntPtr.Zero, size);
        for (int attempt = 0; attempt < 4; attempt++)
        {
            size = Math.Max(size, 4096) * 2;
            var buffer = Marshal.AllocHGlobal(size);
            if (call(buffer, size) == 0) return buffer;
            Marshal.FreeHGlobal(buffer);
        }
        return IntPtr.Zero;
    }

    private static void ReadTcp4(List<NetConnection> list)
    {
        var buffer = Table((b, s) => { int n = s; return GetExtendedTcpTable(b, ref n, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0); });
        if (buffer == IntPtr.Zero) return;
        try
        {
            int count = Marshal.ReadInt32(buffer);
            for (int i = 0; i < count; i++)
            {
                var e = buffer + 4 + i * 24; // MIB_TCPROW_OWNER_PID: six DWORDs
                uint state = (uint)Marshal.ReadInt32(e);
                var local = new IPAddress((uint)Marshal.ReadInt32(e, 4));
                int lport = Port((uint)Marshal.ReadInt32(e, 8));
                var remote = new IPAddress((uint)Marshal.ReadInt32(e, 12));
                int rport = Port((uint)Marshal.ReadInt32(e, 16));
                int pid = Marshal.ReadInt32(e, 20);
                list.Add(new NetConnection(pid, "TCP", local, lport, state == 2 ? null : remote, rport, State(state)));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static void ReadTcp6(List<NetConnection> list)
    {
        var buffer = Table((b, s) => { int n = s; return GetExtendedTcpTable(b, ref n, false, AF_INET6, TCP_TABLE_OWNER_PID_ALL, 0); });
        if (buffer == IntPtr.Zero) return;
        try
        {
            int count = Marshal.ReadInt32(buffer);
            for (int i = 0; i < count; i++)
            {
                // MIB_TCP6ROW_OWNER_PID: local address (16), scope, port, remote address (16), scope, port, state, pid = 56 bytes.
                var e = buffer + 4 + i * 56;
                var local = Address6(e, Marshal.ReadInt32(e, 16));
                int lport = Port((uint)Marshal.ReadInt32(e, 20));
                var remote = Address6(e + 24, Marshal.ReadInt32(e, 40));
                int rport = Port((uint)Marshal.ReadInt32(e, 44));
                uint state = (uint)Marshal.ReadInt32(e, 48);
                int pid = Marshal.ReadInt32(e, 52);
                list.Add(new NetConnection(pid, "TCP", local, lport, state == 2 ? null : remote, rport, State(state)));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static void ReadUdp(List<NetConnection> list, int family)
    {
        var buffer = Table((b, s) => { int n = s; return GetExtendedUdpTable(b, ref n, false, family, UDP_TABLE_OWNER_PID, 0); });
        if (buffer == IntPtr.Zero) return;
        try
        {
            int count = Marshal.ReadInt32(buffer);
            for (int i = 0; i < count; i++)
            {
                if (family == AF_INET)
                {
                    var e = buffer + 4 + i * 12; // address, port, pid
                    list.Add(new NetConnection(Marshal.ReadInt32(e, 8), "UDP", new IPAddress((uint)Marshal.ReadInt32(e)),
                        Port((uint)Marshal.ReadInt32(e, 4)), null, 0, ""));
                }
                else
                {
                    var e = buffer + 4 + i * 28; // address (16), scope, port, pid
                    list.Add(new NetConnection(Marshal.ReadInt32(e, 24), "UDP", Address6(e, Marshal.ReadInt32(e, 16)),
                        Port((uint)Marshal.ReadInt32(e, 20)), null, 0, ""));
                }
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static IPAddress Address6(IntPtr at, int scope)
    {
        var bytes = new byte[16];
        Marshal.Copy(at, bytes, 0, 16);
        return new IPAddress(bytes, (uint)scope);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCPROW
    {
        public uint dwState, dwLocalAddr, dwLocalPort, dwRemoteAddr, dwRemotePort;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCP6ROW
    {
        public uint State;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] LocalAddr;
        public uint dwLocalScopeId, dwLocalPort;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] RemoteAddr;
        public uint dwRemoteScopeId, dwRemotePort;
    }

    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, uint reserved);

    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedUdpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, uint reserved);

    [DllImport("iphlpapi.dll")]
    private static extern uint SetPerTcpConnectionEStats(ref MIB_TCPROW row, int type, IntPtr rw, uint version, uint size, uint offset);

    [DllImport("iphlpapi.dll")]
    private static extern uint GetPerTcpConnectionEStats(ref MIB_TCPROW row, int type, IntPtr rw, uint rwVersion, uint rwSize,
        IntPtr ros, uint rosVersion, uint rosSize, IntPtr rod, uint rodVersion, uint rodSize);

    [DllImport("iphlpapi.dll")]
    private static extern uint SetPerTcp6ConnectionEStats(ref MIB_TCP6ROW row, int type, IntPtr rw, uint version, uint size, uint offset);

    [DllImport("iphlpapi.dll")]
    private static extern uint GetPerTcp6ConnectionEStats(ref MIB_TCP6ROW row, int type, IntPtr rw, uint rwVersion, uint rwSize,
        IntPtr ros, uint rosVersion, uint rosSize, IntPtr rod, uint rodVersion, uint rodSize);
}
