using System.ComponentModel.DataAnnotations;

namespace SaludPass.Application.DTOs;

public record PlanDto(
    Guid Id,
    string Code,
    string Name,
    string CoverageType,
    decimal MonthlyPremiumDop,
    decimal AnnualCoverageLimitDop,
    int CopayPercent,
    int MaxDependents,
    string Description
);

public record DependentDto(
    Guid Id,
    string FullName,
    string? MaskedDocumentId,
    string Relationship,
    DateOnly BirthDate,
    string MemberCardCode,
    bool IsActive,
    DateTimeOffset CreatedAt
);

public record PolicySummaryDto(
    Guid Id,
    string PolicyNumber,
    string MemberCardCode,
    string HolderName,
    string Status,
    string PlanName,
    string PlanCode,
    string CoverageType,
    decimal MonthlyPremiumDop,
    decimal AnnualCoverageLimitDop,
    int CopayPercent,
    int ActiveDependentsCount,
    int MaxDependents,
    DateTimeOffset StartDate,
    DateTimeOffset EndDate
);

public record PolicyDetailDto(
    Guid Id,
    string PolicyNumber,
    string MemberCardCode,
    string HolderName,
    string HolderMaskedDocumentId,
    string Status,
    PlanDto Plan,
    DateTimeOffset StartDate,
    DateTimeOffset EndDate,
    IReadOnlyList<DependentDto> Dependents
);

public record AddDependentRequest(
    [Required, MinLength(3), MaxLength(120)] string FullName,
    [MaxLength(20)] string? DocumentId,
    [Required, MaxLength(20)] string Relationship,
    [Required] DateOnly BirthDate
);

public record DigitalCardDto(
    Guid PolicyId,
    string PolicyNumber,
    string MemberCardCode,
    string HolderName,
    string HolderMaskedDocumentId,
    string PlanName,
    string CoverageType,
    int CopayPercent,
    string Status,
    DateTimeOffset PolicyEndDate,
    IReadOnlyList<string> CoveredDependentNames,
    string QrPayload,
    string VerificationCode,
    DateTimeOffset IssuedAt,
    DateTimeOffset OfflineValidUntil
);

public record VerifyCardRequest(
    [Required, MinLength(10)] string QrPayload
);

public record VerifyCardResponse(
    bool IsValid,
    string ReasonCode,
    string Message,
    string? PolicyNumber,
    string? MemberCardCode,
    string? HolderName,
    string? PlanName,
    string? PolicyStatus,
    DateTimeOffset? OfflineValidUntil,
    DateTimeOffset VerifiedAt
);
