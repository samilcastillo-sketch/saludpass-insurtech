using Microsoft.EntityFrameworkCore;
using SaludPass.Application.Interfaces;
using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;

namespace SaludPass.Infrastructure.Persistence;

public class PaymentRepository : IPaymentRepository
{
    private readonly SaludPassDbContext _db;

    public PaymentRepository(SaludPassDbContext db) => _db = db;

    public Task<PremiumPayment?> GetByIdWithDetailsAsync(Guid paymentId, CancellationToken ct = default) =>
        _db.PremiumPayments.AsNoTracking()
            .Include(p => p.Policy)
                .ThenInclude(pl => pl.Plan)
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct);

    public Task<PremiumPayment?> GetByIdempotencyKeyAsync(Guid userId, string idempotencyKey, CancellationToken ct = default) =>
        _db.PremiumPayments.AsNoTracking()
            .Include(p => p.Policy)
                .ThenInclude(pl => pl.Plan)
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.UserId == userId && p.IdempotencyKey == idempotencyKey, ct);

    public Task<bool> ExistsCompletedForPeriodAsync(Guid policyId, int periodYear, int periodMonth, CancellationToken ct = default) =>
        _db.PremiumPayments.AnyAsync(
            p => p.PolicyId == policyId
                 && p.PeriodYear == periodYear
                 && p.PeriodMonth == periodMonth
                 && p.Status == PaymentStatus.Completed,
            ct);

    public async Task<IReadOnlyList<PremiumPayment>> ListByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        await _db.PremiumPayments.AsNoTracking()
            .Include(p => p.Policy)
                .ThenInclude(pl => pl.Plan)
            .Include(p => p.User)
            .Where(p => p.UserId == userId)
            .OrderByDescending(p => p.PaidAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PremiumPayment>> ListAllForBackofficeAsync(int take = 50, CancellationToken ct = default) =>
        await _db.PremiumPayments.AsNoTracking()
            .Include(p => p.Policy)
                .ThenInclude(pl => pl.Plan)
            .Include(p => p.User)
            .OrderByDescending(p => p.PaidAt)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(ct);

    public Task<int> CountAllAsync(CancellationToken ct = default) =>
        _db.PremiumPayments.CountAsync(ct);

    public async Task<bool> TrySaveAtomicAsync(PremiumPayment payment, AuditLog auditLog, CancellationToken ct = default)
    {
        await _db.PremiumPayments.AddAsync(payment, ct);
        await _db.AuditLogs.AddAsync(auditLog, ct);

        try
        {
            await _db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            _db.Entry(payment).State = EntityState.Detached;
            _db.Entry(auditLog).State = EntityState.Detached;
            return false;
        }
    }
}
