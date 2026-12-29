using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SaludPass.Application.Interfaces;
using SaludPass.Domain.Entities;
using SaludPass.Infrastructure.Options;

namespace SaludPass.Infrastructure.Security;

/// <summary>
/// Firma y verifica payloads compactos de carnet digital QR usando HMAC-SHA256.
/// Formato: SP1.{base64url(jsonPayload)}.{base64url(hmacSignature)}
/// Permite verificación de integridad en clínicas/farmacias y uso offline con expiración controlada.
/// </summary>
public class DigitalCardTokenService : IDigitalCardTokenService
{
    private const string Prefix = "SP1";
    private readonly byte[] _signingKey;

    private record CardWirePayload(
        Guid PolicyId,
        string PolicyNumber,
        string MemberCardCode,
        long IssuedAtUnix,
        long ExpiresAtUnix
    );

    public DigitalCardTokenService(IOptions<JwtOptions> jwtOptions)
    {
        var secret = jwtOptions.Value.SecretKey;
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32)
            throw new InvalidOperationException("Se requiere una clave de al menos 32 caracteres para firmar carnets digitales.");

        // Derivamos una subclava separada con dominio propio para no reutilizar la clave JWT directamente.
        _signingKey = SHA256.HashData(Encoding.UTF8.GetBytes($"SALUDPASS_CARD_SIGNING_V1:{secret}"));
    }

    public (string QrPayload, string VerificationCode, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt) SignCard(
        Policy policy,
        TimeSpan offlineTtl)
    {
        var issuedAt = DateTimeOffset.UtcNow;
        var expiresAt = issuedAt.Add(offlineTtl);
        if (expiresAt > policy.EndDate)
            expiresAt = policy.EndDate;

        var payload = new CardWirePayload(
            policy.Id,
            policy.PolicyNumber,
            policy.MemberCardCode,
            issuedAt.ToUnixTimeSeconds(),
            expiresAt.ToUnixTimeSeconds()
        );

        var payloadJson = JsonSerializer.SerializeToUtf8Bytes(payload);
        var payloadB64 = Base64UrlEncode(payloadJson);
        var signatureBytes = ComputeSignature(payloadB64);
        var signatureB64 = Base64UrlEncode(signatureBytes);

        // Código corto legible para validación manual rápida en recepción.
        var verificationCode = Convert.ToHexString(signatureBytes)[..8];

        return ($"{Prefix}.{payloadB64}.{signatureB64}", verificationCode, issuedAt, expiresAt);
    }

    public bool TryVerifySignature(string qrPayload, out DigitalCardClaims? claims, out string reasonCode)
    {
        claims = null;
        if (string.IsNullOrWhiteSpace(qrPayload))
        {
            reasonCode = "EMPTY_PAYLOAD";
            return false;
        }

        var parts = qrPayload.Trim().Split('.');
        if (parts.Length != 3 || parts[0] != Prefix)
        {
            reasonCode = "INVALID_FORMAT";
            return false;
        }

        var payloadB64 = parts[1];
        byte[] providedSig;
        try
        {
            providedSig = Base64UrlDecode(parts[2]);
        }
        catch (FormatException)
        {
            reasonCode = "INVALID_SIGNATURE_ENCODING";
            return false;
        }

        var expectedSig = ComputeSignature(payloadB64);
        if (!CryptographicOperations.FixedTimeEquals(providedSig, expectedSig))
        {
            reasonCode = "INVALID_SIGNATURE";
            return false;
        }

        try
        {
            var payloadBytes = Base64UrlDecode(payloadB64);
            var wire = JsonSerializer.Deserialize<CardWirePayload>(payloadBytes);
            if (wire is null)
            {
                reasonCode = "INVALID_PAYLOAD";
                return false;
            }

            claims = new DigitalCardClaims(
                wire.PolicyId,
                wire.PolicyNumber,
                wire.MemberCardCode,
                DateTimeOffset.FromUnixTimeSeconds(wire.IssuedAtUnix),
                DateTimeOffset.FromUnixTimeSeconds(wire.ExpiresAtUnix)
            );
            reasonCode = "VALID_SIGNATURE";
            return true;
        }
        catch
        {
            reasonCode = "MALFORMED_PAYLOAD";
            return false;
        }
    }

    private byte[] ComputeSignature(string payloadB64)
    {
        var data = Encoding.UTF8.GetBytes($"{Prefix}.{payloadB64}");
        return HMACSHA256.HashData(_signingKey, data);
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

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
