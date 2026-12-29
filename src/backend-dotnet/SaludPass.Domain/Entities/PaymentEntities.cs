using SaludPass.Domain.Enums;

namespace SaludPass.Domain.Entities;

public class PremiumPayment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ReceiptNumber { get; set; } = string.Empty; // Ej: REC-2026-000001

    public Guid PolicyId { get; set; }
    public Policy Policy { get; set; } = null!;

    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public decimal AmountDop { get; set; }
    public string Currency { get; set; } = "DOP";

    public int PeriodYear { get; set; }
    public int PeriodMonth { get; set; }

    /// <summary>
    /// Clave única enviada por el cliente (Idempotency-Key) para evitar cobros duplicados ante reintentos.
    /// </summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    /// Huella SHA-256 canónica de la petición original para detectar reutilización maliciosa o errónea de la clave.
    /// </summary>
    public string RequestFingerprint { get; set; } = string.Empty;

    public PaymentMethod PaymentMethod { get; set; }

    /// <summary>
    /// Solo últimos 4 dígitos o referencia enmascarada (PCI-DSS: nunca almacenar PAN ni CVV).
    /// </summary>
    public string MaskedInstrument { get; set; } = string.Empty;

    public PaymentStatus Status { get; set; } = PaymentStatus.Completed;
    public string GatewayReference { get; set; } = string.Empty;

    public DateTimeOffset PaidAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
