using SaludPass.Domain.Entities;

namespace SaludPass.Application.Interfaces;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken ct = default);
    Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default);
    Task<bool> DocumentExistsAsync(string normalizedDocument, CancellationToken ct = default);
    Task AddAsync(User user, CancellationToken ct = default);
    Task<IReadOnlyList<User>> ListAsync(int take = 50, CancellationToken ct = default);
    Task<(int TotalAffiliates, int ActiveUsers)> GetCountsAsync(CancellationToken ct = default);
}

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByHashWithUserAsync(string tokenHash, CancellationToken ct = default);
    Task<IReadOnlyList<RefreshToken>> GetActiveByFamilyAsync(Guid familyId, CancellationToken ct = default);
    Task AddAsync(RefreshToken token, CancellationToken ct = default);
}

public interface IAuditLogRepository
{
    Task AddAsync(AuditLog log, CancellationToken ct = default);
    Task<IReadOnlyList<AuditLog>> ListRecentAsync(int take = 50, CancellationToken ct = default);
    Task<int> CountRecentAsync(TimeSpan window, CancellationToken ct = default);
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface IPasswordHasher
{
    string Hash(string plainPassword);
    bool Verify(string plainPassword, string storedHash);
}

public interface IJwtTokenService
{
    string GenerateAccessToken(User user);
    int AccessTokenExpiresInSeconds { get; }
    int RefreshTokenExpiresInDays { get; }
    (string RawToken, string TokenHash) GenerateRefreshToken();
    string HashToken(string rawToken);
}
