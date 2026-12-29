using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludPass.Application.DTOs;
using SaludPass.Application.Interfaces;
using SaludPass.Application.Services;
using SaludPass.Domain.Enums;

namespace SaludPass.Api.Controllers;

/// <summary>
/// Endpoints administrativos protegidos por RBAC (Fase 1 y 2).
/// Demuestra separación estricta de privilegios entre AFILIADO, ANALISTA y AUDITOR.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class BackofficeController : ControllerBase
{
    private readonly IUserRepository _users;
    private readonly IPolicyRepository _policies;
    private readonly IPolicyService _policyService;
    private readonly IClaimService _claimService;
    private readonly IPaymentService _paymentService;
    private readonly IAuditLogRepository _auditLogs;

    public BackofficeController(
        IUserRepository users,
        IPolicyRepository policies,
        IPolicyService policyService,
        IClaimService claimService,
        IPaymentService paymentService,
        IAuditLogRepository auditLogs)
    {
        _users = users;
        _policies = policies;
        _policyService = policyService;
        _claimService = claimService;
        _paymentService = paymentService;
        _auditLogs = auditLogs;
    }

    /// <summary>
    /// Resumen operativo accesible solo para roles ANALISTA y AUDITOR.
    /// </summary>
    [HttpGet("overview")]
    [Authorize(Roles = $"{RoleNames.Analista},{RoleNames.Auditor}")]
    [ProducesResponseType(typeof(AnalystOverviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AnalystOverviewDto>> GetOverview(CancellationToken ct)
    {
        var (affiliates, activeUsers) = await _users.GetCountsAsync(ct);
        var (totalPolicies, activeDependents) = await _policies.GetPolicyCountsAsync(ct);
        var recentEvents = await _auditLogs.CountRecentAsync(TimeSpan.FromHours(24), ct);

        return Ok(new AnalystOverviewDto(
            affiliates,
            activeUsers,
            totalPolicies,
            activeDependents,
            recentEvents,
            "Panel operativo Fase 2 activo: pólizas, dependientes y verificación QR."
        ));
    }

    /// <summary>
    /// Listado global de pólizas para supervisión operativa (ANALISTA o AUDITOR).
    /// </summary>
    [HttpGet("policies")]
    [Authorize(Roles = $"{RoleNames.Analista},{RoleNames.Auditor}")]
    [ProducesResponseType(typeof(IReadOnlyList<PolicySummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<PolicySummaryDto>>> ListPolicies([FromQuery] int take = 50, CancellationToken ct = default)
    {
        var list = await _policyService.ListAllForBackofficeAsync(take, ct);
        return Ok(list);
    }

    /// <summary>
    /// Listado global de solicitudes de autorización médica y reembolsos (ANALISTA o AUDITOR).
    /// </summary>
    [HttpGet("claims")]
    [Authorize(Roles = $"{RoleNames.Analista},{RoleNames.Auditor}")]
    [ProducesResponseType(typeof(IReadOnlyList<ClaimSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<ClaimSummaryDto>>> ListClaims(
        [FromQuery] string? status = null,
        [FromQuery] int take = 50,
        CancellationToken ct = default)
    {
        var list = await _claimService.ListForBackofficeAsync(status, take, ct);
        return Ok(list);
    }

    /// <summary>
    /// Listado global de pagos de prima procesados (ANALISTA o AUDITOR).
    /// </summary>
    [HttpGet("payments")]
    [Authorize(Roles = $"{RoleNames.Analista},{RoleNames.Auditor}")]
    [ProducesResponseType(typeof(IReadOnlyList<PaymentReceiptDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<PaymentReceiptDto>>> ListPayments([FromQuery] int take = 50, CancellationToken ct = default)
    {
        var list = await _paymentService.ListAllForBackofficeAsync(take, ct);
        return Ok(list);
    }

    /// <summary>
    /// Listado de usuarios registrados con cédula enmascarada (ANALISTA o AUDITOR).
    /// </summary>
    [HttpGet("users")]
    [Authorize(Roles = $"{RoleNames.Analista},{RoleNames.Auditor}")]
    [ProducesResponseType(typeof(IReadOnlyList<UserProfileDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<UserProfileDto>>> ListUsers([FromQuery] int take = 50, CancellationToken ct = default)
    {
        var users = await _users.ListAsync(take, ct);
        return Ok(users.Select(u => u.ToProfileDto()).ToList());
    }

    /// <summary>
    /// Bitácora de auditoría de seguridad accesible exclusivamente para el rol AUDITOR.
    /// </summary>
    [HttpGet("audit-logs")]
    [Authorize(Roles = RoleNames.Auditor)]
    [ProducesResponseType(typeof(IReadOnlyList<AuditLogDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AuditLogDto>>> ListAuditLogs([FromQuery] int take = 50, CancellationToken ct = default)
    {
        var logs = await _auditLogs.ListRecentAsync(take, ct);
        return Ok(logs.Select(l => l.ToDto()).ToList());
    }
}
