using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;
using SaludPass.Application.DTOs;
using SaludPass.Application.Services;
using SaludPass.Domain.Enums;
using SaludPass.Domain.Exceptions;
using SaludPass.Infrastructure.Options;
using SaludPass.Infrastructure.Persistence;
using SaludPass.Infrastructure.Security;

namespace SaludPass.Tests;

public class AuthServiceTests
{
    private static (AuthService Service, SaludPassDbContext Db, PasswordHasher Hasher) CreateSut()
    {
        var dbOptions = new DbContextOptionsBuilder<SaludPassDbContext>()
            .UseInMemoryDatabase($"SaludPassTest_{Guid.NewGuid()}")
            .Options;

        var db = new SaludPassDbContext(dbOptions);
        var hasher = new PasswordHasher();
        var jwtOptions = Options.Create(new JwtOptions
        {
            Issuer = "SaludPass.Test",
            Audience = "SaludPass.TestClient",
            SecretKey = "TEST_ONLY_SUPER_SECRET_KEY_AT_LEAST_32_CHARS_LONG!",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        });
        var jwtService = new JwtTokenService(jwtOptions);

        var service = new AuthService(
            new UserRepository(db),
            new RefreshTokenRepository(db),
            new AuditLogRepository(db),
            hasher,
            jwtService,
            db);

        return (service, db, hasher);
    }

    private static RequestContext Ctx(string corr = "corr-test-1") => new("127.0.0.1", corr);

    [Fact]
    public void PasswordHasher_GeneratesSaltedHashes_AndVerifiesCorrectly()
    {
        var hasher = new PasswordHasher();
        var hash1 = hasher.Hash("Segura123!");
        var hash2 = hasher.Hash("Segura123!");

        Assert.NotEqual(hash1, hash2);
        Assert.True(hasher.Verify("Segura123!", hash1));
        Assert.False(hasher.Verify("OtraClave123!", hash1));
    }

    [Fact]
    public void MaskDocumentId_HidesSensitiveMiddleDigits()
    {
        var masked = UserMappingHelper.MaskDocumentId("00112345674");
        Assert.Equal("001-*******-4", masked);
    }

    [Fact]
    public async Task RegisterAsync_AssignsAfiliadoRole_MasksDocument_AndAudits()
    {
        var (service, db, _) = CreateSut();

        var response = await service.RegisterAsync(
            new RegisterRequest("María Gómez", "maria@ejemplo.do", "001-1234567-4", "Segura123!"),
            Ctx());

        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(response.RefreshToken));
        Assert.Equal(RoleNames.Afiliado, response.User.Role);
        Assert.Equal("001-*******-4", response.User.MaskedDocumentId);

        var audit = await db.AuditLogs.SingleAsync();
        Assert.Equal("AUTH_REGISTER", audit.Action);
        Assert.Equal("SUCCESS", audit.Outcome);
    }

    [Fact]
    public async Task RegisterAsync_ThrowsConflict_OnDuplicateEmail()
    {
        var (service, _, _) = CreateSut();
        await service.RegisterAsync(new RegisterRequest("Uno", "dup@ejemplo.do", "00111111111", "Segura123!"), Ctx());

        await Assert.ThrowsAsync<ConflictDomainException>(() =>
            service.RegisterAsync(new RegisterRequest("Dos", "DUP@ejemplo.do", "00222222222", "Segura123!"), Ctx()));
    }

    [Fact]
    public async Task RegisterAsync_ThrowsValidation_OnWeakPasswordOrInvalidDocument()
    {
        var (service, _, _) = CreateSut();

        await Assert.ThrowsAsync<ValidationDomainException>(() =>
            service.RegisterAsync(new RegisterRequest("Test", "a@ejemplo.do", "12345", "Segura123!"), Ctx()));

        await Assert.ThrowsAsync<ValidationDomainException>(() =>
            service.RegisterAsync(new RegisterRequest("Test", "b@ejemplo.do", "00111111112", "simple"), Ctx()));
    }

    [Fact]
    public async Task LoginAsync_InvalidPassword_ThrowsUnauthorized_AndLogsFailure()
    {
        var (service, db, _) = CreateSut();
        await service.RegisterAsync(new RegisterRequest("Juan", "juan@ejemplo.do", "00111111113", "Segura123!"), Ctx());

        await Assert.ThrowsAsync<UnauthorizedDomainException>(() =>
            service.LoginAsync(new LoginRequest("juan@ejemplo.do", "Incorrecta!"), Ctx("corr-bad")));

        var failureAudit = await db.AuditLogs.OrderByDescending(a => a.CreatedAt).FirstAsync();
        Assert.Equal("AUTH_LOGIN", failureAudit.Action);
        Assert.Equal("FAILURE", failureAudit.Outcome);
        Assert.Equal("corr-bad", failureAudit.CorrelationId);
    }

    [Fact]
    public async Task RefreshAsync_RotatesToken_AndDetectsReuseAttack()
    {
        var (service, db, _) = CreateSut();
        var initial = await service.RegisterAsync(
            new RegisterRequest("Laura", "laura@ejemplo.do", "00111111114", "Segura123!"),
            Ctx());

        var rotated = await service.RefreshAsync(new RefreshTokenRequest(initial.RefreshToken), Ctx("corr-rot"));
        Assert.NotEqual(initial.RefreshToken, rotated.RefreshToken);

        // Simulamos un atacante reenviando el refresh token original ya rotado.
        var ex = await Assert.ThrowsAsync<UnauthorizedDomainException>(() =>
            service.RefreshAsync(new RefreshTokenRequest(initial.RefreshToken), Ctx("corr-reuse")));
        Assert.Equal("TOKEN_REUSE_DETECTED", ex.ErrorCode);

        // Toda la familia debe quedar revocada (incluido el token rotado legítimo).
        var activeCount = await db.RefreshTokens.CountAsync(t => t.RevokedAt == null);
        Assert.Equal(0, activeCount);

        var reuseAudit = await db.AuditLogs.FirstOrDefaultAsync(a => a.Action == "AUTH_REFRESH_REUSE_DETECTED");
        Assert.NotNull(reuseAudit);
        Assert.Equal("DENIED", reuseAudit!.Outcome);
    }

    [Fact]
    public async Task LogoutAsync_RevokesToken_AndIsIdempotent()
    {
        var (service, _, _) = CreateSut();
        var auth = await service.RegisterAsync(
            new RegisterRequest("Pedro", "pedro@ejemplo.do", "00111111115", "Segura123!"),
            Ctx());

        await service.LogoutAsync(new LogoutRequest(auth.RefreshToken), Ctx());
        await service.LogoutAsync(new LogoutRequest("token-inexistente-idempotente"), Ctx());

        await Assert.ThrowsAsync<UnauthorizedDomainException>(() =>
            service.RefreshAsync(new RefreshTokenRequest(auth.RefreshToken), Ctx()));
    }
}
