using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;
using SaludPass.Application.DTOs;
using SaludPass.Application.Interfaces;
using SaludPass.Application.Services;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;
using SaludPass.Domain.Exceptions;
using SaludPass.Infrastructure.Options;
using SaludPass.Infrastructure.Persistence;
using SaludPass.Infrastructure.Security;

namespace SaludPass.Tests;

public class ClaimWorkflowTests
{
    private class InMemoryPrivateFileStorage : IPrivateFileStorage
    {
        private readonly Dictionary<string, byte[]> _store = new();

        public Task<string> SaveAsync(byte[] content, string contentType, CancellationToken ct = default)
        {
            var key = $"mem_{Guid.NewGuid():N}";
            _store[key] = content;
            return Task.FromResult(key);
        }

        public Task<byte[]?> ReadAsync(string storageKey, CancellationToken ct = default)
        {
            _store.TryGetValue(storageKey, out var bytes);
            return Task.FromResult(bytes);
        }
    }

    private static async Task<(ClaimService Service, User Owner, User Other, User Analyst, Policy Policy)> CreateSutAsync()
    {
        var dbOptions = new DbContextOptionsBuilder<SaludPassDbContext>()
            .UseInMemoryDatabase($"SaludPassClaimTest_{Guid.NewGuid()}")
            .Options;

        var db = new SaludPassDbContext(dbOptions);
        var jwtOptions = Options.Create(new JwtOptions
        {
            SecretKey = "TEST_ONLY_FILE_SIGNING_SECRET_KEY_32_CHARS_MINIMUM!"
        });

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
            DocumentId = "00199999998",
            Role = UserRole.Afiliado,
            PasswordHash = "h"
        };
        var analyst = new User
        {
            FullName = "Ana Analista",
            Email = "analista@ejemplo.do",
            DocumentId = "00112345672",
            Role = UserRole.Analista,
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
            PolicyNumber = "SP-2026-000777",
            MemberCardCode = "8091-7777-0001",
            UserId = owner.Id,
            User = owner,
            PlanId = plan.Id,
            Plan = plan,
            Status = PolicyStatus.Active,
            StartDate = DateTimeOffset.UtcNow.AddDays(-10),
            EndDate = DateTimeOffset.UtcNow.AddDays(300)
        };

        db.Users.AddRange(owner, other, analyst);
        db.InsurancePlans.Add(plan);
        db.Policies.Add(policy);
        await db.SaveChangesAsync();

        var service = new ClaimService(
            new ClaimRepository(db),
            new PolicyRepository(db),
            new AuditLogRepository(db),
            new InMemoryPrivateFileStorage(),
            new SignedFileAccessTokenService(jwtOptions),
            db);

        return (service, owner, other, analyst, policy);
    }

    private static RequestContext Ctx() => new("127.0.0.1", "corr-p3");

    [Fact]
    public async Task StateMachine_FullHappyPath_AndTerminalImmutability()
    {
        var (service, owner, _, analyst, policy) = await CreateSutAsync();

        var claim = await service.CreateClaimAsync(
            new CreateClaimRequest(policy.Id, null, "AUTORIZACION_MEDICA", "Clínica Abreu", "Resonancia rodilla", 15000m),
            owner.Id, RoleNames.Afiliado, Ctx());
        Assert.Equal("RECIBIDO", claim.Status);

        // Salto inválido directo RECIBIDO -> APROBADO.
        await Assert.ThrowsAsync<ConflictDomainException>(() =>
            service.TransitionStatusAsync(claim.Id, new TransitionClaimRequest("APROBADO", 15000m, "ok"), analyst.Id, RoleNames.Analista, Ctx()));

        claim = await service.TransitionStatusAsync(claim.Id, new TransitionClaimRequest("EN_REVISION", null, "Tomada"), analyst.Id, RoleNames.Analista, Ctx());
        Assert.Equal("EN_REVISION", claim.Status);

        claim = await service.TransitionStatusAsync(claim.Id, new TransitionClaimRequest("OBSERVADO", null, "Falta indicación médica"), analyst.Id, RoleNames.Analista, Ctx());
        Assert.Equal("OBSERVADO", claim.Status);

        claim = await service.ResubmitClaimAsync(claim.Id, new ResubmitClaimRequest("Indicación adjuntada"), owner.Id, RoleNames.Afiliado, Ctx());
        Assert.Equal("EN_REVISION", claim.Status);

        // Monto aprobado mayor al solicitado debe rechazarse.
        await Assert.ThrowsAsync<ValidationDomainException>(() =>
            service.TransitionStatusAsync(claim.Id, new TransitionClaimRequest("APROBADO", 20000m, "Excede"), analyst.Id, RoleNames.Analista, Ctx()));

        claim = await service.TransitionStatusAsync(claim.Id, new TransitionClaimRequest("APROBADO", 13500m, "Aprobado con copago"), analyst.Id, RoleNames.Analista, Ctx());
        Assert.Equal("APROBADO", claim.Status);
        Assert.Equal(13500m, claim.ApprovedAmountDop);
        Assert.Equal(5, claim.History.Count);

        // Estado terminal inmutable: APROBADO -> RECHAZADO debe fallar.
        await Assert.ThrowsAsync<ConflictDomainException>(() =>
            service.TransitionStatusAsync(claim.Id, new TransitionClaimRequest("RECHAZADO", null, "Intento"), analyst.Id, RoleNames.Analista, Ctx()));
    }

    [Fact]
    public async Task AttachmentUpload_ValidatesMagicBytes_AndIssuesSignedUrl()
    {
        var (service, owner, other, _, policy) = await CreateSutAsync();
        var claim = await service.CreateClaimAsync(
            new CreateClaimRequest(policy.Id, null, "REEMBOLSO", "Laboratorio Amadita", "Analítica completa", 3200m),
            owner.Id, RoleNames.Afiliado, Ctx());

        // Archivo falso (texto plano haciéndose pasar por PDF).
        var spoofedPdf = Encoding.UTF8.GetBytes("MZ_FAKE_EXECUTABLE_DATA");
        var ex = await Assert.ThrowsAsync<ValidationDomainException>(() =>
            service.UploadAttachmentAsync(claim.Id, new FileUploadInput("factura.pdf", "application/pdf", spoofedPdf), owner.Id, RoleNames.Afiliado, Ctx()));
        Assert.Equal("INVALID_FILE_SIGNATURE", ex.ErrorCode);

        // PDF legítimo con magic bytes %PDF-.
        var realPdf = Encoding.UTF8.GetBytes("%PDF-1.4\n1 0 obj\n<<>>\nendobj\n");
        var attachment = await service.UploadAttachmentAsync(claim.Id, new FileUploadInput("../../factura_segura.pdf", "application/pdf", realPdf), owner.Id, RoleNames.Afiliado, Ctx());
        Assert.Equal("factura_segura.pdf", attachment.OriginalFileName);
        Assert.Equal(64, attachment.Sha256Checksum.Length);

        // Otro afiliado no puede solicitar URL firmada (anti-IDOR).
        await Assert.ThrowsAsync<ForbiddenDomainException>(() =>
            service.CreateAttachmentDownloadUrlAsync(claim.Id, attachment.Id, other.Id, RoleNames.Afiliado, Ctx()));

        var signedUrl = await service.CreateAttachmentDownloadUrlAsync(claim.Id, attachment.Id, owner.Id, RoleNames.Afiliado, Ctx());
        var token = Uri.UnescapeDataString(signedUrl.DownloadUrl.Split("token=")[1]);

        var downloaded = await service.DownloadByTokenAsync(token, Ctx());
        Assert.Equal(realPdf, downloaded.Content);

        // Token alterado debe rechazarse.
        var tamperedToken = token[..^1] + (token[^1] == 'A' ? 'B' : 'A');
        await Assert.ThrowsAsync<UnauthorizedDomainException>(() =>
            service.DownloadByTokenAsync(tamperedToken, Ctx()));
    }

    [Fact]
    public async Task RoleChecks_BlockNonAnalystsFromTransitioning_AndBlockIDOR()
    {
        var (service, owner, other, _, policy) = await CreateSutAsync();
        var claim = await service.CreateClaimAsync(
            new CreateClaimRequest(policy.Id, null, "AUTORIZACION_MEDICA", "CEDIMAT", "Consulta especialidad", 4500m),
            owner.Id, RoleNames.Afiliado, Ctx());

        await Assert.ThrowsAsync<ForbiddenDomainException>(() =>
            service.GetClaimDetailAsync(claim.Id, other.Id, RoleNames.Afiliado));

        await Assert.ThrowsAsync<ForbiddenDomainException>(() =>
            service.TransitionStatusAsync(claim.Id, new TransitionClaimRequest("EN_REVISION", null, "No autorizado"), owner.Id, RoleNames.Afiliado, Ctx()));
    }
}
