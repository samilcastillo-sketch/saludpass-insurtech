using System.ComponentModel.DataAnnotations;

namespace SaludPass.Application.DTOs;

/// <summary>
/// Petición de pago de prima mensual.
/// El monto NUNCA se acepta del cliente; siempre se toma del plan vigente en servidor.
/// Por higiene PCI-DSS solo se reciben los últimos 4 dígitos de la tarjeta.
/// </summary>
public record CreatePaymentRequest(
    [Required] Guid PolicyId,
    [Range(2020, 2100)] int PeriodYear,
    [Range(1, 12)] int PeriodMonth,
    [Required, MaxLength(20)] string PaymentMethod, // TARJETA | TRANSFERENCIA
    [MaxLength(4)] string? CardLast4
);

public record PaymentReceiptDto(
    Guid Id,
    string ReceiptNumber,
    Guid PolicyId,
    string PolicyNumber,
    string PlanName,
    string HolderName,
    string HolderMaskedDocumentId,
    decimal AmountDop,
    string Currency,
    int PeriodYear,
    int PeriodMonth,
    string PaymentMethod,
    string MaskedInstrument,
    string Status,
    string GatewayReference,
    string IdempotencyKey,
    DateTimeOffset PaidAt
);

public record PaymentExecutionResult(
    PaymentReceiptDto Receipt,
    bool IsIdempotentReplay
);

public record PdfReceiptFile(
    byte[] Content,
    string FileName
);
