using SaludPass.Domain.Enums;

namespace SaludPass.Domain.Entities;

public class InsurancePlan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty; // Ej: PLAN-ROYAL
    public string Name { get; set; } = string.Empty;
    public string CoverageType { get; set; } = "SALUD"; // SALUD | VIDA | AUTO
    public decimal MonthlyPremiumDop { get; set; }
    public decimal AnnualCoverageLimitDop { get; set; }
    public int CopayPercent { get; set; }
    public int MaxDependents { get; set; } = 5;
    public string Description { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public ICollection<Policy> Policies { get; set; } = new List<Policy>();
}

public class Policy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string PolicyNumber { get; set; } = string.Empty; // Ej: SP-2026-000101
    public string MemberCardCode { get; set; } = string.Empty; // Ej: 8091-0001-0101

    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public Guid PlanId { get; set; }
    public InsurancePlan Plan { get; set; } = null!;

    public PolicyStatus Status { get; set; } = PolicyStatus.Active;
    public DateTimeOffset StartDate { get; set; }
    public DateTimeOffset EndDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Dependent> Dependents { get; set; } = new List<Dependent>();

    public bool IsCurrentlyValid(DateTimeOffset now) =>
        Status == PolicyStatus.Active && now >= StartDate && now <= EndDate;
}

public class Dependent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PolicyId { get; set; }
    public Policy Policy { get; set; } = null!;

    public string FullName { get; set; } = string.Empty;
    public string? DocumentId { get; set; } // Opcional para menores de edad
    public RelationshipType Relationship { get; set; }
    public DateOnly BirthDate { get; set; }
    public string MemberCardCode { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RemovedAt { get; set; }
}
