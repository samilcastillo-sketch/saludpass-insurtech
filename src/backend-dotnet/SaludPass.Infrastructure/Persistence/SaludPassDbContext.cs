using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SaludPass.Application.Interfaces;
using SaludPass.Domain.Entities;

namespace SaludPass.Infrastructure.Persistence;

public class SaludPassDbContext : DbContext, IUnitOfWork
{
    public SaludPassDbContext(DbContextOptions<SaludPassDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<InsurancePlan> InsurancePlans => Set<InsurancePlan>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<Dependent> Dependents => Set<Dependent>();
    public DbSet<MedicalClaim> MedicalClaims => Set<MedicalClaim>();
    public DbSet<ClaimAttachment> ClaimAttachments => Set<ClaimAttachment>();
    public DbSet<ClaimStatusHistory> ClaimStatusHistory => Set<ClaimStatusHistory>();
    public DbSet<PremiumPayment> PremiumPayments => Set<PremiumPayment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(u => u.Id);
            entity.Property(u => u.FullName).IsRequired().HasMaxLength(120);
            entity.Property(u => u.Email).IsRequired().HasMaxLength(180);
            entity.Property(u => u.DocumentId).IsRequired().HasMaxLength(20);
            entity.Property(u => u.PasswordHash).IsRequired().HasMaxLength(512);
            entity.Property(u => u.Role).HasConversion<string>().HasMaxLength(30).IsRequired();
            entity.HasIndex(u => u.Email).IsUnique();
            entity.HasIndex(u => u.DocumentId).IsUnique();
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("refresh_tokens");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.TokenHash).IsRequired().HasMaxLength(128);
            entity.Property(t => t.ReplacedByTokenHash).HasMaxLength(128);
            entity.Property(t => t.RevokedReason).HasMaxLength(64);
            entity.Property(t => t.CreatedByIp).HasMaxLength(64);
            entity.HasIndex(t => t.TokenHash).IsUnique();
            entity.HasIndex(t => t.FamilyId);

            entity.HasOne(t => t.User)
                  .WithMany(u => u.RefreshTokens)
                  .HasForeignKey(t => t.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("audit_logs");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Action).IsRequired().HasMaxLength(80);
            entity.Property(a => a.Outcome).IsRequired().HasMaxLength(20);
            entity.Property(a => a.Resource).HasMaxLength(200);
            entity.Property(a => a.CorrelationId).HasMaxLength(100);
            entity.Property(a => a.IpAddress).HasMaxLength(64);
            entity.Property(a => a.Details).HasMaxLength(500);
            entity.HasIndex(a => a.CreatedAt);
            entity.HasIndex(a => a.UserId);
        });

        modelBuilder.Entity<InsurancePlan>(entity =>
        {
            entity.ToTable("insurance_plans");
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Code).IsRequired().HasMaxLength(40);
            entity.Property(p => p.Name).IsRequired().HasMaxLength(120);
            entity.Property(p => p.CoverageType).IsRequired().HasMaxLength(30);
            entity.Property(p => p.MonthlyPremiumDop).HasPrecision(12, 2);
            entity.Property(p => p.AnnualCoverageLimitDop).HasPrecision(14, 2);
            entity.Property(p => p.Description).HasMaxLength(400);
            entity.HasIndex(p => p.Code).IsUnique();
        });

        modelBuilder.Entity<Policy>(entity =>
        {
            entity.ToTable("policies");
            entity.HasKey(p => p.Id);
            entity.Property(p => p.PolicyNumber).IsRequired().HasMaxLength(40);
            entity.Property(p => p.MemberCardCode).IsRequired().HasMaxLength(40);
            entity.Property(p => p.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.HasIndex(p => p.PolicyNumber).IsUnique();
            entity.HasIndex(p => p.MemberCardCode).IsUnique();
            entity.HasIndex(p => p.UserId);

            entity.HasOne(p => p.User)
                  .WithMany()
                  .HasForeignKey(p => p.UserId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(p => p.Plan)
                  .WithMany(pl => pl.Policies)
                  .HasForeignKey(p => p.PlanId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Dependent>(entity =>
        {
            entity.ToTable("dependents");
            entity.HasKey(d => d.Id);
            entity.Property(d => d.FullName).IsRequired().HasMaxLength(120);
            entity.Property(d => d.DocumentId).HasMaxLength(20);
            entity.Property(d => d.Relationship).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(d => d.MemberCardCode).IsRequired().HasMaxLength(50);
            entity.HasIndex(d => d.MemberCardCode).IsUnique();
            entity.HasIndex(d => d.PolicyId);

            entity.HasOne(d => d.Policy)
                  .WithMany(p => p.Dependents)
                  .HasForeignKey(d => d.PolicyId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MedicalClaim>(entity =>
        {
            entity.ToTable("medical_claims");
            entity.HasKey(c => c.Id);
            entity.Property(c => c.ClaimNumber).IsRequired().HasMaxLength(40);
            entity.Property(c => c.Type).HasConversion<string>().HasMaxLength(30).IsRequired();
            entity.Property(c => c.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(c => c.ProviderName).IsRequired().HasMaxLength(120);
            entity.Property(c => c.ProcedureSummary).IsRequired().HasMaxLength(500);
            entity.Property(c => c.RequestedAmountDop).HasPrecision(14, 2);
            entity.Property(c => c.ApprovedAmountDop).HasPrecision(14, 2);
            entity.Property(c => c.ReviewerNotes).HasMaxLength(500);
            entity.HasIndex(c => c.ClaimNumber).IsUnique();
            entity.HasIndex(c => c.UserId);
            entity.HasIndex(c => c.Status);

            entity.HasOne(c => c.Policy)
                  .WithMany()
                  .HasForeignKey(c => c.PolicyId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(c => c.User)
                  .WithMany()
                  .HasForeignKey(c => c.UserId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(c => c.Dependent)
                  .WithMany()
                  .HasForeignKey(c => c.DependentId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ClaimAttachment>(entity =>
        {
            entity.ToTable("claim_attachments");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.OriginalFileName).IsRequired().HasMaxLength(120);
            entity.Property(a => a.StorageKey).IsRequired().HasMaxLength(120);
            entity.Property(a => a.ContentType).IsRequired().HasMaxLength(60);
            entity.Property(a => a.Sha256Checksum).IsRequired().HasMaxLength(64);
            entity.HasIndex(a => a.StorageKey).IsUnique();
            entity.HasIndex(a => a.ClaimId);

            entity.HasOne(a => a.Claim)
                  .WithMany(c => c.Attachments)
                  .HasForeignKey(a => a.ClaimId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ClaimStatusHistory>(entity =>
        {
            entity.ToTable("claim_status_history");
            entity.HasKey(h => h.Id);
            entity.Property(h => h.FromStatus).HasConversion<string>().HasMaxLength(20);
            entity.Property(h => h.ToStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(h => h.ChangedByRole).IsRequired().HasMaxLength(30);
            entity.Property(h => h.Notes).HasMaxLength(500);
            entity.HasIndex(h => h.ClaimId);

            entity.HasOne(h => h.Claim)
                  .WithMany(c => c.StatusHistory)
                  .HasForeignKey(h => h.ClaimId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PremiumPayment>(entity =>
        {
            entity.ToTable("premium_payments");
            entity.HasKey(p => p.Id);
            entity.Property(p => p.ReceiptNumber).IsRequired().HasMaxLength(40);
            entity.Property(p => p.AmountDop).HasPrecision(14, 2);
            entity.Property(p => p.Currency).IsRequired().HasMaxLength(10);
            entity.Property(p => p.IdempotencyKey).IsRequired().HasMaxLength(100);
            entity.Property(p => p.RequestFingerprint).IsRequired().HasMaxLength(64);
            entity.Property(p => p.PaymentMethod).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(p => p.MaskedInstrument).IsRequired().HasMaxLength(30);
            entity.Property(p => p.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(p => p.GatewayReference).IsRequired().HasMaxLength(60);

            entity.HasIndex(p => p.ReceiptNumber).IsUnique();
            entity.HasIndex(p => new { p.UserId, p.IdempotencyKey }).IsUnique();
            entity.HasIndex(p => new { p.PolicyId, p.PeriodYear, p.PeriodMonth }).IsUnique();

            entity.HasOne(p => p.Policy)
                  .WithMany()
                  .HasForeignKey(p => p.PolicyId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(p => p.User)
                  .WithMany()
                  .HasForeignKey(p => p.UserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        // SQLite no traduce ORDER BY ni comparaciones >= sobre DateTimeOffset nativamente.
        // Guardamos UTC ticks en SQLite y mantenemos timestamptz nativo en PostgreSQL.
        if (Database.IsSqlite())
        {
            var utcTicksConverter = new ValueConverter<DateTimeOffset, long>(
                v => v.UtcTicks,
                v => new DateTimeOffset(v, TimeSpan.Zero));

            var nullableUtcTicksConverter = new ValueConverter<DateTimeOffset?, long?>(
                v => v.HasValue ? v.Value.UtcTicks : null,
                v => v.HasValue ? new DateTimeOffset(v.Value, TimeSpan.Zero) : null);

            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.ClrType == typeof(DateTimeOffset))
                        property.SetValueConverter(utcTicksConverter);
                    else if (property.ClrType == typeof(DateTimeOffset?))
                        property.SetValueConverter(nullableUtcTicksConverter);
                }
            }
        }
    }
}
