using System.Security.Cryptography;
using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Updates;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Signed update files (audit, 2026-12-05).</summary>
public class UpdateSignatureTests
{
    private const string Hash = "ab12ab12ab12ab12ab12ab12ab12ab12ab12ab12ab12ab12ab12ab12ab12ab12";

    private static string Json(string? signature) => $$"""
        { "channel": "beta", "version": "0.9.38",
          "msi": { "url": "https://www.kodiakcleaner.app/download/KodiakCleaner-Installer.msi", "sha256": "{{Hash}}" },
          "portable": { "url": "https://www.kodiakcleaner.app/download/KodiakCleanerPortable.zip", "sha256": "{{Hash}}" }
          {{(signature is null ? "" : $", \"signature\": \"{signature}\"")}} }
        """;

    [Fact]
    public void A_signed_file_verifies_and_any_change_or_other_key_fails()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pub = key.ExportSubjectPublicKeyInfoPem();
        var info = UpdateManifest.Parse(Json(null), ReleaseChannel.Beta)!;
        var payload = UpdateSignature.Payload("Beta", info);
        // Exactly the lines the publish workflow prints with printf '%s\n'.
        Assert.Equal("kodiak-cleaner-update-1\nbeta\n0.9.38\nhttps://www.kodiakcleaner.app/download/KodiakCleaner-Installer.msi\n" + Hash +
            "\nhttps://www.kodiakcleaner.app/download/KodiakCleanerPortable.zip\n" + Hash + "\n", payload);

        var sig = UpdateSignature.Sign(key.ExportPkcs8PrivateKeyPem(), payload);
        var signed = UpdateManifest.Parse(Json(sig), ReleaseChannel.Beta)!;
        Assert.Equal(sig, signed.Signature);
        Assert.True(UpdateSignature.Verify(pub, UpdateSignature.Payload("Beta", signed), signed.Signature));

        Assert.False(UpdateSignature.Verify(pub, payload.Replace("0.9.38", "0.9.39"), sig));
        Assert.False(UpdateSignature.Verify(pub, payload, null));
        Assert.False(UpdateSignature.Verify(pub, payload, "not base64!"));
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.False(UpdateSignature.Verify(other.ExportSubjectPublicKeyInfoPem(), payload, sig));
    }

    [Fact]
    public void The_workflow_signs_the_same_lines_and_the_private_key_never_goes_in_git()
    {
        var workflow = File.ReadAllText(Path.Combine(Repo.Root, "..", ".github", "workflows", "publish-downloads.yml"));
        // sign <file> <channel> <version> <msi url> <msi sha> <portable url> <portable sha>: the lines of UpdateSignature.Payload.
        Assert.Contains("printf '%s\\n' kodiak-cleaner-update-1 \"$2\" \"$3\" \"$4\" \"$(tr A-F a-f <<<\"$5\")\" \"$6\" \"$(tr A-F a-f <<<\"$7\")\"", workflow);
        Assert.Contains("sign \"src/static/updates/$c.json\" \"$c\" \"$WIN_VER\" \"$u\" \"$hash\" \"$zu\" \"$zhash\"", workflow);
        Assert.Contains("openssl dgst -sha256 -sign", workflow);
        Assert.Contains("keys/update-private.pem", Repo.Read(".gitignore"));
        Assert.Contains("update-public.pem", Repo.Read("src", "KodiakCleaner.App", "UpdateService.cs"));
    }
}
