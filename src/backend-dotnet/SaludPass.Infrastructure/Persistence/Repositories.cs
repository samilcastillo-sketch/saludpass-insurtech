using Microsoft.EntityFrameworkCore;
using SaludPass.Application.Interfaces;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;

namespace SaludPass.Infrastructure.Persistence;

public class UserRepository : IUserRepository
{
    private readonly SaludPassDbContext _db;

    public UserRepository(SaludPassDbContext db) => _db = db;

    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default) =>
        _db.Users.AnyAsync(u => u.Email == normalizedEmail, ct);

    public Task<bool> DocumentExistsAsync(string normalizedDocument, CancellationToken ct = default) =>
        _db.Users.AnyAsync(u => u.DocumentId == normalizedDocument, ct);

    public Task AddAsync(User user, CancellationToken ct = default) =>
        _db.Users.AddAsync(user, ct).AsTask();

    public async Task<IReadOnlyList<User>> ListAsync(int take = 50, CancellationToken ct = default) =>
        await _db.Users.AsNoTracking()
            .OrderByDescending(u => u.CreatedAt)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(ct);

    public async Task<(int TotalAffiliates, int ActiveUsers)> GetCountsAsync(CancellationToken ct = default)
    {
        var affiliates = await _db.Users.CountAsync(u => u.Role == UserRole.Afiliado, ct);
        var active = await _db.Users.CountAsync(u => u.IsActive, ct);
        return (affiliates, active);
    }
}

public class RefreshTokenRepository : IRefreshTokenRepository
{
    private readonly SaludPassDbContext _db;

    public RefreshTokenRepository(SaludPassDbContext db) => _db = db;

    public Task<RefreshToken?> GetByHashWithUserAsync(string tokenHash, CancellationToken ct = default) =>
        _db.RefreshTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task<IReadOnlyList<RefreshToken>> GetActiveByFamilyAsync(Guid familyId, CancellationToken ct = default) =>
        await _db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ToListAsync(ct);

    public Task AddAsync(RefreshToken token, CancellationToken ct = default) =>
        _db.RefreshTokens.AddAsync(token, ct).AsTask();
}

public class AuditLogRepository : IAuditLogRepository
{
    private readonly SaludPassDbContext _db;

    public AuditLogRepository(SaludPassDbContext db) => _db = db;

    public Task AddAsync(AuditLog log, CancellationToken ct = default) =>
        _db.AuditLogs.AddAsync(log, ct).AsTask();

    public async Task<IReadOnlyList<AuditLog>> ListRecentAsync(int take = 50, CancellationToken ct = default) =>
        await _db.AuditLogs.AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(ct);

    public Task<int> CountRecentAsync(TimeSpan window, CancellationToken ct = default)
    {
        var cutoff = DateTimeOffset.UtcNow.Subtract(window);
        return _db.AuditLogs.CountAsync(a => a.CreatedAt >= cutoff, ct);
    }
}
