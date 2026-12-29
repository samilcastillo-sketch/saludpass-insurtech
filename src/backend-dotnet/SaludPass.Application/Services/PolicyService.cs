using SaludPass.Application.DTOs;
using SaludPass.Application.Interfaces;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;
using SaludPass.Domain.Exceptions;

namespace SaludPass.Application.Services;

public interface IPolicyService
{
    Task<IReadOnlyList<PolicySummaryDto>> GetMyPoliciesAsync(Guid currentUserId, CancellationToken ct = default);
    Task<PolicyDetailDto> GetPolicyDetailAsync(Guid policyId, Guid currentUserId, string currentUserRole, CancellationToken ct = default);
    Task<DependentDto> AddDependentAsync(Guid policyId, AddDependentRequest request, Guid currentUserId, string currentUserRole, RequestContext context, CancellationToken ct = default);
    Task RemoveDependentAsync(Guid policyId, Guid dependentId, Guid currentUserId, string currentUserRole, RequestContext context, CancellationToken ct = default);
    Task<DigitalCardDto> GetDigitalCardAsync(Guid policyId, Guid currentUserId, string currentUserRole, RequestContext context, CancellationToken ct = default);
    Task<VerifyCardResponse> VerifyDigitalCardAsync(VerifyCardRequest request, Guid verifierUserId, RequestContext context, CancellationToken ct = default);
    Task<IReadOnlyList<PolicySummaryDto>> ListAllForBackofficeAsync(int take = 50, CancellationToken ct = default);
}

public class PolicyService : IPolicyService
{
    private static readonly TimeSpan DefaultOfflineCardTtl = TimeSpan.FromHours(72);

    private readonly IPolicyRepository _policies;
    private readonly IAuditLogRepository _auditLogs;
    private readonly IDigitalCardTokenService _cardTokenService;
    private readonly IUnitOfWork _unitOfWork;

    public PolicyService(
        IPolicyRepository policies,
        IAuditLogRepository auditLogs,
        IDigitalCardTokenService cardTokenService,
        IUnitOfWork unitOfWork)
    {
        _policies = policies;
        _auditLogs = auditLogs;
        _cardTokenService = cardTokenService;
        _unitOfWork = unitOfWork;
    }

    public async Task<IReadOnlyList<PolicySummaryDto>> GetMyPoliciesAsync(Guid currentUserId, CancellationToken ct = default)
    {
        var policies = await _policies.ListByUserIdAsync(currentUserId, ct);
        return policies.Select(ToSummaryDto).ToList();
    }

    public async Task<PolicyDetailDto> GetPolicyDetailAsync(Guid policyId, Guid currentUserId, string currentUserRole, CancellationToken ct = default)
    {
        var policy = await GetAuthorizedPolicyAsync(policyId, currentUserId, currentUserRole, ct);
        return ToDetailDto(policy);
    }

    public async Task<DependentDto> AddDependentAsync(
        Guid policyId,
        AddDependentRequest request,
        Guid currentUserId,
        string currentUserRole,
        RequestContext context,
        CancellationToken ct = default)
    {
        if (currentUserRole == RoleNames.Auditor)
            throw new ForbiddenDomainException("El rol AUDITOR tiene acceso de solo lectura.", "READ_ONLY_ROLE");

        var policy = await GetAuthorizedPolicyAsync(policyId, currentUserId, currentUserRole, ct);

        if (policy.Status != PolicyStatus.Active)
            throw new ValidationDomainException("Solo se pueden agregar dependientes a una póliza activa.", "POLICY_NOT_ACTIVE");

        if (!PolicyEnumExtensions.TryParseRelationship(request.Relationship, out var relationship))
            throw new ValidationDomainException("Parentesco inválido. Valores permitidos: CONYUGE, HIJO, PADRE, MADRE.", "INVALID_RELATIONSHIP");

        var activeDependents = policy.Dependents.Where(d => d.IsActive).ToList();
        if (activeDependents.Count >= policy.Plan.MaxDependents)
            throw new ConflictDomainException($"El plan {policy.Plan.Name} permite un máximo de {policy.Plan.MaxDependents} dependientes activos.", "MAX_DEPENDENTS_REACHED");

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (request.BirthDate > today)
            throw new ValidationDomainException("La fecha de nacimiento no puede estar en el futuro.", "INVALID_BIRTH_DATE");

        string? normalizedDoc = null;
        if (!string.IsNullOrWhiteSpace(request.DocumentId))
        {
            normalizedDoc = UserMappingHelper.NormalizeDocumentId(request.DocumentId);
            if (normalizedDoc.Length != 11)
                throw new ValidationDomainException("La cédula del dependiente debe contener exactamente 11 dígitos.", "INVALID_DOCUMENT_ID");

            if (activeDependents.Any(d => d.DocumentId == normalizedDoc))
                throw new ConflictDomainException("Este dependiente ya se encuentra activo en la póliza.", "DEPENDENT_ALREADY_EXISTS");
        }

        var nextSequence = policy.Dependents.Count + 1;
        var dependent = new Dependent
        {
            PolicyId = policy.Id,
            FullName = request.FullName.Trim(),
            DocumentId = normalizedDoc,
            Relationship = relationship,
            BirthDate = request.BirthDate,
            MemberCardCode = $"{policy.MemberCardCode}-D{nextSequence:00}",
            IsActive = true
        };

        await _policies.AddDependentAsync(dependent, ct);

        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = currentUserId,
            Action = "POLICY_DEPENDENT_ADDED",
            Outcome = "SUCCESS",
            Resource = $"/api/v1/policies/{policy.Id}/dependents",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"PolicyNumber={policy.PolicyNumber}; Relationship={relationship.ToCode()}; CardCode={dependent.MemberCardCode}"
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        return ToDependentDto(dependent);
    }

    public async Task RemoveDependentAsync(
        Guid policyId,
        Guid dependentId,
        Guid currentUserId,
        string currentUserRole,
        RequestContext context,
        CancellationToken ct = default)
    {
        if (currentUserRole == RoleNames.Auditor)
            throw new ForbiddenDomainException("El rol AUDITOR tiene acceso de solo lectura.", "READ_ONLY_ROLE");

        var policy = await GetAuthorizedPolicyAsync(policyId, currentUserId, currentUserRole, ct);
        var dependent = policy.Dependents.FirstOrDefault(d => d.Id == dependentId && d.IsActive)
                        ?? throw new NotFoundDomainException("Dependiente activo no encontrado en esta póliza.", "DEPENDENT_NOT_FOUND");

        // Borrado lógico (soft-delete) para conservar trazabilidad e historial de auditoría.
        dependent.IsActive = false;
        dependent.RemovedAt = DateTimeOffset.UtcNow;

        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = currentUserId,
            Action = "POLICY_DEPENDENT_REMOVED",
            Outcome = "SUCCESS",
            Resource = $"/api/v1/policies/{policy.Id}/dependents/{dependentId}",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"PolicyNumber={policy.PolicyNumber}; CardCode={dependent.MemberCardCode}"
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<DigitalCardDto> GetDigitalCardAsync(
        Guid policyId,
        Guid currentUserId,
        string currentUserRole,
        RequestContext context,
        CancellationToken ct = default)
    {
        var policy = await GetAuthorizedPolicyAsync(policyId, currentUserId, currentUserRole, ct);

        var (qrPayload, verificationCode, issuedAt, offlineValidUntil) = _cardTokenService.SignCard(policy, DefaultOfflineCardTtl);
        var dependentNames = policy.Dependents
            .Where(d => d.IsActive)
            .OrderBy(d => d.CreatedAt)
            .Select(d => d.FullName)
            .ToList();

        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = currentUserId,
            Action = "DIGITAL_CARD_ISSUED",
            Outcome = "SUCCESS",
            Resource = $"/api/v1/policies/{policy.Id}/digital-card",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"PolicyNumber={policy.PolicyNumber}; VerificationCode={verificationCode}"
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        return new DigitalCardDto(
            policy.Id,
            policy.PolicyNumber,
            policy.MemberCardCode,
            policy.User.FullName,
            UserMappingHelper.MaskDocumentId(policy.User.DocumentId),
            policy.Plan.Name,
            policy.Plan.CoverageType,
            policy.Plan.CopayPercent,
            policy.Status.ToCode(),
            policy.EndDate,
            dependentNames,
            qrPayload,
            verificationCode,
            issuedAt,
            offlineValidUntil
        );
    }

    public async Task<VerifyCardResponse> VerifyDigitalCardAsync(
        VerifyCardRequest request,
        Guid verifierUserId,
        RequestContext context,
        CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;

        if (!_cardTokenService.TryVerifySignature(request.QrPayload, out var claims, out var reasonCode) || claims is null)
        {
            await LogCardVerificationAsync(verifierUserId, "DENIED", context, $"Reason={reasonCode}", ct);
            return new VerifyCardResponse(false, reasonCode, "El código QR del carnet no es válido o fue alterado.", null, null, null, null, null, null, now);
        }

        if (now > claims.ExpiresAt)
        {
            await LogCardVerificationAsync(verifierUserId, "DENIED", context, $"Reason=CARD_EXPIRED; Policy={claims.PolicyNumber}", ct);
            return new VerifyCardResponse(false, "CARD_EXPIRED", "El carnet offline expiró. El afiliado debe sincronizarlo nuevamente.", claims.PolicyNumber, claims.MemberCardCode, null, null, null, claims.ExpiresAt, now);
        }

        var policy = await _policies.GetByIdWithDetailsAsync(claims.PolicyId, ct);
        if (policy is null)
        {
            await LogCardVerificationAsync(verifierUserId, "DENIED", context, $"Reason=POLICY_NOT_FOUND; Policy={claims.PolicyNumber}", ct);
            return new VerifyCardResponse(false, "POLICY_NOT_FOUND", "La póliza referenciada no existe.", claims.PolicyNumber, claims.MemberCardCode, null, null, null, claims.ExpiresAt, now);
        }

        if (!policy.IsCurrentlyValid(now))
        {
            await LogCardVerificationAsync(verifierUserId, "DENIED", context, $"Reason=POLICY_NOT_ACTIVE; Policy={policy.PolicyNumber}; Status={policy.Status.ToCode()}", ct);
            return new VerifyCardResponse(false, "POLICY_NOT_ACTIVE", "La póliza no se encuentra vigente actualmente.", policy.PolicyNumber, policy.MemberCardCode, policy.User.FullName, policy.Plan.Name, policy.Status.ToCode(), claims.ExpiresAt, now);
        }

        await LogCardVerificationAsync(verifierUserId, "SUCCESS", context, $"Policy={policy.PolicyNumber}", ct);
        return new VerifyCardResponse(true, "VALID", "Carnet digital verificado y póliza vigente.", policy.PolicyNumber, policy.MemberCardCode, policy.User.FullName, policy.Plan.Name, policy.Status.ToCode(), claims.ExpiresAt, now);
    }

    public async Task<IReadOnlyList<PolicySummaryDto>> ListAllForBackofficeAsync(int take = 50, CancellationToken ct = default)
    {
        var policies = await _policies.ListAllWithDetailsAsync(take, ct);
        return policies.Select(ToSummaryDto).ToList();
    }

    /// <summary>
    /// Control estricto contra IDOR / BOLA: un AFILIADO solo puede consultar o modificar sus propias pólizas.
    /// </summary>
    private async Task<Policy> GetAuthorizedPolicyAsync(Guid policyId, Guid currentUserId, string currentUserRole, CancellationToken ct)
    {
        var policy = await _policies.GetByIdWithDetailsAsync(policyId, ct)
                     ?? throw new NotFoundDomainException("Póliza no encontrada.", "POLICY_NOT_FOUND");

        var isStaff = currentUserRole is RoleNames.Analista or RoleNames.Auditor;
        if (!isStaff && policy.UserId != currentUserId)
            throw new ForbiddenDomainException("No tienes permiso para acceder a esta póliza.", "POLICY_ACCESS_DENIED");

        return policy;
    }

    private async Task LogCardVerificationAsync(Guid verifierUserId, string outcome, RequestContext context, string details, CancellationToken ct)
    {
        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = verifierUserId,
            Action = "DIGITAL_CARD_VERIFIED",
            Outcome = outcome,
            Resource = "/api/v1/cards/verify",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = details
        }, ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    private static PolicySummaryDto ToSummaryDto(Policy policy) => new(
        policy.Id,
        policy.PolicyNumber,
        policy.MemberCardCode,
        policy.User.FullName,
        policy.Status.ToCode(),
        policy.Plan.Name,
        policy.Plan.Code,
        policy.Plan.CoverageType,
        policy.Plan.MonthlyPremiumDop,
        policy.Plan.AnnualCoverageLimitDop,
        policy.Plan.CopayPercent,
        policy.Dependents.Count(d => d.IsActive),
        policy.Plan.MaxDependents,
        policy.StartDate,
        policy.EndDate
    );

    private static PolicyDetailDto ToDetailDto(Policy policy) => new(
        policy.Id,
        policy.PolicyNumber,
        policy.MemberCardCode,
        policy.User.FullName,
        UserMappingHelper.MaskDocumentId(policy.User.DocumentId),
        policy.Status.ToCode(),
        new PlanDto(
            policy.Plan.Id,
            policy.Plan.Code,
            policy.Plan.Name,
            policy.Plan.CoverageType,
            policy.Plan.MonthlyPremiumDop,
            policy.Plan.AnnualCoverageLimitDop,
            policy.Plan.CopayPercent,
            policy.Plan.MaxDependents,
            policy.Plan.Description
        ),
        policy.StartDate,
        policy.EndDate,
        policy.Dependents
            .OrderByDescending(d => d.IsActive)
            .ThenBy(d => d.CreatedAt)
            .Select(ToDependentDto)
            .ToList()
    );

    private static DependentDto ToDependentDto(Dependent dependent) => new(
        dependent.Id,
        dependent.FullName,
        dependent.DocumentId is null ? null : UserMappingHelper.MaskDocumentId(dependent.DocumentId),
        dependent.Relationship.ToCode(),
        dependent.BirthDate,
        dependent.MemberCardCode,
        dependent.IsActive,
        dependent.CreatedAt
    );
}
