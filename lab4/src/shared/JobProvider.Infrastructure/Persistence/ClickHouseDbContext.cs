using JobProvider.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobProvider.Infrastructure.Persistence;

/// <summary>
/// EF-контекст для ClickHouse. Используется ТОЛЬКО хостом Qualifier.
/// Таблицы создаются сырым DDL в <see cref="ClickHouseSchemaInitializer"/>
/// (провайдер ClickHouse не поддерживает EF-миграции).
/// </summary>
public class ClickHouseDbContext(DbContextOptions<ClickHouseDbContext> options) : DbContext(options)
{
    public DbSet<VacancyFact> VacancyFacts => Set<VacancyFact>();
    public DbSet<QuerySalaryStats> QuerySalaryStats => Set<QuerySalaryStats>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<VacancyFact>(entity =>
        {
            entity.ToTable("vacancy_facts");
            // Ключ включает Version — это соответствует логике ReplacingMergeTree(Version)
            entity.HasKey(e => new { e.SearchQueryId, e.Provider, e.ExternalId, e.Version });

            entity.Property(e => e.Provider).IsRequired();
            entity.Property(e => e.ExternalId).IsRequired();
            entity.Property(e => e.Title).IsRequired();
        });

        modelBuilder.Entity<QuerySalaryStats>(entity =>
        {
            entity.ToTable("query_salary_stats");
            entity.HasKey(e => new { e.SearchQueryId, e.Version });

            entity.Property(e => e.Currency).IsRequired();
        });
    }
}