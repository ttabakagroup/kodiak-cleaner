using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// Where Drive Health keeps each drive's permanent log (Ted, 2026-12-06): C:\ProgramData\Kodiak Cleaner\Drive Health for an
/// installed or Store copy (the same for every account, and it outlives a reset of Documents), beside the exe for a portable
/// copy. On Windows the folder's permissions let every account read it and add new lines and files, but nobody, administrators
/// included, can delete, rename or overwrite anything in it without first changing its permissions (taking ownership, as an
/// administrator). Combined with the hash chain in each History.jsonl, a removed or edited check can't go unnoticed.
/// </summary>
public static class DriveHealthLog
{
    public static string DefaultRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Kodiak Cleaner", "Drive Health");

    /// <summary>Makes the folder (and the protected root above it, where it's new) and locks it down on Windows.</summary>
    public static void EnsureFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            // A log made by 0.9.42 or 0.9.43 had no Owner Rights entry, so whoever made it could change its permissions and
            // delete it; it's locked down again the next time a check is added (Ted, 2026-12-06).
            if (OperatingSystem.IsWindows() && !IsProtected(folder)) Protect(folder);
            return;
        }
        Directory.CreateDirectory(folder);
        if (OperatingSystem.IsWindows()) Protect(folder);
    }

    /// <summary>Owner Rights (S-1-3-4): replaces the rights Windows otherwise gives a file's owner (changing its permissions).</summary>
    [SupportedOSPlatform("windows")]
    public static SecurityIdentifier OwnerRights => new("S-1-3-4");

    /// <summary>True when the folder carries the current protection (its Owner Rights entry).</summary>
    [SupportedOSPlatform("windows")]
    public static bool IsProtected(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier))
                .OfType<FileSystemAccessRule>().Any(r => OwnerRights.Equals(r.IdentityReference));
        }
        catch (Exception e) when (e is UnauthorizedAccessException or InvalidOperationException or IOException) { return true; }
    }

    /// <summary>Appends text without asking for the right to overwrite (the only write right the log grants).</summary>
    public static void AppendText(string path, string text)
    {
        var bytes = new UTF8Encoding(false).GetBytes(text);
        if (OperatingSystem.IsWindows())
        {
            using var fs = new FileInfo(path).Create(FileMode.Append, FileSystemRights.AppendData | FileSystemRights.Synchronize,
                FileShare.Read, 4096, FileOptions.WriteThrough, null);
            fs.Write(bytes);
            return;
        }
        using var f = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        f.Write(bytes);
    }

    /// <summary>Writes a new file that doesn't exist yet (a report copy); an existing file is never replaced.</summary>
    public static void WriteNew(string path, string text)
    {
        if (File.Exists(path)) return;
        AppendText(path, text);
    }

    /// <summary>
    /// The log folder's permissions: inherited ones removed; SYSTEM full control (Windows itself); Administrators and Users read
    /// the folders and add files and subfolders; files can be read and appended to. No one is given Delete, Delete Subfolders
    /// and Files, Write Data (overwrite) or Take Ownership. Owner Rights is read-only, so the person who made a file (its owner)
    /// can't change its permissions, which Windows otherwise always allows. Only Administrators may change permissions, so
    /// removing a log takes an elevated administrator changing them first, as the uninstall does.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static void Protect(string folder)
    {
        try
        {
            var sec = new DirectorySecurity();
            sec.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
            const InheritanceFlags both = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            sec.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, both, PropagationFlags.None, AccessControlType.Allow));
            var folderRights = FileSystemRights.ReadAndExecute | FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories | FileSystemRights.Synchronize;
            var fileRights = FileSystemRights.ReadAndExecute | FileSystemRights.AppendData | FileSystemRights.Synchronize;
            foreach (var who in new[] { admins, users })
            {
                var change = who == admins ? FileSystemRights.ChangePermissions : 0;
                sec.AddAccessRule(new FileSystemAccessRule(who, folderRights | change, InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
                sec.AddAccessRule(new FileSystemAccessRule(who, fileRights | change, InheritanceFlags.ObjectInherit, PropagationFlags.InheritOnly, AccessControlType.Allow));
            }
            sec.AddAccessRule(new FileSystemAccessRule(OwnerRights, FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize, both, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(folder).SetAccessControl(sec);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or InvalidOperationException or IOException or PrivilegeNotHeldException)
        {
            // A folder made inside an existing protected one already inherits the same rules.
        }
    }

    /// <summary>True when the log folder holds at least one file.</summary>
    public static bool HasLogs(string root) =>
        Directory.Exists(root) && Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Any();

    /// <summary>
    /// Uninstall (Ted, 2026-12-06: ask during uninstall): the question is asked as the person removing Kodiak Cleaner, but
    /// only the elevated part can delete the log. A "delete them" answer is left as this file beside the log, with the time it
    /// was written; the elevated part only acts on one written in the last <see cref="RequestMinutes"/> minutes.
    /// </summary>
    public static string RequestFile(string root) => Path.Combine(Path.GetDirectoryName(root.TrimEnd('\\', '/'))!, "Remove Drive Health Logs.txt");
    public const int RequestMinutes = 30;

    public static void RequestRemoval(string root, DateTime utcNow)
    {
        var file = RequestFile(root);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, utcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Whether a fresh removal request is waiting; the request file is deleted either way.</summary>
    public static bool TakeRequest(string root, DateTime utcNow)
    {
        var file = RequestFile(root);
        if (!File.Exists(file)) return false;
        bool fresh = false;
        try
        {
            fresh = DateTime.TryParse(File.ReadAllText(file).Trim(), System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.RoundtripKind, out var when)
                    && when.ToUniversalTime() <= utcNow && utcNow - when.ToUniversalTime() < TimeSpan.FromMinutes(RequestMinutes);
        }
        catch (IOException) { }
        try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return fresh;
    }

    /// <summary>The root locked down on first use (its parent C:\ProgramData\Kodiak Cleaner stays as Windows made it).</summary>
    public static void EnsureRoot(string root) => EnsureFolder(root);

    /// <summary>
    /// Unlocks and deletes the whole log folder, only when the person asked (for example at uninstall). Needs administrator
    /// rights: Windows' own takeown and icacls give it back to the Administrators group with normal permissions, then it's deleted.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static bool Remove(string root)
    {
        if (!Directory.Exists(root)) return true;
        static void Run(string exe, params string[] args)
        {
            var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe)) { CreateNoWindow = true, UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = System.Diagnostics.Process.Start(psi);
            p?.WaitForExit(60_000);
        }
        try
        {
            Run("takeown.exe", "/f", root, "/a", "/r", "/d", "y");
            Run("icacls.exe", root, "/reset", "/t", "/c", "/q");
            Directory.Delete(root, recursive: true);
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
