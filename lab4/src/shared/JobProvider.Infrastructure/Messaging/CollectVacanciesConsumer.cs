using JobProvider.Infrastructure.Persistence;
using JobProvider.Infrastructure.Services;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace JobProvider.Infrastructure.Messaging;

/// <summary>
/// Консьюмер команды <see cref="CollectVacanciesCommand"/>.
/// Загружает <see cref="Domain.Entities.SearchQuery"/> и делегирует
/// работу <see cref="CollectionOrchestrator"/>. Одновременных сборов может быть
/// столько, сколько задано <c>PrefetchCount</c> в конфигурации RMQ endpoint.
/// </summary>
public class CollectVacanciesConsumer(
    AppDbContext db,
    CollectionOrchestrator orchestrator,
    IConfiguration configuration,
    ILogger<CollectVacanciesConsumer> logger) : IConsumer<CollectVacanciesCommand>
{
    public async Task Consume(ConsumeContext<CollectVacanciesCommand> context)
    {
        var msg = context.Message;

        var query = await db.SearchQueries
            .FirstOrDefaultAsync(q => q.Id == msg.SearchQueryId, context.CancellationToken);

        if (query is null)
        {
            logger.LogWarning("SearchQuery {Id} не найден — команда пропущена", msg.SearchQueryId);
            return;
        }

        if (!query.IsActive && !msg.IsForced)
        {
            logger.LogInformation("SearchQuery {Id} неактивен и команда не форс — пропуск", msg.SearchQueryId);
            return;
        }

        var maxConcurrency = configuration.GetValue("Scheduler:MaxConcurrency", 5);

        logger.LogInformation(
            "Consumer старт: '{Query}' через {Provider} (forced={Forced}, correlationId={Cid})",
            query.Text, msg.Provider, msg.IsForced, msg.CorrelationId);

        await orchestrator.RunCollectionAsync(
            query, msg.Provider, maxConcurrency, msg.IsForced, context.CancellationToken);
    }
}

/// <summary>
/// Определение потребителя для настройки endpoint'а (имя очереди, retry, конкурентность).
/// </summary>
public class CollectVacanciesConsumerDefinition : ConsumerDefinition<CollectVacanciesConsumer>
{
    public CollectVacanciesConsumerDefinition()
    {
        EndpointName = "jobs.collect";
        ConcurrentMessageLimit = 8;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<CollectVacanciesConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.UseMessageRetry(r => r.Exponential(
            retryLimit: 5,
            minInterval: TimeSpan.FromSeconds(2),
            maxInterval: TimeSpan.FromMinutes(2),
            intervalDelta: TimeSpan.FromSeconds(5)));

        if (endpointConfigurator is IRabbitMqReceiveEndpointConfigurator rmq)
        {
            rmq.PrefetchCount = 8;
        }
    }
}
