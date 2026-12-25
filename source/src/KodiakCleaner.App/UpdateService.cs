using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

public sealed record UpdateCheckResult(bool Available, UpdateInfo? Info, string Message)
{
    /// <summary>
    /// The notice's icon (Ted, 2026-12-10): You have the latest version is good news (green checkmark), a new version or nothing
    /// published yet is a note, and only a check that failed gets the warning sign.
    /// </summary>
    public KodiakCleaner.Core.Util.NoticeKind Kind { get; init; } = Available
        ? KodiakCleaner.Core.Util.NoticeKind.Info
        : Info is not null ? KodiakCleaner.Core.Util.NoticeKind.Good : KodiakCleaner.Core.Util.NoticeKind.Warning;
}

/// <summary>
/// Checks Kodiak Cleaner's website for a newer version and installs it (since 0.8.40; earlier versions asked GitHub, which
/// stopped answering once the repository went private). Only runs when the user clicks "Check now" or turns on automatic
/// updates; nothing else ever contacts the network.
/// </summary>
public static class UpdateService
{
    // No redirects: the update file and the installer are only accepted from the website itself, never from wherever
    // a redirect leads (a sign-in page, another host).
    private static readonly HttpClient Http = CreateClient();
    /// <summary>Given to the copy that reopens after an update, so it comes to the front (Windows keeps a program started in the background behind other windows).</summary>
    public const string UpdatedArg = KodiakCleaner.Core.Util.LaunchCounter.UpdatedArg;
    private static string? _pendingMsi;
    private static string? _pendingSha;
    /// <summary>The pending download is a Portable ZIP that replaces this portable copy's files on exit (Ted, 2026-11-28).</summary>
    private static bool _pendingIsPortable;

    private static bool IsPortable => Integration.Kind == InstallKind.Portable;
    private static string PortableFolder => Path.GetDirectoryName(Integration.ExePath)!;

    /// <summary>
    /// Whether this copy can download and install <paramref name="info"/> itself: the MSI copy always; a portable copy when the
    /// website's update file names a Portable ZIP and its folder can be written (not on a read-only drive). Otherwise the
    /// person downloads the new version from the website.
    /// </summary>
    public static bool CanInstall(UpdateInfo info) =>
        UpdatePerk.InstallsInApp(Integration.Kind, Supporter.IsSupporter) &&
        (!IsPortable || (info.PortableUrl is not null && info.PortableSha256 is not null && PortableUpdate.CanWrite(PortableFolder)));

    public static string? PendingVersion { get; private set; }

    /// <summary>
    /// The only thing between this copy and installing updates itself is a Supporter code (Ted, 2026-12-25: updates inside the app
    /// are a Supporter perk). Free copies still check and say a new version is out, and send the person to the website.
    /// </summary>
    public static bool NeedsSupporter => UpdatePerk.NeedsSupporter(Integration.Kind, Supporter.IsSupporter);

    /// <summary>Ted's update key (keys/update-public.pem), or null in a build made before it existed.</summary>
    private static readonly string? UpdatePublicKey = AppInfo.ReadResource("update-public.pem");

    /// <summary>Kodiak Cleaner opens again once its update is installed; not after Scheduled Update Check's, which ran with no window.</summary>
    public static bool ReopenAfterInstall { get; set; } = true;

    /// <summary>
    /// How the new version opens after an update (Ted, 2026-12-14: "only show the GUI when needed or asked"): the open switch it gets
    /// (--tray, --minimized or --window). Restart to Update and Install Now from the window ask for --window; the tray menu and
    /// <see cref="QuietUpdateWatch"/> reopen it the way it was; an install on close reopens it in the tray (null).
    /// </summary>
    public static string? ReopenSwitch { get; set; }

    private static string ReopenArgs => $"{UpdatedArg} {ReopenSwitch ?? "--tray"}";

    private static HttpClient CreateClient()
    {
        var c = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"KodiakCleaner/{AppInfo.Version.ToString(3)}");
        return c;
    }

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
    {
        const string unreachable = "Could not reach the Kodiak Cleaner website to check for updates.";
        try
        {
            using var resp = await Http.GetAsync(UpdateManifest.Url(AppInfo.Channel), ct);
            // Only a check that reached the website counts as "Last checked".
            if (resp.StatusCode == HttpStatusCode.NotFound)
            {
                MarkChecked();
                return new(false, null, $"No {AppInfo.Channel} updates have been published yet.") { Kind = KodiakCleaner.Core.Util.NoticeKind.Info };
            }
            if (!resp.IsSuccessStatusCode || resp.Content.Headers.ContentType?.MediaType != "application/json")
                return new(false, null, $"{unreachable} The website didn't answer with update information. Please try again later.");
            var info = UpdateManifest.Parse(await resp.Content.ReadAsStringAsync(ct), AppInfo.Channel);
            MarkChecked();
            if (info is null) return new(false, null, "The website's update information couldn't be used, so nothing was downloaded.");
            // A build that carries the update key only trusts an update file that key signed (audit, 2026-12-05), so a
            // taken-over website can't send an installer of its own.
            if (UpdatePublicKey is { } key && !UpdateSignature.Verify(key, UpdateSignature.Payload(AppInfo.Channel.ToString(), info), info.Signature))
            {
                ActivityLog.Write("Updates", "The update file's signature didn't check out, so it was ignored.");
                return new(false, null, "The website's update information isn't signed by Kodiak Cleaner, so nothing was downloaded. Please try again later.");
            }
            var newName = ReleaseChannels.VersionName(info.Version, AppInfo.Channel, AppInfo.TargetStable);
            return UpdateManifest.IsNewer(info, AppInfo.Version)
                ? new(true, info, $"{AppInfo.Name} {newName} is available. You have {AppInfo.VersionName}.")
                : new(false, info, $"You have the latest version ({AppInfo.VersionName}).");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return new(false, null, $"{unreachable} {e.Message}");
        }
    }

    /// <summary>
    /// What <paramref name="info"/> brings: every version after the installed one up to the offered one, newest first, from the
    /// website's changelog file (Ted, 2026-12-03: skipping versions still shows each one's changes). Null when the file can't be
    /// read; the update itself still works without it.
    /// </summary>
    public static async Task<IReadOnlyList<ChangelogRelease>?> ChangesAsync(UpdateInfo info, CancellationToken ct = default)
    {
        try
        {
            using var resp = await Http.GetAsync(UpdateChanges.Url, ct);
            if (!resp.IsSuccessStatusCode || resp.Content.Headers.ContentType?.MediaType != "application/json") return null;
            var releases = UpdateChanges.Parse(await resp.Content.ReadAsStringAsync(ct));
            var between = UpdateChanges.Between(releases, AppInfo.Version, info.Version);
            return between.Count > 0 ? between : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            ActivityLog.Write("Updates", "Couldn't read the website's changelog: " + e.Message);
            return null;
        }
    }

    private static void MarkChecked()
    {
        Settings.Current.LastUpdateCheckUtc = DateTime.UtcNow;
        Settings.Current.Save();
    }

    /// <summary>
    /// Downloads the installer (or, for a portable copy, the Portable ZIP) and checks it against the SHA-256 in the website's
    /// update file. It is then installed when Kodiak Cleaner closes (or right away via <see cref="InstallPendingNow"/>).
    /// </summary>
    public static async Task<string> DownloadAsync(UpdateInfo info, CancellationToken ct = default, IProgress<double>? progress = null,
        IProgress<(long Done, long Total)>? bytes = null, Action? verifying = null)
    {
        if (!CanInstall(info))
            throw new InvalidOperationException(NeedsSupporter
                ? $"Updates that install inside {AppInfo.ShortName} come with a Supporter code. Download the new version from the website."
                : IsPortable
                ? "This portable copy can't update itself here (its folder can't be changed, or the website doesn't offer the portable download yet). Download the new ZIP from the website."
                : "This copy of Kodiak Cleaner can't install updates from the website.");

        bool portable = IsPortable;
        var url = portable ? info.PortableUrl! : info.MsiUrl;
        var sha = portable ? info.PortableSha256! : info.Sha256;
        var what = portable ? "portable download" : "installer";
        var dir = Path.Combine(Path.GetTempPath(), AppInfo.Id + "-Update");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"{AppInfo.Id}-{info.Version.ToString(3)}{(portable ? "-Portable.zip" : ".msi")}");
        using (var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"The website didn't send the {what} ({(int)resp.StatusCode}). Please try again later.");
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
            // Reports how far it has got (0 to 1) when the size is known: the Check for Updates button draws it round its edge.
            long total = resp.Content.Headers.ContentLength ?? 0, done = 0;
            var buffer = new byte[81920];
            int read;
            double last = -1;
            while ((read = await src.ReadAsync(buffer, ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                done += read;
                // The update banner's words and bar (Ted, 2026-12-10): how much has come so far, about every 1% (or 512 KB
                // when the size isn't known).
                if (total <= 0)
                {
                    if (done - (long)last >= 512 * 1024) { last = done; bytes?.Report((done, 0)); }
                    continue;
                }
                double part = Math.Min(1, (double)done / total);
                if (part - last >= 0.01 || part >= 1) { last = part; progress?.Report(part); bytes?.Report((done, total)); }
            }
        }
        verifying?.Invoke();

        if (!HashMatches(file, sha))
        {
            File.Delete(file);
            throw new InvalidOperationException($"The downloaded {what} did not match its published checksum and was deleted.");
        }
        KodiakCleaner.Core.Util.ActivityLog.Write("Updates", $"Downloaded and verified Kodiak Cleaner {info.Version.ToString(3)}{(portable ? " (portable)" : "")}");
        _pendingMsi = file;
        _pendingSha = sha;
        _pendingIsPortable = portable;
        PendingVersion = info.Version.ToString(3);
        return file;
    }

    /// <summary>
    /// Called when Kodiak Cleaner exits: starts a downloaded, verified update and returns without waiting, so this process can exit
    /// and Windows Installer can replace its files. Fully silent (Ted, 2026-12-14): no Windows Installer window (/qn) either way.
    /// Run as administrator, a hidden cmd.exe runs msiexec (it inherits the rights, so nothing asks) and reopens Kodiak Cleaner after
    /// exit code 0 or 3010. As a standard user msiexec /qn can't ask for permission itself, so a hidden PowerShell asks once (Windows'
    /// own prompt, the only thing shown), runs it and reopens Kodiak Cleaner as the user, the old copy if the prompt was declined.
    /// It reopens the way <see cref="ReopenSwitch"/> says (in the tray unless asked), so Kodiak Cleaner always starts up again.
    /// </summary>
    public static void InstallPendingOnExit()
    {
        if (_pendingMsi is null || _pendingSha is null || !File.Exists(_pendingMsi)) return;
        var msi = _pendingMsi;
        _pendingMsi = null;
        if (_pendingIsPortable) { NoteReopen(); ApplyPortable(msi, _pendingSha); return; }
        // Copy to a fresh, unpredictable name and verify that copy, so nothing can swap the file after the check.
        var run = Path.Combine(Path.GetDirectoryName(msi)!, Path.GetRandomFileName() + ".msi");
        try
        {
            File.Copy(msi, run, overwrite: false);
            if (!HashMatches(run, _pendingSha)) { File.Delete(run); return; }
            KodiakCleaner.Core.Util.ActivityLog.Write("Updates", $"Installing the update {Path.GetFileName(msi)} silently" +
                (Elevation.IsAdministrator ? " (as administrator, no prompt)" : " (Windows asks for permission once)"));
            NoteReopen();
            var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "KodiakCleaner.exe");
            var reopen = ReopenAfterInstall ? exe : null;
            var later = $"{RecycleBinMenuCheck.Arg} {RecycleBinMenuCheck.AfterUpdateArg}";
            ProcessStartInfo start;
            if (Elevation.IsAdministrator)
                start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    UpdateCommand.InstallThenReopen(run, reopen, ReopenArgs, $"\"{exe}\" {later}", quiet: true));
            else
                start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                    UpdateCommand.PowerShellArgs(UpdateCommand.ElevatedInstallScript(run, reopen, ReopenArgs, ReopenSwitch ?? "--tray", exe, later)));
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            Process.Start(start);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
    }

    /// <summary>When the new copy will open hidden, it says in a tray notice that it updated (only if it really is that version).</summary>
    private static void NoteReopen()
    {
        if (!ReopenAfterInstall || ReopenSwitch == "--window" || PendingVersion is null) return;
        var s = Settings.Current;
        s.QuietUpdateTo = PendingVersion;
        try { s.Save(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    /// <summary>
    /// The portable copy's update, as Kodiak Cleaner closes (Ted, 2026-11-28): the verified ZIP's files replace this copy's own
    /// files in its folder (<see cref="PortableUpdate.Apply"/>: renamed aside, never half done, KodiakCleaner.ini, Backups, Logs
    /// and Reports untouched), then the new KodiakCleaner.exe opens with --updated. It waits for this copy to let go of the
    /// single-instance lock, and deletes the replaced files once this one has exited (<see cref="CleanUpAfterPortableUpdate"/>).
    /// Any failure leaves the old copy in place and is logged; the next check downloads the update again.
    /// </summary>
    private static void ApplyPortable(string zip, string sha)
    {
        var run = Path.Combine(Path.GetDirectoryName(zip)!, Path.GetRandomFileName() + ".zip");
        try
        {
            File.Copy(zip, run, overwrite: false);
            if (!HashMatches(run, sha)) return;
            var folder = PortableFolder;
            var written = PortableUpdate.Apply(run, folder);
            ActivityLog.Write("Updates", $"Updated the portable copy to {PendingVersion} ({written.Count} files replaced in {folder})");
            var exe = Path.Combine(folder, PortableUpdate.ExeName);
            if (ReopenAfterInstall) Process.Start(new ProcessStartInfo(exe, ReopenArgs) { UseShellExecute = false, WorkingDirectory = folder });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            ActivityLog.Error("Updates", e);
        }
        finally
        {
            try { File.Delete(run); File.Delete(zip); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// At start, for a portable copy: deletes the files an update replaced. The copy that installed it may still be closing,
    /// so a few tries are made in the background; anything still locked is left for the next start.
    /// </summary>
    /// <summary>
    /// Deletes installers and portable downloads earlier updates left in the update folder (this channel's and an earlier
    /// channel's), in the background at every start (Ted, 2026-12-05). Logged when it frees anything.
    /// </summary>
    public static void CleanUpOldDownloads()
    {
        var folders = new[] { AppInfo.Id }.Concat(AppInfo.OtherChannels.Select(AppInfo.IdFor))
            .Select(id => Path.Combine(Path.GetTempPath(), id + "-Update")).ToList();
        _ = Task.Run(() =>
        {
            int files = 0;
            long bytes = 0;
            foreach (var folder in folders)
            {
                try
                {
                    var (f, b) = UpdateDownloads.CleanUp(folder, DateTime.UtcNow);
                    files += f;
                    bytes += b;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            if (files > 0)
                ActivityLog.Write("Updates", $"Deleted {files} installer{(files == 1 ? "" : "s")} left by earlier updates ({KodiakCleaner.Core.Util.ByteSize.Format(bytes)})");
        });
    }

    /// <summary>
    /// Deletes the built-in Windows parts earlier versions unpacked to %TEMP%\.net\KodiakCleaner (about 10 MB per version that has
    /// run; .NET never removes them). Keeps the running copy's own folder (Core <see cref="UnpackedCopies"/>).
    /// </summary>
    public static void CleanUpOldUnpackedCopies()
    {
        _ = Task.Run(() =>
        {
            try
            {
                var baseDir = Environment.GetEnvironmentVariable("DOTNET_BUNDLE_EXTRACT_BASE_DIR");
                if (string.IsNullOrWhiteSpace(baseDir)) baseDir = Path.Combine(Path.GetTempPath(), ".net");
                var appFolder = Path.Combine(baseDir, Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? AppInfo.Id));
                var current = UnpackedCopies.CurrentFolder(appFolder, AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string);
                var (folders, bytes) = UnpackedCopies.CleanUp(appFolder, current, DateTime.UtcNow);
                if (folders > 0)
                    ActivityLog.Write("Updates", $"Deleted {folders} unpacked cop{(folders == 1 ? "y" : "ies")} of earlier versions ({KodiakCleaner.Core.Util.ByteSize.Format(bytes)})");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        });
    }

    public static void CleanUpAfterPortableUpdate()
    {
        if (!IsPortable) return;
        var folder = PortableFolder;
        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 10; i++)
            {
                try { if (PortableUpdate.CleanUp(folder) == 0) return; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        });
    }

    /// <param name="reopenAs">How the new version opens: --window when asked from the window (the default), or the way it was.</param>
    public static void InstallPendingNow(string reopenAs = "--window")
    {
        ReopenSwitch = reopenAs;
        System.Windows.Application.Current.Shutdown();
    }

    private static bool _autoChecking;

    /// <summary>
    /// Automatic updates: a background check at start (<paramref name="atStartup"/>) and, while Kodiak Cleaner is open, whenever
    /// Settings > Updates' interval says one is due (Ted, 0.8.44). Nothing more is checked once an update is waiting to install.
    /// A found update is only announced unless Download and Install Updates Automatically is also on (Ted, 0.8.51).
    /// </summary>
    public static async Task AutoCheckAsync(bool atStartup)
    {
        var s = Settings.Current;
        if (!s.AutoUpdate || !InstallKinds.ChecksForUpdates(Integration.Kind) || PendingVersion is not null || _autoChecking) return;
        if (!UpdateSchedule.IsDue(s.UpdateInterval, s.LastUpdateCheckUtc, DateTime.UtcNow, atStartup)) return;
        _autoChecking = true;
        try { await AutoCheckNowAsync(); }
        finally { _autoChecking = false; }
    }

    /// <summary>
    /// What the automatic check found goes in the update banner at the top of the window (Ted, 2026-12-10): with Download Update,
    /// or downloading there with its progress and then Restart to Update when Download and Install Updates Automatically is on.
    /// </summary>
    private static async Task AutoCheckNowAsync()
    {
        var result = await CheckAsync();
        if (!result.Available || result.Info is null) return;
        if (!Settings.Current.AutoInstall || !CanInstall(result.Info))
        {
            UpdateFlow.Current.Found(result.Info, result.Message, asked: false);
            return;
        }
        await UpdateFlow.Current.DownloadAsync(result.Info, asked: false);
    }

    private static bool HashMatches(string file, string expectedHex)
    {
        using var fs = File.OpenRead(file);
        return HashMatches(fs, expectedHex);
    }

    private static bool HashMatches(Stream stream, string expectedHex)
    {
        stream.Position = 0;
        var actual = Convert.ToHexString(SHA256.HashData(stream));
        return string.Equals(actual, expectedHex, StringComparison.OrdinalIgnoreCase);
    }
}
