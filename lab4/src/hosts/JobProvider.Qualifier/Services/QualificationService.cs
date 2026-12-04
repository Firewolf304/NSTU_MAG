using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace JobProvider.Qualifier.Services;

/// <summary>
/// Пайплайн квалификации (один цикл) по каждому активному запросу:
/// 1. Определение «времени коллектора» — старт последнего успешного сбора.
/// 2. Подсчёт зарплатного среза (медиана/перцентили) по живым вакансиям.
/// 3. Полный пересчёт маски причин + скоринг (причины не накапливаются между циклами).
/// 4. Детект удалённых на провайдере — только если сбор реально был и вакансию в нём не увидели.
/// 5. Запись результатов в Postgres (источник истины) и фактов в ClickHouse.
/// </summary>
public class QualificationService(
    AppDbContext pg,
    ClickHouseDbContext ch,
    VacancyScoringService scoring,
    QualifierOptions options,
    ILogger<QualificationService> logger)
{
    /// <summary>Запуск одного цикла квалификации.</summary>
    public async Task RunCycleAsync(CancellationToken ct)
    {
        var queries = await pg.SearchQueries
            .AsNoTracking()
            .Where(q => q.IsActive)
            .Select(q => new { q.Id, q.Text })
            .ToListAsync(ct);

        logger.LogInformation("Квалификация: {Count} активных запросов", queries.Count);

        foreach (var query in queries)
        {
            ct.ThrowIfCancellationRequested();
            await QualifyQueryAsync(query.Id, query.Text, ct);
        }
    }

    /// <summary>
    /// Квалификация одного поискового запроса.
    /// </summary>
    public Task QualifyQueryAsync(Guid queryId, CancellationToken ct)
        => QualifyQueryAsync(queryId, null, ct);

    private async Task QualifyQueryAsync(Guid queryId, string? queryText, CancellationToken ct)
    {
        var queryBlacklistPhrases = await pg.SearchQueryBlacklistPhrases
            .AsNoTracking()
            .Where(p => p.SearchQueryId == queryId)
            .Select(p => p.Phrase)
            .ToListAsync(ct);

        var vacancies = await pg.Vacancies
            .Where(v => v.SearchQueryId == queryId)
            .ToListAsync(ct);

        if (vacancies.Count == 0) return;

        // ── 1. Время коллектора: старт последнего завершённого сбора ──
        var lastSweepAt = await GetLastSweepAtAsync(queryId, ct);
        var sweepAge = lastSweepAt.HasValue ? DateTimeOffset.UtcNow - lastSweepAt.Value : (TimeSpan?)null;
        var freshnessTrusted = sweepAge.HasValue && sweepAge.Value <= options.MaxCollectionRunAge;

        if (!freshnessTrusted)
        {
            // Коллектор молчит (или ни разу не отработал) — судить о пропаже вакансий нельзя.
            logger.LogWarning(
                "Запрос {QueryId}: последний успешный сбор {SweepAt} (возраст {Age}) — детект удалённых отключён",
                queryId, lastSweepAt, sweepAge);
        }

        // Контекст решает, имеем ли мы моральное право считать вакансию пропавшей.
        var freshnessAnchor = freshnessTrusted ? lastSweepAt : null;

        // ── 2. Зарплатный срез по вакансиям, живым на момент расчёта ──
        var stats = ComputeSalaryStats(queryId, vacancies);
        var context = new QualificationContext(freshnessAnchor, stats);

        // ── 3. Дубликаты контента ──
        var contentCounts = vacancies
            .Where(v => !string.IsNullOrEmpty(v.ContentHash))
            .GroupBy(v => v.ContentHash!)
            .ToDictionary(g => g.Key, g => g.Count());

        // ── 4. Пересчёт причин и скоринга ──
        var blacklisted = 0;
        var deleted = 0;
        var restored = 0;

        foreach (var v in vacancies)
        {
            var wasDeleted = v.IsDeleted;

            var dupCount = v.ContentHash is not null && contentCounts.TryGetValue(v.ContentHash, out var c) ? c : 1;
            var reasons = scoring.ApplyBlacklistRules(v, context, dupCount, queryBlacklistPhrases, queryText);

            // Удалена на провайдере — только по факту состоявшихся сборов.
            var missing = scoring.IsMissingOnProvider(v, context);
            if (missing) reasons |= BlacklistReason.ProviderDeleted;

            v.SalaryNormalized = VacancyScoringService.NormalizeSalary(v);
            v.QualityScore = scoring.ComputeQualityScore(v);
            v.TrustScore = scoring.ComputeTrustScore(v, stats);

            // Маска перезаписывается целиком: ошибочный вердикт прошлого цикла снимается сам.
            v.BlacklistReason = reasons;
            v.IsBlacklist = VacancyScoringService.IsHardBlacklisted(reasons);
            v.IsDeleted = missing;

            if (v.IsBlacklist) blacklisted++;
            if (v.IsDeleted) deleted++;
            if (wasDeleted && !v.IsDeleted) restored++;
        }

        // ── 5. Сохранение в Postgres (источник истины для ядра) ──
        await pg.SaveChangesAsync(ct);

        // ── 6. Факты в ClickHouse ──
        var version = (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var facts = vacancies.Select(v => ToFact(v, version)).ToList();
        await ch.VacancyFacts.AddRangeAsync(facts, ct);

        if (stats is not null)
        {
            stats.Version = version;
            stats.InsertedAt = DateTime.UtcNow;
            await ch.QuerySalaryStats.AddAsync(stats, ct);
        }

        await ch.SaveChangesAsync(ct);

        logger.LogInformation(
            "Запрос {QueryId}: всего {Total}, удалено {Deleted}, восстановлено {Restored}, в блэклисте {Blacklisted}, срез зарплат {Sample}",
            queryId, vacancies.Count, deleted, restored, blacklisted, stats?.SampleSize ?? 0);
    }

    /// <summary>
    /// Старт последнего сбора, который реально дошёл до провайдера
    /// (Completed / PartiallyCompleted). Зависшие Running и Failed игнорируются —
    /// по ним нельзя судить об отсутствии вакансии.
    /// </summary>
    private async Task<DateTimeOffset?> GetLastSweepAtAsync(Guid queryId, CancellationToken ct)
    {
        var runs = await pg.CollectionRuns
            .AsNoTracking()
            .Where(r => r.SearchQueryId == queryId
                        && (r.Status == CollectionStatus.Completed || r.Status == CollectionStatus.PartiallyCompleted)
                        && r.Fetched > 0)
            .OrderByDescending(r => r.StartedAt)
            .Select(r => (DateTimeOffset?)r.StartedAt)
            .FirstOrDefaultAsync(ct);

        return runs;
    }

    /// <summary>
    /// Линейный расчёт среза зарплат: сортировка → медиана → перцентили.
    /// Учитываются только вакансии с зарплатой в доминирующей валюте.
    /// </summary>
    private QuerySalaryStats? ComputeSalaryStats(Guid queryId, List<Vacancy> vacancies)
    {
        // Доминирующая валюта среза
        var currency = vacancies
            .Where(v => !string.IsNullOrEmpty(v.SalaryCurrency) && (v.SalaryFrom.HasValue || v.SalaryTo.HasValue))
            .GroupBy(v => v.SalaryCurrency!)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .FirstOrDefault();

        if (currency is null) return null;

        var salaries = vacancies
            .Where(v => string.Equals(v.SalaryCurrency, currency, StringComparison.OrdinalIgnoreCase))
            .Select(VacancyScoringService.NormalizeSalary)
            .Where(s => s > 0)
            .OrderBy(s => s)
            .ToList();

        if (salaries.Count < options.MinSalarySample) return null;

        return new QuerySalaryStats
        {
            SearchQueryId = queryId,
            Currency = currency,
            SampleSize = salaries.Count,
            TotalCount = vacancies.Count,
            Median = Percentile(salaries, 0.50m),
            P5 = Percentile(salaries, 0.05m),
            P95 = Percentile(salaries, 0.95m),
            Min = salaries[0],
            Max = salaries[^1]
        };
    }

    /// <summary>Перцентиль ближайшего ранга по отсортированному списку.</summary>
    private static decimal Percentile(IReadOnlyList<decimal> sorted, decimal p)
    {
        if (sorted.Count == 0) return 0m;
        var index = (int)Math.Round(p * (sorted.Count - 1), MidpointRounding.AwayFromZero);
        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }

    private static VacancyFact ToFact(Vacancy v, ulong version) => new()
    {
        Version = version,
        InsertedAt = DateTime.UtcNow,
        VacancyId = v.Id,
        SearchQueryId = v.SearchQueryId,
        ExternalId = v.ExternalId,
        Provider = v.Provider.ToString(),
        Title = v.Title,
        CompanyName = v.CompanyName,
        Location = v.Location,
        Url = v.Url,
        Experience = v.Experience,
        Employment = v.Employment,
        Schedule = v.Schedule,
        SalaryFrom = v.SalaryFrom,
        SalaryTo = v.SalaryTo,
        SalaryCurrency = v.SalaryCurrency,
        SalaryNormalized = v.SalaryNormalized,
        PublishedAt = v.PublishedAt?.UtcDateTime,
        FirstSeenAt = v.FirstSeenAt.UtcDateTime,
        LastSeenAt = v.LastSeenAt.UtcDateTime,
        LastChangedAt = v.LastChangedAt?.UtcDateTime,
        QualityScore = v.QualityScore,
        TrustScore = v.TrustScore,
        IsBlacklist = v.IsBlacklist,
        IsDeleted = v.IsDeleted,
        BlacklistReasons = (long)v.BlacklistReason
    };
}
