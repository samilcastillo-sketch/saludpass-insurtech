using System.Text.RegularExpressions;
using SaludPass.Application.DTOs;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;

namespace SaludPass.Application.Services;

public static partial class UserMappingHelper
{
    [GeneratedRegex(@"[^\d]")]
    private static partial Regex NonDigitsRegex();

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public static string NormalizeDocumentId(string documentId) => NonDigitsRegex().Replace(documentId, string.Empty);

    /// <summary>
    /// Enmascara la cédula (PII) para evitar exposición completa en respuestas y logs.
    /// Ejemplo: 00112345674 -> 001-*******-4
    /// </summary>
    public static string MaskDocumentId(string normalizedDocument)
    {
        if (string.IsNullOrWhiteSpace(normalizedDocument) || normalizedDocument.Length < 4)
            return "***";

        var prefix = normalizedDocument[..Math.Min(3, normalizedDocument.Length)];
        var suffix = normalizedDocument[^1..];
        var hiddenCount = Math.Max(4, normalizedDocument.Length - prefix.Length - 1);
        return $"{prefix}-{new string('*', hiddenCount)}-{suffix}";
    }

    public static UserProfileDto ToProfileDto(this User user) => new(
        user.Id,
        user.FullName,
        user.Email,
        MaskDocumentId(user.DocumentId),
        user.Role.ToClaimValue(),
        user.IsActive,
        user.CreatedAt,
        user.LastLoginAt
    );

    public static AuditLogDto ToDto(this AuditLog log) => new(
        log.Id,
        log.UserId,
        log.Action,
        log.Outcome,
        log.Resource,
        log.CorrelationId,
        log.IpAddress,
        log.Details,
        log.CreatedAt
    );
}
