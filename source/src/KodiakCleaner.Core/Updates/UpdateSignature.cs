using System.Security.Cryptography;
using System.Text;

namespace KodiakCleaner.Core.Updates;

/// <summary>
/// The update file's signature (audit, 2026-12-05). The SHA-256 in the update file only shows the download wasn't damaged; both
/// come from the same website, so someone who took the website over could change both. The publish workflow therefore signs
/// the file's contents with Ted's update key (ECDSA P-256, a GitHub secret), and a build that carries keys/update-public.pem only
/// accepts an update file whose signature that key verifies. The publish workflow builds the same text with printf '%s\n'.
/// </summary>
public static class UpdateSignature
{
    /// <summary>What is signed: one line each, in this order, ending with a line break. Hashes in lowercase.</summary>
    public static string Payload(string channel, UpdateInfo info) => string.Join("\n", new[]
    {
        "kodiak-cleaner-update-1",
        channel.ToLowerInvariant(),
        info.Version.ToString(3),
        info.MsiUrl,
        info.Sha256.ToLowerInvariant(),
        info.PortableUrl ?? "",
        info.PortableSha256?.ToLowerInvariant() ?? "",
    }) + "\n";

    /// <summary>
    /// True when <paramref name="signatureBase64"/> (a DER ECDSA signature over SHA-256, as openssl dgst -sign writes it)
    /// is the public key's signature of <paramref name="payload"/>. Anything missing or malformed is false.
    /// </summary>
    public static bool Verify(string publicKeyPem, string payload, string? signatureBase64)
    {
        if (string.IsNullOrWhiteSpace(signatureBase64)) return false;
        try
        {
            var signature = Convert.FromBase64String(signatureBase64.Trim());
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKeyPem);
            return key.VerifyData(Encoding.UTF8.GetBytes(payload), signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (Exception e) when (e is FormatException or CryptographicException or ArgumentException) { return false; }
    }

    /// <summary>Signs like the publish workflow does (for tests and the key tool).</summary>
    public static string Sign(string privateKeyPem, string payload)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(privateKeyPem);
        return Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
    }
}
