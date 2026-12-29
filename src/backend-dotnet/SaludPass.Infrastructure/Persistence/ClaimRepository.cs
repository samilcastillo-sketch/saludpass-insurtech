using Microsoft.EntityFrameworkCore;
using SaludPass.Application.Interfaces;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;

namespace SaludPass.Infrastructure.Persistence;

public class ClaimRepository : IClaimRepository
{
    private readonly SaludPassDbContext _db;

    public ClaimRepository(SaludPassDbContext db) => _db = db;

    public Task AddAsync(MedicalClaim claim, CancellationToken ct = default) =>
        _db.MedicalClaims.AddAsync(claim, ct).AsTask();

    public Task<MedicalClaim?> GetByIdWithDetailsAsync(Guid claimId, CancellationToken ct = default) =>
        _db.MedicalClaims
            .Include(c => c.Policy)
                .ThenInclude(p => p.Plan)
            .Include(c => c.User)
            .Include(c => c.Dependent)
            .Include(c => c.Attachments)
            .Include(c => c.StatusHistory)
            .FirstOrDefaultAsync(c => c.Id == claimId, ct);

    public Task<ClaimAttachment?> GetAttachmentByIdAsync(Guid attachmentId, CancellationToken ct = default) =>
        _db.ClaimAttachments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == attachmentId, ct);

    public async Task<IReadOnlyList<MedicalClaim>> ListByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        await _db.MedicalClaims.AsNoTracking()
            .Include(c => c.Policy)
            .Include(c => c.User)
            .Include(c => c.Dependent)
            .Include(c => c.Attachments)
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.UpdatedAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<MedicalClaim>> ListForBackofficeAsync(ClaimStatus? statusFilter = null, int take = 50, CancellationToken ct = default)
    {
        var query = _db.MedicalClaims.AsNoTracking()
            .Include(c => c.Policy)
            .Include(c => c.User)
            .Include(c => c.Dependent)
            .Include(c => c.Attachments)
            .AsQueryable();

        if (statusFilter.HasValue)
            query = query.Where(c => c.Status == statusFilter.Value);

        return await query
            .OrderByDescending(c => c.UpdatedAt)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(ct);
    }

    public Task AddAttachmentAsync(ClaimAttachment attachment, CancellationToken ct = default) =>
        _db.ClaimAttachments.AddAsync(attachment, ct).AsTask();

    public Task AddStatusHistoryAsync(ClaimStatusHistory entry, CancellationToken ct = default) =>
        _db.ClaimStatusHistory.AddAsync(entry, ct).AsTask();

    public Task<int> CountAllAsync(CancellationToken ct = default) =>
        _db.MedicalClaims.CountAsync(ct);
}
