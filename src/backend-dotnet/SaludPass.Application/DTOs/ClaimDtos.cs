using System.ComponentModel.DataAnnotations;

namespace SaludPass.Application.DTOs;

public record CreateClaimRequest(
    [Required] Guid PolicyId,
    Guid? DependentId,
    [Required, MaxLength(30)] string Type, // AUTORIZACION_MEDICA | REEMBOLSO
    [Required, MinLength(3), MaxLength(120)] string ProviderName,
    [Required, MinLength(5), MaxLength(500)] string ProcedureSummary,
    [Range(0.01, 50_000_000)] decimal RequestedAmountDop
);

public record TransitionClaimRequest(
    [Required, MaxLength(30)] string TargetStatus, // EN_REVISION | OBSERVADO | APROBADO | RECHAZADO
    decimal? ApprovedAmountDop,
    [MaxLength(500)] string? Notes
);

public record ResubmitClaimRequest(
    [MaxLength(500)] string? Notes
);

public record ClaimAttachmentDto(
    Guid Id,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string Sha256Checksum,
    DateTimeOffset UploadedAt
);

public record ClaimStatusHistoryDto(
    Guid Id,
    string? FromStatus,
    string ToStatus,
    Guid ChangedByUserId,
    string ChangedByRole,
    string? Notes,
    DateTimeOffset CreatedAt
);

public record ClaimSummaryDto(
    Guid Id,
    string ClaimNumber,
    Guid PolicyId,
    string PolicyNumber,
    string HolderName,
    string? DependentName,
    string Type,
    string Status,
    string ProviderName,
    decimal RequestedAmountDop,
    decimal? ApprovedAmountDop,
    int AttachmentsCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
);

public record ClaimDetailDto(
    Guid Id,
    string ClaimNumber,
    Guid PolicyId,
    string PolicyNumber,
    string HolderName,
    string HolderMaskedDocumentId,
    Guid? DependentId,
    string? DependentName,
    string Type,
    string Status,
    string ProviderName,
    string ProcedureSummary,
    decimal RequestedAmountDop,
    decimal? ApprovedAmountDop,
    string? ReviewerNotes,
    Guid? ReviewedByUserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ReviewedAt,
    IReadOnlyList<ClaimAttachmentDto> Attachments,
    IReadOnlyList<ClaimStatusHistoryDto> History
);

public record AttachmentDownloadUrlDto(
    Guid AttachmentId,
    string FileName,
    string DownloadUrl,
    DateTimeOffset ExpiresAt
);

public record AttachmentFileResult(
    byte[] Content,
    string ContentType,
    string FileName
);

public record FileUploadInput(
    string FileName,
    string ContentType,
    byte[] Content
);
