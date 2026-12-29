using Microsoft.EntityFrameworkCore;
using SaludPass.Application.Interfaces;
using SaludPass.Domain.Entities;

namespace SaludPass.Infrastructure.Persistence;

public class PolicyRepository : IPolicyRepository
{
    private readonly SaludPassDbContext _db;

    public PolicyRepository(SaludPassDbContext db) => _db = db;

    public async Task<IReadOnlyList<Policy>> ListByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        await _db.Policies.AsNoTracking()
            .Include(p => p.User)
            .Include(p => p.Plan)
            .Include(p => p.Dependents)
            .Where(p => p.UserId == userId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

    public Task<Policy?> GetByIdWithDetailsAsync(Guid policyId, CancellationToken ct = default) =>
        _db.Policies
            .Include(p => p.User)
            .Include(p => p.Plan)
            .Include(p => p.Dependents)
            .FirstOrDefaultAsync(p => p.Id == policyId, ct);

    public Task<Policy?> GetByPolicyNumberAsync(string policyNumber, CancellationToken ct = default) =>
        _db.Policies
            .Include(p => p.User)
            .Include(p => p.Plan)
            .Include(p => p.Dependents)
            .FirstOrDefaultAsync(p => p.PolicyNumber == policyNumber, ct);

    public async Task<IReadOnlyList<Policy>> ListAllWithDetailsAsync(int take = 50, CancellationToken ct = default) =>
        await _db.Policies.AsNoTracking()
            .Include(p => p.User)
            .Include(p => p.Plan)
            .Include(p => p.Dependents)
            .OrderByDescending(p => p.CreatedAt)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(ct);

    public Task AddDependentAsync(Dependent dependent, CancellationToken ct = default) =>
        _db.Dependents.AddAsync(dependent, ct).AsTask();

    public async Task<(int TotalPolicies, int ActiveDependents)> GetPolicyCountsAsync(CancellationToken ct = default)
    {
        var totalPolicies = await _db.Policies.CountAsync(ct);
        var activeDependents = await _db.Dependents.CountAsync(d => d.IsActive, ct);
        return (totalPolicies, activeDependents);
    }
}
