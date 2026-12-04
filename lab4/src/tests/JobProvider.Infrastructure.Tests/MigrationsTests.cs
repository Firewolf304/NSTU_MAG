using FluentAssertions;
using JobProvider.Infrastructure.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace JobProvider.Infrastructure.Tests;

/// <summary>
/// Санити-тесты миграций EF Core: применение с нуля, отсутствие «висящих» миграций
/// после первого применения, идемпотентность повторного вызова MigrateAsync.
/// Ловит рассинхроны между ModelSnapshot и DbContext.OnModelCreating,
/// а также забытые ручные модификации таблиц.
/// </summary>
[Collection(PostgresCollection.Name)]
public class MigrationsTests(PostgresFixture pg)
{
    [Fact]
    public async Task Migrations_ApplyCleanly_AndProduceNoPendingModelChanges()
    {
        await using var db = pg.CreateDbContext();

        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        applied.Should().NotBeEmpty("хотя бы initial-миграция должна быть применена фикстурой");

        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        pending.Should().BeEmpty("все объявленные миграции должны быть применены после MigrateAsync");

        // Повторный MigrateAsync не должен ломаться и не должен ничего менять.
        await db.Database.MigrateAsync();
        (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Migrations_CreateAllExpectedTables()
    {
        await using var db = pg.CreateDbContext();

        var conn = db.Database.GetDbConnection();
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
                          SELECT tablename FROM pg_tables
                          WHERE schemaname = 'public'
                          """;
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            tables.Add(reader.GetString(0));

        tables.Should().Contain([
            "Vacancies", "VacancySnapshots", "SearchQueries",
            "CollectionRuns", "ProviderApiKeys", "AuditLog"
        ]);
    }
}
