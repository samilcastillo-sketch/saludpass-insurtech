using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludPass.Api.Middleware;
using SaludPass.Application.DTOs;
using SaludPass.Application.Services;
using SaludPass.Domain.Enums;

namespace SaludPass.Api.Controllers;

/// <summary>
/// Verificación criptográfica de carnets digitales QR para recepción médica/farmacias.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize(Roles = $"{RoleNames.Analista},{RoleNames.Auditor}")]
public class CardsController : ControllerBase
{
    private readonly IPolicyService _policyService;

    public CardsController(IPolicyService policyService) => _policyService = policyService;

    /// <summary>
    /// Valida la firma HMAC-SHA256, expiración y vigencia real de la póliza detrás de un código QR.
    /// </summary>
    [HttpPost("verify")]
    [ProducesResponseType(typeof(VerifyCardResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<VerifyCardResponse>> Verify([FromBody] VerifyCardRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var verifierUserId))
            return Unauthorized();

        var context = new RequestContext(
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            HttpContext.Items[CorrelationIdMiddleware.HeaderName]?.ToString());

        var result = await _policyService.VerifyDigitalCardAsync(request, verifierUserId, context, ct);
        return Ok(result);
    }
}
