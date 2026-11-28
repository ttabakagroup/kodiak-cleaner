using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace KodiakCleaner.App;

/// <summary>
/// While an Archives and Discs job runs (Ted, 2026-11-28: "I don't want it to pop open windows"), Windows' AutoPlay pop-ups and
/// Explorer windows for the new partitions on the drive being written are cancelled. AutoPlay asks the window in front with the
/// "QueryCancelAutoPlay" message; answering 1 cancels it. Only while a job runs; other drives plugged in then are skipped too.
/// </summary>
public static class AutoPlayGuard
{
    private static int _jobs;
    private static uint _message;

    /// <summary>Counts a running job until the returned object is disposed.</summary>
    public static IDisposable Hold()
    {
        Interlocked.Increment(ref _jobs);
        return new Release();
    }

    public static void Attach(Window window)
    {
        _message = RegisterWindowMessage("QueryCancelAutoPlay");
        if (_message == 0 || PresentationSource.FromVisual(window) is not HwndSource source) return;
        source.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg != (int)_message || Volatile.Read(ref _jobs) == 0) return IntPtr.Zero;
            handled = true;
            return new IntPtr(1);
        });
    }

    private sealed class Release : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) Interlocked.Decrement(ref _jobs); }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string message);
}
