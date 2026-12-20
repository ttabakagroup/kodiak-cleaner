using System.Security.Cryptography;
using System.Text;

namespace KodiakCleaner.Core.Guards;

/// <summary>A tool Kodiak Lock can lock: its page key and name.</summary>
public sealed record LockableTool(string Key, string Title, bool LockedByDefault);

/// <summary>
/// Kodiak Lock (Ted, 2026-12-20: "add password protection to lock down specific applications"): a PIN or password that has to be typed
/// (or Windows Hello / Touch ID used) before the risky tools open. It keeps the people who share this computer out of tools that can
/// erase or remove things; someone who can edit Kodiak Cleaner's settings file can still get around it, and the text says so.
/// The PIN is never stored: only a salted PBKDF2-SHA256 hash.
/// </summary>
public static class KodiakLock
{
    /// <summary>The tools it can lock, A to Z. The risky ones are locked by default.</summary>
    public static IReadOnlyList<LockableTool> Tools { get; } =
    [
        new("wiper", "Drive Wiper", true),
        new("drivers", "Driver Cleaner", true),
        new("shredder", "File Shredder", true),
        new("privacyswitches", "Privacy Switches", false),
        new("programs", "Programs", true),
        new("registry", "Registry", true),
        new("services", "Services", false),
        new("settings", "Settings", true),
        new("startup", "Startup", false),
    ];

    public static IReadOnlyList<string> DefaultTools => Tools.Where(t => t.LockedByDefault).Select(t => t.Key).ToList();

    /// <summary>Lock Again After: minutes; 0 = as soon as you leave the tool, -1 = when Kodiak Cleaner closes. Default 5 minutes.</summary>
    public static IReadOnlyList<(int Minutes, string Label)> RelockChoices { get; } =
    [
        (0, "Right Away"),
        (5, "After 5 Minutes"),
        (15, "After 15 Minutes"),
        (60, "After 1 Hour"),
        (-1, "When Kodiak Cleaner Closes"),
    ];

    public const int DefaultRelock = 5;

    public const int MinLength = 4;
    private const int Iterations = 210_000;

    /// <summary>Why <paramref name="pin"/> can't be used, or null.</summary>
    public static string? Problem(string pin, string again)
    {
        if (pin.Length < MinLength) return $"Use at least {MinLength} characters.";
        if (pin.Length > 128) return "Use 128 characters or fewer.";
        if (pin != again) return "The two don't match. Type the same PIN or password twice.";
        return null;
    }

    /// <summary>"pbkdf2-sha256$iterations$salt$hash" (base64).</summary>
    public static string Hash(string pin)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Derive(pin, salt, Iterations, 32);
        return $"pbkdf2-sha256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string pin, string? stored)
    {
        var parts = (stored ?? "").Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2-sha256" || !int.TryParse(parts[1], out var n) || n < 10_000) return false;
        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var want = Convert.FromBase64String(parts[3]);
            var got = Derive(pin, salt, n, want.Length);
            return CryptographicOperations.FixedTimeEquals(got, want);
        }
        catch (FormatException) { return false; }
    }

    /// <summary>
    /// PBKDF2-HMAC-SHA256. Windows' own PBKDF2 first; where the system has none (Wine, used for screenshots) the same sum is worked
    /// out here with HMAC-SHA256, so both give the same bytes.
    /// </summary>
    public static byte[] Derive(string pin, byte[] salt, int iterations, int length)
    {
        var password = Encoding.UTF8.GetBytes(pin);
        try { return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, length); }
        catch (CryptographicException) { return DeriveByHand(password, salt, iterations, length); }
    }

    internal static byte[] DeriveByHand(byte[] password, byte[] salt, int iterations, int length)
    {
        using var hmac = new HMACSHA256(password);
        var output = new byte[length];
        var u = new byte[32];
        var next = new byte[32];
        for (int block = 1, done = 0; done < length; block++)
        {
            var first = new byte[salt.Length + 4];
            salt.CopyTo(first, 0);
            first[^4] = (byte)(block >> 24); first[^3] = (byte)(block >> 16); first[^2] = (byte)(block >> 8); first[^1] = (byte)block;
            if (!hmac.TryComputeHash(first, u, out _)) throw new CryptographicException();
            var t = (byte[])u.Clone();
            for (var i = 1; i < iterations; i++)
            {
                if (!hmac.TryComputeHash(u, next, out _)) throw new CryptographicException();
                next.CopyTo(u, 0);
                for (var j = 0; j < t.Length; j++) t[j] ^= u[j];
            }
            var take = Math.Min(t.Length, length - done);
            Array.Copy(t, 0, output, done, take);
            done += take;
        }
        return output;
    }

    /// <summary>True when the lock is set up (on, with a PIN) and covers <paramref name="key"/>.</summary>
    public static bool Covers(bool on, string? hash, IEnumerable<string> locked, string key) =>
        on && !string.IsNullOrEmpty(hash) && locked.Contains(key, StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether an unlock at <paramref name="unlockedAt"/> still holds (Right Away ends when you leave the tool, not here).</summary>
    public static bool StillOpen(DateTime? unlockedAt, int relockMinutes, DateTime now) =>
        unlockedAt is { } at && (relockMinutes < 0 || relockMinutes == 0 || now - at < TimeSpan.FromMinutes(relockMinutes));

    /// <summary>After 5 wrong tries in a row, the next try waits: 30 seconds, doubling, up to 5 minutes.</summary>
    public static TimeSpan WaitAfter(int wrongInARow) =>
        wrongInARow < 5 ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Min(300, 30 * Math.Pow(2, wrongInARow - 5)));

    /// <summary>The tool keys as saved, A to Z, known ones only.</summary>
    public static string Save(IEnumerable<string> keys) =>
        string.Join(",", Tools.Where(t => keys.Contains(t.Key, StringComparer.OrdinalIgnoreCase)).Select(t => t.Key));

    public static List<string> Read(string? saved) =>
        saved is null ? DefaultTools.ToList()
            : saved.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(k => Tools.Any(t => t.Key.Equals(k, StringComparison.OrdinalIgnoreCase))).Select(k => k.ToLowerInvariant()).ToList();

    /// <summary>The help line under Lock Risky Tools: what it does and, plainly, what it doesn't.</summary>
    public const string Honest =
        "It keeps people who share this computer out of the tools that erase or remove things. It isn't a replacement for your own account " +
        "password: someone who can change Kodiak Cleaner's files can still get around it.";
}

/// <summary>
/// The interface IDs Windows Runtime gives generic types (an IAsyncOperation of a result), worked out the way Windows does: a version 5
/// UUID of the type's signature. Kodiak Cleaner uses them to call Windows Hello without the Windows SDK projections.
/// </summary>
public static class WinRtIid
{
    private static readonly Guid Namespace = new("11f47ad5-7b73-42c0-abae-878b1e16adee");

    public static readonly Guid AsyncOperation = new("9fc2b0bb-e446-44e2-aa61-9cab8f636af2");

    /// <summary>IAsyncOperation of an enum, e.g. ("Windows.Security.Credentials.UI.UserConsentVerificationResult").</summary>
    public static Guid AsyncOperationOfEnum(string enumName) =>
        Parameterized($"pinterface({{{AsyncOperation:D}}};enum({enumName};i4))");

    public static Guid Parameterized(string signature)
    {
        var ns = Namespace.ToByteArray();
        // Guid.ToByteArray is little-endian in its first three fields; the UUID algorithm wants network order.
        Array.Reverse(ns, 0, 4); Array.Reverse(ns, 4, 2); Array.Reverse(ns, 6, 2);
        var data = ns.Concat(Encoding.UTF8.GetBytes(signature)).ToArray();
        var hash = SHA1.HashData(data);
        var b = hash[..16];
        b[6] = (byte)((b[6] & 0x0F) | 0x50);
        b[8] = (byte)((b[8] & 0x3F) | 0x80);
        Array.Reverse(b, 0, 4); Array.Reverse(b, 4, 2); Array.Reverse(b, 6, 2);
        return new Guid(b);
    }
}
