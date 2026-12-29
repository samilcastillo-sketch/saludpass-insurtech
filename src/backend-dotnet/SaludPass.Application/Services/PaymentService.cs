using System.Security.Cryptography;
using System.Text;
using SaludPass.Application.DTOs;
using SaludPass.Application.Interfaces;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;
using SaludPass.Domain.Exceptions;

namespace SaludPass.Application.Services;

public interface IPaymentService
{
    Task<PaymentExecutionResult> ProcessPremiumPaymentAsync(
        CreatePaymentRequest request,
        string? idempotencyKey,
        Guid currentUserId,
        string currentUserRole,
        RequestContext context,
        CancellationToken ct = default);

    Task<IReadOnlyList<PaymentReceiptDto>> GetMyPaymentsAsync(Guid currentUserId, CancellationToken ct = default);
    Task<PaymentReceiptDto> GetReceiptAsync(Guid paymentId, Guid currentUserId, string currentUserRole, CancellationToken ct = default);
    Task<PdfReceiptFile> GetReceiptPdfAsync(Guid paymentId, Guid currentUserId, string currentUserRole, CancellationToken ct = default);
    Task<IReadOnlyList<PaymentReceiptDto>> ListAllForBackofficeAsync(int take = 50, CancellationToken ct = default);
}

public class PaymentService : IPaymentService
{
    private readonly IPaymentRepository _payments;
    private readonly IPolicyRepository _policies;
    private readonly IReceiptPdfGenerator _pdfGenerator;

    public PaymentService(
        IPaymentRepository payments,
        IPolicyRepository policies,
        IReceiptPdfGenerator pdfGenerator)
    {
        _payments = payments;
        _policies = policies;
        _pdfGenerator = pdfGenerator;
    }

    public async Task<PaymentExecutionResult> ProcessPremiumPaymentAsync(
        CreatePaymentRequest request,
        string? idempotencyKey,
        Guid currentUserId,
        string currentUserRole,
        RequestContext context,
        CancellationToken ct = default)
    {
        if (currentUserRole == RoleNames.Auditor)
            throw new ForbiddenDomainException("El rol AUDITOR tiene acceso de solo lectura.", "READ_ONLY_ROLE");

        var normalizedKey = ValidateIdempotencyKey(idempotencyKey);

        if (!PaymentEnumExtensions.TryParseMethod(request.PaymentMethod, out var method))
            throw new ValidationDomainException("Método de pago inválido. Usa TARJETA o TRANSFERENCIA.", "INVALID_PAYMENT_METHOD");

        var maskedInstrument = ResolveMaskedInstrument(method, request.CardLast4);
        var fingerprint = ComputeFingerprint(request.PolicyId, request.PeriodYear, request.PeriodMonth, method, maskedInstrument);

        // 1. Verificar idempotencia antes de tocar cualquier regla de negocio o cobrar.
        var existingByKey = await _payments.GetByIdempotencyKeyAsync(currentUserId, normalizedKey, ct);
        if (existingByKey is not null)
            return HandleExistingIdempotentPayment(existingByKey, fingerprint);

        // 2. Verificar existencia y propiedad de la póliza (anti-IDOR).
        var policy = await _policies.GetByIdWithDetailsAsync(request.PolicyId, ct)
                     ?? throw new NotFoundDomainException("Póliza no encontrada.", "POLICY_NOT_FOUND");

        var isStaff = currentUserRole == RoleNames.Analista;
        if (!isStaff && policy.UserId != currentUserId)
            throw new ForbiddenDomainException("No tienes permiso para pagar esta póliza.", "POLICY_ACCESS_DENIED");

        if (!policy.IsCurrentlyValid(DateTimeOffset.UtcNow))
            throw new ValidationDomainException("Solo se permiten pagos sobre pólizas vigentes y activas.", "POLICY_NOT_ACTIVE");

        // 3. Evitar doble pago del mismo período con distinta Idempotency-Key.
        if (await _payments.ExistsCompletedForPeriodAsync(policy.Id, request.PeriodYear, request.PeriodMonth, ct))
            throw new ConflictDomainException(
                $"El período {request.PeriodYear}-{request.PeriodMonth:D2} de esta póliza ya fue pagado.",
                "PERIOD_ALREADY_PAID");

        // 4. El monto autoritativo siempre viene del plan en el servidor (nunca del cliente).
        var authoritativeAmount = decimal.Round(policy.Plan.MonthlyPremiumDop, 2);
        var now = DateTimeOffset.UtcNow;
        var seq = await _payments.CountAllAsync(ct) + 1;
        var gatewayRef = $"GW-{now:yyyyMMdd}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4))}";

        var payment = new PremiumPayment
        {
            ReceiptNumber = $"REC-{now.Year}-{seq:D6}",
            PolicyId = policy.Id,
            Policy = policy,
            UserId = policy.UserId,
            User = policy.User,
            AmountDop = authoritativeAmount,
            Currency = "DOP",
            PeriodYear = request.PeriodYear,
            PeriodMonth = request.PeriodMonth,
            IdempotencyKey = normalizedKey,
            RequestFingerprint = fingerprint,
            PaymentMethod = method,
            MaskedInstrument = maskedInstrument,
            Status = PaymentStatus.Completed,
            GatewayReference = gatewayRef,
            PaidAt = now,
            CreatedAt = now
        };

        var auditLog = new AuditLog
        {
            UserId = currentUserId,
            Action = "PREMIUM_PAYMENT_COMPLETED",
            Outcome = "SUCCESS",
            Resource = "/api/v1/payments",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"Receipt={payment.ReceiptNumber}; Policy={policy.PolicyNumber}; Period={request.PeriodYear}-{request.PeriodMonth:D2}; AmountDOP={authoritativeAmount}; IdemKey={normalizedKey[..Math.Min(16, normalizedKey.Length)]}"
        };

        // 5. Persistencia atómica con recuperación ante carrera concurrente por índice único.
        var saved = await _payments.TrySaveAtomicAsync(payment, auditLog, ct);
        if (!saved)
        {
            var raced = await _payments.GetByIdempotencyKeyAsync(currentUserId, normalizedKey, ct);
            if (raced is not null)
                return HandleExistingIdempotentPayment(raced, fingerprint);

            throw new ConflictDomainException(
                "El pago entró en conflicto con otra operación concurrente para la misma póliza o período.",
                "PAYMENT_CONFLICT");
        }

        return new PaymentExecutionResult(ToReceiptDto(payment), false);
    }

    public async Task<IReadOnlyList<PaymentReceiptDto>> GetMyPaymentsAsync(Guid currentUserId, CancellationToken ct = default)
    {
        var list = await _payments.ListByUserIdAsync(currentUserId, ct);
        return list.Select(ToReceiptDto).ToList();
    }

    public async Task<PaymentReceiptDto> GetReceiptAsync(Guid paymentId, Guid currentUserId, string currentUserRole, CancellationToken ct = default)
    {
        var payment = await GetAuthorizedPaymentAsync(paymentId, currentUserId, currentUserRole, ct);
        return ToReceiptDto(payment);
    }

    public async Task<PdfReceiptFile> GetReceiptPdfAsync(Guid paymentId, Guid currentUserId, string currentUserRole, CancellationToken ct = default)
    {
        var payment = await GetAuthorizedPaymentAsync(paymentId, currentUserId, currentUserRole, ct);
        var dto = ToReceiptDto(payment);
        var pdfBytes = _pdfGenerator.GenerateReceiptPdf(dto);
        return new PdfReceiptFile(pdfBytes, $"{dto.ReceiptNumber}.pdf");
    }

    public async Task<IReadOnlyList<PaymentReceiptDto>> ListAllForBackofficeAsync(int take = 50, CancellationToken ct = default)
    {
        var list = await _payments.ListAllForBackofficeAsync(take, ct);
        return list.Select(ToReceiptDto).ToList();
    }

    private static PaymentExecutionResult HandleExistingIdempotentPayment(PremiumPayment existing, string fingerprint)
    {
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(existing.RequestFingerprint),
                Encoding.UTF8.GetBytes(fingerprint)))
        {
            throw new ConflictDomainException(
                "La cabecera Idempotency-Key ya fue utilizada con datos de pago distintos.",
                "IDEMPOTENCY_KEY_PAYLOAD_MISMATCH");
        }

        return new PaymentExecutionResult(ToReceiptDto(existing), true);
    }

    private async Task<PremiumPayment> GetAuthorizedPaymentAsync(Guid paymentId, Guid currentUserId, string currentUserRole, CancellationToken ct)
    {
        var payment = await _payments.GetByIdWithDetailsAsync(paymentId, ct)
                      ?? throw new NotFoundDomainException("Comprobante de pago no encontrado.", "PAYMENT_NOT_FOUND");

        var isStaff = currentUserRole is RoleNames.Analista or RoleNames.Auditor;
        if (!isStaff && payment.UserId != currentUserId)
            throw new ForbiddenDomainException("No tienes permiso para acceder a este comprobante.", "PAYMENT_ACCESS_DENIED");

        return payment;
    }

    private static string ValidateIdempotencyKey(string? rawKey)
    {
        var key = rawKey?.Trim() ?? string.Empty;
        if (key.Length is < 8 or > 100)
            throw new ValidationDomainException(
                "Debes enviar la cabecera Idempotency-Key (entre 8 y 100 caracteres).",
                "INVALID_IDEMPOTENCY_KEY");

        if (key.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
            throw new ValidationDomainException(
                "La cabecera Idempotency-Key no debe contener espacios ni caracteres de control.",
                "INVALID_IDEMPOTENCY_KEY");

        return key;
    }

    private static string ResolveMaskedInstrument(PaymentMethod method, string? cardLast4)
    {
        if (method == PaymentMethod.Transferencia)
            return "ACH-INTERBANCARIO";

        var digits = cardLast4?.Trim() ?? string.Empty;
        if (digits.Length != 4 || !digits.All(char.IsDigit))
            throw new ValidationDomainException(
                "Para pagos con TARJETA envía únicamente los últimos 4 dígitos (cardLast4).",
                "INVALID_CARD_LAST4");

        return $"**** {digits}";
    }

    private static string ComputeFingerprint(Guid policyId, int year, int month, PaymentMethod method, string maskedInstrument)
    {
        var canonical = $"{policyId:D}|{year}|{month:D2}|{method.ToCode()}|{maskedInstrument}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    private static PaymentReceiptDto ToReceiptDto(PremiumPayment p) => new(
        p.Id,
        p.ReceiptNumber,
        p.PolicyId,
        p.Policy.PolicyNumber,
        p.Policy.Plan.Name,
        p.User.FullName,
        UserMappingHelper.MaskDocumentId(p.User.DocumentId),
        p.AmountDop,
        p.Currency,
        p.PeriodYear,
        p.PeriodMonth,
        p.PaymentMethod.ToCode(),
        p.MaskedInstrument,
        p.Status.ToCode(),
        p.GatewayReference,
        p.IdempotencyKey,
        p.PaidAt
    );
}
