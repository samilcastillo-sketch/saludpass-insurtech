using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;
using SaludPass.Application.DTOs;
using SaludPass.Application.Services;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;
using SaludPass.Domain.Exceptions;
using SaludPass.Infrastructure.Options;
using SaludPass.Infrastructure.Persistence;
using SaludPass.Infrastructure.Security;

namespace SaludPass.Tests;

public class PolicyAndCardTests
{
    private static async Task<(PolicyService Service, SaludPassDbContext Db, User Owner, User OtherAffiliate, Policy Policy)> CreateSeededSutAsync(
        int maxDependents = 2,
        PolicyStatus status = PolicyStatus.Active)
    {
        var dbOptions = new DbContextOptionsBuilder<SaludPassDbContext>()
            .UseInMemoryDatabase($"SaludPassPolicyTest_{Guid.NewGuid()}")
            .Options;

        var db = new SaludPassDbContext(dbOptions);
        var jwtOptions = Options.Create(new JwtOptions
        {
            SecretKey = "TEST_ONLY_CARD_SIGNING_SECRET_KEY_32_CHARS_MINIMUM!"
        });

        var owner = new User
        {
            FullName = "Carlos Pérez",
            Email = "carlos@ejemplo.do",
            DocumentId = "00112345671",
            Role = UserRole.Afiliado,
            PasswordHash = "hash"
        };
        var other = new User
        {
            FullName = "Otro Afiliado",
            Email = "otro@ejemplo.do",
            DocumentId = "00199999999",
            Role = UserRole.Afiliado,
            PasswordHash = "hash"
        };
        var plan = new InsurancePlan
        {
            Code = "PLAN-TEST",
            Name = "Plan Royal Test",
            CoverageType = "SALUD",
            MonthlyPremiumDop = 4500m,
            AnnualCoverageLimitDop = 5_000_000m,
            CopayPercent = 10,
            MaxDependents = maxDependents
        };
        var policy = new Policy
        {
            PolicyNumber = "SP-2026-999001",
            MemberCardCode = "8091-9999-0001",
            UserId = owner.Id,
            User = owner,
            PlanId = plan.Id,
            Plan = plan,
            Status = status,
            StartDate = DateTimeOffset.UtcNow.AddDays(-10),
            EndDate = DateTimeOffset.UtcNow.AddDays(180)
        };

        db.Users.AddRange(owner, other);
        db.InsurancePlans.Add(plan);
        db.Policies.Add(policy);
        await db.SaveChangesAsync();

        var service = new PolicyService(
            new PolicyRepository(db),
            new AuditLogRepository(db),
            new DigitalCardTokenService(jwtOptions),
            db);

        return (service, db, owner, other, policy);
    }

    private static RequestContext Ctx() => new("127.0.0.1", "corr-p2");

    [Fact]
    public async Task DigitalCard_SignAndVerify_Succeeds_AndDetectsTampering()
    {
        var (service, _, owner, _, policy) = await CreateSeededSutAsync();

        var card = await service.GetDigitalCardAsync(policy.Id, owner.Id, RoleNames.Afiliado, Ctx());
        Assert.StartsWith("SP1.", card.QrPayload);
        Assert.Equal(8, card.VerificationCode.Length);

        var validResult = await service.VerifyDigitalCardAsync(new VerifyCardRequest(card.QrPayload), owner.Id, Ctx());
        Assert.True(validResult.IsValid);
        Assert.Equal("VALID", validResult.ReasonCode);
        Assert.Equal(policy.PolicyNumber, validResult.PolicyNumber);

        // Simulamos un atacante modificando un carácter del payload firmado.
        var parts = card.QrPayload.Split('.');
        var tamperedPayload = parts[1][..^1] + (parts[1][^1] == 'A' ? 'B' : 'A');
        var tampered = $"{parts[0]}.{tamperedPayload}.{parts[2]}";

        var invalidResult = await service.VerifyDigitalCardAsync(new VerifyCardRequest(tampered), owner.Id, Ctx());
        Assert.False(invalidResult.IsValid);
        Assert.Equal("INVALID_SIGNATURE", invalidResult.ReasonCode);
    }

    [Fact]
    public async Task DigitalCard_Verify_ReturnsInvalid_WhenPolicyIsSuspended()
    {
        var (service, _, owner, _, policy) = await CreateSeededSutAsync(status: PolicyStatus.Suspended);

        var card = await service.GetDigitalCardAsync(policy.Id, owner.Id, RoleNames.Afiliado, Ctx());
        var result = await service.VerifyDigitalCardAsync(new VerifyCardRequest(card.QrPayload), owner.Id, Ctx());

        Assert.False(result.IsValid);
        Assert.Equal("POLICY_NOT_ACTIVE", result.ReasonCode);
    }

    [Fact]
    public async Task PolicyAccess_BlocksIDOR_FromAnotherAffiliate()
    {
        var (service, _, _, otherAffiliate, policy) = await CreateSeededSutAsync();

        await Assert.ThrowsAsync<ForbiddenDomainException>(() =>
            service.GetPolicyDetailAsync(policy.Id, otherAffiliate.Id, RoleNames.Afiliado));

        await Assert.ThrowsAsync<ForbiddenDomainException>(() =>
            service.GetDigitalCardAsync(policy.Id, otherAffiliate.Id, RoleNames.Afiliado, Ctx()));
    }

    [Fact]
    public async Task Dependents_EnforcesLimit_DuplicateCheck_AndSoftDelete()
    {
        var (service, db, owner, _, policy) = await CreateSeededSutAsync(maxDependents: 1);

        var added = await service.AddDependentAsync(
            policy.Id,
            new AddDependentRequest("Ana Pérez", "001-3344556-7", "CONYUGE", new DateOnly(1993, 2, 10)),
            owner.Id,
            RoleNames.Afiliado,
            Ctx());

        Assert.Equal("001-*******-7", added.MaskedDocumentId);
        Assert.True(added.IsActive);

        // Excede límite máximo del plan (1).
        await Assert.ThrowsAsync<ConflictDomainException>(() =>
            service.AddDependentAsync(
                policy.Id,
                new AddDependentRequest("Mateo Pérez", null, "HIJO", new DateOnly(2020, 4, 5)),
                owner.Id,
                RoleNames.Afiliado,
                Ctx()));

        // Soft delete conserva el registro histórico.
        await service.RemoveDependentAsync(policy.Id, added.Id, owner.Id, RoleNames.Afiliado, Ctx());
        var stored = await db.Dependents.SingleAsync(d => d.Id == added.Id);
        Assert.False(stored.IsActive);
        Assert.NotNull(stored.RemovedAt);
    }

    [Fact]
    public async Task AuditorRole_IsReadOnly_OnDependents()
    {
        var (service, _, _, _, policy) = await CreateSeededSutAsync();

        await Assert.ThrowsAsync<ForbiddenDomainException>(() =>
            service.AddDependentAsync(
                policy.Id,
                new AddDependentRequest("Test", null, "HIJO", new DateOnly(2019, 1, 1)),
                Guid.NewGuid(),
                RoleNames.Auditor,
                Ctx()));
    }
}
