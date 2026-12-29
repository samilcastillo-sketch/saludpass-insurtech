using SaludPass.Domain.Entities;

namespace SaludPass.Application.Interfaces;

public interface IPolicyRepository
{
    Task<IReadOnlyList<Policy>> ListByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<Policy?> GetByIdWithDetailsAsync(Guid policyId, CancellationToken ct = default);
    Task<Policy?> GetByPolicyNumberAsync(string policyNumber, CancellationToken ct = default);
    Task<IReadOnlyList<Policy>> ListAllWithDetailsAsync(int take = 50, CancellationToken ct = default);
    Task AddDependentAsync(Dependent dependent, CancellationToken ct = default);
    Task<(int TotalPolicies, int ActiveDependents)> GetPolicyCountsAsync(CancellationToken ct = default);
}

public record DigitalCardClaims(
    Guid PolicyId,
    string PolicyNumber,
    string MemberCardCode,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt
);

public interface IDigitalCardTokenService
{
    (string QrPayload, string VerificationCode, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt) SignCard(Policy policy, TimeSpan offlineTtl);
    bool TryVerifySignature(string qrPayload, out DigitalCardClaims? claims, out string reasonCode);
}
