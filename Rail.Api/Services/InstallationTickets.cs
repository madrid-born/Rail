using System.Security.Cryptography;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace Rail.Api.Services;

public sealed class InstallationTickets(IDataProtectionProvider dataProtection, TimeProvider clock)
{
    private readonly IDataProtector protector = dataProtection.CreateProtector("Rail.AccountSession.Installation.v1");

    public string Create(string userId, string stamp, string publicKey, Guid? revision, ClaimsPrincipal principal,
        DateTimeOffset? takeoverAt = null)
    {
        var now = clock.GetUtcNow();
        var usableAt = takeoverAt > now ? takeoverAt.Value : now;
        return protector.Protect(JsonSerializer.Serialize(new Grant(userId, stamp, publicKey, revision, takeoverAt is not null,
            usableAt.AddMinutes(5), principal.FindFirstValue(ClaimTypes.AuthenticationMethod), principal.FindFirstValue("amr"))));
    }

    public bool TryVerify(string ticket, string signature, out Grant? grant, out string? fingerprint)
    {
        grant = null;
        fingerprint = null;
        try
        {
            var candidate = JsonSerializer.Deserialize<Grant>(protector.Unprotect(ticket));
            if (candidate is null || candidate.ExpiresAtUtc <= clock.GetUtcNow()) return false;
            using var key = ECDsa.Create();
            if (!ReadKey(key, candidate.PublicKey, out var keyBytes)) return false;
            var signed = WebEncoders.Base64UrlDecode(signature);
            if (signed.Length != 64 || !key.VerifyData(Encoding.UTF8.GetBytes(ticket), signed,
                    HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return false;

            grant = candidate;
            fingerprint = Fingerprint(keyBytes);
            return true;
        }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException or ArgumentException)
        {
            return false;
        }
    }

    public static string? ReadFingerprint(string publicKey)
    {
        using var key = ECDsa.Create();
        try { return ReadKey(key, publicKey, out var bytes) ? Fingerprint(bytes) : null; }
        catch (Exception error) when (error is CryptographicException or FormatException or ArgumentException) { return null; }
    }

    private static bool ReadKey(ECDsa key, string publicKey, out byte[] bytes)
    {
        var supplied = WebEncoders.Base64UrlDecode(publicKey);
        key.ImportSubjectPublicKeyInfo(supplied, out var read);
        bytes = key.ExportSubjectPublicKeyInfo();
        return read == supplied.Length && key.ExportParameters(false).Curve.Oid.Value == "1.2.840.10045.3.1.7";
    }

    private static string Fingerprint(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    public sealed record Grant(string UserId, string SecurityStamp, string PublicKey, Guid? Revision, bool Takeover,
        DateTimeOffset ExpiresAtUtc, string? AuthenticationMethod, string? AuthenticationReference);
}
