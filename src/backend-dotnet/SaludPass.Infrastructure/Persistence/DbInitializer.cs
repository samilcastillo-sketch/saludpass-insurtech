using Microsoft.EntityFrameworkCore;
using SaludPass.Application.Interfaces;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;

namespace SaludPass.Infrastructure.Persistence;

public static class DbInitializer
{
    public static async Task InitializeAsync(
        SaludPassDbContext db,
        IPasswordHasher passwordHasher,
        bool seedDemoUsers,
        CancellationToken ct = default)
    {
        await db.Database.EnsureCreatedAsync(ct);

        if (!seedDemoUsers)
            return;

        if (!await db.Users.AnyAsync(ct))
        {
            var demoUsers = new[]
            {
                new User
                {
                    FullName = "Carlos Pérez (Afiliado Demo)",
                    Email = "afiliado@saludpass.do",
                    DocumentId = "00112345671",
                    Role = UserRole.Afiliado,
                    PasswordHash = passwordHasher.Hash("SaludPass123!")
                },
                new User
                {
                    FullName = "Ana Martínez (Analista Demo)",
                    Email = "analista@saludpass.do",
                    DocumentId = "00112345672",
                    Role = UserRole.Analista,
                    PasswordHash = passwordHasher.Hash("Analista123!")
                },
                new User
                {
                    FullName = "Luis Gómez (Auditor Demo)",
                    Email = "auditor@saludpass.do",
                    DocumentId = "00112345673",
                    Role = UserRole.Auditor,
                    PasswordHash = passwordHasher.Hash("Auditor123!")
                }
            };

            await db.Users.AddRangeAsync(demoUsers, ct);
            await db.AuditLogs.AddAsync(new AuditLog
            {
                Action = "SYSTEM_SEED_DEMO_USERS",
                Outcome = "SUCCESS",
                Resource = "Startup",
                Details = "Seeded 3 demo RBAC users (AFILIADO, ANALISTA, AUDITOR)."
            }, ct);
            await db.SaveChangesAsync(ct);
        }

        if (!await db.InsurancePlans.AnyAsync(ct))
        {
            var basicPlan = new InsurancePlan
            {
                Code = "PLAN-BASICO",
                Name = "Plan Básico Familiar",
                CoverageType = "SALUD",
                MonthlyPremiumDop = 1850m,
                AnnualCoverageLimitDop = 1_000_000m,
                CopayPercent = 20,
                MaxDependents = 4,
                Description = "Cobertura ambulatoria, emergencias, laboratorios y hospitalización en red nacional."
            };
            var royalPlan = new InsurancePlan
            {
                Code = "PLAN-ROYAL",
                Name = "Plan Royal Salud",
                CoverageType = "SALUD",
                MonthlyPremiumDop = 4950m,
                AnnualCoverageLimitDop = 5_000_000m,
                CopayPercent = 10,
                MaxDependents = 5,
                Description = "Amplia red de clínicas, odontología, maternidad y habitación privada."
            };
            var globalPlan = new InsurancePlan
            {
                Code = "PLAN-GLOBAL",
                Name = "Plan Global Internacional",
                CoverageType = "SALUD",
                MonthlyPremiumDop = 9800m,
                AnnualCoverageLimitDop = 15_000_000m,
                CopayPercent = 5,
                MaxDependents = 6,
                Description = "Cobertura médica nacional e internacional, medicamentos y evacuación aérea."
            };

            await db.InsurancePlans.AddRangeAsync(new[] { basicPlan, royalPlan, globalPlan }, ct);
            await db.SaveChangesAsync(ct);

            var affiliate = await db.Users.FirstOrDefaultAsync(u => u.Email == "afiliado@saludpass.do", ct);
            if (affiliate is not null)
            {
                var now = DateTimeOffset.UtcNow;
                var policy = new Policy
                {
                    PolicyNumber = "SP-2026-000101",
                    MemberCardCode = "8091-0001-0101",
                    UserId = affiliate.Id,
                    PlanId = royalPlan.Id,
                    Status = PolicyStatus.Active,
                    StartDate = now.AddMonths(-2),
                    EndDate = now.AddMonths(10)
                };

                policy.Dependents.Add(new Dependent
                {
                    FullName = "Laura Pérez",
                    DocumentId = "00122334455",
                    Relationship = RelationshipType.Conyuge,
                    BirthDate = new DateOnly(1992, 5, 14),
                    MemberCardCode = "8091-0001-0101-D01",
                    IsActive = true
                });

                policy.Dependents.Add(new Dependent
                {
                    FullName = "Mateo Pérez",
                    DocumentId = null,
                    Relationship = RelationshipType.Hijo,
                    BirthDate = new DateOnly(2020, 9, 3),
                    MemberCardCode = "8091-0001-0101-D02",
                    IsActive = true
                });

                await db.Policies.AddAsync(policy, ct);
                await db.AuditLogs.AddAsync(new AuditLog
                {
                    UserId = affiliate.Id,
                    Action = "SYSTEM_SEED_DEMO_POLICY",
                    Outcome = "SUCCESS",
                    Resource = "Startup",
                    Details = $"Seeded Policy={policy.PolicyNumber} with 2 active dependents."
                }, ct);
                await db.SaveChangesAsync(ct);
            }
        }

        if (!await db.MedicalClaims.AnyAsync(ct))
        {
            var policy = await db.Policies.Include(p => p.User).FirstOrDefaultAsync(p => p.PolicyNumber == "SP-2026-000101", ct);
            var analyst = await db.Users.FirstOrDefaultAsync(u => u.Email == "analista@saludpass.do", ct);
            if (policy is not null && analyst is not null)
            {
                var now = DateTimeOffset.UtcNow;
                var demoClaim = new MedicalClaim
                {
                    ClaimNumber = $"AUT-{now.Year}-000001",
                    PolicyId = policy.Id,
                    UserId = policy.UserId,
                    Type = ClaimType.AutorizacionMedica,
                    Status = ClaimStatus.InReview,
                    ProviderName = "Clínica Abreu (Demo)",
                    ProcedureSummary = "Resonancia magnética de rodilla derecha con contraste",
                    RequestedAmountDop = 18500m,
                    CreatedAt = now.AddHours(-6),
                    UpdatedAt = now.AddHours(-2)
                };
                demoClaim.StatusHistory.Add(new ClaimStatusHistory
                {
                    ClaimId = demoClaim.Id,
                    FromStatus = null,
                    ToStatus = ClaimStatus.Received,
                    ChangedByUserId = policy.UserId,
                    ChangedByRole = RoleNames.Afiliado,
                    Notes = "Solicitud recibida en plataforma.",
                    CreatedAt = now.AddHours(-6)
                });
                demoClaim.StatusHistory.Add(new ClaimStatusHistory
                {
                    ClaimId = demoClaim.Id,
                    FromStatus = ClaimStatus.Received,
                    ToStatus = ClaimStatus.InReview,
                    ChangedByUserId = analyst.Id,
                    ChangedByRole = RoleNames.Analista,
                    Notes = "Asignada a revisión médica.",
                    CreatedAt = now.AddHours(-2)
                });

                await db.MedicalClaims.AddAsync(demoClaim, ct);
                await db.SaveChangesAsync(ct);
            }
        }

        if (!await db.PremiumPayments.AnyAsync(ct))
        {
            var policy = await db.Policies.Include(p => p.Plan).FirstOrDefaultAsync(p => p.PolicyNumber == "SP-2026-000101", ct);
            if (policy is not null)
            {
                var prevMonth = DateTimeOffset.UtcNow.AddMonths(-1);
                await db.PremiumPayments.AddAsync(new PremiumPayment
                {
                    ReceiptNumber = $"REC-{prevMonth.Year}-000001",
                    PolicyId = policy.Id,
                    UserId = policy.UserId,
                    AmountDop = policy.Plan.MonthlyPremiumDop,
                    Currency = "DOP",
                    PeriodYear = prevMonth.Year,
                    PeriodMonth = prevMonth.Month,
                    IdempotencyKey = "seed-demo-payment-0001",
                    RequestFingerprint = "seed-fingerprint-demo-0001",
                    PaymentMethod = PaymentMethod.Tarjeta,
                    MaskedInstrument = "**** 4242",
                    Status = PaymentStatus.Completed,
                    GatewayReference = $"GW-{prevMonth:yyyyMMdd}-DEMO0001",
                    PaidAt = prevMonth,
                    CreatedAt = prevMonth
                }, ct);
                await db.SaveChangesAsync(ct);
            }
        }
    }
}
