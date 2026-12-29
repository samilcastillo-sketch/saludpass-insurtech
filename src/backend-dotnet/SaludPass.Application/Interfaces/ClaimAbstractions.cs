using SaludPass.Domain.Entities;
using SaludPass.Domain.Enums;

namespace SaludPass.Application.Interfaces;

public interface IClaimRepository
{
    Task AddAsync(MedicalClaim claim, CancellationToken ct = default);
    Task<MedicalClaim?> GetByIdWithDetailsAsync(Guid claimId, CancellationToken ct = default);
    Task<ClaimAttachment?> GetAttachmentByIdAsync(Guid attachmentId, CancellationToken ct = default);
    Task<IReadOnlyList<MedicalClaim>> ListByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<MedicalClaim>> ListForBackofficeAsync(ClaimStatus? statusFilter = null, int take = 50, CancellationToken ct = default);
    Task AddAttachmentAsync(ClaimAttachment attachment, CancellationToken ct = default);
    Task AddStatusHistoryAsync(ClaimStatusHistory entry, CancellationToken ct = default);
    Task<int> CountAllAsync(CancellationToken ct = default);
}

public interface IPrivateFileStorage
{
    Task<string> SaveAsync(byte[] content, string contentType, CancellationToken ct = default);
    Task<byte[]?> ReadAsync(string storageKey, CancellationToken ct = default);
}

public record FileAccessTokenClaims(
    Guid AttachmentId,
    Guid ClaimId,
    DateTimeOffset ExpiresAt
);

public interface IFileAccessTokenService
{
    (string Token, DateTimeOffset ExpiresAt) CreateDownloadToken(Guid attachmentId, Guid claimId, TimeSpan ttl);
    bool TryValidateToken(string token, out FileAccessTokenClaims? claims);
}
