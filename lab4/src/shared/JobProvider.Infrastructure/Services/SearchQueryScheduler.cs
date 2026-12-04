using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Messaging;
using JobProvider.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace JobProvider.Infrastructure.Services;

/// <summary>
/// Планировщик поисковых запросов: атомарно выбирает «созревшие» запросы
/// (NextRunAt &lt;= now), передвигает их NextRunAt на следующий тик и публикует
/// команды <see cref="CollectVacanciesCommand"/> в RabbitMQ.
/// </summary>
/// <remarks>
/// Ключевые свойства:
/// <list type="bullet">
///   <item>Не блокируется на выполнении сбора — только диспатчит команды.</item>
///   <item>Idempotent: одновременный запуск нескольких инстансов безопасен
///         за счёт <c>UPDATE ... WHERE NextRunAt &lt;= now</c> с RETURNING.</item>
///   <item>Форс-режим (<see cref="EnqueueForceAsync"/>) не сдвигает <c>NextRunAt</c>
///         и не отменяет очередной регулярный запуск.</item>
/// </list>
/// </remarks>
public class SearchQueryScheduler(
    AppDbContext db,
    IPublishEndpoint publishEndpoint,
    IConfiguration configuration,
    ILogger<SearchQueryScheduler> logger)
{
    /// <summary>
    /// Выбрать «созревшие» запросы, сдвинуть их NextRunAt и опубликовать команды.
    /// Возвращает число запланированных команд.
    /// </summary>
    public async Task<int> DispatchDueAsync(CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;

        // 1. Кандидаты: только активные, у которых время пришло.
        var dueQueries = await db.SearchQueries
            .Where(q => q.IsActive && q.NextRunAt <= now)
            .ToListAsync(ct);

        if (dueQueries.Count == 0)
            return 0;

        var providers = GetActiveProviders();
        var published = 0;

        foreach (var query in dueQueries)
        {
            // 2. Атомарный «захват»: сдвигаем NextRunAt только если он всё ещё <= now.
            //    Если другой инстанс уже сдвинул — 0 строк, пропускаем.
            var claimed = await db.SearchQueries
                .Where(q => q.Id == query.Id && q.NextRunAt <= now)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(q => q.NextRunAt, _ => now + query.RefreshInterval), ct);

            if (claimed == 0)
            {
                logger.LogDebug("Запрос {QueryId} уже захвачен другим инстансом — пропуск", query.Id);
                continue;
            }

            foreach (var providerType in providers)
            {
                await publishEndpoint.Publish(new CollectVacanciesCommand
                {
                    SearchQueryId = query.Id,
                    Provider = providerType,
                    IsForced = false
                }, ct);
                published++;
            }

            logger.LogInformation(
                "Запланирован сбор для '{Query}'. Следующий тик: {Next}",
                query.Text, now + query.RefreshInterval);
        }

        return published;
    }

    /// <summary>
    /// Форсированный запуск сбора для конкретного запроса.
    /// Не сдвигает <c>NextRunAt</c> — плановый цикл продолжает идти в своём темпе.
    /// Rate-limit провайдера уважается на уровне HTTP-хендлера.
    /// </summary>
    public async Task EnqueueForceAsync(Guid searchQueryId, ProviderType? provider = null, CancellationToken ct = default)
    {
        var providers = provider is not null ? [provider.Value] : GetActiveProviders();

        foreach (var providerType in providers)
        {
            await publishEndpoint.Publish(new CollectVacanciesCommand
            {
                SearchQueryId = searchQueryId,
                Provider = providerType,
                IsForced = true
            }, ct);
        }

        logger.LogInformation("Форс-запуск запроса {QueryId} по {Count} провайдерам", searchQueryId, providers.Count);
    }

    /// <summary>
    /// Список активных провайдеров из конфигурации.
    /// </summary>
    private List<ProviderType> GetActiveProviders()
    {
        var names = configuration.GetSection("ActiveProviders").Get<List<string>>() ?? ["HeadHunter"];
        return names
            .Select(n => Enum.TryParse<ProviderType>(n, true, out var p) ? (ProviderType?)p : null)
            .Where(p => p.HasValue)
            .Select(p => p!.Value)
            .ToList();
    }
}
