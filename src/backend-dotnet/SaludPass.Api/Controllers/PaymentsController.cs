using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludPass.Api.Middleware;
using SaludPass.Application.DTOs;
using SaludPass.Application.Services;

namespace SaludPass.Api.Controllers;

/// <summary>
/// Pagos de prima mensual con idempotencia estricta (Idempotency-Key),
/// monto autoritativo desde servidor, higiene PCI-DSS y recibo oficial en PDF.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class PaymentsController : ControllerBase
{
    public const string IdempotencyHeaderName = "Idempotency-Key";
    public const string IdempotentReplayHeaderName = "X-Idempotent-Replay";

    private readonly IPaymentService _paymentService;

    public PaymentsController(IPaymentService paymentService) => _paymentService = paymentService;

    /// <summary>
    /// Procesa el pago de prima mensual. Requiere la cabecera Idempotency-Key.
    /// Retorna 201 Created en el primer cobro y 200 OK + X-Idempotent-Replay: true en reintentos seguros.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(PaymentReceiptDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(PaymentReceiptDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PaymentReceiptDto>> Create([FromBody] CreatePaymentRequest request, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        var idempotencyKey = Request.Headers[IdempotencyHeaderName].FirstOrDefault();
        var result = await _paymentService.ProcessPremiumPaymentAsync(
            request,
            idempotencyKey,
            userId,
            role,
            BuildRequestContext(),
            ct);

        if (result.IsIdempotentReplay)
        {
            Response.Headers[IdempotentReplayHeaderName] = "true";
            return Ok(result.Receipt);
        }

        Response.Headers[IdempotentReplayHeaderName] = "false";
        return StatusCode(StatusCodes.Status201Created, result.Receipt);
    }

    /// <summary>
    /// Lista el historial de pagos del afiliado autenticado.
    /// </summary>
    [HttpGet("my")]
    [ProducesResponseType(typeof(IReadOnlyList<PaymentReceiptDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PaymentReceiptDto>>> GetMyPayments(CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out _))
            return Unauthorized();

        var list = await _paymentService.GetMyPaymentsAsync(userId, ct);
        return Ok(list);
    }

    /// <summary>
    /// Obtiene el detalle de un comprobante de pago (anti-IDOR).
    /// </summary>
    [HttpGet("{paymentId:guid}")]
    [ProducesResponseType(typeof(PaymentReceiptDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PaymentReceiptDto>> GetReceipt(Guid paymentId, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        var receipt = await _paymentService.GetReceiptAsync(paymentId, userId, role, ct);
        return Ok(receipt);
    }

    /// <summary>
    /// Descarga el comprobante oficial de pago en formato PDF 1.4.
    /// </summary>
    [HttpGet("{paymentId:guid}/receipt.pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadReceiptPdf(Guid paymentId, CancellationToken ct)
    {
        if (!TryGetUserContext(out var userId, out var role))
            return Unauthorized();

        var pdf = await _paymentService.GetReceiptPdfAsync(paymentId, userId, role, ct);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(pdf.Content, "application/pdf", pdf.FileName);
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
