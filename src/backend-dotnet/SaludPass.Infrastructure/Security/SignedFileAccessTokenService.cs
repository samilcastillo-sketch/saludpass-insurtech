using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SaludPass.Application.Interfaces;
using SaludPass.Infrastructure.Options;

namespace SaludPass.Infrastructure.Security;

/// <summary>
/// Emite tokens firmados de corta vida (5 min) estilo S3 Pre-Signed URL
/// para descargas privadas de adjuntos médicos sin exponer el archivo públicamente.
/// </summary>
public class SignedFileAccessTokenService : IFileAccessTokenService
{
    private const string Prefix = "SPF1";
    private readonly byte[] _signingKey;

    private record FileWirePayload(Guid AttachmentId, Guid ClaimId, long ExpiresAtUnix);

    public SignedFileAccessTokenService(IOptions<JwtOptions> jwtOptions)
    {
        var secret = jwtOptions.Value.SecretKey;
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32)
            throw new InvalidOperationException("Se requiere una clave de al menos 32 caracteres para firmar URLs privadas.");

        _signingKey = SHA256.HashData(Encoding.UTF8.GetBytes($"SALUDPASS_FILE_URL_V1:{secret}"));
    }

    public (string Token, DateTimeOffset ExpiresAt) CreateDownloadToken(Guid attachmentId, Guid claimId, TimeSpan ttl)
    {
        var expiresAt = DateTimeOffset.UtcNow.Add(ttl);
        var payload = new FileWirePayload(attachmentId, claimId, expiresAt.ToUnixTimeSeconds());
        var payloadB64 = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(payload));
        var sigB64 = Base64UrlEncode(ComputeSignature(payloadB64));
        return ($"{Prefix}.{payloadB64}.{sigB64}", expiresAt);
    }

    public bool TryValidateToken(string token, out FileAccessTokenClaims? claims)
    {
        claims = null;
        if (string.IsNullOrWhiteSpace(token))
            return false;

        var parts = token.Trim().Split('.');
        if (parts.Length != 3 || parts[0] != Prefix)
            return false;

        byte[] providedSig;
        try
        {
            providedSig = Base64UrlDecode(parts[2]);
        }
        catch (FormatException)
        {
            return false;
        }

        var expectedSig = ComputeSignature(parts[1]);
        if (!CryptographicOperations.FixedTimeEquals(providedSig, expectedSig))
            return false;

        try
        {
            var wire = JsonSerializer.Deserialize<FileWirePayload>(Base64UrlDecode(parts[1]));
            if (wire is null) return false;

            claims = new FileAccessTokenClaims(
                wire.AttachmentId,
                wire.ClaimId,
                DateTimeOffset.FromUnixTimeSeconds(wire.ExpiresAtUnix));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private byte[] ComputeSignature(string payloadB64) =>
        HMACSHA256.HashData(_signingKey, Encoding.UTF8.GetBytes($"{Prefix}.{payloadB64}"));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static byte[] Base64UrlDecode(string input)
    {
        var normalized = input.Replace('-', '+').Replace('_', '/');
        var padding = normalized.Length % 4;
        if (padding == 2) normalized += "==";
        else if (padding == 3) normalized += "=";
        else if (padding == 1) throw new FormatException("Longitud base64url inválida.");
        return Convert.FromBase64String(normalized);
    }
}
