using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludPass.Api.Middleware;
using SaludPass.Application.DTOs;
using SaludPass.Application.Services;
using SaludPass.Domain.Enums;

namespace SaludPass.Api.Controllers;

/// <summary>
/// Gestión de autorizaciones médicas y reembolsos (Fase 3):
/// máquina de estados finita, subida privada validada por magic bytes y URLs firmadas.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class ClaimsController : ControllerBase
{
    private readonly IClaimService _claimService;

    public ClaimsController(IClaimService claimService) => _claimService = claimService;

    /// <summary>
    /// Abre una nueva solicitud de autorización médica o reembolso (estado inicial RECIBIDO).
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(ClaimDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ClaimDetailDto>> Create([FromBody] CreateClaimRequest request, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        var created = await _claimService.CreateClaimAsync(request, userId, role, BuildRequestContext(), ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>
    /// Lista las solicitudes propias del afiliado autenticado.
    /// </summary>
    [HttpGet("my")]
    [ProducesResponseType(typeof(IReadOnlyList<ClaimSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ClaimSummaryDto>>> GetMyClaims(CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out _))
            return Unauthorized();

        var list = await _claimService.GetMyClaimsAsync(userId, ct);
        return Ok(list);
    }

    /// <summary>
    /// Obtiene el detalle, adjuntos e historial inmutable de una solicitud (anti-IDOR).
    /// </summary>
    [HttpGet("{claimId:guid}")]
    [ProducesResponseType(typeof(ClaimDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClaimDetailDto>> GetDetail(Guid claimId, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        var detail = await _claimService.GetClaimDetailAsync(claimId, userId, role, ct);
        return Ok(detail);
    }

    /// <summary>
    /// Sube una factura o indicación médica (PDF, JPG o PNG, máx. 5 MB) validada por magic bytes.
    /// </summary>
    [HttpPost("{claimId:guid}/attachments")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(ClaimAttachmentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ClaimAttachmentDto>> UploadAttachment(Guid claimId, IFormFile file, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        if (file is null || file.Length == 0)
            return BadRequest(new ProblemDetails { Status = 400, Title = "EMPTY_FILE", Detail = "Debes adjuntar un archivo válido." });

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);

        var input = new FileUploadInput(file.FileName, file.ContentType ?? string.Empty, ms.ToArray());
        var attachment = await _claimService.UploadAttachmentAsync(claimId, input, userId, role, BuildRequestContext(), ct);
        return StatusCode(StatusCodes.Status201Created, attachment);
    }

    /// <summary>
    /// Emite una URL firmada temporal (5 min) estilo S3 Pre-Signed URL para descargar un adjunto privado.
    /// </summary>
    [HttpGet("{claimId:guid}/attachments/{attachmentId:guid}/download-url")]
    [ProducesResponseType(typeof(AttachmentDownloadUrlDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AttachmentDownloadUrlDto>> GetDownloadUrl(Guid claimId, Guid attachmentId, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        var signed = await _claimService.CreateAttachmentDownloadUrlAsync(claimId, attachmentId, userId, role, BuildRequestContext(), ct);
        return Ok(signed);
    }

    /// <summary>
    /// Descarga un adjunto privado validando exclusivamente el token firmado temporal (HMAC-SHA256).
    /// </summary>
    [HttpGet("attachments/download")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadByToken([FromQuery] string token, CancellationToken ct)
    {
        var file = await _claimService.DownloadByTokenAsync(token, BuildRequestContext(), ct);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>
    /// Permite al afiliado reenviar una solicitud en estado OBSERVADO hacia EN_REVISION.
    /// </summary>
    [HttpPost("{claimId:guid}/resubmit")]
    [ProducesResponseType(typeof(ClaimDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ClaimDetailDto>> Resubmit(Guid claimId, [FromBody] ResubmitClaimRequest request, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        var updated = await _claimService.ResubmitClaimAsync(claimId, request, userId, role, BuildRequestContext(), ct);
        return Ok(updated);
    }

    /// <summary>
    /// Transiciona el estado de una solicitud siguiendo la máquina de estados finita (solo ANALISTA).
    /// </summary>
    [HttpPost("{claimId:guid}/transition")]
    [Authorize(Roles = RoleNames.Analista)]
    [ProducesResponseType(typeof(ClaimDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ClaimDetailDto>> Transition(Guid claimId, [FromBody] TransitionClaimRequest request, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        var updated = await _claimService.TransitionStatusAsync(claimId, request, userId, role, BuildRequestContext(), ct);
        return Ok(updated);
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
