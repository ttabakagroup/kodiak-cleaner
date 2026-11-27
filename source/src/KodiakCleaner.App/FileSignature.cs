using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using KodiakCleaner.Core.Tools.ResourceWatch;

namespace KodiakCleaner.App;

/// <summary>
/// Whether a program file is signed (Resource Watch, Ted 2026-11-27): Windows' own WinVerifyTrust on the file's own signature, then
/// the Windows catalogs (most of Windows' own files are signed there, not in the file). Offline only: no revocation check and no
/// download, so checking never goes online. Also reads the file's description and dates.
/// </summary>
public static class FileSignature
{
    public static SignatureInfo Check(string path)
    {
        var fi = new FileInfo(path);
        if (!fi.Exists) return new SignatureInfo(SignatureKind.Unknown, "", "", null, 0, default);
        string description = "";
        try { description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FileNotFoundException) { }

        var kind = SignatureKind.Unknown;
        string publisher = "";
        try
        {
            if (Verify(path))
            {
                kind = SignatureKind.Signed;
                publisher = Publisher(path);
            }
            else if (InCatalog(path))
            {
                kind = SignatureKind.Signed;
                publisher = "Microsoft Windows";
            }
            else kind = SignatureKind.Unsigned;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or IOException or UnauthorizedAccessException) { }

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (kind == SignatureKind.Signed && windows.Length > 0 &&
            path.StartsWith(windows.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) &&
            publisher.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase))
            kind = SignatureKind.Windows;
        return new SignatureInfo(kind, publisher, description, fi.CreationTimeUtc, fi.Length, fi.LastWriteTimeUtc);
    }

    private static string Publisher(string path)
    {
        try
        {
#pragma warning disable SYSLIB0057 // the signer of a signed file; the replacement API doesn't read Authenticode signatures
            using var cert = new System.Security.Cryptography.X509Certificates.X509Certificate2(
                System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            return cert.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false);
        }
        catch (System.Security.Cryptography.CryptographicException) { return ""; }
    }

    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    /// <summary>The file's own Authenticode signature checks out (offline).</summary>
    private static bool Verify(string path)
    {
        var file = new WintrustFileInfo { cbStruct = Marshal.SizeOf<WintrustFileInfo>(), pcwszFilePath = path };
        var filePtr = Marshal.AllocHGlobal(file.cbStruct);
        try
        {
            Marshal.StructureToPtr(file, filePtr, false);
            var data = new WintrustData
            {
                cbStruct = Marshal.SizeOf<WintrustData>(), dwUIChoice = 2 /* none */, fdwRevocationChecks = 0 /* none */,
                dwUnionChoice = 1 /* file */, pFile = filePtr, dwStateAction = 0,
                dwProvFlags = 0x1000 /* cache-only URL retrieval: never goes online */ | 0x10 /* no revocation check */,
            };
            var guid = GenericVerifyV2;
            return WinVerifyTrust(new IntPtr(-1), ref guid, ref data) == 0;
        }
        finally
        {
            Marshal.DestroyStructure<WintrustFileInfo>(filePtr);
            Marshal.FreeHGlobal(filePtr);
        }
    }

    /// <summary>The file's hash is in one of Windows' signed catalogs (how most of Windows' own files are signed).</summary>
    private static bool InCatalog(string path)
    {
        if (!CryptCATAdminAcquireContext2(out var admin, IntPtr.Zero, "SHA256", IntPtr.Zero, 0)) return false;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            int size = 0;
            CryptCATAdminCalcHashFromFileHandle2(admin, fs.SafeFileHandle.DangerousGetHandle(), ref size, null, 0);
            if (size <= 0) return false;
            var hash = new byte[size];
            if (!CryptCATAdminCalcHashFromFileHandle2(admin, fs.SafeFileHandle.DangerousGetHandle(), ref size, hash, 0)) return false;
            var cat = CryptCATAdminEnumCatalogFromHash(admin, hash, size, 0, IntPtr.Zero);
            if (cat == IntPtr.Zero) return false;
            CryptCATAdminReleaseCatalogContext(admin, cat, 0);
            return true;
        }
        finally { CryptCATAdminReleaseContext(admin, 0); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WintrustFileInfo
    {
        public int cbStruct;
        [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WintrustData
    {
        public int cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public int dwUIChoice;
        public int fdwRevocationChecks;
        public int dwUnionChoice;
        public IntPtr pFile;
        public int dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public int dwProvFlags;
        public int dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WintrustData data);
    [DllImport("wintrust.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CryptCATAdminAcquireContext2(out IntPtr admin, IntPtr subsystem, string hashAlgorithm, IntPtr policy, int flags);
    [DllImport("wintrust.dll", SetLastError = true)]
    private static extern bool CryptCATAdminCalcHashFromFileHandle2(IntPtr admin, IntPtr file, ref int size, byte[]? hash, int flags);
    [DllImport("wintrust.dll", SetLastError = true)]
    private static extern IntPtr CryptCATAdminEnumCatalogFromHash(IntPtr admin, byte[] hash, int size, int flags, IntPtr prev);
    [DllImport("wintrust.dll")]
    private static extern bool CryptCATAdminReleaseCatalogContext(IntPtr admin, IntPtr catalog, int flags);
    [DllImport("wintrust.dll")]
    private static extern bool CryptCATAdminReleaseContext(IntPtr admin, int flags);
}
