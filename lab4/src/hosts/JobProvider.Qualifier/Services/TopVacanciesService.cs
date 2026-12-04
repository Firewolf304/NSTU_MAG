using JobProvider.Domain.DTO;
using JobProvider.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobProvider.Qualifier.Services;

/// <summary>
/// Отдача «топ-N подходящих вакансий» по запросу.
/// Читает из ClickHouse (FINAL — дедупликация версий), исключая блэклист и удалённые.
/// </summary>
public class TopVacanciesService(ClickHouseDbContext ch, QualifierOptions options)
{
    /// <summary>
    /// Топ вакансий по запросу: без блэклиста, без удалённых,
    /// отсортированы по взвешенному рейтингу (качество + доверие + бонус за зарплату).
    /// Ранжирование и LIMIT выполняются на стороне ClickHouse — в приложение едет только топ.
    /// </summary>
    public async Task<List<TopVacancyDto>> GetTopAsync(Guid searchQueryId, CancellationToken ct = default)
    {
        // Параметры не используются намеренно: EF-провайдер ClickHouse рендерит их как "{p0}",
        // что конфликтует с нативным синтаксисом параметров ClickHouse "{name:Type}" и падает
        // с SYNTAX_ERROR. Guid форматируется в канонический вид ("D") — инъекция невозможна.
        var id = searchQueryId.ToString("D");
        var limit = Math.Max(options.TopCount, 1);

        // FINAL гарантирует, что берём последнюю версию строки из ReplacingMergeTree.
#pragma warning disable EF1002 // Значения санитизированы выше (Guid + int), параметры ClickHouse несовместимы с EF
        var candidates = await ch.VacancyFacts

            .FromSqlRaw($"""
                SELECT *
                FROM vacancy_facts FINAL
                WHERE SearchQueryId = toUUID('{id}')
                  AND IsBlacklist = 0
                  AND IsDeleted = 0
                ORDER BY
                    0.5 * QualityScore
                  + 0.4 * TrustScore
                  + 0.1 * (SalaryNormalized > 0) DESC,
                    LastSeenAt DESC
                LIMIT {limit}
                """)
            .AsNoTracking()
            .ToListAsync(ct);
#pragma warning restore EF1002

        return candidates

            .Select(f => new TopVacancyDto(
                f.VacancyId,
                f.Title,
                f.CompanyName,
                f.Location,
                f.SalaryNormalized,
                f.SalaryCurrency,
                f.Url,
                f.QualityScore,
                f.TrustScore))
            .ToList();
    }
}
