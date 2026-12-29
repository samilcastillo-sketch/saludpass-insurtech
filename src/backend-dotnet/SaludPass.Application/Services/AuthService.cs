using SaludPass.Application.DTOs;
using SaludPass.Application.Interfaces;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;
using SaludPass.Domain.Exceptions;

namespace SaludPass.Application.Services;

public record RequestContext(string? IpAddress, string? CorrelationId);

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, RequestContext context, CancellationToken ct = default);
    Task<AuthResponse> LoginAsync(LoginRequest request, RequestContext context, CancellationToken ct = default);
    Task<AuthResponse> RefreshAsync(RefreshTokenRequest request, RequestContext context, CancellationToken ct = default);
    Task LogoutAsync(LogoutRequest request, RequestContext context, CancellationToken ct = default);
    Task<UserProfileDto> GetProfileAsync(Guid userId, CancellationToken ct = default);
}

public class AuthService : IAuthService
{
    private readonly IUserRepository _users;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IAuditLogRepository _auditLogs;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenService _jwtService;
    private readonly IUnitOfWork _unitOfWork;

    public AuthService(
        IUserRepository users,
        IRefreshTokenRepository refreshTokens,
        IAuditLogRepository auditLogs,
        IPasswordHasher passwordHasher,
        IJwtTokenService jwtService,
        IUnitOfWork unitOfWork)
    {
        _users = users;
        _refreshTokens = refreshTokens;
        _auditLogs = auditLogs;
        _passwordHasher = passwordHasher;
        _jwtService = jwtService;
        _unitOfWork = unitOfWork;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, RequestContext context, CancellationToken ct = default)
    {
        var email = UserMappingHelper.NormalizeEmail(request.Email);
        var documentId = UserMappingHelper.NormalizeDocumentId(request.DocumentId);

        if (documentId.Length != 11)
            throw new ValidationDomainException("La cédula debe contener exactamente 11 dígitos.", "INVALID_DOCUMENT_ID");

        if (!HasStrongPassword(request.Password))
            throw new ValidationDomainException(
                "La contraseña debe tener al menos 8 caracteres, una mayúscula, una minúscula y un número.",
                "WEAK_PASSWORD");

        if (await _users.EmailExistsAsync(email, ct))
            throw new ConflictDomainException("Ya existe una cuenta registrada con este correo.", "EMAIL_ALREADY_EXISTS");

        if (await _users.DocumentExistsAsync(documentId, ct))
            throw new ConflictDomainException("Ya existe una cuenta registrada con este documento.", "DOCUMENT_ALREADY_EXISTS");

        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            DocumentId = documentId,
            PasswordHash = _passwordHasher.Hash(request.Password),
            Role = UserRole.Afiliado, // Siempre se registra con el menor privilegio posible
            IsActive = true,
            LastLoginAt = DateTimeOffset.UtcNow
        };

        await _users.AddAsync(user, ct);
        var (rawRefresh, tokenHash) = _jwtService.GenerateRefreshToken();

        await _refreshTokens.AddAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = tokenHash,
            FamilyId = Guid.NewGuid(),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(_jwtService.RefreshTokenExpiresInDays),
            CreatedByIp = context.IpAddress
        }, ct);

        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = "AUTH_REGISTER",
            Outcome = "SUCCESS",
            Resource = "/api/v1/auth/register",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"Role={user.Role.ToClaimValue()}"
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        var accessToken = _jwtService.GenerateAccessToken(user);
        return new AuthResponse(accessToken, rawRefresh, "Bearer", _jwtService.AccessTokenExpiresInSeconds, user.ToProfileDto());
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, RequestContext context, CancellationToken ct = default)
    {
        var email = UserMappingHelper.NormalizeEmail(request.Email);
        var user = await _users.GetByEmailAsync(email, ct);

        if (user is null || !user.IsActive || !_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            await _auditLogs.AddAsync(new AuditLog
            {
                UserId = user?.Id,
                Action = "AUTH_LOGIN",
                Outcome = "FAILURE",
                Resource = "/api/v1/auth/login",
                CorrelationId = context.CorrelationId,
                IpAddress = context.IpAddress,
                Details = "Credenciales inválidas o cuenta inactiva"
            }, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            throw new UnauthorizedDomainException("Correo o contraseña inválidos.", "INVALID_CREDENTIALS");
        }

        user.LastLoginAt = DateTimeOffset.UtcNow;

        var (rawRefresh, tokenHash) = _jwtService.GenerateRefreshToken();
        await _refreshTokens.AddAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = tokenHash,
            FamilyId = Guid.NewGuid(),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(_jwtService.RefreshTokenExpiresInDays),
            CreatedByIp = context.IpAddress
        }, ct);

        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = "AUTH_LOGIN",
            Outcome = "SUCCESS",
            Resource = "/api/v1/auth/login",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"Role={user.Role.ToClaimValue()}"
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        var accessToken = _jwtService.GenerateAccessToken(user);
        return new AuthResponse(accessToken, rawRefresh, "Bearer", _jwtService.AccessTokenExpiresInSeconds, user.ToProfileDto());
    }

    public async Task<AuthResponse> RefreshAsync(RefreshTokenRequest request, RequestContext context, CancellationToken ct = default)
    {
        var incomingHash = _jwtService.HashToken(request.RefreshToken);
        var existingToken = await _refreshTokens.GetByHashWithUserAsync(incomingHash, ct);

        if (existingToken is null)
            throw new UnauthorizedDomainException("Refresh token inválido.", "INVALID_REFRESH_TOKEN");

        // Detección de reutilización: si alguien reenvía un token ya rotado, se revoca toda la familia.
        if (existingToken.IsRevoked)
        {
            var familyTokens = await _refreshTokens.GetActiveByFamilyAsync(existingToken.FamilyId, ct);
            foreach (var activeToken in familyTokens)
            {
                activeToken.RevokedAt = DateTimeOffset.UtcNow;
                activeToken.RevokedReason = "REUSE_DETECTED";
            }

            await _auditLogs.AddAsync(new AuditLog
            {
                UserId = existingToken.UserId,
                Action = "AUTH_REFRESH_REUSE_DETECTED",
                Outcome = "DENIED",
                Resource = "/api/v1/auth/refresh",
                CorrelationId = context.CorrelationId,
                IpAddress = context.IpAddress,
                Details = $"FamilyId={existingToken.FamilyId}; RevokedCount={familyTokens.Count}"
            }, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            throw new UnauthorizedDomainException("Sesión revocada por seguridad. Inicia sesión nuevamente.", "TOKEN_REUSE_DETECTED");
        }

        if (existingToken.IsExpired || !existingToken.User.IsActive)
            throw new UnauthorizedDomainException("El refresh token ha expirado.", "REFRESH_TOKEN_EXPIRED");

        var (newRawRefresh, newHash) = _jwtService.GenerateRefreshToken();

        existingToken.RevokedAt = DateTimeOffset.UtcNow;
        existingToken.RevokedReason = "ROTATED";
        existingToken.ReplacedByTokenHash = newHash;

        await _refreshTokens.AddAsync(new RefreshToken
        {
            UserId = existingToken.UserId,
            TokenHash = newHash,
            FamilyId = existingToken.FamilyId,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(_jwtService.RefreshTokenExpiresInDays),
            CreatedByIp = context.IpAddress
        }, ct);

        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = existingToken.UserId,
            Action = "AUTH_REFRESH",
            Outcome = "SUCCESS",
            Resource = "/api/v1/auth/refresh",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress,
            Details = $"FamilyId={existingToken.FamilyId}"
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        var accessToken = _jwtService.GenerateAccessToken(existingToken.User);
        return new AuthResponse(accessToken, newRawRefresh, "Bearer", _jwtService.AccessTokenExpiresInSeconds, existingToken.User.ToProfileDto());
    }

    public async Task LogoutAsync(LogoutRequest request, RequestContext context, CancellationToken ct = default)
    {
        var hash = _jwtService.HashToken(request.RefreshToken);
        var existingToken = await _refreshTokens.GetByHashWithUserAsync(hash, ct);

        if (existingToken is null)
            return; // Idempotente: cerrar sesión sobre un token inexistente no filtra información.

        if (!existingToken.IsRevoked)
        {
            existingToken.RevokedAt = DateTimeOffset.UtcNow;
            existingToken.RevokedReason = "LOGOUT";
        }

        await _auditLogs.AddAsync(new AuditLog
        {
            UserId = existingToken.UserId,
            Action = "AUTH_LOGOUT",
            Outcome = "SUCCESS",
            Resource = "/api/v1/auth/logout",
            CorrelationId = context.CorrelationId,
            IpAddress = context.IpAddress
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<UserProfileDto> GetProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _users.GetByIdAsync(userId, ct)
                   ?? throw new NotFoundDomainException("Usuario no encontrado.", "USER_NOT_FOUND");
        return user.ToProfileDto();
    }

    private static bool HasStrongPassword(string password) =>
        password.Length >= 8 &&
        password.Any(char.IsUpper) &&
        password.Any(char.IsLower) &&
        password.Any(char.IsDigit);
}
