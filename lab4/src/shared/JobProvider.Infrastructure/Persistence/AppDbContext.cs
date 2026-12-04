using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace JobProvider.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Vacancy> Vacancies => Set<Vacancy>();
    public DbSet<VacancySnapshot> VacancySnapshots => Set<VacancySnapshot>();
    public DbSet<SearchQuery> SearchQueries => Set<SearchQuery>();
    public DbSet<SearchQueryBlacklistPhrase> SearchQueryBlacklistPhrases => Set<SearchQueryBlacklistPhrase>();
    public DbSet<CollectionRun> CollectionRuns => Set<CollectionRun>();
    public DbSet<ProviderApiKey> ProviderApiKeys => Set<ProviderApiKey>();
    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Vacancy>(e =>
        {
            e.HasKey(v => v.Id);
            e.HasIndex(v => new { v.ExternalId, v.Provider }).IsUnique();
            e.HasIndex(v => v.Provider);
            e.HasIndex(v => v.LastSeenAt);
            e.Property(v => v.SalaryFrom).HasColumnType("decimal(18,2)");
            e.Property(v => v.SalaryTo).HasColumnType("decimal(18,2)");
            e.Property(v => v.BlacklistReason)
                .HasConversion<long>()
                .HasDefaultValue(BlacklistReason.None);
            e.Property(v => v.QualityScore).HasColumnType("decimal(5,4)").HasDefaultValue(0m);
            e.Property(v => v.TrustScore).HasColumnType("decimal(5,4)").HasDefaultValue(0m);
            e.Property(v => v.IsBlacklist).HasDefaultValue(false);
            e.Property(v => v.IsDeleted).HasDefaultValue(false);
            e.Property(v => v.SalaryNormalized).HasColumnType("decimal(18,2)").HasDefaultValue(0m);

            e.HasIndex(v => v.IsBlacklist);
            e.HasIndex(v => v.IsDeleted);
            e.HasIndex(v => v.QualityScore);
        });

        modelBuilder.Entity<VacancySnapshot>(e =>
        {
            e.HasKey(s => s.Id);
            e.HasIndex(s => s.VacancyId);
            e.HasIndex(s => s.CapturedAt);
            e.Property(s => s.SalaryFrom).HasColumnType("decimal(18,2)");
            e.Property(s => s.SalaryTo).HasColumnType("decimal(18,2)");
            e.HasOne(s => s.Vacancy).WithMany(v => v.Snapshots).HasForeignKey(s => s.VacancyId);
            e.HasOne(s => s.CollectionRun).WithMany(r => r.Snapshots).HasForeignKey(s => s.CollectionRunId);
        });

        modelBuilder.Entity<SearchQuery>(e =>
        {
            e.HasKey(q => q.Id);
            e.HasIndex(q => q.IsActive);
        });

        modelBuilder.Entity<SearchQueryBlacklistPhrase>(e =>
        {
            e.HasKey(p => p.Id);
            e.Property(p => p.Phrase).HasMaxLength(500);
            e.HasIndex(p => new { p.SearchQueryId, p.Phrase }).IsUnique();
            e.HasOne(p => p.SearchQuery)
                .WithMany(q => q.BlacklistPhrases)
                .HasForeignKey(p => p.SearchQueryId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CollectionRun>(e =>
        {
            e.HasKey(r => r.Id);
            e.HasIndex(r => r.SearchQueryId);
            e.HasIndex(r => r.Status);
            e.HasOne(r => r.SearchQuery).WithMany(q => q.CollectionRuns).HasForeignKey(r => r.SearchQueryId);
        });

        modelBuilder.Entity<ProviderApiKey>(e =>
        {
            e.HasKey(k => k.Id);
            e.HasIndex(k => new { k.Provider, k.IsActive });
        });

        modelBuilder.Entity<AuditLogEntry>(e =>
        {
            e.HasKey(a => a.Id);
            e.HasIndex(a => a.Timestamp);
            e.HasIndex(a => a.EventType);
        });
    }
}
