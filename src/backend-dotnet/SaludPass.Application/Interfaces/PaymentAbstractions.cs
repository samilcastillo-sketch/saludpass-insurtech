using SaludPass.Application.DTOs;
using SaludPass.Domain.Entities;

namespace SaludPass.Application.Interfaces;

public interface IPaymentRepository
{
    Task<PremiumPayment?> GetByIdWithDetailsAsync(Guid paymentId, CancellationToken ct = default);
    Task<PremiumPayment?> GetByIdempotencyKeyAsync(Guid userId, string idempotencyKey, CancellationToken ct = default);
    Task<bool> ExistsCompletedForPeriodAsync(Guid policyId, int periodYear, int periodMonth, CancellationToken ct = default);
    Task<IReadOnlyList<PremiumPayment>> ListByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<PremiumPayment>> ListAllForBackofficeAsync(int take = 50, CancellationToken ct = default);
    Task<int> CountAllAsync(CancellationToken ct = default);

    /// <summary>
    /// Persiste el pago y el log de auditoría de forma atómica; devuelve false si ocurre colisión de índice único.
    /// </summary>
    Task<bool> TrySaveAtomicAsync(PremiumPayment payment, AuditLog auditLog, CancellationToken ct = default);
}

public interface IReceiptPdfGenerator
{
    byte[] GenerateReceiptPdf(PaymentReceiptDto receipt);
}
