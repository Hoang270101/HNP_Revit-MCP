using System.Security.Cryptography;
using System.Text;

namespace VibeRevit.Logic;

/// <summary>
/// Issues and validates short-lived confirmation tokens for bulk/destructive operations.
/// Tokens bind the operation name, document title, and canonical argument hash with an expiry window.
/// </summary>
public sealed class ConfirmationTokenService
{
    private readonly byte[] _secret;
    private readonly TimeSpan _ttl;
    private readonly Func<DateTimeOffset> _clock;

    public ConfirmationTokenService(
        byte[]? secret = null,
        TimeSpan? ttl = null,
        Func<DateTimeOffset>? clock = null)
    {
        _secret = secret is { Length: >= 16 } ? secret : RandomNumberGenerator.GetBytes(32);
        _ttl = ttl ?? TimeSpan.FromMinutes(10);
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public string Issue(string operation, string documentTitle, string argsHash)
    {
        var expiresUnix = _clock().Add(_ttl).ToUnixTimeSeconds();
        var payload = $"{operation}|{documentTitle}|{argsHash}|{expiresUnix}";
        var sig = ComputeHmacHex(payload);
        return $"{expiresUnix}.{sig}";
    }

    public (bool Valid, string? Reason) Validate(
        string? token,
        string operation,
        string documentTitle,
        string argsHash)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return (false, "Missing confirmation token. Run with dryRun=true first to obtain a confirmToken.");
        }

        var parts = token.Split('.', 2);
        if (parts.Length != 2 || !long.TryParse(parts[0], out var expiresUnix))
        {
            return (false, "Malformed confirmation token.");
        }

        var nowUnix = _clock().ToUnixTimeSeconds();
        if (nowUnix > expiresUnix)
        {
            return (false, "Confirmation token has expired. Re-run with dryRun=true to obtain a fresh token.");
        }

        var expectedPayload = $"{operation}|{documentTitle}|{argsHash}|{expiresUnix}";
        var expectedSig = ComputeHmacHex(expectedPayload);
        var actualBytes = Encoding.ASCII.GetBytes(parts[1]);
        var expectedBytes = Encoding.ASCII.GetBytes(expectedSig);

        if (actualBytes.Length != expectedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
        {
            return (false, "Confirmation token does not match the operation, document, or arguments.");
        }

        return (true, null);
    }

    public static string HashArgs(string canonicalJson)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonicalJson));
        return Convert.ToHexString(bytes[..8]).ToLowerInvariant();
    }

    private string ComputeHmacHex(string payload)
    {
        using var hmac = new HMACSHA256(_secret);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash[..12]).ToLowerInvariant();
    }
}
