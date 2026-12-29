using SaludPass.Domain.Enums;

namespace SaludPass.Domain.Entities;

public class MedicalClaim
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ClaimNumber { get; set; } = string.Empty; // Ej: AUT-2026-000001

    public Guid PolicyId { get; set; }
    public Policy Policy { get; set; } = null!;

    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public Guid? DependentId { get; set; }
    public Dependent? Dependent { get; set; }

    public ClaimType Type { get; set; }
    public ClaimStatus Status { get; set; } = ClaimStatus.Received;

    public string ProviderName { get; set; } = string.Empty; // Clínica, hospital o laboratorio
    public string ProcedureSummary { get; set; } = string.Empty;
    public decimal RequestedAmountDop { get; set; }
    public decimal? ApprovedAmountDop { get; set; }

    public string? ReviewerNotes { get; set; }
    public Guid? ReviewedByUserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAt { get; set; }

    public ICollection<ClaimAttachment> Attachments { get; set; } = new List<ClaimAttachment>();
    public ICollection<ClaimStatusHistory> StatusHistory { get; set; } = new List<ClaimStatusHistory>();
}

public class ClaimAttachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClaimId { get; set; }
    public MedicalClaim Claim { get; set; } = null!;

    /// <summary>
    /// Nombre original saneado solo para visualización; nunca se usa como ruta en disco.
    /// </summary>
    public string OriginalFileName { get; set; } = string.Empty;

    /// <summary>
    /// Clave opaca única en el almacenamiento privado (S3/MinIO o disco local).
    /// </summary>
    public string StorageKey { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string Sha256Checksum { get; set; } = string.Empty;

    public Guid UploadedByUserId { get; set; }
    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class ClaimStatusHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClaimId { get; set; }
    public MedicalClaim Claim { get; set; } = null!;

    public ClaimStatus? FromStatus { get; set; }
    public ClaimStatus ToStatus { get; set; }
    public Guid ChangedByUserId { get; set; }
    public string ChangedByRole { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
