using System.Text;
using Microsoft.EntityFrameworkCore;
using Xunit;
using SaludPass.Application.DTOs;
using SaludPass.Application.Services;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;
using SaludPass.Domain.Exceptions;
using SaludPass.Infrastructure.Pdf;
using SaludPass.Infrastructure.Persistence;

namespace SaludPass.Tests;

public class PaymentIdempotencyTests
{
    private static async Task<(PaymentService Service, SaludPassDbContext Db, User Owner, User Other, Policy Policy)> CreateSutAsync()
    {
        var dbOptions = new DbContextOptionsBuilder<SaludPassDbContext>()
            .UseInMemoryDatabase($"SaludPassPayTest_{Guid.NewGuid()}")
            .Options;

        var db = new SaludPassDbContext(dbOptions);

        var owner = new User
        {
            FullName = "Carlos Pérez",
            Email = "carlos@ejemplo.do",
            DocumentId = "00112345671",
            Role = UserRole.Afiliado,
            PasswordHash = "h"
        };
        var other = new User
        {
            FullName = "Otro Afiliado",
            Email = "otro@ejemplo.do",
            DocumentId = "00199999997",
            Role = UserRole.Afiliado,
            PasswordHash = "h"
        };
        var plan = new InsurancePlan
        {
            Code = "PLAN-ROYAL",
            Name = "Plan Royal Salud",
            CoverageType = "SALUD",
            MonthlyPremiumDop = 4950m,
            AnnualCoverageLimitDop = 5_000_000m,
            CopayPercent = 10,
            MaxDependents = 5
        };
        var policy = new Policy
        {
            PolicyNumber = "SP-2026-000500",
            MemberCardCode = "8091-5000-0001",
            UserId = owner.Id,
            User = owner,
            PlanId = plan.Id,
            Plan = plan,
            Status = PolicyStatus.Active,
            StartDate = DateTimeOffset.UtcNow.AddMonths(-1),
            EndDate = DateTimeOffset.UtcNow.AddMonths(11)
        };

        db.Users.AddRange(owner, other);
        db.InsurancePlans.Add(plan);
        db.Policies.Add(policy);
        await db.SaveChangesAsync();

        var service = new PaymentService(
            new PaymentRepository(db),
            new PolicyRepository(db),
            new SimpleReceiptPdfGenerator());

        return (service, db, owner, other, policy);
    }

    private static RequestContext Ctx() => new("127.0.0.1", "corr-p4");

    [Fact]
    public async Task ProcessPayment_IsIdempotent_AndChargesAuthoritativePlanAmount()
    {
        var (service, db, owner, _, policy) = await CreateSutAsync();
        var req = new CreatePaymentRequest(policy.Id, 2026, 12, "TARJETA", "4242");

        var first = await service.ProcessPremiumPaymentAsync(req, "idem-key-0001", owner.Id, RoleNames.Afiliado, Ctx());
        Assert.False(first.IsIdempotentReplay);
        Assert.Equal(4950m, first.Receipt.AmountDop);
        Assert.Equal("**** 4242", first.Receipt.MaskedInstrument);

        var replay = await service.ProcessPremiumPaymentAsync(req, "idem-key-0001", owner.Id, RoleNames.Afiliado, Ctx());
        Assert.True(replay.IsIdempotentReplay);
        Assert.Equal(first.Receipt.Id, replay.Receipt.Id);
        Assert.Equal(first.Receipt.ReceiptNumber, replay.Receipt.ReceiptNumber);

        // Solo debe existir un registro de pago en base de datos.
        Assert.Equal(1, await db.PremiumPayments.CountAsync());
    }

    [Fact]
    public async Task ProcessPayment_RejectsKeyReuseWithDifferentPayload_AndDuplicatePeriod()
    {
        var (service, _, owner, _, policy) = await CreateSutAsync();

        await service.ProcessPremiumPaymentAsync(
            new CreatePaymentRequest(policy.Id, 2026, 12, "TARJETA", "4242"),
            "idem-key-mismatch",
            owner.Id, RoleNames.Afiliado, Ctx());

        // Misma Idempotency-Key pero mes diferente -> 409 IDEMPOTENCY_KEY_PAYLOAD_MISMATCH.
        var ex1 = await Assert.ThrowsAsync<ConflictDomainException>(() =>
            service.ProcessPremiumPaymentAsync(
                new CreatePaymentRequest(policy.Id, 2027, 1, "TARJETA", "4242"),
                "idem-key-mismatch",
                owner.Id, RoleNames.Afiliado, Ctx()));
        Assert.Equal("IDEMPOTENCY_KEY_PAYLOAD_MISMATCH", ex1.ErrorCode);

        // Distinta Idempotency-Key pero mismo período ya pagado -> 409 PERIOD_ALREADY_PAID.
        var ex2 = await Assert.ThrowsAsync<ConflictDomainException>(() =>
            service.ProcessPremiumPaymentAsync(
                new CreatePaymentRequest(policy.Id, 2026, 12, "TRANSFERENCIA", null),
                "idem-key-other-period-dup",
                owner.Id, RoleNames.Afiliado, Ctx()));
        Assert.Equal("PERIOD_ALREADY_PAID", ex2.ErrorCode);
    }

    [Fact]
    public async Task ProcessPayment_ValidatesIdempotencyKey_CardLast4_AndReadOnlyAuditor()
    {
        var (service, _, owner, _, policy) = await CreateSutAsync();

        await Assert.ThrowsAsync<ValidationDomainException>(() =>
            service.ProcessPremiumPaymentAsync(
                new CreatePaymentRequest(policy.Id, 2026, 12, "TARJETA", "4242"),
                "short",
                owner.Id, RoleNames.Afiliado, Ctx()));

        await Assert.ThrowsAsync<ValidationDomainException>(() =>
            service.ProcessPremiumPaymentAsync(
                new CreatePaymentRequest(policy.Id, 2026, 12, "TARJETA", "1234567890123456"),
                "idem-key-bad-pan",
                owner.Id, RoleNames.Afiliado, Ctx()));

        await Assert.ThrowsAsync<ForbiddenDomainException>(() =>
            service.ProcessPremiumPaymentAsync(
                new CreatePaymentRequest(policy.Id, 2026, 12, "TRANSFERENCIA", null),
                "idem-key-auditor",
                Guid.NewGuid(), RoleNames.Auditor, Ctx()));
    }

    [Fact]
    public async Task PaymentAndPdfReceipt_BlockIDOR_AndEmitValidPdf()
    {
        var (service, _, owner, other, policy) = await CreateSutAsync();

        await Assert.ThrowsAsync<ForbiddenDomainException>(() =>
            service.ProcessPremiumPaymentAsync(
                new CreatePaymentRequest(policy.Id, 2026, 12, "TRANSFERENCIA", null),
                "idem-key-idor-pay",
                other.Id, RoleNames.Afiliado, Ctx()));

        var result = await service.ProcessPremiumPaymentAsync(
            new CreatePaymentRequest(policy.Id, 2026, 12, "TARJETA", "9876"),
            "idem-key-pdf-001",
            owner.Id, RoleNames.Afiliado, Ctx());

        await Assert.ThrowsAsync<ForbiddenDomainException>(() =>
            service.GetReceiptPdfAsync(result.Receipt.Id, other.Id, RoleNames.Afiliado));

        var pdf = await service.GetReceiptPdfAsync(result.Receipt.Id, owner.Id, RoleNames.Afiliado);
        var text = Encoding.ASCII.GetString(pdf.Content);

        Assert.StartsWith("%PDF-1.4", text);
        Assert.Contains("%%EOF", text);
        Assert.Contains(result.Receipt.ReceiptNumber, text);
        Assert.Contains("4,950.00", text);
        Assert.EndsWith(".pdf", pdf.FileName);
    }
}
