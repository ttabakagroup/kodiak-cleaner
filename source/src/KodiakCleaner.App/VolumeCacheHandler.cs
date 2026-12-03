using System.IO;
using System.Runtime.InteropServices;
using KodiakCleaner.Core.Tools;
using Microsoft.Win32;

namespace KodiakCleaner.App;

/// <summary>
/// Runs one Disk Cleanup item without Disk Cleanup (Ted, 0.9.23: everything silent). Each item Disk Cleanup lists is a Windows
/// "volume cache handler", a COM object registered under Explorer\VolumeCaches; Disk Cleanup itself just loads them and calls
/// Initialize, GetSpaceUsed and Purge. This does the same in Kodiak Cleaner's own process, so the cleaning is Windows' own code
/// and no window ever opens.
/// </summary>
internal static class VolumeCacheHandler
{
    private const int S_OK = 0;

    [ComImport, Guid("6E793361-73C6-11D0-8469-00AA00442901"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEmptyVolumeCacheCallBack
    {
        [PreserveSig] int ScanProgress(ulong spaceUsed, uint flags, [MarshalAs(UnmanagedType.LPWStr)] string? status);
        [PreserveSig] int PurgeProgress(ulong spaceFreed, ulong spaceToFree, uint flags, [MarshalAs(UnmanagedType.LPWStr)] string? status);
    }

    [ComImport, Guid("8FCE5227-04DA-11d1-A004-00805F8ABE06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEmptyVolumeCache
    {
        [PreserveSig] int Initialize(IntPtr regKey, [MarshalAs(UnmanagedType.LPWStr)] string volume, out IntPtr displayName, out IntPtr description, ref uint flags);
        [PreserveSig] int GetSpaceUsed(out ulong spaceUsed, IEmptyVolumeCacheCallBack callback);
        [PreserveSig] int Purge(ulong spaceToFree, IEmptyVolumeCacheCallBack callback);
        [PreserveSig] int ShowProperties(IntPtr hwnd);
        [PreserveSig] int Deactivate(out uint flags);
    }

    [ComImport, Guid("02b7e3ba-4db3-11d2-b2d9-00c04f8eec8c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEmptyVolumeCache2
    {
        // IEmptyVolumeCache's methods first, in the same order, then InitializeEx.
        [PreserveSig] int Initialize(IntPtr regKey, [MarshalAs(UnmanagedType.LPWStr)] string volume, out IntPtr displayName, out IntPtr description, ref uint flags);
        [PreserveSig] int GetSpaceUsed(out ulong spaceUsed, IEmptyVolumeCacheCallBack callback);
        [PreserveSig] int Purge(ulong spaceToFree, IEmptyVolumeCacheCallBack callback);
        [PreserveSig] int ShowProperties(IntPtr hwnd);
        [PreserveSig] int Deactivate(out uint flags);
        [PreserveSig] int InitializeEx(IntPtr regKey, [MarshalAs(UnmanagedType.LPWStr)] string volume, [MarshalAs(UnmanagedType.LPWStr)] string keyName,
            out IntPtr displayName, out IntPtr description, out IntPtr buttonText, ref uint flags);
    }

    /// <summary>Tells the handler to keep going, or to stop when the person cancelled.</summary>
    [ComVisible(true)]
    private sealed class Progress : IEmptyVolumeCacheCallBack
    {
        private const int E_ABORT = unchecked((int)0x80004004);
        private readonly CancellationToken _ct;
        private readonly IProgress<TaskProgress>? _report;
        public Progress(CancellationToken ct, IProgress<TaskProgress>? report) { _ct = ct; _report = report; }
        public int ScanProgress(ulong spaceUsed, uint flags, string? status) => _ct.IsCancellationRequested ? E_ABORT : S_OK;

        /// <summary>Windows says how much it has freed of how much (0.9.30): that's this step's progress bar.</summary>
        public int PurgeProgress(ulong spaceFreed, ulong spaceToFree, uint flags, string? status)
        {
            if (ToolProgress.Freed(spaceFreed, spaceToFree) is { } p) _report?.Report(p);
            return _ct.IsCancellationRequested ? E_ABORT : S_OK;
        }
    }

    // Flags Disk Cleanup passes in: this is a scheduled, unattended run (no questions, no settings button).
    private const uint EVCF_SETTINGSMODE = 0x20;
    private const uint EVCF_OUTOFDISKSPACE = 0x80;

    /// <summary>Bytes the handler says it can free, or null when it couldn't be asked.</summary>
    public static (long? Bytes, string Status) Run(RegistryKey handlerKey, string keyName, string volume, bool purge, CancellationToken ct,
        IProgress<TaskProgress>? progress = null)
    {
        (long?, string) result = (null, "Windows wouldn't start this item");
        // Handlers are written for Disk Cleanup's single-threaded apartment.
        var thread = new Thread(() => result = RunOnThisThread(handlerKey, keyName, volume, purge, ct, progress)) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }

    private static (long?, string) RunOnThisThread(RegistryKey handlerKey, string keyName, string volume, bool purge, CancellationToken ct,
        IProgress<TaskProgress>? progress)
    {
        if (handlerKey.GetValue(null) is not string clsidText || !Guid.TryParse(clsidText, out var clsid))
            return (null, "Windows wouldn't start this item");
        object? handler = null;
        try
        {
            var type = Type.GetTypeFromCLSID(clsid, throwOnError: false);
            if (type is null) return (null, "Windows wouldn't start this item");
            handler = Activator.CreateInstance(type);
            var callback = new Progress(ct, progress);
            var key = handlerKey.Handle.DangerousGetHandle();
            uint flags = EVCF_SETTINGSMODE | EVCF_OUTOFDISKSPACE;
            int hr;
            IntPtr name = IntPtr.Zero, description = IntPtr.Zero, button = IntPtr.Zero;
            IEmptyVolumeCache? v1 = null;
            IEmptyVolumeCache2? v2 = handler as IEmptyVolumeCache2;
            if (v2 is not null) hr = v2.InitializeEx(key, volume, keyName, out name, out description, out button, ref flags);
            else if ((v1 = handler as IEmptyVolumeCache) is not null) hr = v1.Initialize(key, volume, out name, out description, ref flags);
            else return (null, "Windows wouldn't start this item");
            foreach (var p in new[] { name, description, button }) if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p);
            // S_FALSE: the handler has nothing to clean on this drive.
            if (hr != S_OK) return (0, hr == 1 ? "Nothing to clean" : $"Windows reported a problem (0x{hr:X8})");

            ulong used = 0;
            hr = v2?.GetSpaceUsed(out used, callback) ?? v1!.GetSpaceUsed(out used, callback);
            if (ct.IsCancellationRequested) return (0, "Stopped");
            if (!purge) return ((long)used, "Ready");
            hr = v2?.Purge(used, callback) ?? v1!.Purge(used, callback);
            uint after;
            if (v2 is not null) v2.Deactivate(out after); else v1!.Deactivate(out after);
            if (ct.IsCancellationRequested) return (0, "Stopped");
            return hr == S_OK ? ((long)used, "Cleaned with Windows' own Disk Cleanup item") : (0, $"Windows reported a problem (0x{hr:X8})");
        }
        catch (Exception e) when (e is COMException or InvalidCastException or UnauthorizedAccessException or IOException)
        {
            return (null, "Windows wouldn't start this item");
        }
        finally
        {
            if (handler is not null && Marshal.IsComObject(handler)) Marshal.FinalReleaseComObject(handler);
        }
    }
}
