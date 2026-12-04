using Microsoft.EntityFrameworkCore;

namespace JobProvider.Infrastructure.Persistence;

/// <summary>
/// Создаёт таблицы в ClickHouse при старте хоста Qualifier.
/// EF-провайдер ClickHouse не поддерживает миграции, поэтому DDL выполняется напрямую.
/// </summary>
public static class ClickHouseSchemaInitializer
{
    /// <summary>
    /// Ключ дедупликации: одна актуальная строка на (запрос, провайдер, внешний ID).
    /// Version в ORDER BY быть НЕ ДОЛЖНО — иначе каждая версия становится отдельной строкой
    /// и ReplacingMergeTree/FINAL не схлопывают историю.
    /// </summary>
    public const string VacancyFactsSortingKey = "SearchQueryId, Provider, ExternalId";

    public const string QuerySalaryStatsSortingKey = "SearchQueryId";

    private const string VacancyFactsDdl = $"""
        CREATE TABLE IF NOT EXISTS vacancy_facts
        (
            Version           UInt64,
            InsertedAt        DateTime,

            VacancyId         UUID,
            SearchQueryId     UUID,
            ExternalId        String,
            Provider          LowCardinality(String),

            Title             String,
            CompanyName       Nullable(String),
            Location          Nullable(String),
            Url               Nullable(String),
            Experience        Nullable(String),
            Employment        Nullable(String),
            Schedule          Nullable(String),

            SalaryFrom        Nullable(Decimal(18,2)),
            SalaryTo          Nullable(Decimal(18,2)),
            SalaryCurrency    Nullable(String),
            SalaryNormalized  Decimal(18,2),

            PublishedAt       Nullable(DateTime),
            FirstSeenAt       DateTime,
            LastSeenAt        DateTime,
            LastChangedAt     Nullable(DateTime),

            QualityScore      Decimal(5,4),
            TrustScore        Decimal(5,4),
            IsBlacklist       UInt8,
            IsDeleted         UInt8,
            BlacklistReasons  Int64
        )
        ENGINE = ReplacingMergeTree(Version)
        PARTITION BY toYYYYMM(FirstSeenAt)
        ORDER BY ({VacancyFactsSortingKey})
        """;

    private const string QuerySalaryStatsDdl = $"""
        CREATE TABLE IF NOT EXISTS query_salary_stats
        (
            Version       UInt64,
            InsertedAt    DateTime,

            SearchQueryId UUID,
            Currency      LowCardinality(String),
            SampleSize    Int32,
            TotalCount    Int32,

            Median        Decimal(18,2),
            P5            Decimal(18,2),
            P95           Decimal(18,2),
            Min           Decimal(18,2),
            Max           Decimal(18,2)
        )
        ENGINE = ReplacingMergeTree(Version)
        ORDER BY ({QuerySalaryStatsSortingKey})
        """;

    public static async Task InitializeAsync(ClickHouseDbContext db, CancellationToken ct = default)
    {
        // Таблицы, созданные ранней (ошибочной) версией схемы с Version в ключе сортировки,
        // пересоздаём: дедупликация там физически невозможна, а данные — производные от Postgres.
        await DropIfSortingKeyMismatchedAsync(db, "vacancy_facts", VacancyFactsSortingKey, ct);
        await DropIfSortingKeyMismatchedAsync(db, "query_salary_stats", QuerySalaryStatsSortingKey, ct);

        await db.Database.ExecuteSqlRawAsync(VacancyFactsDdl, ct);
        await db.Database.ExecuteSqlRawAsync(QuerySalaryStatsDdl, ct);
    }

    // Имена таблиц — константы из этого же файла, пользовательский ввод сюда не попадает.
#pragma warning disable EF1002
    private static async Task DropIfSortingKeyMismatchedAsync(
        ClickHouseDbContext db, string table, string expectedSortingKey, CancellationToken ct)
    {
        var actual = await db.Database
            .SqlQueryRaw<string>(
                $"SELECT sorting_key AS Value FROM system.tables WHERE database = currentDatabase() AND name = '{table}'")
            .ToListAsync(ct);

        if (actual.Count == 0) return;
        if (string.Equals(actual[0], expectedSortingKey, StringComparison.OrdinalIgnoreCase)) return;

        await db.Database.ExecuteSqlRawAsync($"DROP TABLE IF EXISTS {table}", ct);
    }
#pragma warning restore EF1002

}
