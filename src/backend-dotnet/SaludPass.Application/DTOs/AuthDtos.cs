using System.ComponentModel.DataAnnotations;

namespace SaludPass.Application.DTOs;

public record RegisterRequest(
    [Required, MinLength(3), MaxLength(120)] string FullName,
    [Required, EmailAddress, MaxLength(180)] string Email,
    [Required, MinLength(11), MaxLength(20)] string DocumentId,
    [Required, MinLength(8), MaxLength(100)] string Password
);

public record LoginRequest(
    [Required, EmailAddress, MaxLength(180)] string Email,
    [Required, MinLength(1), MaxLength(100)] string Password
);

public record RefreshTokenRequest(
    [Required, MinLength(10)] string RefreshToken
);

public record LogoutRequest(
    [Required, MinLength(10)] string RefreshToken
);

public record UserProfileDto(
    Guid Id,
    string FullName,
    string Email,
    string MaskedDocumentId,
    string Role,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt
);

public record AuthResponse(
    string AccessToken,
    string RefreshToken,
    string TokenType,
    int ExpiresInSeconds,
    UserProfileDto User
);

public record AuditLogDto(
    Guid Id,
    Guid? UserId,
    string Action,
    string Outcome,
    string? Resource,
    string? CorrelationId,
    string? IpAddress,
    string? Details,
    DateTimeOffset CreatedAt
);

public record AnalystOverviewDto(
    int TotalAffiliates,
    int ActiveUsers,
    int TotalPolicies,
    int ActiveDependents,
    int RecentAuditEvents,
    string Message
);
