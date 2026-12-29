using System.Security.Cryptography;
using SaludPass.Application.DTOs;
using SaludPass.Application.Interfaces;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;
using SaludPass.Domain.Exceptions;

namespace SaludPass.Application.Services;

public interface IClaimService
{
    Task<ClaimDetailDto> CreateClaimAsync(CreateClaimRequest request, Guid currentUserId, string currentUserRole, RequestContext context, CancellationToken ct = default);
    Task<IReadOnlyList<ClaimSummaryDto>> GetMyClaimsAsync(Guid currentUserId, CancellationToken ct = default);
    Task<ClaimDetailDto> GetClaimDetailAsync(Guid claimId, Guid currentUserId, string currentUserRole, CancellationToken ct = default);
    Task<IReadOnlyList<ClaimSummaryDto>> ListForBackofficeAsync(string? statusFilter, int take = 50, CancellationToken ct = default);
    Task<ClaimAttachmentDto> UploadAttachmentAsync(Guid claimId, FileUploadInput file, Guid currentUserId, string currentUserRole, RequestContext context, CancellationToken ct = default);
    Task<AttachmentDownloadUrlDto> CreateAttachmentDownloadUrlAsync(Guid claimId, Guid attachmentId, Guid currentUserId, string currentUserRole, RequestContext context, CancellationToken ct = default);
    Task<AttachmentFileResult> DownloadByTokenAsync(string token, RequestContext context, CancellationToken ct = default);
    Task<ClaimDetailDto> TransitionStatusAsync(Guid claimId, TransitionClaimRequest request, Guid actorUserId, string actorRole, RequestContext context, CancellationToken ct = default);
    Task<ClaimDetailDto> ResubmitClaimAsync(Guid claimId, ResubmitClaimRequest request, Guid currentUserId, string currentUserRole, RequestContext context, CancellationToken ct = default);
}

public class ClaimService : IClaimService
{
    private const long MaxAttachmentSizeBytes = 5 * 1024 * 1024; // 5 MB
    private static readonly TimeSpan DownloadUrlTtl = TimeSpan.FromMinutes(5);

    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "image/jpeg",
        "image/png"
    };

    private readonly IClaimRepository _claims;
    private readonly IPolicyRepository _policies;
    private readonly IAuditLogRepository _auditLogs;
    private readonly IPrivateFileStorage _fileStorage;
    private readonly IFileAccessTokenService _fileTokenService;
    private readonly IUnitOfWork _unitOfWork;

    public ClaimService(
        IClaimRepository claims,
        IPolicyRepository policies,
        IAuditLogRepository auditLogs,
        IPrivateFileStorage fileStorage,
        IFileAccessTokenService fileTokenService,
        IUnitOfWork unitOfWork)
    {
        _claims = claims;
        _policies = policies;
        _auditLogs = auditLogs;
        _fileStorage = fileStorage;
        _fileTokenService = fileTokenService;
        _unitOfWork = unitOfWork;
    }

    public async Task<ClaimDetailDto> CreateClaimAsync(
        CreateClaimRequest request,
        Guid currentUserId,
        string currentUserRole,
        RequestContext context,
        CancellationToken ct = default)
    {
        if (currentUserRole == RoleNames.Auditor)
            throw new ForbiddenDomainException("El rol AUDITOR tiene acceso de solo lectura.", "READ_ONLY_ROLE");

        if (!ClaimEnumExtensions.TryParseType(request.Type, out var claimType))
            throw new ValidationDomainException("Tipo inválido. Usa AUTORIZACION_MEDICA o REEMBOLSO.", "INVALID_CLAIM_TYPE");

        var policy = await _policies.GetByIdWithDetailsAsync(request.PolicyId, ct)
                     ?? throw new NotFoundDomainException("Póliza no encontrada.", "POLICY_NOT_FOUND");

        var isStaff = currentUserRole is RoleNames.Analista;
        if (!isStaff && policy.UserId != currentUserId)
            throw new ForbiddenDomainException("No puedes crear solicitudes sobre una póliza ajena.", "POLICY_ACCESS_DENIED");

        if (!policy.IsCurrentlyValid(DateTimeOffset.UtcNow))
            throw new ValidationDomainException("Solo se pueden abrir solicitudes en pólizas vigentes y activas.", "POLICY_NOT_ACTIVE");

        if (request.RequestedAmountDop <= 0)
            throw new ValidationDomainException("El monto solicitado debe ser mayor que cero.", "INVALID_AMOUNT");

        if (request.RequestedAmountDop > policy.Plan.AnnualCoverageLimitDop)
            throw new ValidationDomainException("El monto solicitado supera el límite anual del plan.", "AMOUNT_EXCEEDS_COVERAGE");

        Dependent? dependent = null;
        if (request.DependentId.HasValue)
        {
            dependent = policy.Dependents.FirstOrDefault(d => d.Id == request.DependentId.Value && d.IsActive)
                        ?? throw new ValidationDomainException("El dependiente no pertenece a esta póliza o está inactivo.", "INVALID_DEPENDENT");
        }

        var seq = await _claims.CountAllAsync(ct) + 1;
        var now = DateTimeOffset.UtcNow;
        var claim = new MedicalClaim
        {
            ClaimNumber = $"{claimType.ToPrefix()}-{now.Year}-{seq:D6}",
            PolicyId = policy.Id,
            Policy = policy,
            UserId = policy.UserId,
            User = policy.User,
            DependentId = dependent?.Id,
            Dependent = dependent,
            Type = claimType,
            Status = ClaimStatus.Received,
            ProviderName = request.ProviderName.Trim(),
            ProcedureSummary = request.ProcedureSummary.Trim(),
            RequestedAmountDop = decimal.Round(request.RequestedAmountDop, 2),
            CreatedAt = now,
            UpdatedAt = now
        };

        claim.StatusHistory.Add(new ClaimStatusHistory
        {
            ClaimId = claim.Id,
            FromStatus = null,
            ToStatus = ClaimStatus.Received,
            ChangedByUserId = currentUserId,
            ChangedByRole = currentUserRole,
            Notes = "Solicitud recibida en plataforma.",
            CreatedAt = now
        });

        await _claims.AddAsync(claim, ct);
        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = currentUserId,
            Action = "CLAIM_CREATED",
            Outcome = "SUCCESS",
            Resource = "/api/v1/claims",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"ClaimNumber={claim.ClaimNumber}; Type={claimType.ToCode()}; AmountDOP={claim.RequestedAmountDop}"
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        return ToDetailDto(claim);
    }

    public async Task<IReadOnlyList<ClaimSummaryDto>> GetMyClaimsAsync(Guid currentUserId, CancellationToken ct = default)
    {
        var claims = await _claims.ListByUserIdAsync(currentUserId, ct);
        return claims.Select(ToSummaryDto).ToList();
    }

    public async Task<ClaimDetailDto> GetClaimDetailAsync(Guid claimId, Guid currentUserId, string currentUserRole, CancellationToken ct = default)
    {
        var claim = await GetAuthorizedClaimAsync(claimId, currentUserId, currentUserRole, ct);
        return ToDetailDto(claim);
    }

    public async Task<IReadOnlyList<ClaimSummaryDto>> ListForBackofficeAsync(string? statusFilter, int take = 50, CancellationToken ct = default)
    {
        ClaimStatus? parsed = null;
        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            if (!ClaimEnumExtensions.TryParseStatus(statusFilter, out var s))
                throw new ValidationDomainException("Filtro de estado inválido.", "INVALID_STATUS_FILTER");
            parsed = s;
        }

        var claims = await _claims.ListForBackofficeAsync(parsed, take, ct);
        return claims.Select(ToSummaryDto).ToList();
    }

    public async Task<ClaimAttachmentDto> UploadAttachmentAsync(
        Guid claimId,
        FileUploadInput file,
        Guid currentUserId,
        string currentUserRole,
        RequestContext context,
        CancellationToken ct = default)
    {
        if (currentUserRole == RoleNames.Auditor)
            throw new ForbiddenDomainException("El rol AUDITOR tiene acceso de solo lectura.", "READ_ONLY_ROLE");

        var claim = await GetAuthorizedClaimAsync(claimId, currentUserId, currentUserRole, ct);

        if (!ClaimStateMachine.CanUploadAttachments(claim.Status))
            throw new ValidationDomainException("Solo se pueden adjuntar documentos cuando la solicitud está RECIBIDA u OBSERVADA.", "ATTACHMENTS_LOCKED");

        if (file.Content.Length == 0)
            throw new ValidationDomainException("El archivo está vacío.", "EMPTY_FILE");

        if (file.Content.Length > MaxAttachmentSizeBytes)
            throw new ValidationDomainException("El archivo supera el tamaño máximo permitido (5 MB).", "FILE_TOO_LARGE");

        if (!AllowedContentTypes.Contains(file.ContentType))
            throw new ValidationDomainException("Tipo de archivo no permitido. Usa PDF, JPG o PNG.", "UNSUPPORTED_MEDIA_TYPE");

        // Verificación real por magic bytes para evitar archivos ejecutables disfrazados de PDF/imagen.
        if (!HasValidMagicBytes(file.Content, file.ContentType))
            throw new ValidationDomainException("El contenido real del archivo no coincide con el tipo declarado.", "INVALID_FILE_SIGNATURE");

        var storageKey = await _fileStorage.SaveAsync(file.Content, file.ContentType, ct);
        var checksum = Convert.ToHexString(SHA256.HashData(file.Content)).ToLowerInvariant();
        var safeDisplayName = SanitizeDisplayFileName(file.FileName);

        var attachment = new ClaimAttachment
        {
            ClaimId = claim.Id,
            OriginalFileName = safeDisplayName,
            StorageKey = storageKey,
            ContentType = file.ContentType.ToLowerInvariant(),
            SizeBytes = file.Content.Length,
            Sha256Checksum = checksum,
            UploadedByUserId = currentUserId,
            UploadedAt = DateTimeOffset.UtcNow
        };

        claim.UpdatedAt = DateTimeOffset.UtcNow;
        await _claims.AddAttachmentAsync(attachment, ct);
        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = currentUserId,
            Action = "CLAIM_ATTACHMENT_UPLOADED",
            Outcome = "SUCCESS",
            Resource = $"/api/v1/claims/{claim.Id}/attachments",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"ClaimNumber={claim.ClaimNumber}; ContentType={attachment.ContentType}; Bytes={attachment.SizeBytes}; Sha256={checksum[..12]}"
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        return ToAttachmentDto(attachment);
    }

    public async Task<AttachmentDownloadUrlDto> CreateAttachmentDownloadUrlAsync(
        Guid claimId,
        Guid attachmentId,
        Guid currentUserId,
        string currentUserRole,
        RequestContext context,
        CancellationToken ct = default)
    {
        var claim = await GetAuthorizedClaimAsync(claimId, currentUserId, currentUserRole, ct);
        var attachment = claim.Attachments.FirstOrDefault(a => a.Id == attachmentId)
                         ?? throw new NotFoundDomainException("Adjunto no encontrado en esta solicitud.", "ATTACHMENT_NOT_FOUND");

        var (token, expiresAt) = _fileTokenService.CreateDownloadToken(attachment.Id, claim.Id, DownloadUrlTtl);

        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = currentUserId,
            Action = "CLAIM_ATTACHMENT_URL_ISSUED",
            Outcome = "SUCCESS",
            Resource = $"/api/v1/claims/{claim.Id}/attachments/{attachmentId}/download-url",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"ClaimNumber={claim.ClaimNumber}; ExpiresAt={expiresAt:O}"
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        return new AttachmentDownloadUrlDto(
            attachment.Id,
            attachment.OriginalFileName,
            $"/api/v1/claims/attachments/download?token={Uri.EscapeDataString(token)}",
            expiresAt
        );
    }

    public async Task<AttachmentFileResult> DownloadByTokenAsync(string token, RequestContext context, CancellationToken ct = default)
    {
        if (!_fileTokenService.TryValidateToken(token, out var claims) || claims is null)
        {
            await _auditLogs.AddAsync(new AuditLog
            {
                Action = "CLAIM_ATTACHMENT_DOWNLOAD",
                Outcome = "DENIED",
                Resource = "/api/v1/claims/attachments/download",
                CorrelationId = context.CorrelationId,
                IpAddress = context.IpAddress,
                Details = "Token firmado inválido o alterado."
            }, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            throw new UnauthorizedDomainException("El enlace de descarga no es válido.", "INVALID_DOWNLOAD_TOKEN");
        }

        if (DateTimeOffset.UtcNow > claims.ExpiresAt)
            throw new UnauthorizedDomainException("El enlace de descarga ha expirado. Solicita uno nuevo.", "DOWNLOAD_TOKEN_EXPIRED");

        var attachment = await _claims.GetAttachmentByIdAsync(claims.AttachmentId, ct)
                         ?? throw new NotFoundDomainException("Adjunto no encontrado.", "ATTACHMENT_NOT_FOUND");

        if (attachment.ClaimId != claims.ClaimId)
            throw new UnauthorizedDomainException("El token no corresponde al adjunto solicitado.", "INVALID_DOWNLOAD_TOKEN");

        var bytes = await _fileStorage.ReadAsync(attachment.StorageKey, ct)
                    ?? throw new NotFoundDomainException("Archivo no disponible en el almacenamiento privado.", "FILE_NOT_FOUND");

        return new AttachmentFileResult(bytes, attachment.ContentType, attachment.OriginalFileName);
    }

    public async Task<ClaimDetailDto> TransitionStatusAsync(
        Guid claimId,
        TransitionClaimRequest request,
        Guid actorUserId,
        string actorRole,
        RequestContext context,
        CancellationToken ct = default)
    {
        if (actorRole != RoleNames.Analista)
            throw new ForbiddenDomainException("Solo el rol ANALISTA puede resolver transiciones de estado.", "ANALYST_ONLY");

        if (!ClaimEnumExtensions.TryParseStatus(request.TargetStatus, out var targetStatus))
            throw new ValidationDomainException("Estado destino inválido.", "INVALID_STATUS");

        var claim = await _claims.GetByIdWithDetailsAsync(claimId, ct)
                    ?? throw new NotFoundDomainException("Solicitud no encontrada.", "CLAIM_NOT_FOUND");

        if (!ClaimStateMachine.CanTransition(claim.Status, targetStatus))
            throw new ConflictDomainException(
                $"Transición no permitida de {claim.Status.ToCode()} a {targetStatus.ToCode()}.",
                "INVALID_STATE_TRANSITION");

        if (targetStatus == ClaimStatus.Approved)
        {
            if (!request.ApprovedAmountDop.HasValue || request.ApprovedAmountDop.Value <= 0)
                throw new ValidationDomainException("Debes indicar un monto aprobado mayor que cero.", "APPROVED_AMOUNT_REQUIRED");

            if (request.ApprovedAmountDop.Value > claim.RequestedAmountDop)
                throw new ValidationDomainException("El monto aprobado no puede superar el monto solicitado.", "APPROVED_AMOUNT_EXCEEDS_REQUESTED");

            claim.ApprovedAmountDop = decimal.Round(request.ApprovedAmountDop.Value, 2);
        }

        if (targetStatus is ClaimStatus.Observed or ClaimStatus.Rejected && string.IsNullOrWhiteSpace(request.Notes))
            throw new ValidationDomainException("Debes incluir una justificación al observar o rechazar la solicitud.", "NOTES_REQUIRED");

        var previous = claim.Status;
        var now = DateTimeOffset.UtcNow;
        claim.Status = targetStatus;
        claim.ReviewerNotes = request.Notes?.Trim();
        claim.ReviewedByUserId = actorUserId;
        claim.UpdatedAt = now;
        if (targetStatus is ClaimStatus.Approved or ClaimStatus.Rejected)
            claim.ReviewedAt = now;

        var historyEntry = new ClaimStatusHistory
        {
            ClaimId = claim.Id,
            FromStatus = previous,
            ToStatus = targetStatus,
            ChangedByUserId = actorUserId,
            ChangedByRole = actorRole,
            Notes = request.Notes?.Trim(),
            CreatedAt = now
        };
        await _claims.AddStatusHistoryAsync(historyEntry, ct);

        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = actorUserId,
            Action = "CLAIM_STATUS_TRANSITIONED",
            Outcome = "SUCCESS",
            Resource = $"/api/v1/claims/{claim.Id}/transition",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"ClaimNumber={claim.ClaimNumber}; {previous.ToCode()}->{targetStatus.ToCode()}; ApprovedDOP={claim.ApprovedAmountDop}"
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        return ToDetailDto(claim);
    }

    public async Task<ClaimDetailDto> ResubmitClaimAsync(
        Guid claimId,
        ResubmitClaimRequest request,
        Guid currentUserId,
        string currentUserRole,
        RequestContext context,
        CancellationToken ct = default)
    {
        if (currentUserRole == RoleNames.Auditor)
            throw new ForbiddenDomainException("El rol AUDITOR tiene acceso de solo lectura.", "READ_ONLY_ROLE");

        var claim = await GetAuthorizedClaimAsync(claimId, currentUserId, currentUserRole, ct);

        if (claim.Status != ClaimStatus.Observed)
            throw new ConflictDomainException("Solo se pueden reenviar solicitudes en estado OBSERVADO.", "INVALID_STATE_TRANSITION");

        var now = DateTimeOffset.UtcNow;
        claim.Status = ClaimStatus.InReview;
        claim.UpdatedAt = now;

        await _claims.AddStatusHistoryAsync(new ClaimStatusHistory
        {
            ClaimId = claim.Id,
            FromStatus = ClaimStatus.Observed,
            ToStatus = ClaimStatus.InReview,
            ChangedByUserId = currentUserId,
            ChangedByRole = currentUserRole,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? "Reenviada por el afiliado con información actualizada." : request.Notes.Trim(),
            CreatedAt = now
        }, ct);

        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = currentUserId,
            Action = "CLAIM_RESUBMITTED",
            Outcome = "SUCCESS",
            Resource = $"/api/v1/claims/{claim.Id}/resubmit",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"ClaimNumber={claim.ClaimNumber}; OBSERVADO->EN_REVISION"
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        return ToDetailDto(claim);
    }

    private async Task<MedicalClaim> GetAuthorizedClaimAsync(Guid claimId, Guid currentUserId, string currentUserRole, CancellationToken ct)
    {
        var claim = await _claims.GetByIdWithDetailsAsync(claimId, ct)
                    ?? throw new NotFoundDomainException("Solicitud no encontrada.", "CLAIM_NOT_FOUND");

        var isStaff = currentUserRole is RoleNames.Analista or RoleNames.Auditor;
        if (!isStaff && claim.UserId != currentUserId)
            throw new ForbiddenDomainException("No tienes permiso para acceder a esta solicitud.", "CLAIM_ACCESS_DENIED");

        return claim;
    }

    private static bool HasValidMagicBytes(byte[] bytes, string contentType)
    {
        if (bytes.Length < 4) return false;

        return contentType.ToLowerInvariant() switch
        {
            // %PDF-
            "application/pdf" => bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46,
            // FF D8 FF
            "image/jpeg" => bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
            // 89 50 4E 47
            "image/png" => bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47,
            _ => false
        };
    }

    private static string SanitizeDisplayFileName(string rawName)
    {
        var name = Path.GetFileName(rawName ?? "documento");
        var cleaned = new string(name.Where(ch => char.IsLetterOrDigit(ch) || ch is '.' or '-' or '_' or ' ').ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "documento" : cleaned[..Math.Min(cleaned.Length, 100)];
    }

    private static ClaimSummaryDto ToSummaryDto(MedicalClaim c) => new(
        c.Id,
        c.ClaimNumber,
        c.PolicyId,
        c.Policy.PolicyNumber,
        c.User.FullName,
        c.Dependent?.FullName,
        c.Type.ToCode(),
        c.Status.ToCode(),
        c.ProviderName,
        c.RequestedAmountDop,
        c.ApprovedAmountDop,
        c.Attachments.Count,
        c.CreatedAt,
        c.UpdatedAt
    );

    private static ClaimDetailDto ToDetailDto(MedicalClaim c) => new(
        c.Id,
        c.ClaimNumber,
        c.PolicyId,
        c.Policy.PolicyNumber,
        c.User.FullName,
        UserMappingHelper.MaskDocumentId(c.User.DocumentId),
        c.DependentId,
        c.Dependent?.FullName,
        c.Type.ToCode(),
        c.Status.ToCode(),
        c.ProviderName,
        c.ProcedureSummary,
        c.RequestedAmountDop,
        c.ApprovedAmountDop,
        c.ReviewerNotes,
        c.ReviewedByUserId,
        c.CreatedAt,
        c.UpdatedAt,
        c.ReviewedAt,
        c.Attachments.OrderByDescending(a => a.UploadedAt).Select(ToAttachmentDto).ToList(),
        c.StatusHistory.OrderBy(h => h.CreatedAt).Select(h => new ClaimStatusHistoryDto(
            h.Id,
            h.FromStatus?.ToCode(),
            h.ToStatus.ToCode(),
            h.ChangedByUserId,
            h.ChangedByRole,
            h.Notes,
            h.CreatedAt
        )).ToList()
    );

    private static ClaimAttachmentDto ToAttachmentDto(ClaimAttachment a) => new(
        a.Id,
        a.OriginalFileName,
        a.ContentType,
        a.SizeBytes,
        a.Sha256Checksum,
        a.UploadedAt
    );
}
