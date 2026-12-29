using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludPass.Api.Middleware;
using SaludPass.Application.DTOs;
using SaludPass.Application.Services;

namespace SaludPass.Api.Controllers;

/// <summary>
/// Gestión de pólizas, dependientes y carnet digital QR verificable (Fase 2).
/// Incluye protección estricta contra IDOR: un AFILIADO solo accede a sus propias pólizas.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class PoliciesController : ControllerBase
{
    private readonly IPolicyService _policyService;

    public PoliciesController(IPolicyService policyService) => _policyService = policyService;

    /// <summary>
    /// Lista las pólizas del usuario autenticado.
    /// </summary>
    [HttpGet("my")]
    [ProducesResponseType(typeof(IReadOnlyList<PolicySummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PolicySummaryDto>>> GetMyPolicies(CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out _))
            return Unauthorized();

        var policies = await _policyService.GetMyPoliciesAsync(userId, ct);
        return Ok(policies);
    }

    /// <summary>
    /// Obtiene el detalle completo de una póliza con su plan y dependientes.
    /// </summary>
    [HttpGet("{policyId:guid}")]
    [ProducesResponseType(typeof(PolicyDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PolicyDetailDto>> GetDetail(Guid policyId, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        var detail = await _policyService.GetPolicyDetailAsync(policyId, userId, role, ct);
        return Ok(detail);
    }

    /// <summary>
    /// Agrega un dependiente a una póliza activa respetando el límite del plan.
    /// </summary>
    [HttpPost("{policyId:guid}/dependents")]
    [ProducesResponseType(typeof(DependentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DependentDto>> AddDependent(Guid policyId, [FromBody] AddDependentRequest request, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        var dependent = await _policyService.AddDependentAsync(policyId, request, userId, role, BuildRequestContext(), ct);
        return StatusCode(StatusCodes.Status201Created, dependent);
    }

    /// <summary>
    /// Desactiva un dependiente (borrado lógico auditable).
    /// </summary>
    [HttpDelete("{policyId:guid}/dependents/{dependentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveDependent(Guid policyId, Guid dependentId, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        await _policyService.RemoveDependentAsync(policyId, dependentId, userId, role, BuildRequestContext(), ct);
        return NoContent();
    }

    /// <summary>
    /// Emite el carnet digital firmado con HMAC-SHA256 listo para caché offline (72h).
    /// </summary>
    [HttpGet("{policyId:guid}/digital-card")]
    [ProducesResponseType(typeof(DigitalCardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DigitalCardDto>> GetDigitalCard(Guid policyId, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        var card = await _policyService.GetDigitalCardAsync(policyId, userId, role, BuildRequestContext(), ct);
        return Ok(card);
    }

    private bool TryGetUserContext(out Guid userId, out string role)
    {
        role = User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId) && !string.IsNullOrEmpty(role);
    }

    private RequestContext BuildRequestContext() => new(
        HttpContext.Connection.RemoteIpAddress?.ToString(),
        HttpContext.Items[CorrelationIdMiddleware.HeaderName]?.ToString()
    );
}
