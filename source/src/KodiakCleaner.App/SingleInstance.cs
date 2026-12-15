using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>Keeps one Kodiak Cleaner window: a second launch (e.g. from the jump list) hands its arguments to the first.</summary>
public static class SingleInstance
{
    private static Mutex? _mutex;
    private static readonly string Name = $"{AppInfo.Id}-{Environment.UserName}-{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

    /// <summary>True when a Kodiak Cleaner window is already open (a new launch only hands over its arguments).</summary>
    public static bool IsRunning
    {
        get
        {
            try { return Mutex.TryOpenExisting(@"Local\" + Name, out var m) && DisposeAndTrue(m); }
            catch (UnauthorizedAccessException) { return true; } // an elevated copy owns it
        }
    }

    private static bool DisposeAndTrue(Mutex m) { m.Dispose(); return true; }

    /// <param name="waitForPrevious">After Restart as Administrator: give the closing copy a few seconds to let go first.</param>
    /// <returns>true if this is the first instance.</returns>
    public static bool Claim(bool waitForPrevious = false)
    {
        try
        {
            if (!waitForPrevious)
            {
                _mutex = new Mutex(initiallyOwned: true, @"Local\" + Name, out bool created);
                return created;
            }
            _mutex = new Mutex(initiallyOwned: false, @"Local\" + Name);
            try { return _mutex.WaitOne(TimeSpan.FromSeconds(10)); }
            catch (AbandonedMutexException) { return true; } // the previous copy exited without releasing it
        }
        catch (UnauthorizedAccessException)
        {
            // An elevated copy created it, and a normal launch can't open it: that copy is the first instance.
            return false;
        }
    }

    /// <summary>What became of arguments handed to the open copy.</summary>
    public enum HandOff
    {
        /// <summary>The open copy took them.</summary>
        Taken,
        /// <summary>The open copy runs as administrator and this start doesn't, so it declined work it was asked to do: run it here.</summary>
        Declined,
        /// <summary>The open copy couldn't be reached (it may be closing).</summary>
        Unreachable,
    }

    /// <returns>false when the open copy couldn't be reached (it may be closing).</returns>
    public static bool SendToFirst(string[] args) => Send(args) != HandOff.Unreachable;

    /// <summary>
    /// Hands <paramref name="args"/> to the open copy. A start without administrator rights asking an administrator copy to do work
    /// (Core <see cref="KodiakCleaner.Core.Util.HandOffPolicy"/>) is declined: then the rest (pages, bring back) is sent again and the
    /// work comes back as Declined for this start to run itself.
    /// </summary>
    public static HandOff Send(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", Name, PipeDirection.InOut);
            client.Connect(2000);
            var bytes = Encoding.UTF8.GetBytes(string.Join("\n", args));
            client.Write(bytes, 0, bytes.Length);
            client.WriteByte(HandOffPolicy.End);
            client.Flush();
            int answer = ReadAnswer(client);
            if (answer != HandOffPolicy.Declined) return HandOff.Taken; // Taken, or an older copy that never answers
            var (send, _) = HandOffPolicy.Split(args);
            if (send.Length > 0) SendToFirst(send);
            return HandOff.Declined;
        }
        catch (UnauthorizedAccessException)
        {
            // An older open copy listens one way only: hand over the old way.
            return SendOneWay(args) ? HandOff.Taken : HandOff.Unreachable;
        }
        catch (Exception e) when (e is IOException or TimeoutException) { return HandOff.Unreachable; }
    }

    private static int ReadAnswer(NamedPipeClientStream client)
    {
        try
        {
            var buffer = new byte[1];
            var t = client.ReadAsync(buffer, 0, 1);
            return t.Wait(TimeSpan.FromSeconds(3)) && t.Result == 1 ? buffer[0] : -1;
        }
        catch (Exception e) when (e is IOException or AggregateException or ObjectDisposedException) { return -1; }
    }

    private static bool SendOneWay(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", Name, PipeDirection.Out);
            client.Connect(2000);
            var bytes = Encoding.UTF8.GetBytes(string.Join("\n", args));
            client.Write(bytes, 0, bytes.Length);
            return true;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// The pipe later launches write to, open to this person's account only. Not PipeOptions.CurrentUserOnly: that allows only
    /// the token's owner, which for a copy running as administrator is the Administrators group, so a normal launch (a
    /// second start, the jump list, a scheduled cleaning) couldn't reach a copy started with Always Start as Administrator
    /// or Restart as Administrator, and was silently dropped.
    /// </summary>
    private static NamedPipeServerStream CreateServer()
    {
        using var me = WindowsIdentity.GetCurrent();
        var user = me.User!;
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.SetOwner(user);
        try { return NamedPipeServerStreamAcl.Create(Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security); }
        catch (UnauthorizedAccessException)
        {
            // Windows refused that owner: keep the previous behavior rather than stop listening.
            return new NamedPipeServerStream(Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        }
    }

    /// <summary>Reads until the end byte a new sender writes, or until an older sender closes the pipe.</summary>
    private static async Task<byte[]> ReadArgsAsync(Stream pipe)
    {
        using var all = new MemoryStream();
        var buffer = new byte[4096];
        while (all.Length < 1_000_000)
        {
            int n = await pipe.ReadAsync(buffer);
            if (n == 0) break;
            int end = Array.IndexOf(buffer, HandOffPolicy.End, 0, n);
            all.Write(buffer, 0, end >= 0 ? end : n);
            if (end >= 0) break;
        }
        return all.ToArray();
    }

    /// <summary>True when the program on the other end of the pipe runs as administrator (false when that can't be told: fail closed).</summary>
    private static bool SenderIsElevated(NamedPipeServerStream server)
    {
        if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out uint pid)) return false;
        var process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (process == IntPtr.Zero) return false;
        try
        {
            if (!OpenProcessToken(process, 0x0008 /* TOKEN_QUERY */, out var token)) return false;
            try { return GetTokenInformation(token, 20 /* TokenElevation */, out int elevated, sizeof(int), out _) && elevated != 0; }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint clientProcessId);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>Listens for later launches and passes their arguments to <paramref name="onArgs"/> on the UI thread.</summary>
    public static void Listen(Action<string[]> onArgs)
    {
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    await using var server = CreateServer();
                    await server.WaitForConnectionAsync();
                    var args = Encoding.UTF8.GetString(await ReadArgsAsync(server)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    bool take = HandOffPolicy.Accept(args, Elevation.IsAdministrator, Elevation.IsAdministrator && SenderIsElevated(server));
                    try { server.WriteByte(take ? HandOffPolicy.Taken : HandOffPolicy.Declined); server.Flush(); }
                    catch (IOException) { } // an older sender has already gone (it never waits for an answer)
                    if (!take)
                    {
                        ActivityLog.Write("Start", "A start without administrator rights asked this administrator copy to run " +
                            string.Join(", ", args.Where(HandOffPolicy.IsWork)) + "; it runs that itself, with its own rights");
                        continue;
                    }
                    _ = dispatcher.BeginInvoke(() => onArgs(args));
                }
                catch (IOException) { await Task.Delay(500); }
            }
        });
    }
}
