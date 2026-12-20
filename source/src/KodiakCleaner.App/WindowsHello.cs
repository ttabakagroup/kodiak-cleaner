using System.Runtime.InteropServices;
using KodiakCleaner.Core.Guards;

namespace KodiakCleaner.App;

/// <summary>
/// Windows Hello for Kodiak Lock (face, fingerprint or the Windows Hello PIN), through Windows' UserConsentVerifier. Called straight
/// through its COM interfaces, so the app needs no Windows SDK projection (which would add megabytes). Any failure means "not
/// available" and the PIN box is used instead.
/// </summary>
public static class WindowsHello
{
    private const string ClassName = "Windows.Security.Credentials.UI.UserConsentVerifier";
    private static readonly Guid StaticsIid = new("af4f3f91-564c-4ddc-b8b8-973447627c0f");
    private static readonly Guid InteropIid = new("39e050c3-4e74-441a-8dc0-b81104df949c");
    private static readonly Guid AsyncInfoIid = new("00000036-0000-0000-c000-000000000046");
    private static readonly Guid ResultOpIid = WinRtIid.AsyncOperationOfEnum("Windows.Security.Credentials.UI.UserConsentVerificationResult");
    private static readonly Guid AvailabilityOpIid = WinRtIid.AsyncOperationOfEnum("Windows.Security.Credentials.UI.UserConsentVerifierAvailability");

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);

    [DllImport("combase.dll", PreserveSig = true, CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string source, int length, out IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    private static bool? _available;

    /// <summary>True when Windows Hello is set up for this account (asked once, then remembered for this run).</summary>
    public static async Task<bool> IsAvailableAsync()
    {
        if (_available is { } known) return known;
        try
        {
            var op = Call(StaticsIid, CheckAvailability);
            var value = await WaitAsync(op, AvailabilityOpIid);
            _available = value == 0; // Available
        }
        catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or TimeoutException)
        {
            _available = false;
        }
        return _available.Value;
    }

    /// <summary>Shows Windows Hello over <paramref name="window"/>. True only when Windows says it was verified.</summary>
    public static async Task<bool> VerifyAsync(IntPtr window, string message)
    {
        try
        {
            var text = IntPtr.Zero;
            Check(WindowsCreateString(message, message.Length, out text));
            IntPtr op;
            try { op = Call(InteropIid, (IntPtr factory, out IntPtr result) => RequestForWindow(factory, window, text, out result)); }
            finally { WindowsDeleteString(text); }
            return await WaitAsync(op, ResultOpIid) == 0; // Verified
        }
        catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or TimeoutException)
        {
            return false;
        }
    }

    private delegate int FactoryCall(IntPtr factory, out IntPtr result);

    private static IntPtr Call(Guid iid, FactoryCall call)
    {
        var name = IntPtr.Zero;
        Check(WindowsCreateString(ClassName, ClassName.Length, out name));
        try
        {
            Check(RoGetActivationFactory(name, ref iid, out var factory));
            try
            {
                Check(call(factory, out var result));
                return result;
            }
            finally { Marshal.Release(factory); }
        }
        finally { WindowsDeleteString(name); }
    }

    // IUserConsentVerifierStatics: IInspectable (6 slots), then CheckAvailabilityAsync (6), RequestVerificationAsync (7).
    private static unsafe int CheckAvailability(IntPtr statics, out IntPtr op)
    {
        var vtable = *(IntPtr**)statics;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)vtable[6];
        IntPtr result;
        var hr = fn(statics, &result);
        op = result;
        return hr;
    }

    // IUserConsentVerifierInterop: IInspectable (6 slots), then RequestVerificationForWindowAsync(HWND, HSTRING, REFIID, void**) (6).
    private static unsafe int RequestForWindow(IntPtr interop, IntPtr window, IntPtr message, out IntPtr op)
    {
        var vtable = *(IntPtr**)interop;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, Guid*, IntPtr*, int>)vtable[6];
        var iid = ResultOpIid;
        IntPtr result;
        var hr = fn(interop, window, message, &iid, &result);
        op = result;
        return hr;
    }

    /// <summary>
    /// Waits for an IAsyncOperation of an enum by asking its IAsyncInfo for the status (Started 0, Completed 1, Canceled 2, Error 3),
    /// then reads GetResults (slot 8). Windows Hello's own window is open meanwhile, so a light poll is enough.
    /// </summary>
    private static async Task<int> WaitAsync(IntPtr op, Guid opIid)
    {
        try
        {
            var infoIid = AsyncInfoIid;
            Check(Marshal.QueryInterface(op, ref infoIid, out var info));
            try
            {
                var started = DateTime.UtcNow;
                while (true)
                {
                    var status = Status(info);
                    if (status == 1) break;
                    if (status >= 2) throw new InvalidOperationException("Windows Hello didn't finish.");
                    if (DateTime.UtcNow - started > TimeSpan.FromMinutes(5)) throw new TimeoutException();
                    await Task.Delay(100);
                }
            }
            finally { Marshal.Release(info); }
            Check(Marshal.QueryInterface(op, ref opIid, out var typed));
            try { return Results(typed); }
            finally { Marshal.Release(typed); }
        }
        finally { Marshal.Release(op); }
    }

    private static unsafe int Status(IntPtr info)
    {
        var vtable = *(IntPtr**)info;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, int*, int>)vtable[7]; // get_Status
        int status;
        Check(fn(info, &status));
        return status;
    }

    private static unsafe int Results(IntPtr op)
    {
        var vtable = *(IntPtr**)op;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, int*, int>)vtable[8]; // GetResults
        int value;
        Check(fn(op, &value));
        return value;
    }

    private static void Check(int hr)
    {
        if (hr < 0) throw new COMException("Windows Hello isn't available.", hr);
    }
}
